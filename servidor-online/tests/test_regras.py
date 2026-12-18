"""Regras de queda pelo painel (regras.py): validação, versão, o que vai para os launchers e a mesma conta do launcher."""
import os
import sys
import tempfile
import unittest

os.environ["DATA_DIR"] = tempfile.mkdtemp(prefix="regras-teste-")
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import regras  # noqa: E402

BOA = {"codigo": "falta_vcredist", "frases": "VCRUNTIME140.dll\nwas not found", "ports": "vodka, sherex",
       "conselho_pt": "Falta o Visual C++ da Microsoft. Instale o pacote 2015-2022 x64 e abra de novo.",
       "correcao": "Reinstall", "nota": "report #999"}


class RegrasTests(unittest.TestCase):
    def setUp(self):
        if os.path.exists(regras.STATE):
            os.remove(regras.STATE)

    def test_salva_e_publica(self):
        code, r = regras.save({"regras": [BOA]})
        self.assertEqual(code, 200, r)
        self.assertEqual(r["versao"], 1)
        pub = regras.public()
        self.assertEqual(pub["versao"], 1)
        rule = pub["regras"][0]
        self.assertEqual(rule["frases"], ["vcruntime140.dll", "was not found"])
        self.assertEqual(rule["ports"], ["sherex", "vodka"])
        self.assertNotIn("nota", rule)
        self.assertEqual(rule["port_alvo"], "")
        self.assertEqual(regras.save({"regras": [BOA]})[1]["versao"], 2)

    def test_inativa_nao_vai(self):
        regras.save({"regras": [dict(BOA, ativa=False)]})
        self.assertEqual(regras.public()["regras"], [])
        self.assertEqual(len(regras.admin_list()[1]["regras"]), 1)

    def test_erros_nao_mudam_nada(self):
        regras.save({"regras": [BOA]})
        for bad, why in [(dict(BOA, codigo="Com Espaço"), "código"), (dict(BOA, frases="abc"), "frase"),
                         (dict(BOA, conselho_pt=""), "conselho"), (dict(BOA, correcao="FormatC"), "correção"),
                         ([BOA, BOA], "repetido")]:
            code, r = regras.save({"regras": bad if isinstance(bad, list) else [bad]})
            self.assertEqual(code, 400, why)
        self.assertEqual(regras.public()["versao"], 1)
        self.assertEqual(regras.save({"regras": [BOA] * 101})[0], 400)
        self.assertEqual(regras.save({"x": 1})[0], 400)

    def test_texto_limpo(self):
        code, _ = regras.save({"regras": [dict(BOA, conselho_pt="Linha\x00 com\ncontrole " + "x" * 900)]})
        self.assertEqual(code, 200)
        t = regras.public()["regras"][0]["conselho_pt"]
        self.assertNotIn("\x00", t)
        self.assertNotIn("\n", t)
        self.assertLessEqual(len(t), 600)

    def test_troca_de_port(self):
        regras.save({"regras": [dict(BOA, correcao="ChangePort", port_alvo="OldWolf")]})
        self.assertEqual(regras.public()["regras"][0]["port_alvo"], "oldwolf")

    def test_match(self):
        regras.save({"regras": [BOA]})
        rs = regras.public()["regras"]
        self.assertIsNotNone(regras.match(rs, "The code execution cannot proceed because VCRUNTIME140.dll was not found", "vodka"))
        self.assertIsNone(regras.match(rs, "VCRUNTIME140.dll was not found", "larp"))
        self.assertIsNone(regras.match(rs, "VCRUNTIME140.dll", "vodka"))


if __name__ == "__main__":
    unittest.main()
