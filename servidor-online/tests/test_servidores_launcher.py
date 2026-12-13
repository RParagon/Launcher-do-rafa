"""Quantos do launcher estão em cada servidor do sixm: o "server" do /ping vira só a conta, por certificado."""
import os
import sys
import tempfile
import unittest

os.environ.setdefault("DATA_DIR", tempfile.mkdtemp(prefix="servidores-teste-"))
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import online  # noqa: E402
import sixm  # noqa: E402

FP1, FP2 = "a" * 64, "b" * 64


class ServidoresLauncherTests(unittest.TestCase):
    def setUp(self):
        with online.lock:
            online.seen.clear()
            online.sixm_since.clear()
        sixm._cache.update(at=0.0, ok_at=0.0, servers={}, error="")

    def ping(self, uid, data):
        with online.lock:
            return online.Handler.ping(None, uid, data, "127.0.0.1")

    def test_conta_por_servidor(self):
        self.ping("1" * 32, {"port": "donniealpha", "playing": True, "server": FP1})
        self.ping("2" * 32, {"port": "larp", "playing": True, "server": FP1})
        self.ping("3" * 32, {"port": "larp", "playing": True, "server": FP2})
        self.ping("4" * 32, {"port": "larp", "playing": False, "server": FP2})    # jogo fechado: não conta
        self.ping("5" * 32, {"port": "larp", "playing": True, "server": "nao-hex"})  # inválido: ignorado
        self.ping("6" * 32, {"port": "larp", "playing": True})                      # launcher antigo
        with online.lock:
            c = online.counts()
        self.assertEqual(c["servers"], {FP1: 2, FP2: 1})
        self.assertEqual(c["playing"], 5)

    def test_trocar_de_servidor_manda_a_conta_nova(self):
        self.ping("1" * 32, {"port": "larp", "playing": True, "server": FP1})
        before = online.version[0]
        self.ping("1" * 32, {"port": "larp", "playing": True, "server": FP2})
        self.assertGreater(online.version[0], before)
        with online.lock:
            self.assertEqual(online.counts()["servers"], {FP2: 1})

    def test_tupla_antiga_nao_quebra(self):
        with online.lock:
            online.seen["7" * 32] = (0, "nvidia", True, "127.0.0.1")
            self.assertEqual(online.counts()["servers"], {})


    # ---- o painel do sixm (GET /api/sixm): quem, onde e desde quando

    def lista(self):
        return sixm.parse_list({"servers": [
            {"name": "Servidor BR", "description": "RP 24h", "join": "1.2.3.4:30120", "fingerprint": FP1, "players": ["Ana", "Bia", 7, ""], "max_players": 64},
            {"name": "Vazio", "join": "5.6.7.8:30120", "fingerprint": "C" * 64, "players": [], "max_players": 32},
            {"name": "torto", "fingerprint": "nao-hex"}, "lixo"]})

    def test_lista_publica_ignora_o_torto(self):
        l = self.lista()
        self.assertEqual(set(l), {FP1, "c" * 64})
        self.assertEqual(l[FP1]["jogadores"], ["Ana", "Bia", "7"])
        self.assertEqual((l[FP1]["total"], l[FP1]["max"], l[FP1]["endereco"]), (3, 64, "1.2.3.4:30120"))

    def test_desde_quando_e_saida(self):
        uid = "1" * 32
        self.ping(uid, {"port": "larp", "playing": True, "server": FP1})
        first = online.sixm_since[uid]
        self.ping(uid, {"port": "larp", "playing": True, "server": FP1})
        self.assertEqual(online.sixm_since[uid], first)            # continua no mesmo: não zera
        self.ping(uid, {"port": "larp", "playing": True, "server": FP2})
        self.assertEqual(online.sixm_since[uid][0], FP2)           # trocou: conta de novo
        self.ping(uid, {"port": "larp", "playing": False})
        self.assertNotIn(uid, online.sixm_since)                   # fechou o jogo: saiu

    def test_snapshot_junta_lista_e_nossos(self):
        people = [("1" * 32, "larp", FP1, 100.0), ("2" * 32, "vodka", FP1, 50.0), ("3" * 32, "larp", FP2, 10.0)]
        d = sixm.snapshot(people, now=1000.0, fetch=self.lista)
        self.assertEqual((d["nossos"], d["servidores_com_nossos"], d["servidores"], d["jogadores_nos_servidores"]), (3, 2, 2, 3))
        br = d["lista"][0]
        self.assertEqual(br["nome"], "Servidor BR")
        self.assertEqual([p["port"] for p in br["nossos"]], ["vodka", "larp"])   # quem entrou antes vem primeiro
        self.assertTrue(all(p["nome"].startswith("Jogador ") and not p["apelido"] for p in br["nossos"]))
        fora = next(s for s in d["lista"] if s["fp"] == FP2)
        self.assertEqual((fora["nome"], fora["na_lista"], fora["total"]), ("Fora da lista pública", False, None))
        self.assertEqual(d["lista"][-1]["nossos"], [])                            # o vazio vai para o fim

    def test_lista_fora_do_ar_fica_a_ultima(self):
        sixm.public_list(now=1000.0, fetch=self.lista)
        def falha():
            raise OSError("fora")
        servers, at, err = sixm.public_list(now=1000.0 + sixm.LIST_EVERY + 1, fetch=falha)
        self.assertEqual((len(servers), at), (2, 1000.0))
        self.assertIn("não respondeu", err)
        _, at2, _ = sixm.public_list(now=1000.0 + sixm.LIST_EVERY + 2, fetch=self.lista)
        self.assertEqual(at2, 1000.0)                                             # dentro do intervalo: não busca de novo

if __name__ == "__main__":
    unittest.main()
