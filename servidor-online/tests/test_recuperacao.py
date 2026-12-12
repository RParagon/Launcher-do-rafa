"""O que a correção da lentidão (12/2026) precisa manter: quem desiste ou trava não atrapalha os outros, e as contas
guardadas dão os mesmos números.  python -m unittest discover -s tests"""
import contextlib
import io
import json
import os
import socket
import struct
import sys
import tempfile
import threading
import time
import unittest
from unittest.mock import patch

os.environ.setdefault("DATA_DIR", tempfile.mkdtemp(prefix="recuperacao-teste-"))
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import aovivo  # noqa: E402
import online  # noqa: E402
import relatorios  # noqa: E402


class QuemDesiste(unittest.TestCase):
    def test_sem_traceback_e_o_servidor_continua(self):
        server = online.Server(("127.0.0.1", 0), online.Handler)
        threading.Thread(target=server.serve_forever, daemon=True).start()
        entrou, solta, saiu = threading.Event(), threading.Event(), threading.Event()
        grande = json.dumps({"x": "y" * 20_000_000}).encode()  # não cabe no buffer: a escrita encontra a conexão fechada

        def devagar():
            entrou.set()
            solta.wait(5)
            return grande

        original = online.Handler.reply_body

        def responde(handler, *a, **k):
            try:
                return original(handler, *a, **k)
            finally:
                saiu.set()

        err = io.StringIO()
        try:
            with contextlib.redirect_stderr(err):
                with patch.object(online, "counts_body", devagar), patch.object(online.Handler, "reply_body", responde):
                    s = socket.create_connection(("127.0.0.1", server.server_port))
                    s.sendall(b"GET /online HTTP/1.1\r\nHost: x\r\n\r\n")
                    self.assertTrue(entrou.wait(5))
                    s.setsockopt(socket.SOL_SOCKET, socket.SO_LINGER, struct.pack("hh" if os.name == "nt" else "ii", 1, 0))
                    s.close()  # com RST, como um launcher que fechou
                    solta.set()
                    self.assertTrue(saiu.wait(5))
                    time.sleep(0.2)
                with socket.create_connection(("127.0.0.1", server.server_port), timeout=5) as s:
                    s.sendall(b"GET /online HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n")
                    self.assertIn(b"200", s.recv(64))
        finally:
            server.shutdown()
            server.server_close()
        self.assertEqual(err.getvalue(), "")


class Ouvintes(unittest.TestCase):
    def setUp(self):
        self.conta, self.fechados = ["1"], []
        for nome, valor in (("EVERY", 0.05), ("STUCK", 0.5)):
            p = patch.object(aovivo, nome, valor)
            p.start()
            self.addCleanup(p.stop)
        self.b = aovivo.Broadcaster(lambda: self.conta[0], self.fechados.append)

    def ouvinte(self, uid):
        servidor, cliente = socket.socketpair()
        servidor.setsockopt(socket.SOL_SOCKET, socket.SO_SNDBUF, 4096)
        cliente.settimeout(5)
        self.addCleanup(cliente.close)
        self.b.add(servidor, uid)
        return cliente

    def test_recebe_a_mudanca(self):
        c = self.ouvinte("a").makefile("rb")
        self.assertEqual(c.readline(), b"data: 1\n")
        self.conta[0] = "2"
        c.readline()
        self.assertEqual(c.readline(), b"data: 2\n")

    def test_travado_sai_e_os_outros_seguem(self):
        self.ouvinte("travado")  # nunca lê
        bom = self.ouvinte("bom").makefile("rb")
        prazo = time.monotonic() + 10
        n = 0
        while "travado" not in self.fechados and time.monotonic() < prazo:
            n += 1
            self.conta[0] = f"{n}" + "x" * 300_000
            while not bom.readline().startswith(f"data: {n}x".encode()):
                pass
        self.assertEqual(self.fechados, ["travado"])


class Recomenda(unittest.TestCase):
    """A configuração de cada placa sai de uma conta só por port: tem de ser a mesma de olhar placa por placa."""

    @classmethod
    def setUpClass(cls):
        cls._antes = (relatorios.DB_PATH, relatorios._db)
        relatorios.DB_PATH = os.path.join(tempfile.mkdtemp(prefix="recuperacao-teste-"), "relatorios.db")
        relatorios._db = None
        relatorios._cache.clear()

        def partida(pc, gpu, dlss, fps, samples=100, result="ok"):
            relatorios.add_session({"pc": pc, "port": "nvidia", "version": "v1", "gpu": gpu, "result": result, "minutes": 20,
                                    "fps_avg": fps, "fps_low": fps / 2 if fps else None, "samples": samples,
                                    "settings": {"VICTORY_MENU_DLSS": dlss} if dlss else {"OUTRA": "1"}})
        for pc in ("a", "b"):
            partida(pc, "NVIDIA GeForce RTX 4060", "quality", 60)
            partida(pc, "GeForce RTX 4060", "performance", 80)
            partida(pc, "NVIDIA GeForce RTX 4060", "", 200)                   # padrão: não é recomendação
            partida(pc, "NVIDIA GeForce RTX 4060", "balanced", 150, samples=5)  # pouco tempo jogando
            partida(pc, "NVIDIA GeForce RTX 4060", "ultra", 500)              # FPS de menu
            partida(pc, "NVIDIA GeForce RTX 3050", "balanced", 40)
        partida("a", "NVIDIA GeForce RTX 4060", "dlaa", 120)                  # um PC só
        partida("a", "NVIDIA GeForce RTX 4060", "quality", None, result="nao_abriu")

    @classmethod
    def tearDownClass(cls):
        relatorios._db.close()
        relatorios.DB_PATH, relatorios._db = cls._antes
        relatorios._cache.clear()

    def test_cada_placa_com_a_dela(self):
        r = relatorios.recommend("NVIDIA GeForce RTX 4060", "nvidia")
        self.assertEqual(r["config"], {"label": "DLSS=performance", "fps": 80.0, "fps_low": 40.0, "pcs": 2,
                                       "settings": {"VICTORY_MENU_DLSS": "performance"}})
        self.assertEqual(relatorios.recommend("GeForce RTX 3050", "nvidia")["config"]["settings"], {"VICTORY_MENU_DLSS": "balanced"})
        self.assertEqual((r["pcs"], r["versions"][0]["sessions"], r["versions"][0]["failed"]), (2, 14, 1))

    def test_placa_desconhecida_ou_vazia(self):
        self.assertIsNone(relatorios.recommend("", "nvidia")["config"])
        self.assertIsNone(relatorios.recommend("Placa X", "nvidia")["config"])


if __name__ == "__main__":
    unittest.main()
