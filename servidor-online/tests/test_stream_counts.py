"""Uma contagem compartilhada, em vez de uma varredura por conexão SSE."""
import json
import http.client
import os
import sys
import threading
import unittest
from http.server import ThreadingHTTPServer
from unittest.mock import patch

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import online


class StreamCountsTests(unittest.TestCase):
    def test_real_stream_connections_share_the_snapshot(self):
        server = ThreadingHTTPServer(("127.0.0.1", 0), online.Handler)
        server.daemon_threads = True
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        clients = []
        responses = []
        try:
            with online.lock:
                online.bump()
            with patch.object(online, "counts", wraps=online.counts) as count:
                frames = []
                for _ in range(4):
                    client = http.client.HTTPConnection("127.0.0.1", server.server_port, timeout=3)
                    clients.append(client)
                    client.request("GET", "/stream")
                    response = client.getresponse()
                    responses.append(response)
                    self.assertEqual(response.status, 200)
                    frames.append(response.readline())
                self.assertTrue(frames[0].startswith(b"data: "))
                self.assertTrue(all(frame == frames[0] for frame in frames))
                self.assertEqual(count.call_count, 1)
        finally:
            for response in responses:
                response.close()
            for client in clients:
                client.close()
            server.shutdown()
            server.server_close()
            thread.join(timeout=3)

    def test_all_listeners_reuse_one_snapshot_until_counts_change(self):
        with online.lock:
            online.bump()
            with patch.object(online, "counts", wraps=online.counts) as count:
                frames = [online.stream_counts() for _ in range(800)]
                self.assertEqual(count.call_count, 1)
                self.assertTrue(all(frame == frames[0] for frame in frames))
                self.assertIn("online", json.loads(frames[0]))
                online.bump()
                online.stream_counts()
                self.assertEqual(count.call_count, 2)

    def test_new_player_and_stars_reach_next_snapshot(self):
        uid = "stream-counts-test"
        with online.lock:
            original = online.stars[0]
            try:
                online.bump()
                before = json.loads(online.stream_counts())
                online.seen[uid] = (0, "nvidia", True, "127.0.0.1")
                online.stars[0] = 987
                online.bump()
                after = json.loads(online.stream_counts())
                self.assertEqual(after["online"], before["online"] + 1)
                self.assertEqual(after["playing"], before["playing"] + 1)
                self.assertEqual(after["stars"], 987)
            finally:
                online.seen.pop(uid, None)
                online.stars[0] = original
                online.bump()


if __name__ == "__main__":
    unittest.main()
