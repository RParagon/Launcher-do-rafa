"""O que pesa nas quedas (/api/opcoes), com partidas de mentira:  python -m unittest discover -s tests"""

import os
import sys
import tempfile
import unittest

os.environ["DATA_DIR"] = tempfile.mkdtemp(prefix="opcoes-teste-")
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import relatorios  # noqa: E402


def partida(pc, fg, caiu, minutos, menu=False, vram=8):
    relatorios.add_session({
        "pc": pc, "port": "donnie", "version": "v0.2.2", "gpu": "NVIDIA GeForce RTX 4060", "vram": vram,
        "result": "caiu" if caiu else "ok", "minutes": minutos, "known": "driver_caiu" if caiu else None,
        "settings": {"DONNIE_MENU_FRAMEGEN": fg} if fg else {"DONNIE_MENU_CONSOLE": "series-s"},
        "mod_menu": {"tag": "modmenu-x", "engine": "lrafa", "started": True} if menu else None})


class Opcoes(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # um banco só deste teste: outro teste pode ter importado o relatorios antes, com o banco na pasta do código
        cls._antes = (relatorios.DB_PATH, relatorios._db)
        relatorios.DB_PATH = os.path.join(tempfile.mkdtemp(prefix="opcoes-teste-"), "relatorios.db")
        relatorios._db = None
        # 6 PCs jogam com e sem a geração de quadros: com ela (FG=2) caem quase sempre, sem ela quase nunca
        for i in range(6):
            pc = f"pc{i}"
            for _ in range(3):
                partida(pc, "2", True, 4, menu=i % 2 == 0)
            for _ in range(3):
                partida(pc, "", False, 30, menu=i % 2 == 0)
        # uma partida sem as configurações (launcher antigo): fica de fora
        relatorios.add_session({"pc": "velho", "port": "donnie", "result": "caiu", "minutes": 1})
        cls.r = relatorios.settings_impact("donnie", 14, min_sessions=3)

    @classmethod
    def tearDownClass(cls):
        relatorios._db.close()
        relatorios.DB_PATH, relatorios._db = cls._antes

    def opcao(self, key):
        return next(o for o in self.r["options"] if o["key"] == key)

    def test_fora_sem_configuracoes(self):
        self.assertEqual(self.r["sessions"], 36)

    def test_geracao_de_quadros(self):
        fg = self.opcao("DONNIE_MENU_FRAMEGEN")
        vals = {v["value"]: v for v in fg["values"]}
        self.assertEqual(set(vals), {"2", "padrão"})
        self.assertEqual(vals["2"]["crashed"], 1.0)
        self.assertEqual(vals["padrão"]["crashed"], 0.0)
        self.assertEqual(fg["spread"], 1.0)
        self.assertEqual(vals["2"]["per_hour"], 15.0)  # 18 quedas em 72 minutos
        self.assertEqual(vals["2"]["known"], [("driver_caiu", 18)])
        sp = vals["2"]["same_pc"]
        self.assertEqual(sp["pcs"], 6)
        self.assertEqual((sp["with"]["crashed"], sp["without"]["crashed"]), (1.0, 0.0))
        self.assertTrue(fg["main"])
        self.assertEqual(fg["name"], "FG")

    def test_mod_menu_e_cruzamento(self):
        menu = {v["value"]: v for v in self.opcao("MOD_MENU")["values"]}
        self.assertEqual(menu["ligado"]["crashed"], menu["desligado"]["crashed"])  # o menu não muda nada aqui
        cruz = {v["value"] for v in self.opcao("DONNIE_MENU_FRAMEGEN+MOD_MENU")["values"]}
        self.assertIn("2 + mod menu ligado", cruz)
        self.assertIn("padrão + mod menu desligado", cruz)
        # a que mais muda as quedas vem primeiro
        self.assertEqual(self.r["options"][0]["spread"], 1.0)

    def test_versao_do_menu_e_do_port(self):
        menu = {v["value"]: v for v in self.opcao("MOD_MENU_VER")["values"]}
        self.assertEqual(set(menu), {"x", "sem mod menu"})
        self.assertEqual(menu["x"]["sessions"], 18)
        # uma versão só do port: não há o que comparar
        self.assertNotIn("PORT_VER", {o["key"] for o in self.r["options"]})

    def test_port_sem_partidas(self):
        r = relatorios.settings_impact("larp", 14)
        self.assertEqual((r["sessions"], r["options"]), (0, []))


if __name__ == "__main__":
    unittest.main()
