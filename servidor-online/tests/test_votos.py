"""Votos do RANKING (votos.py): só PC com partida vota, um voto por port, no máximo MAX_VOTES, e dá para tirar."""
import os
import sys
import tempfile
import unittest
import uuid

os.environ["DATA_DIR"] = tempfile.mkdtemp(prefix="votos-teste-")
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import relatorios  # noqa: E402
import votos  # noqa: E402

# códigos e ports novos a cada rodada: os testes do servidor podem dividir o mesmo banco
A, B, D, SEM = (uuid.uuid4().hex for _ in range(4))
P = "t" + uuid.uuid4().hex[:12]


class VotosTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        relatorios.add_session({"pc": A, "port": "vodka", "minutes": 30, "result": "ok"})
        relatorios.add_session({"pc": B, "port": "larp", "minutes": 5, "result": "caiu"})
        relatorios.add_session({"pc": D, "port": "larp", "minutes": 5, "result": "ok"})

    def test_votos(self):
        self.assertEqual(votos.vote(A, P, True, "1")[0], 200)
        self.assertEqual(votos.vote(A, P, True, "1")[1]["votos"], 1, "votar de novo não soma")
        code, r = votos.vote(B, P, True, "2")
        self.assertEqual((code, r["votos"], r["meus"]), (200, 2, [P]))
        self.assertEqual(votos.vote(SEM, P, True, "3")[0], 404, "sem partida não vota")
        b = votos.board(A)
        self.assertEqual((b["votos"][P], b["meus"]), (2, [P]))
        self.assertEqual(votos.board("")["meus"], [])
        code, r = votos.vote(B, P, False, "2")
        self.assertEqual((code, r["votos"], r["meus"]), (200, 1, []))
        adm = votos.admin_list()
        self.assertIn(P, [x["port"] for x in adm["ports"]])
        self.assertNotIn(relatorios.pc_hash(A), str(adm), "o código do PC não sai")
        self.assertNotIn(A, str(votos.board(A)))

    def test_limite_e_validacao(self):
        for i in range(votos.MAX_VOTES):
            votos.vote(D, f"{P}-{i}", True, "9")
        self.assertEqual(votos.vote(D, P + "-mais", True, "9")[0], 409)
        self.assertEqual(votos.vote(D, f"{P}-0", True, "9")[0], 200, "o que já votou continua valendo")
        self.assertEqual(votos.vote(A, "Nome Com Espaço", True, "1")[0], 400)
        self.assertEqual(votos.vote("x", P, True, "1")[0], 400)


if __name__ == "__main__":
    unittest.main()
