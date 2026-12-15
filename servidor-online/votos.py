"""
Votos do RANKING (RANKING > PORTS no launcher): cada PC marca os ports do PortWatch que ainda não estão no launcher e
que ele gostaria de jogar por lá. O port é o id do PortWatch (o mesmo do community.json: "yotikz", "kestrel"...). Só
vota um PC que já mandou partida (não dá para encher de votos com códigos inventados), no máximo MAX_VOTES ports por
PC; votar de novo no mesmo port não soma, e dá para tirar o voto. O código do PC nunca sai daqui (no banco é o pc_hash).

    GET  /ranking/votos?pc=<32 hex>            {"votos": {port: n}, "meus": [port], "max": MAX_VOTES}
    POST /ranking/voto {"pc", "port", "voto"}  marca (voto true) ou tira (false) o voto do PC nesse port
    GET  /api/votos (senha)                    os ports mais pedidos, com os votos de sempre e dos últimos 7 dias
"""
import re
import threading
import time

import relatorios

MAX_VOTES = 5
VOTES_PER_HOUR = 40
_PORT = re.compile(r"[a-z0-9][a-z0-9._-]{0,63}")

_lock = threading.Lock()
_ready = False
_cache = relatorios.Cache()
_by_ip = {}


def _table():
    global _ready
    if _ready:
        return
    with _lock:
        if _ready:
            return
        with relatorios._db_lock:
            relatorios.db().execute("""CREATE TABLE IF NOT EXISTS votos_port (
                pc TEXT NOT NULL, port TEXT NOT NULL, ts REAL NOT NULL, PRIMARY KEY (pc, port))""")
            relatorios.db().commit()
        _ready = True


def _valid_pc(pc):
    return isinstance(pc, str) and re.fullmatch(r"[0-9a-f]{32}", pc) is not None


def valid_port(port):
    return isinstance(port, str) and _PORT.fullmatch(port) is not None


def _allow(ip):
    hour = int(time.time() // 3600)
    with _lock:
        h, n = _by_ip.get(ip, (hour, 0))
        if h != hour:
            h, n = hour, 0
        if n >= VOTES_PER_HOUR:
            return False
        _by_ip[ip] = (h, n + 1)
        if len(_by_ip) > 50_000:
            for k in [k for k, v in _by_ip.items() if v[0] != hour]:
                del _by_ip[k]
    return True


def _counts():
    with relatorios.reading() as c:
        return {r["port"]: r["n"] for r in c.execute("SELECT port, COUNT(*) AS n FROM votos_port GROUP BY port")}


def _mine(h):
    with relatorios.reading() as c:
        return sorted(r["port"] for r in c.execute("SELECT port FROM votos_port WHERE pc = ?", (h,)))


def board(pc=""):
    """Os votos de cada port e os do próprio PC (vazio sem um código válido)."""
    _table()
    votes = _cache.get("counts", 30, 300, _counts)
    mine = _mine(relatorios.pc_hash(pc)) if _valid_pc(pc) else []
    return {"votos": votes, "meus": mine, "max": MAX_VOTES}


def vote(pc, port, wanted, ip=""):
    """(código, resposta). Marca ou tira o voto do PC no port."""
    if not _valid_pc(pc) or not valid_port(port):
        return 400, {"erro": "pedido inválido"}
    if not _allow(ip):
        return 429, {"erro": "limite"}
    _table()
    h = relatorios.pc_hash(pc)
    with relatorios._db_lock:
        c = relatorios.db()
        if wanted:
            if c.execute("SELECT 1 FROM sessions WHERE pc = ? LIMIT 1", (h,)).fetchone() is None:
                return 404, {"erro": "sem_partidas"}
            had = c.execute("SELECT 1 FROM votos_port WHERE pc = ? AND port = ?", (h, port)).fetchone() is not None
            if not had:
                if c.execute("SELECT COUNT(*) FROM votos_port WHERE pc = ?", (h,)).fetchone()[0] >= MAX_VOTES:
                    return 409, {"erro": "max_votos", "max": MAX_VOTES}
                c.execute("INSERT INTO votos_port (pc, port, ts) VALUES (?,?,?)", (h, port, time.time()))
        else:
            c.execute("DELETE FROM votos_port WHERE pc = ? AND port = ?", (h, port))
        c.commit()
        n = c.execute("SELECT COUNT(*) FROM votos_port WHERE port = ?", (port,)).fetchone()[0]
    _cache.clear()
    return 200, {"ok": True, "port": port, "voto": bool(wanted), "votos": n, "meus": _mine(h), "max": MAX_VOTES}


def admin_list():
    """Para o painel: os ports pedidos, do mais votado para o menos, com os votos dos últimos 7 dias."""
    _table()
    week = time.time() - 7 * 86400
    with relatorios.reading() as c:
        rows = [dict(r) for r in c.execute("""SELECT port, COUNT(*) AS votos, SUM(ts >= ?) AS semana, MAX(ts) AS ultimo
                                              FROM votos_port GROUP BY port ORDER BY votos DESC, ultimo DESC LIMIT 200""", (week,))]
        pcs = c.execute("SELECT COUNT(DISTINCT pc) FROM votos_port").fetchone()[0]
    for r in rows:
        r["semana"] = r["semana"] or 0
    return {"ports": rows, "pcs": pcs, "max": MAX_VOTES}
