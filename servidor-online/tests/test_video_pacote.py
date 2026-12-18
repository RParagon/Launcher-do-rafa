"""Pacote de envios de vídeo (videos.py): o Pix do pacote, os créditos só depois do pagamento confirmado (uma vez só),
o envio sem o Pix de R$ 1 gastando crédito e o crédito de volta num vídeo recusado."""
import io
import os
import sys
import tempfile
import unittest
import uuid
from unittest.mock import patch

os.environ["DATA_DIR"] = tempfile.mkdtemp(prefix="video-pacote-teste-")
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import doacao  # noqa: E402
import relatorios  # noqa: E402
import videos  # noqa: E402

MP4 = b"\x00\x00\x00\x18ftypmp42" + b"\x00" * 100


class FakeMP:
    """O Mercado Pago de mentira: os Pix criados e o que cada um responde."""

    def __init__(self):
        self.pay = {}

    def create(self, valor, ip, description=""):
        pid = str(uuid.uuid4().int % 10**12)
        self.pay[pid] = {"id": pid, "status": "pending", "description": description, "transaction_amount": round(float(valor), 2)}
        return 200, {"id": pid, "pix": "000201-pix-" + pid, "valor": round(float(valor), 2), "expira": 0}

    def payment(self, pid):
        return dict(self.pay[str(pid)]) if str(pid) in self.pay else None


class VideoPacoteTests(unittest.TestCase):
    def setUp(self):
        self.mp = FakeMP()
        self.patches = [patch.object(doacao, "TOKEN", "teste"), patch.object(doacao, "create", self.mp.create),
                        patch.object(doacao, "payment", self.mp.payment), patch.object(doacao, "_record", lambda r: None),
                        patch.object(videos, "PIX_ON", True), patch.object(videos, "make_thumb", lambda vid: False)]
        for p in self.patches:
            p.start()
        self.uid = uuid.uuid4().hex
        videos._by_ip.clear()

    def tearDown(self):
        for p in self.patches:
            p.stop()

    def send(self, port, pid="", ip="1.2.3.4"):
        return videos.upload_part(port, self.uid, pid, "Tester", "", uuid.uuid4().hex, 0, len(MP4), len(MP4), io.BytesIO(MP4), ip)

    def first_video(self):
        """O primeiro vídeo, pago com o Pix de R$ 1 normal."""
        code, pix = videos.create_pix("vodka", self.uid, "9.9.9.9")
        self.assertEqual(code, 200)
        self.mp.pay[pix["id"]]["status"] = "approved"
        code, r = self.send("vodka", pix["id"])
        self.assertEqual(code, 200, r)
        return r["id"]

    def test_pacote(self):
        vid = self.first_video()
        code, p = videos.create_pack(vid, 10, 80, "9.9.9.9")
        self.assertEqual(code, 200, p)
        self.assertEqual((p["qtd"], p["valor"]), (10, 80.0))
        # antes de pagar: nada muda
        self.assertTrue(videos.listing("larp", self.uid)["pix"])
        self.assertEqual(videos.listing("larp", self.uid)["creditos"], 0)
        self.assertEqual(self.send("larp")[0], 402, "sem crédito e sem Pix: não envia")
        # pago: os 10 créditos entram, uma vez só
        self.mp.pay[p["id"]]["status"] = "approved"
        info = videos.listing("larp", self.uid)
        self.assertEqual((info["pix"], info["creditos"]), (False, 10))
        videos._settle()
        videos._settle()
        self.assertEqual(videos.listing("larp", self.uid)["creditos"], 10, "o mesmo pagamento não soma de novo")
        self.assertEqual(videos.create_pix("larp", self.uid, "9.9.9.9"), (200, {"sem_pix": True, "creditos": 10}))
        code, r = self.send("larp", ip="5.5.5.5")
        self.assertEqual(code, 200, r)
        self.assertEqual(videos.listing("larp", self.uid)["creditos"], 9)
        self.assertEqual(self.send("larp", ip="5.5.5.6")[0], 409, "continua um vídeo esperando por port")
        # recusado: o crédito volta
        self.assertEqual(videos.decide(r["id"], False)[0], 200)
        self.assertEqual(videos.listing("larp", self.uid)["creditos"], 10)
        # o envio com crédito no envio inteiro (sem partes) também gasta um
        code, r = videos.upload("larp", self.uid, "", "Tester", "", len(MP4), io.BytesIO(MP4), "6.6.6.6")
        self.assertEqual(code, 200, r)
        self.assertEqual(videos.listing("larp", self.uid)["creditos"], 9)
        adm = videos.admin_list()
        mine = [x for x in adm["pacotes"] if x["pid"] == p["id"]][0]
        self.assertEqual((mine["status"], mine["creditos"], mine["comprados"]), ("pago", 9, 10))
        self.assertTrue(any(v["id"] == r["id"] and v["credito"] == 1 for v in adm["videos"]))

    def test_pix_errado_nao_vale(self):
        vid = self.first_video()
        code, p = videos.create_pack(vid, 10, 80, "9.9.9.9")
        self.assertEqual(code, 200)
        # pago com valor menor: não vale
        self.mp.pay[p["id"]].update(status="approved", transaction_amount=8.0)
        self.assertEqual(videos.listing("larp", self.uid)["creditos"], 0)
        # um Pix de vídeo comum (outra descrição) não vira pacote, e o Pix do pacote não serve de Pix de vídeo
        self.mp.pay[p["id"]].update(transaction_amount=80.0, description=videos.DESCRIPTION)
        self.assertEqual(videos.listing("larp", self.uid)["creditos"], 0)
        self.mp.pay[p["id"]].update(description=videos.PACK_DESCRIPTION)
        self.assertFalse(videos._paid(p["id"]), "o Pix do pacote não é aceito como o Pix de R$ 1 de um vídeo")
        # cancelado: deixa de esperar
        code, p2 = videos.create_pack(vid, 5, 40, "9.9.9.9")
        self.mp.pay[p2["id"]]["status"] = "cancelled"
        videos._settle()
        st = {x["pid"]: x["status"] for x in videos.admin_list()["pacotes"]}
        self.assertEqual(st[p2["id"]], "vencido")

    def test_validacao(self):
        vid = self.first_video()
        self.assertEqual(videos.create_pack(vid, 0, 80, "x")[0], 400)
        self.assertEqual(videos.create_pack(vid, videos.PACK_MAX + 1, 80, "x")[0], 400)
        self.assertEqual(videos.create_pack(999999, 10, 80, "x")[0], 404)
        self.assertEqual(videos.create_pack("abc", 10, 80, "x")[0], 400)
        with patch.object(videos, "PIX_ON", False):
            self.assertEqual(videos.create_pack(vid, 10, 80, "x")[0], 503)


if __name__ == "__main__":
    unittest.main()


class PacoteJaPagoTests(VideoPacoteTests):
    def test_pacote(self):  # o de cima já roda na outra classe
        pass

    def test_liberar_pacote_pago_por_fora(self):
        vid = self.first_video()
        self.assertEqual(videos.grant_pack(vid, 0, 80)[0], 400)
        self.assertEqual(videos.grant_pack(99999, 10, 80)[0], 404)
        code, r = videos.grant_pack(vid, 10, 80)
        self.assertEqual(code, 200, r)
        self.assertEqual((r["qtd"], r["creditos"]), (10, 10))
        # sem Mercado Pago nenhum: já vale, em qualquer port
        info = videos.listing("larp", self.uid)
        self.assertEqual((info["pix"], info["creditos"]), (False, 10))
        for i, port in enumerate(["larp", "sherex", "kovak"]):
            code, s = self.send(port, ip=f"6.6.6.{i}")
            self.assertEqual(code, 200, s)
        self.assertEqual(videos.listing("larp", self.uid)["creditos"], 7)
        videos._settle()  # o conferir do Mercado Pago não mexe no pacote já pago
        self.assertEqual(videos.listing("larp", self.uid)["creditos"], 7)
        packs = [p for p in videos.admin_list()["pacotes"] if p["video"] == vid]
        self.assertEqual([(p["status"], p["qtd"], p["valor"]) for p in packs], [("pago", 10, 80.0)])
