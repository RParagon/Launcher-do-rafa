import concurrent.futures
import os
import sys
import threading
import time
import unittest

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from cache import Cache
import cache as query_cache


class QueryCacheTests(unittest.TestCase):
    def test_stale_keys_do_not_create_unbounded_refresh_threads(self):
        cache = Cache()
        for key in range(12):
            cache.get(key, 60, 120, lambda: 1)
        before = set(threading.enumerate())
        for _ in range(query_cache.HEAVY):
            query_cache._heavy.acquire()
        try:
            for key in range(12):
                self.assertEqual(cache.get(key, 0, 120, lambda: 2), 1)
            refreshers = [t for t in threading.enumerate() if t not in before and t.name == "cache"]
            self.assertLessEqual(len(refreshers), query_cache.HEAVY)
        finally:
            for _ in range(query_cache.HEAVY):
                query_cache._heavy.release()
            for t in set(threading.enumerate()) - before:
                t.join(3)

    def test_cold_requests_share_one_calculation(self):
        cache = Cache()
        started, release = threading.Event(), threading.Event()
        calls = []

        def calculate():
            calls.append(1)
            started.set()
            self.assertTrue(release.wait(3))
            return {"pcs": 42}

        with concurrent.futures.ThreadPoolExecutor(max_workers=16) as pool:
            futures = [pool.submit(cache.get, "same", 60, 120, calculate) for _ in range(16)]
            self.assertTrue(started.wait(2))
            release.set()
            values = [f.result(timeout=3) for f in futures]
        self.assertEqual(len(calls), 1)
        self.assertTrue(all(v == {"pcs": 42} for v in values))

    def test_stale_value_returns_while_refresh_is_blocked(self):
        cache = Cache()
        cache.get("same", 60, 120, lambda: 10)
        started, release = threading.Event(), threading.Event()

        def refresh():
            started.set()
            release.wait(3)
            return 20

        try:
            self.assertEqual(cache.get("same", 0, 120, refresh), 10)
            self.assertTrue(started.wait(2))
            for _ in range(50):
                self.assertEqual(cache.get("same", 0, 120, refresh), 10)
        finally:
            release.set()
        deadline = time.monotonic() + 2
        while cache.get("same", 60, 120, refresh) != 20 and time.monotonic() < deadline:
            time.sleep(.01)
        self.assertEqual(cache.get("same", 60, 120, refresh), 20)

    def test_failed_calculation_can_be_retried(self):
        cache = Cache()

        def broken():
            raise ValueError("falha temporária")

        with self.assertRaises(ValueError):
            cache.get("same", 60, 120, broken)
        self.assertEqual(cache.get("same", 60, 120, lambda: 42), 42)


if __name__ == "__main__":
    unittest.main()
