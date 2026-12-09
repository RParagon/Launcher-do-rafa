"""A senha do painel também vale no cabeçalho X-Painel-Key (para uma credencial injetada pelo ambiente)."""
import http.client
import json
import os
import sys
import threading
import unittest
from http.server import ThreadingHTTPServer
from unittest.mock import patch

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import online
import relatorios


class AdminHeaderTests(unittest.TestCase):
    def post(self, port, headers):
        client = http.client.HTTPConnection("127.0.0.1", port, timeout=3)
        try:
            body = json.dumps({"id": "nao-e-numero", "texto": "oi"})
            client.request("POST", "/api/reportes/responder", body=body, headers={"Content-Type": "application/json", **headers})
            return client.getresponse().status
        finally:
            client.close()

    def test_header_key(self):
        server = ThreadingHTTPServer(("127.0.0.1", 0), online.Handler)
        server.daemon_threads = True
        threading.Thread(target=server.serve_forever, daemon=True).start()
        try:
            with patch.object(relatorios, "ADMIN_KEY", "senha-de-teste-bem-comprida"):
                port = server.server_port
                self.assertEqual(self.post(port, {}), 403)
                self.assertEqual(self.post(port, {"X-Painel-Key": "errada"}), 403)
                # com a senha certa passa da porta (e para no id inválido)
                self.assertEqual(self.post(port, {"X-Painel-Key": "senha-de-teste-bem-comprida"}), 400)
            with patch.object(relatorios, "ADMIN_KEY", ""):
                self.assertEqual(self.post(server.server_port, {"X-Painel-Key": ""}), 403)
        finally:
            server.shutdown()
            server.server_close()


if __name__ == "__main__":
    unittest.main()
