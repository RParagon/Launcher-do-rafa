"""Regressões da indisponibilidade com centenas de launchers conectados."""
import concurrent.futures
import http.client
import json
import os
import sys
import threading
import time
import unittest

sys.path.insert(0, os.environ.get("LDR_SERVER_SOURCE", os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))
import online
import relatorios


class LoadTests(unittest.TestCase):
    def test_disconnect_removes_last_uid_stream_and_presence(self):
        server = getattr(online, "Server", online.ThreadingHTTPServer)(("127.0.0.1", 0), online.Handler)
        server.daemon_threads = True
        threading.Thread(target=server.serve_forever, daemon=True).start()
        uid = "ea" * 16
        response = None
        client = http.client.HTTPConnection("127.0.0.1", server.server_port, timeout=5)
        try:
            with online.lock:
                online.seen[uid] = (time.time(), "nvidia", True, "127.0.0.1")
                online.bump()
            client.request("GET", "/stream?id=" + uid)
            response = client.getresponse()
            self.assertTrue(response.readline().startswith(b"data: "))
            with online.lock:
                self.assertEqual(online.streams[uid], 1)
            response.close()
            deadline = time.monotonic() + 3
            while time.monotonic() < deadline:
                with online.lock:
                    if uid not in online.seen:
                        break
                time.sleep(.02)
            with online.lock:
                self.assertNotIn(uid, online.seen)
                self.assertNotIn(uid, online.streams)
        finally:
            if response:
                response.close()
            client.close()
            server.shutdown()
            server.server_close()
            with online.lock:
                online.seen.pop(uid, None)
                online.bump()

    def test_streams_do_not_hold_request_threads(self):
        server = getattr(online, "Server", online.ThreadingHTTPServer)(("127.0.0.1", 0), online.Handler)
        server.daemon_threads = True
        runner = threading.Thread(target=server.serve_forever, daemon=True)
        runner.start()
        clients = []
        responses = []
        before = threading.active_count()
        try:
            for _ in range(40):
                client = http.client.HTTPConnection("127.0.0.1", server.server_port, timeout=5)
                clients.append(client)
                client.request("GET", "/stream")
                response = client.getresponse()
                responses.append(response)
                self.assertEqual(response.status, 200)
                self.assertTrue(response.readline().startswith(b"data: "))
            deadline = time.monotonic() + 2
            while threading.active_count() > before + 3 and time.monotonic() < deadline:
                time.sleep(.02)
            self.assertLessEqual(threading.active_count() - before, 3,
                                 "cada /stream ainda ocupa uma thread de atendimento")
            ordinary = http.client.HTTPConnection("127.0.0.1", server.server_port, timeout=2)
            try:
                ordinary.request("GET", "/online")
                self.assertIn("online", json.loads(ordinary.getresponse().read()))
            finally:
                ordinary.close()
        finally:
            for response in responses:
                response.close()
            for client in clients:
                client.close()
            server.shutdown()
            server.server_close()

    def test_analytics_do_not_wait_for_writer_lock(self):
        # Usa DATA_DIR isolado fornecido pelo comando de teste.
        relatorios.db()
        with concurrent.futures.ThreadPoolExecutor(max_workers=1) as pool:
            with relatorios._db_lock:
                result = pool.submit(relatorios.players, 30)
                try:
                    value = result.result(timeout=2)
                except concurrent.futures.TimeoutError:
                    self.fail("a leitura dos PCs do mês ficou presa na trava de gravação")
                self.assertIsInstance(value, int)


if __name__ == "__main__":
    unittest.main()
