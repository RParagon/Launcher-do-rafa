"""Partidas medidas de verdade (launcher 4.5.29+): mediana, 1% pior, o menor mantido e a chave das configurações."""
import os
import sys
import tempfile
import unittest

os.environ["DATA_DIR"] = tempfile.mkdtemp(prefix="medidas-teste-")
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import relatorios  # noqa: E402


class Medidas(unittest.TestCase):
    def ultima(self):
        return relatorios.db().execute(
            "SELECT fps_median, fps_p1, fps_hold, cfg_key FROM sessions ORDER BY rowid DESC LIMIT 1").fetchone()

    def test_guarda(self):
        relatorios.add_session({"pc": "a" * 32, "port": "vodka", "minutes": 30, "result": "ok",
                                "fps_median": 61.5, "fps_p1": 33.2, "fps_hold": 41, "cfg_key": "A1B2c3d4e5f6"})
        self.assertEqual(tuple(self.ultima()), (61.5, 33.2, 41.0, "a1b2c3d4e5f6"))

    def test_limite(self):
        relatorios.add_session({"pc": "c" * 32, "port": "vodka", "minutes": 30, "result": "ok", "gpu_busy": 57.5, "fps_limit": "CPU"})
        relatorios.add_session({"pc": "c" * 32, "port": "vodka", "minutes": 30, "result": "ok", "gpu_busy": 500, "fps_limit": "hack"})
        rows = relatorios.db().execute("SELECT gpu_busy, fps_limit FROM sessions WHERE rowid > (SELECT MAX(rowid) - 2 FROM sessions) ORDER BY rowid").fetchall()
        self.assertEqual([tuple(r) for r in rows], [(57.5, "cpu"), (None, None)])

    def test_launcher_velho_e_lixo(self):
        relatorios.add_session({"pc": "b" * 32, "port": "vodka", "minutes": 3, "result": "ok"})
        self.assertEqual(tuple(self.ultima()), (None, None, None, None))
        relatorios.add_session({"pc": "b" * 32, "port": "vodka", "minutes": 3, "result": "ok",
                                "fps_median": 99999, "cfg_key": "'; DROP TABLE sessions;--zz"})
        med, _, _, key = self.ultima()
        self.assertIsNone(med)
        self.assertTrue(key is None or all(ch in "0123456789abcdef" for ch in key))


if __name__ == "__main__":
    unittest.main()
