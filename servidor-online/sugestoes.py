"""
Sugestões de Natal: um espaço temporário no launcher (o aviso BOAS FESTAS EM VICE CITY), para o pessoal mandar ideias de
melhoria até o fim do dia 27/12/2026 (horário de Brasília). Depois disso o servidor recusa e o launcher esconde o campo.

  POST /sugestoes/enviar   JSON {uid, nick, texto, launcher}   -> {ok, restam}
  GET  /sugestoes          {aberto, ate}
  Painel (com a senha): GET /api/sugestoes · /api/sugestoes/marcar?id=&boa= · /api/sugestoes/apagar?id=

As ideias só aparecem no painel (nada público: ninguém precisa moderar). Do PC fica só um hash do código anônimo do
launcher. Contra spam: PC bloqueado nos reports, texto mínimo, a mesma ideia do mesmo PC, 5 por PC, 1 por minuto,
10 por hora por IP e SUGESTOES_HORA (300) por hora no servidor todo.
"""
import calendar
import os
import re
import threading
import time

import relatorios
import reportes

ATE = calendar.timegm((2026, 12, 28, 3, 0, 0))   # 28/12 00:00 em Brasília (UTC-3)
MAX_TEXTO = 1000
MAX_NICK = 24
POR_PC = 5
INTERVALO = 60
POR_IP_HORA = 10
POR_HORA = int(os.environ.get("SUGESTOES_HORA", "300"))

_lock = threading.Lock()
_por_ip = {}


def _db():
    c = relatorios.db()
    c.execute("""CREATE TABLE IF NOT EXISTS sugestoes (
        id INTEGER PRIMARY KEY AUTOINCREMENT, ts REAL, uid TEXT, nick TEXT, texto TEXT, launcher TEXT,
        assinatura TEXT, boa INTEGER DEFAULT 0)""")
    c.execute("CREATE INDEX IF NOT EXISTS sugestoes_uid ON sugestoes(uid, ts)")
    return c


def aberto(now=None):
    return (time.time() if now is None else now) < ATE


def public():
    return {"aberto": aberto(), "ate": ATE}


def _allow_ip(ip, now):
    with _lock:
        hits = [t for t in _por_ip.get(ip, []) if now - t < 3600]
        ok = len(hits) < POR_IP_HORA
        if ok:
            hits.append(now)
        _por_ip[ip] = hits
        if len(_por_ip) > 20_000:
            for k in [k for k, v in _por_ip.items() if not v or now - v[-1] >= 3600]:
                del _por_ip[k]
        return ok


def create(d, ip, now=None):
    """Guarda uma sugestão. (código, resposta)."""
    now = time.time() if now is None else now
    if not aberto(now):
        return 410, {"erro": "as sugestões de Natal já fecharam. Obrigado a todo mundo que mandou!"}
    me = reportes._uid(d.get("uid"))
    if me is None:
        return 400, {"erro": "launcher sem código"}
    texto = str(d.get("texto") or "").strip()[:MAX_TEXTO]
    if reportes.text_problem(texto) is not None:
        return 400, {"erro": "conte um pouco mais da ideia (pelo menos uma frase, sem muitos links)"}
    nick = re.sub(r"\s+", " ", relatorios._s(d.get("nick"), MAX_NICK) or "").strip()
    sig = reportes.signature(texto)
    with relatorios._db_lock:
        c = _db()
        if reportes._db().execute("SELECT 1 FROM reportes_bloqueados WHERE uid=?", (me,)).fetchone():
            return 403, {"erro": "o envio deste PC foi bloqueado: fale no Discord"}
        # a mesma ideia de novo (a internet caiu na resposta, por exemplo): já está guardada, não é erro
        n, last = c.execute("SELECT COUNT(*), MAX(ts) FROM sugestoes WHERE uid=?", (me,)).fetchone()
        if c.execute("SELECT 1 FROM sugestoes WHERE uid=? AND assinatura=?", (me, sig)).fetchone():
            return 200, {"ok": True, "restam": max(0, POR_PC - n)}
        if n >= POR_PC:
            return 429, {"erro": f"você já mandou {POR_PC} sugestões. Muito obrigado!"}
        if last and now - last < INTERVALO:
            return 429, {"erro": "espere um minuto antes de mandar outra"}
        if c.execute("SELECT COUNT(*) FROM sugestoes WHERE ts>?", (now - 3600,)).fetchone()[0] >= POR_HORA:
            return 429, {"erro": "muitas sugestões chegando agora: tente daqui a pouco"}
        if not _allow_ip(ip, now):
            return 429, {"erro": "muitas sugestões desta internet agora: tente daqui a pouco"}
        c.execute("INSERT INTO sugestoes (ts, uid, nick, texto, launcher, assinatura) VALUES (?,?,?,?,?,?)",
                  (now, me, nick, texto, relatorios._s(d.get("launcher"), 20), sig))
        c.commit()
    return 200, {"ok": True, "restam": POR_PC - n - 1}


# ------------------------------------------------------------------ painel

def admin_list():
    with relatorios._db_lock:
        rows = _db().execute("SELECT * FROM sugestoes ORDER BY boa DESC, ts DESC LIMIT 3000").fetchall()
    return {**public(), "sugestoes": [{"id": r["id"], "ts": r["ts"], "nick": r["nick"] or "", "texto": r["texto"],
                                       "launcher": r["launcher"] or "", "boa": bool(r["boa"])} for r in rows]}


def _change(sql, args):
    with relatorios._db_lock:
        c = _db()
        n = c.execute(sql, args).rowcount
        c.commit()
    return (200, {"ok": True}) if n else (404, {"erro": "não achei"})


def mark(rid, boa):
    return _change("UPDATE sugestoes SET boa=? WHERE id=?", (1 if boa else 0, int(rid)))


def delete(rid):
    return _change("DELETE FROM sugestoes WHERE id=?", (int(rid),))
