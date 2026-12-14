"""
Caixinha com cartão, em dólar, pelo Stripe (o Embedded Checkout): para quem é de fora do Brasil. O formulário do cartão
é o do próprio Stripe (o número do cartão vai direto para ele, nunca passa por aqui), mostrado dentro do launcher (no
WebView2, a página /doar/cartao/pagar) ou na página do site.

As chaves ficam só no servidor, em variáveis do Easypanel: STRIPE_SECRET_KEY (sk_live_... ou sk_test_..., ou uma chave
restrita rk_ com Checkout Sessions e Balance Transactions de leitura e escrita) e STRIPE_PUBLISHABLE_KEY (pk_..., a
pública, que vai para o navegador). Sem as duas, o cartão fica desligado. STRIPE_CURRENCY muda a moeda (padrão usd).

    POST /doar/cartao {"valor": 5}       cria o pagamento: {"id": "cs_...", "url": <a página daqui>, "segredo", "valor", "moeda"}
    GET  /doar/cartao/pagar?id=cs_...    a página com o formulário do Stripe (o launcher mostra dentro dele)
    GET  /doar/cartao/volta?session_id=  para onde o Stripe manda depois de pagar (agradece)
    GET  /doar/status?id=cs_...          {"status": "approved"|"pending"|"cancelled"} (o mesmo do Pix)

O total da caixinha fica em reais: o valor que o Stripe converteu para a conta (a balance transaction) e o líquido,
depois da taxa. Sem a conversão ainda (logo depois do pagamento), vale STRIPE_BRL_RATE (padrão 5,5) até a ronda de 10
em 10 minutos completar. Nada da pessoa é guardado: só o id do pagamento, o valor e a hora.
"""

import html
import json
import os
import re
import secrets
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

import relatorios

SECRET = os.environ.get("STRIPE_SECRET_KEY", "").strip()
PUBLISHABLE = os.environ.get("STRIPE_PUBLISHABLE_KEY", "").strip()
API = "https://api.stripe.com/v1"
CURRENCY = (os.environ.get("STRIPE_CURRENCY", "usd").strip().lower() or "usd")[:3]
try:
    BRL_RATE = float(os.environ.get("STRIPE_BRL_RATE", "5.5"))
except ValueError:
    BRL_RATE = 5.5
NAME = "Launcher do Rafa - caixinha"
DESCRIPTION = "Caixinha de Natal - Launcher do Rafa"
MIN, MAX = 1, 500            # na moeda (dólares)
PER_IP_HOUR = 8
SWEEP_EVERY = 600
SWEEP_DAYS = 3

_lock = threading.Lock()
_by_ip = {}
_swept = 0.0
_sweeping = threading.Lock()
_SID = re.compile(r"^cs_(test|live)_[A-Za-z0-9]{10,200}$")


def active():
    return SECRET.startswith(("sk_", "rk_")) and PUBLISHABLE.startswith("pk_")


def is_cartao(pid):
    return str(pid or "").startswith("cs_")


# ------------------------------------------------------------------ a API

def _call(method, path, params=None, idempotency=None):
    data = urllib.parse.urlencode(params or []).encode() if method == "POST" else None
    url = API + path + ("?" + urllib.parse.urlencode(params) if method == "GET" and params else "")
    req = urllib.request.Request(url, method=method, data=data)
    req.add_header("Authorization", "Bearer " + SECRET)
    if data is not None:
        req.add_header("Content-Type", "application/x-www-form-urlencoded")
    if idempotency:
        req.add_header("Idempotency-Key", idempotency)  # repetir o mesmo pedido não cria dois pagamentos
    with urllib.request.urlopen(req, timeout=25) as r:
        return json.loads(r.read() or b"{}")


# ------------------------------------------------------------------ os pagamentos (guardados no SQLite)

def _db():
    c = relatorios.db()
    c.execute("""CREATE TABLE IF NOT EXISTS cartao_sessoes (
        sid TEXT PRIMARY KEY, ts REAL, valor REAL, moeda TEXT, segredo TEXT, status TEXT DEFAULT 'criado')""")
    return c


def _ours(sid):
    """(status, segredo) de um pagamento criado aqui, ou None."""
    if not _SID.match(str(sid or "")):
        return None
    with relatorios._db_lock:
        row = _db().execute("SELECT status, segredo FROM cartao_sessoes WHERE sid=?", (sid,)).fetchone()
    return (row[0], row[1]) if row else None


def _set_status(sid, status):
    with relatorios._db_lock:
        c = _db()
        c.execute("UPDATE cartao_sessoes SET status=? WHERE sid=?", (status, sid))
        c.commit()


def create(valor, ip, base_url):
    """Cria o pagamento no Stripe. Devolve (código HTTP, resposta)."""
    if not active():
        return 503, {"erro": "cartão desligado"}
    try:
        valor = round(float(valor), 2)
    except (TypeError, ValueError):
        return 400, {"erro": "valor inválido"}
    if not MIN <= valor <= MAX:
        return 400, {"erro": f"o valor vai de {MIN} a {MAX} {CURRENCY.upper()}"}
    now = time.time()
    with _lock:
        hits = [t for t in _by_ip.get(ip, []) if now - t < 3600]
        if len(hits) >= PER_IP_HOUR:
            return 429, {"erro": "muitos pedidos nesta hora"}
        hits.append(now)
        _by_ip[ip] = hits
    params = [
        ("ui_mode", "embedded"),
        ("mode", "payment"),
        ("submit_type", "donate"),
        # só cartão (Apple Pay e Google Pay entram junto): os outros meios mandam a pessoa para outro site no meio do
        # pagamento, o que dentro do launcher não funciona
        ("payment_method_types[0]", "card"),
        ("line_items[0][quantity]", "1"),
        ("line_items[0][price_data][currency]", CURRENCY),
        ("line_items[0][price_data][unit_amount]", str(int(round(valor * 100)))),
        ("line_items[0][price_data][product_data][name]", NAME),
        ("return_url", base_url + "/doar/cartao/volta?session_id={CHECKOUT_SESSION_ID}"),
        # cartão não precisa sair da página: o fim chega no onComplete (o site agradece ali mesmo, sem ir para cá)
        ("redirect_on_completion", "if_required"),
        ("metadata[caixinha]", "1"),
        ("payment_intent_data[description]", DESCRIPTION),
        ("payment_intent_data[metadata][caixinha]", "1"),
    ]
    try:
        r = _call("POST", "/checkout/sessions", params, idempotency=str(uuid.uuid4()))
    except urllib.error.HTTPError as e:
        detail = e.read()[:400].decode("utf-8", "replace")
        print(f"[cartao] o Stripe recusou ({e.code}): {detail}", flush=True)
        return 502, {"erro": "o Stripe não aceitou agora"}
    except Exception as e:
        print(f"[cartao] erro: {e}", flush=True)
        return 502, {"erro": "sem resposta do Stripe"}
    sid, secret = str(r.get("id") or ""), str(r.get("client_secret") or "")
    if not _SID.match(sid) or not secret:
        return 502, {"erro": "o Stripe não mandou o pagamento"}
    with relatorios._db_lock:
        c = _db()
        c.execute("INSERT OR IGNORE INTO cartao_sessoes (sid, ts, valor, moeda, segredo) VALUES (?,?,?,?,?)",
                  (sid, now, valor, CURRENCY, secret))
        c.commit()
    return 200, {"id": sid, "url": f"{base_url}/doar/cartao/pagar?id={sid}", "segredo": secret,
                 "valor": valor, "moeda": CURRENCY.upper()}


def _record(session):
    """Guarda um pagamento pago da caixinha (a sessão do Stripe, com payment_intent.latest_charge.balance_transaction)."""
    try:
        if (session.get("metadata") or {}).get("caixinha") != "1" or session.get("payment_status") != "paid":
            return False
        sid = str(session["id"])
        original = int(session.get("amount_total") or 0) / 100
        moeda = str(session.get("currency") or CURRENCY).upper()
        bt = (((session.get("payment_intent") or {}) if isinstance(session.get("payment_intent"), dict) else {})
              .get("latest_charge") or {})
        bt = bt.get("balance_transaction") if isinstance(bt, dict) else None
        ts = float(session.get("created") or time.time())
    except (KeyError, TypeError, ValueError):
        return False
    if original <= 0 or not _SID.match(sid):
        return False
    valor, liquido = round(original * BRL_RATE, 2), None
    if isinstance(bt, dict) and str(bt.get("currency", "")).lower() == "brl":
        valor = round(int(bt.get("amount") or 0) / 100, 2) or valor
        liquido = round(int(bt.get("net") or 0) / 100, 2) or None
        ts = float(bt.get("created") or ts)
    import doacao  # aqui dentro: doacao.py importa este arquivo
    with relatorios._db_lock:
        c = doacao._donations_db()
        c.execute("""INSERT OR IGNORE INTO doacoes (pid, valor, ts, liquido, origem, moeda, valor_original)
                     VALUES (?,?,?,?,?,?,?)""", (sid, valor, ts, liquido, "cartao", moeda, original))
        if liquido:  # visto antes sem a conversão: agora com o valor de verdade
            c.execute("UPDATE doacoes SET valor=?, liquido=? WHERE pid=? AND liquido IS NULL", (valor, liquido, sid))
        c.commit()
    return True


_EXPAND = "payment_intent.latest_charge.balance_transaction"


def status(pid):
    """(código HTTP, {"status": ...}) de um pagamento criado aqui."""
    sid = str(pid or "").strip()
    known = _ours(sid)
    if not known:
        return 404, {"erro": "pagamento desconhecido"}
    if known[0] == "approved":
        return 200, {"status": "approved"}
    if not active():
        return 503, {"erro": "cartão desligado"}
    try:
        r = _call("GET", f"/checkout/sessions/{sid}", [("expand[]", _EXPAND)])
    except Exception as e:
        print(f"[cartao] status: {e}", flush=True)
        return 502, {"erro": "sem resposta do Stripe"}
    if r.get("status") == "complete" and r.get("payment_status") == "paid":
        _record(r)
        _set_status(sid, "approved")
        return 200, {"status": "approved"}
    if r.get("status") == "expired":
        _set_status(sid, "cancelled")
        return 200, {"status": "cancelled"}
    return 200, {"status": "pending"}


def paid(pid):
    code, obj = status(pid)
    return code == 200 and obj.get("status") == "approved"


def sweep():
    """A cada 10 minutos: os pagamentos dos últimos dias (quem fechou o launcher antes de cair também conta) e a
    conversão para reais dos que entraram sem ela."""
    global _swept
    if not active() or time.time() - _swept < SWEEP_EVERY or not _sweeping.acquire(blocking=False):
        return
    try:
        since = int(time.time() - SWEEP_DAYS * 86400)
        after = None
        for _ in range(10):
            params = [("status", "complete"), ("limit", "100"), ("created[gte]", str(since)), ("expand[]", "data." + _EXPAND)]
            if after:
                params.append(("starting_after", after))
            r = _call("GET", "/checkout/sessions", params)
            data = r.get("data") or []
            for s in data:
                if _record(s) and _ours(s.get("id")):
                    _set_status(s["id"], "approved")
            if not r.get("has_more") or not data:
                break
            after = data[-1].get("id")
    except Exception as e:
        print(f"[cartao] ronda: {e}", flush=True)
    finally:
        _swept = time.time()
        _sweeping.release()


# ------------------------------------------------------------------ as páginas

def page_csp(nonce):
    """A política da página do formulário: só o script do Stripe e o desta página (as recomendações do Stripe)."""
    return ("default-src 'self'; "
            f"script-src 'nonce-{nonce}' https://js.stripe.com; "
            "frame-src https://js.stripe.com https://*.js.stripe.com https://checkout.stripe.com https://hooks.stripe.com; "
            "connect-src 'self' https://api.stripe.com https://checkout.stripe.com https://*.stripe.com; "
            "img-src 'self' data: https://*.stripe.com; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'")


_PAY = """<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Launcher do Rafa</title>
<style>html,body{{margin:0;background:#0e0620;color:#fff;font-family:Segoe UI,system-ui,sans-serif}}
#checkout{{max-width:560px;margin:0 auto;padding:12px 10px 24px}}
#msg{{text-align:center;color:#ffffff99;font-size:13px;padding:40px 16px}}</style></head>
<body><div id="msg">Loading the payment form…</div><div id="checkout"></div>
<script src="https://js.stripe.com/v3/" nonce="{nonce}"></script>
<script nonce="{nonce}">
(async () => {{
  const msg = document.getElementById("msg");
  try {{
    const stripe = Stripe({pk});
    const checkout = await stripe.initEmbeddedCheckout({{
      fetchClientSecret: async () => {secret},
      onComplete: () => location.replace("volta?session_id=" + encodeURIComponent({sid})),
    }});
    msg.remove();
    checkout.mount("#checkout");
  }} catch (e) {{ msg.textContent = "The payment form did not load. Close this window and try again."; }}
}})();
document.addEventListener("keydown", e => {{
  if (e.key === "Escape" && window.chrome && window.chrome.webview) window.chrome.webview.postMessage("close");
}});
</script></body></html>"""


def pay_page(query):
    """(código, html, nonce) da página com o formulário do Stripe, para um pagamento criado aqui."""
    sid = (urllib.parse.parse_qs(query).get("id") or [""])[0]
    known = _ours(sid)
    if not active() or not known or known[0] != "criado" or not known[1]:
        return 404, _msg("#ff7aa2", "Payment not found", "Close this window and try again from the launcher.",
                         "Pagamento não encontrado. Feche e tente de novo pelo launcher."), None
    nonce = secrets.token_urlsafe(16)
    return 200, _PAY.format(nonce=nonce, pk=json.dumps(PUBLISHABLE), secret=json.dumps(known[1]), sid=json.dumps(sid)), nonce


_PAGE = """<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Launcher do Rafa</title></head>
<body style="margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#0e0620;color:#fff;font-family:Segoe UI,system-ui,sans-serif;text-align:center">
<div style="max-width:440px;padding:32px 28px;border:1px solid #ff6b9d55;border-radius:16px;background:#160a2e">
<div style="font-size:12px;letter-spacing:3px;font-weight:900;color:#ff7aa2">LAUNCHER DO RAFA</div>
<h1 style="font-size:28px;font-style:italic;margin:14px 0 8px;color:{color}">{title}</h1>
<p style="color:#ffffffcc;line-height:1.5">{text}</p>
<p style="color:#ffffff80;font-size:13px;line-height:1.5">{text_pt}</p>
</div></body></html>"""


def _msg(color, title, text, text_pt):
    return _PAGE.format(color=color, title=html.escape(title), text=html.escape(text), text_pt=html.escape(text_pt))


def return_page(query):
    """Para onde o Stripe manda depois do pagamento (?session_id=cs_...): confere e agradece. Devolve o HTML."""
    sid = (urllib.parse.parse_qs(query).get("session_id") or [""])[0]
    result = status(sid)[1].get("status") if _ours(sid) else None
    if result == "approved":
        return _msg("#3ddc97", "Thank you so much!",
                    "Your donation went through. Back in the launcher you can leave a message on the wall.",
                    "Recebido! No launcher, dá para deixar um recado no mural.")
    return _msg("#ffd166", "Almost there", "The payment is still being processed. The launcher will show it once it's done.",
                "O pagamento ainda está sendo processado. O launcher avisa quando cair.")
