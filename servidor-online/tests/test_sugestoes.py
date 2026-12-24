"""Sugestões de Natal (sugestoes.py): só até 27/12, limites por PC, e nada do PC sai no painel."""
import os
import sys
import tempfile
import unittest
import uuid

os.environ.setdefault("DATA_DIR", tempfile.mkdtemp(prefix="sugestoes-teste-"))
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import reportes  # noqa: E402
import relatorios  # noqa: E402
import sugestoes as s  # noqa: E402

T = s.ATE - 7200


def send(uid, texto, now=T, ip=None, nick=""):
    return s.create({"uid": uid, "texto": texto, "nick": nick, "launcher": "4.5.31"}, ip or uuid.uuid4().hex, now)


class SugestoesTests(unittest.TestCase):
    def test_prazo(self):
        self.assertTrue(s.aberto(s.ATE - 1))
        self.assertFalse(s.aberto(s.ATE))
        self.assertEqual(send(uuid.uuid4().hex, "um modo noturno para a biblioteca", s.ATE)[0], 410)

    def test_limites(self):
        me = uuid.uuid4().hex
        self.assertEqual(send(me, "oi")[0], 400)
        self.assertEqual(send("", "um modo noturno para a biblioteca")[0], 400)
        self.assertEqual(send(me, "Um modo noturno para a biblioteca", nick="  Bia   VC ")[1], {"ok": True, "restam": 4})
        self.assertEqual(send(me, "um MODO noturno, para a biblioteca!", T + 5)[0], 200, "a mesma ideia de novo não é erro")
        self.assertEqual(send(me, "separar os mods por categoria seria bom", T + 5)[0], 429, "uma por minuto")
        for i in range(4):
            self.assertEqual(send(me, f"ideia número {i} para melhorar o launcher", T + 100 * (i + 1))[0], 200)
        self.assertEqual(send(me, "mais uma ideia depois do limite", T + 900)[0], 429)
        mine = [x for x in s.admin_list()["sugestoes"] if x["nick"] == "Bia VC"]
        self.assertEqual(len(mine), 1)
        self.assertNotIn(me, str(s.admin_list()))
        self.assertNotIn(reportes._uid(me), str(s.admin_list()))
        rid = mine[0]["id"]
        self.assertEqual(s.mark(rid, True)[0], 200)
        self.assertTrue(next(x for x in s.admin_list()["sugestoes"] if x["id"] == rid)["boa"])
        self.assertEqual(s.delete(rid)[0], 200)
        self.assertEqual(s.delete(rid)[0], 404)

    def test_ip_e_bloqueado(self):
        ip = uuid.uuid4().hex
        codes = [send(uuid.uuid4().hex, f"sugestão de teste da internet {i}", ip=ip)[0] for i in range(s.POR_IP_HORA + 1)]
        self.assertEqual(codes, [200] * s.POR_IP_HORA + [429])
        bad = uuid.uuid4().hex
        with relatorios._db_lock:
            c = reportes._db()
            c.execute("INSERT INTO reportes_bloqueados (uid, ts, motivo) VALUES (?,?,?)", (reportes._uid(bad), T, "teste"))
            c.commit()
        self.assertEqual(send(bad, "uma ideia de um PC bloqueado")[0], 403)


if __name__ == "__main__":
    unittest.main()
