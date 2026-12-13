"""As contas do site (sitestats.py): eventos, resumo e os downloads do GitHub.  python tests/test_sitestats.py"""

import datetime
import http.client
import json
import os
import sys
import tempfile
import threading
import unittest
from unittest.mock import patch

os.environ.setdefault("DATA_DIR", tempfile.mkdtemp(prefix="site-teste-"))
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import sitestats  # noqa: E402
import online  # noqa: E402

V1, V2 = "a" * 32, "b" * 32
UA = "Mozilla/5.0 (Windows NT 10.0) Chrome/130"


def hoje(menos=0):
    return (datetime.datetime.utcnow().date() - datetime.timedelta(days=menos)).isoformat()


class Base(unittest.TestCase):
    def setUp(self):
        db = sitestats._db()
        with sitestats.relatorios._db_lock:
            for t in ("site_conta", "site_visitante", "site_download"):
                db.execute(f"DELETE FROM {t}")
            db.commit()
        sitestats._ips.clear()


class Eventos(Base):
    def test_visita_conta_tudo(self):
        with patch.object(sitestats.geo, "place", return_value=("BR", "SP")):
            st, _ = sitestats.evento({"t": "visita", "v": V1, "ref": "https://www.youtube.com/watch?v=x", "utm": "Video-1",
                                      "lang": "en", "nav": "chrome", "os": "windows", "mob": False}, "1.2.3.4", UA)
            self.assertEqual(st, 200)
            sitestats.evento({"t": "visita", "v": V1, "lang": "xx", "nav": "<script>", "os": "beos", "mob": True}, "1.2.3.4", UA)
            sitestats.evento({"t": "visita", "v": V2}, "5.6.7.8", UA)
        r = sitestats.resumo(7)
        self.assertEqual((r["totais"]["visitas"], r["totais"]["unicos"]), (3, 2))
        top = {k: dict(v) for k, v in r["top"].items()}
        self.assertEqual(top["origem"], {"youtube.com": 1, "direto": 2})
        self.assertEqual(top["campanha"], {"video-1": 1})
        self.assertEqual(top["lingua"], {"pt": 2, "en": 1})
        self.assertEqual(top["navegador"], {"chrome": 1, "outro": 2})
        self.assertEqual(top["sistema"], {"windows": 1, "outro": 2})
        self.assertEqual(top["aparelho"], {"computador": 2, "celular": 1})
        self.assertEqual(top["pais"], {"BR": 3})
        self.assertEqual(r["dias"][-1], {"dia": hoje(), "visitas": 3, "unicos": 2, "baixar": 0})
        self.assertEqual(len(r["dias"]), 7)

    def test_secao_e_clique(self):
        sitestats.evento({"t": "secao", "v": V1, "s": "ports"}, "ip", UA)
        sitestats.evento({"t": "clique", "v": V1, "c": "baixar-windows"}, "ip", UA)
        sitestats.evento({"t": "clique", "v": V1, "c": "baixar-linux"}, "ip", UA)
        sitestats.evento({"t": "clique", "v": V1, "c": "discord"}, "ip", UA)
        r = sitestats.resumo(1)
        self.assertEqual(r["totais"]["baixar"], 2)
        self.assertEqual(dict(r["top"]["secao"]), {"ports": 1})
        self.assertEqual(dict(r["top"]["clique"]), {"baixar-windows": 1, "baixar-linux": 1, "discord": 1})

    def test_invalidos(self):
        for d in [None, [], {"t": "x", "v": V1}, {"t": "visita", "v": "curto"}, {"t": "visita", "v": V1.upper()},
                  {"t": "secao", "v": V1, "s": "../etc"}, {"t": "clique", "v": V1, "c": ""}]:
            self.assertEqual(sitestats.evento(d, "ip", UA)[0], 400, d)
        self.assertEqual(sitestats.resumo(1)["totais"]["visitas"], 0)

    def test_robo_nao_conta(self):
        self.assertEqual(sitestats.evento({"t": "visita", "v": V1}, "ip", "Googlebot/2.1")[0], 200)
        self.assertEqual(sitestats.evento({"t": "visita", "v": V1}, "ip", "HeadlessChrome/120")[0], 200)
        self.assertEqual(sitestats.resumo(1)["totais"]["visitas"], 0)

    def test_limite_por_ip(self):
        with patch.object(sitestats, "POR_IP_HORA", 3):
            st = [sitestats.evento({"t": "secao", "v": V1, "s": "faq"}, "9.9.9.9", UA)[0] for _ in range(5)]
            self.assertEqual(st, [200, 200, 200, 429, 429])
            self.assertEqual(sitestats.evento({"t": "secao", "v": V1, "s": "faq"}, "8.8.8.8", UA)[0], 200)


class Downloads(Base):
    REL = [{"tag_name": "launcher-v4.5.1", "assets": [{"name": "LauncherDoRafa.exe", "download_count": 100},
                                                      {"name": "LauncherDoRafa-linux-x64", "download_count": 10},
                                                      {"name": "LauncherDoRafa.exe.sha256", "download_count": 999}]},
           {"tag_name": "launcher-v4.10.0", "assets": [{"name": "LauncherDoRafa.exe", "download_count": 5}]},
           {"tag_name": "backup-larp-1", "assets": [{"name": "LauncherDoRafa.exe", "download_count": 50}]}]

    def test_totais(self):
        self.assertEqual(sitestats.totais(self.REL), {("launcher-v4.5.1", "windows"): 100, ("launcher-v4.5.1", "linux"): 10,
                                                      ("launcher-v4.10.0", "windows"): 5})

    def test_por_dia_e_versoes(self):
        sitestats.guardar_downloads({("launcher-v4.5.1", "windows"): 100, ("launcher-v4.5.1", "linux"): 10}, hoje(2))
        sitestats.guardar_downloads({("launcher-v4.5.1", "windows"): 130, ("launcher-v4.5.1", "linux"): 12}, hoje(1))
        sitestats.guardar_downloads({("launcher-v4.5.1", "windows"): 150, ("launcher-v4.5.1", "linux"): 12,
                                     ("launcher-v4.10.0", "windows"): 7}, hoje())
        d = sitestats.resumo(7)["downloads"]
        self.assertEqual((d["total"], d["windows"], d["linux"]), (169, 157, 12))
        self.assertEqual(d["por_dia"], [{"dia": hoje(1), "windows": 30, "linux": 2}, {"dia": hoje(), "windows": 27, "linux": 0}])
        self.assertEqual([v["tag"] for v in d["versoes"]], ["launcher-v4.10.0", "launcher-v4.5.1"])
        # o mesmo dia lido de novo troca o total, não soma
        sitestats.guardar_downloads({("launcher-v4.5.1", "windows"): 160}, hoje())
        self.assertEqual(sitestats.resumo(7)["downloads"]["windows"], 167)

    def test_tags_estranhas_nao_quebram(self):
        sitestats.guardar_downloads({("launcher-v4.5.1", "windows"): 1, ("launcher-v4.5.1-beta", "windows"): 1,
                                     ("launcher-teste", "windows"): 1, ("launcher-v4.x.1", "linux"): 1})
        self.assertEqual(len(sitestats.resumo(1)["downloads"]["versoes"]), 4)


class Http(Base):
    @classmethod
    def setUpClass(cls):
        cls.srv = online.Server(("127.0.0.1", 0), online.Handler)
        cls.porta = cls.srv.server_address[1]
        threading.Thread(target=cls.srv.serve_forever, daemon=True).start()

    @classmethod
    def tearDownClass(cls):
        cls.srv.shutdown()
        cls.srv.server_close()

    def pede(self, metodo, caminho, corpo=None, cab=None):
        c = http.client.HTTPConnection("127.0.0.1", self.porta, timeout=10)
        try:
            c.request(metodo, caminho, corpo, cab or {})
            r = c.getresponse()
            return r.status, json.loads(r.read() or b"null")
        finally:
            c.close()

    def test_evento_e_painel(self):
        corpo = json.dumps({"t": "clique", "v": V1, "c": "baixar-windows"}).encode()
        st, obj = self.pede("POST", "/site/evento", corpo, {"Content-Type": "text/plain;charset=UTF-8", "User-Agent": UA})
        self.assertEqual((st, obj), (200, {"ok": True}))
        self.assertEqual(self.pede("POST", "/site/evento", b"{quebrado", {"User-Agent": UA})[0], 400)
        with patch.object(online.relatorios, "ADMIN_KEY", "senha-de-teste-bem-comprida"):
            self.assertEqual(self.pede("GET", "/api/site")[0], 403)
            st, obj = self.pede("GET", "/api/site?dias=30", cab={"X-Painel-Key": "senha-de-teste-bem-comprida"})
            self.assertEqual(st, 200)
            self.assertEqual(len(obj["dias"]), 30)
            self.assertEqual(obj["totais"]["baixar"], 1)


if __name__ == "__main__":
    unittest.main()
