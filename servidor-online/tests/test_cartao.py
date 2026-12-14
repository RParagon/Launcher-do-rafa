"""A caixinha com cartão (cartao.py), contra um Stripe de mentira: criar, a página do formulário, o status, o total
em reais (com a conversão do Stripe), o recado no mural e a ronda. E o PayPal fora dos totais."""
import http.client
import json
import os
import sys
import tempfile
import threading
import time
import unittest
import urllib.parse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from unittest.mock import patch

os.environ["DATA_DIR"] = tempfile.mkdtemp(prefix="cartao-teste-")
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import cartao  # noqa: E402
import doacao  # noqa: E402
import online  # noqa: E402
import relatorios  # noqa: E402

SESSIONS = {}
SEEN = []


class FakeStripe(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def send(self, obj, code=200):
        data = json.dumps(obj).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_POST(self):
        body = urllib.parse.parse_qs(self.rfile.read(int(self.headers["Content-Length"])).decode())
        SEEN.append((self.headers.get("Authorization"), body))
        sid = f"cs_test_{len(SESSIONS) + 1:012d}abcdef"
        SESSIONS[sid] = {"id": sid, "client_secret": sid + "_secret_x", "status": "open", "payment_status": "unpaid",
                         "amount_total": int(body["line_items[0][price_data][unit_amount]"][0]), "currency": "usd",
                         "metadata": {"caixinha": body["metadata[caixinha]"][0]}, "created": int(time.time()),
                         "payment_intent": None}
        self.send(SESSIONS[sid])

    def do_GET(self):
        path = urllib.parse.urlparse(self.path)
        if path.path == "/v1/checkout/sessions":
            self.send({"data": [s for s in SESSIONS.values() if s["status"] == "complete"], "has_more": False})
            return
        sid = path.path.rsplit("/", 1)[-1]
        self.send(SESSIONS[sid]) if sid in SESSIONS else self.send({"error": {}}, 404)


def pay(sid, converted=True):
    s = SESSIONS[sid]
    s.update(status="complete", payment_status="paid")
    bt = {"currency": "brl", "amount": 2750, "net": 2580, "created": int(time.time())} if converted else None
    s["payment_intent"] = {"latest_charge": {"balance_transaction": bt}}


class CartaoTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.stripe = ThreadingHTTPServer(("127.0.0.1", 0), FakeStripe)
        threading.Thread(target=cls.stripe.serve_forever, daemon=True).start()
        cls.server = ThreadingHTTPServer(("127.0.0.1", 0), online.Handler)
        cls.server.daemon_threads = True
        threading.Thread(target=cls.server.serve_forever, daemon=True).start()
        cls.patches = [patch.object(cartao, "API", f"http://127.0.0.1:{cls.stripe.server_port}/v1"),
                       patch.object(cartao, "SECRET", "sk_test_fake"), patch.object(cartao, "PUBLISHABLE", "pk_test_fake"),
                       patch.object(doacao, "TOKEN", "")]
        for p in cls.patches:
            p.start()

    @classmethod
    def tearDownClass(cls):
        for p in cls.patches:
            p.stop()
        cls.server.shutdown()
        cls.stripe.shutdown()

    def req(self, method, path, body=None):
        c = http.client.HTTPConnection("127.0.0.1", self.server.server_port, timeout=5)
        try:
            c.request(method, path, body=json.dumps(body) if body is not None else None,
                      headers={"Content-Type": "text/plain;charset=UTF-8"} if body is not None else {})
            r = c.getresponse()
            data = r.read().decode()
            return r.status, data, dict(r.getheaders())
        finally:
            c.close()

    def test_fluxo(self):
        code, data, _ = self.req("GET", "/doar/ativo")
        ativo = json.loads(data)
        self.assertEqual((code, ativo["cartao"], ativo["cartao_chave"], ativo["moeda_cartao"], ativo["paypal"]), (200, True, "pk_test_fake", "USD", False))

        self.assertEqual(self.req("POST", "/doar/cartao", {"valor": 0.5})[0], 400)
        code, data, _ = self.req("POST", "/doar/cartao", {"valor": 5})
        r = json.loads(data)
        self.assertEqual(code, 200)
        sid = r["id"]
        self.assertTrue(sid.startswith("cs_test_") and r["url"].endswith("/doar/cartao/pagar?id=" + sid) and r["segredo"])
        auth, body = SEEN[-1]
        self.assertEqual(auth, "Bearer sk_test_fake")
        self.assertEqual((body["ui_mode"], body["line_items[0][price_data][unit_amount]"], body["submit_type"]), (["embedded"], ["500"], ["donate"]))
        self.assertEqual(body["payment_method_types[0]"], ["card"])

        # a página do formulário: o script do Stripe com nonce, a chave pública e o segredo desta sessão, nada mais
        code, page, headers = self.req("GET", "/doar/cartao/pagar?id=" + sid)
        csp = headers["Content-Security-Policy"]
        self.assertEqual(code, 200)
        self.assertIn("https://js.stripe.com/v3/", page)
        self.assertIn('"pk_test_fake"', page)
        self.assertIn(json.dumps(r["segredo"]), page)
        self.assertNotIn("sk_test_fake", page)
        self.assertIn("script-src 'nonce-", csp)
        self.assertIn("frame-src https://js.stripe.com", csp)
        self.assertEqual(self.req("GET", "/doar/cartao/pagar?id=cs_test_naoexiste1234")[0], 404)

        self.assertEqual(json.loads(self.req("GET", "/doar/status?id=" + sid)[1])["status"], "pending")
        self.assertEqual(self.req("POST", "/doar/mensagem", {"id": sid, "apelido": "Ana", "mensagem": "valeu"})[0], 403)
        antes = doacao._totals()["arrecadado"]
        pay(sid)
        self.assertEqual(json.loads(self.req("GET", "/doar/status?id=" + sid)[1])["status"], "approved")
        with relatorios._db_lock:
            row = doacao._donations_db().execute("SELECT valor, liquido, origem, moeda, valor_original FROM doacoes WHERE pid=?", (sid,)).fetchone()
        self.assertEqual(tuple(row), (27.5, 25.8, "cartao", "USD", 5.0))
        self.assertEqual(doacao._totals()["arrecadado"], round(antes + 27.5, 2))
        self.assertEqual(self.req("POST", "/doar/mensagem", {"id": sid, "apelido": "Ana", "mensagem": "valeu demais"})[0], 200)
        self.assertEqual(self.req("POST", "/doar/mensagem", {"id": sid, "apelido": "Ana", "mensagem": "de novo"})[0], 409)
        self.assertEqual(self.req("GET", "/doar/cartao/pagar?id=" + sid)[0], 404)  # já pago: a página não abre de novo
        self.assertIn("Thank you", self.req("GET", "/doar/cartao/volta?session_id=" + sid)[1])

        # quem fechou o launcher antes de cair: a ronda pega, primeiro sem a conversão (pela cotação) e depois com ela
        code, data, _ = self.req("POST", "/doar/cartao", {"valor": 10})
        sid2 = json.loads(data)["id"]
        pay(sid2, converted=False)
        cartao._swept = 0
        cartao.sweep()
        with relatorios._db_lock:
            row = doacao._donations_db().execute("SELECT valor, liquido FROM doacoes WHERE pid=?", (sid2,)).fetchone()
        self.assertEqual(tuple(row), (round(10 * cartao.BRL_RATE, 2), None))
        pay(sid2)
        cartao._swept = 0
        cartao.sweep()
        with relatorios._db_lock:
            row = doacao._donations_db().execute("SELECT valor, liquido FROM doacoes WHERE pid=?", (sid2,)).fetchone()
        self.assertEqual(tuple(row), (27.5, 25.8))
        self.assertEqual(json.loads(self.req("GET", "/doar/status?id=" + sid2)[1])["status"], "approved")

    def test_paypal_fora_do_total(self):
        with relatorios._db_lock:
            c = doacao._donations_db()
            c.execute("INSERT OR REPLACE INTO doacoes (pid, valor, ts, liquido, origem) VALUES ('PP-RETIDO', 275, ?, 260, 'paypal')", (time.time(),))
            c.commit()
            total = c.execute("SELECT COALESCE(SUM(valor), 0) FROM doacoes WHERE origem <> 'paypal'").fetchone()[0]
        doacao._cache.clear() if hasattr(doacao._cache, "clear") else None
        self.assertEqual(doacao._totals()["arrecadado"], round(total, 2))
        self.assertNotIn("paypal", doacao.receipts()["por_origem"])

    def test_desligado(self):
        with patch.object(cartao, "SECRET", ""):
            self.assertEqual(self.req("POST", "/doar/cartao", {"valor": 5})[0], 503)
            self.assertFalse(json.loads(self.req("GET", "/doar/ativo")[1])["cartao"])


if __name__ == "__main__":
    unittest.main()
