"""
Ranking de jogadores (RANKING > JOGADORES no launcher): quem mais jogou, em horas, pelas partidas que os launchers já
mandam (POST /session, relatorios.py). Ninguém aparece com nome sem escolher: o launcher manda um apelido e "mostrar";
sem isso o PC conta só para a posição da própria pessoa. O código do PC nunca sai daqui (no banco ele já é o pc_hash).

    GET  /ranking/jogadores?dias=7|30|0&pc=<32 hex>   o top (só quem escolheu aparecer) e a linha da própria pessoa
    POST /ranking/apelido {"pc", "apelido", "mostrar"}  o apelido e se aparece (só de um PC que já mandou partida)
    GET  /api/ranking?dias=7|30|0 (senha)              todos os apelidos com horas e posição, para moderar
    GET  /api/ranking/ocultar?id=&oculto=1|0 (senha)    tira (ou devolve) um apelido do ranking

As horas: a soma dos minutos das partidas que abriram (ok ou caiu), cada partida contando no máximo 12 h (um PC que
ficou com o jogo aberto a noite toda não passa todo mundo).
"""
import re
import threading
import time

import relatorios

TOP = 50
MAX_SESSION_MINUTES = 12 * 60
MAX_NAME = 20
PERIODS = (7, 30, 0)  # 0 = sempre (desde o começo das partidas guardadas)
# nomes que não entram (o resto a moderação do painel tira): o apelido é público
_BLOCKED = re.compile(r"(https?://|www\.|discord\.gg|\.com\b|@everyone|@here)", re.I)

_lock = threading.Lock()
_ready = False
_cache = relatorios.Cache()
_saves_by_ip = {}
SAVES_PER_HOUR = 20


def _table():
    global _ready
    if _ready:
        return
    with _lock:
        if _ready:
            return
        with relatorios._db_lock:
            relatorios.db().execute("""CREATE TABLE IF NOT EXISTS jogadores (
                id INTEGER PRIMARY KEY AUTOINCREMENT, pc TEXT UNIQUE NOT NULL, apelido TEXT NOT NULL,
                mostrar INTEGER NOT NULL DEFAULT 1, oculto INTEGER NOT NULL DEFAULT 0, ts REAL NOT NULL)""")
            relatorios.db().commit()
        _ready = True


def clean_name(nome):
    """O apelido público: letras visíveis, sem marcas do jogo nem links, até MAX_NAME. "" = inválido."""
    nome = "".join(c for c in str(nome or "") if c.isprintable() and c not in "~<>|`*_\\")
    nome = " ".join(nome.split())[:MAX_NAME].strip()
    return "" if _BLOCKED.search(nome) or len(nome) < 2 else nome


def _valid_pc(pc):
    return isinstance(pc, str) and re.fullmatch(r"[0-9a-f]{32}", pc) is not None


def allow_save(ip):
    hour = int(time.time() // 3600)
    with _lock:
        h, n = _saves_by_ip.get(ip, (hour, 0))
        if h != hour:
            h, n = hour, 0
        if n >= SAVES_PER_HOUR:
            return False
        _saves_by_ip[ip] = (h, n + 1)
        if len(_saves_by_ip) > 50_000:
            for k in [k for k, v in _saves_by_ip.items() if v[0] != hour]:
                del _saves_by_ip[k]
    return True


def save_name(pc, apelido, mostrar, ip=""):
    """(código, resposta). Só um PC que já mandou alguma partida (não dá para encher o ranking de nomes)."""
    if not _valid_pc(pc):
        return 400, {"erro": "pedido inválido"}
    mostrar = bool(mostrar)
    nome = clean_name(apelido)
    if mostrar and not nome:
        return 400, {"erro": "apelido", "mensagem": "Use de 2 a 20 letras, sem links."}
    if not allow_save(ip):
        return 429, {"erro": "limite"}
    _table()
    h = relatorios.pc_hash(pc)
    with relatorios._db_lock:
        c = relatorios.db()
        if c.execute("SELECT 1 FROM sessions WHERE pc = ? LIMIT 1", (h,)).fetchone() is None:
            return 404, {"erro": "sem_partidas", "mensagem": "Jogue uma partida pelo launcher primeiro."}
        if not nome:  # só esconder: guarda o apelido que já tinha
            c.execute("UPDATE jogadores SET mostrar = 0, ts = ? WHERE pc = ?", (time.time(), h))
        else:
            c.execute("""INSERT INTO jogadores (pc, apelido, mostrar, ts) VALUES (?,?,?,?)
                         ON CONFLICT(pc) DO UPDATE SET apelido = excluded.apelido, mostrar = excluded.mostrar, ts = excluded.ts""",
                      (h, nome, int(mostrar), time.time()))
        c.commit()
    _cache.clear()
    return 200, {"ok": True, "apelido": nome, "mostrar": mostrar}


def _hours(days):
    """{pc_hash: (minutos, port mais jogado)} do período, de todos os PCs."""
    since = time.time() - days * 86400 if days else 0
    per = {}
    with relatorios.reading() as c:
        for r in c.execute("""SELECT pc, port, SUM(MIN(COALESCE(minutes, 0), ?)) AS m FROM sessions
                              WHERE ts >= ? AND result IN ('ok', 'caiu') AND pc != '' GROUP BY pc, port""",
                           (MAX_SESSION_MINUTES, since)):
            total, best, best_m = per.get(r["pc"], (0.0, "", -1.0))
            m = r["m"] or 0.0
            if m > best_m:
                best, best_m = r["port"], m
            per[r["pc"]] = (total + m, best, best_m)
        names = {r["pc"]: dict(r) for r in c.execute("SELECT pc, apelido, mostrar, oculto FROM jogadores")}
    return {pc: (v[0], v[1]) for pc, v in per.items() if v[0] > 0}, names


def public_names(pcs):
    """{pc_hash: apelido} de quem escolheu aparecer no ranking (e não foi tirado pela moderação). O painel do sixm usa:
    quem não escolheu aparece só como "Jogador" e o começo do código."""
    pcs = [p for p in set(pcs) if p]
    if not pcs:
        return {}
    _table()
    out = {}
    with relatorios.reading() as c:
        for i in range(0, len(pcs), 500):
            part = pcs[i:i + 500]
            for r in c.execute(f"SELECT pc, apelido FROM jogadores WHERE mostrar = 1 AND oculto = 0 AND pc IN ({','.join('?' * len(part))})", part):
                out[r["pc"]] = r["apelido"]
    return out


def _board(days):
    per, names = _hours(days)
    order = sorted(per.items(), key=lambda kv: -kv[1][0])
    place = {pc: i + 1 for i, (pc, _) in enumerate(order)}
    top = []
    for pc, (minutes, port) in order:
        n = names.get(pc)
        if not n or not n["mostrar"] or n["oculto"]:
            continue
        top.append({"pc": pc, "posicao": len(top) + 1, "apelido": n["apelido"], "horas": round(minutes / 60, 1),
                    "port": port, "port_nome": relatorios.PORT_NAMES.get(port, port)})
        if len(top) >= TOP:
            break
    return {"top": top, "per": per, "place": place, "names": names, "total": len(order)}


def board(days, pc=""):
    """O ranking público do período e a linha da pessoa (pc = o InstallId dela; nunca volta na resposta)."""
    days = days if days in PERIODS else 7
    _table()
    b = _cache.get(("board", days), 60, 600, lambda: _board(days))
    me = None
    if _valid_pc(pc):
        h = relatorios.pc_hash(pc)
        minutes, port = b["per"].get(h, (0.0, ""))
        n = b["names"].get(h)
        mine = next((t["posicao"] for t in b["top"] if t["pc"] == h), None)
        me = {"horas": round(minutes / 60, 1), "posicao_geral": b["place"].get(h), "posicao": mine,
              "port_nome": relatorios.PORT_NAMES.get(port, port) if port else "",
              "apelido": n["apelido"] if n else "", "mostrar": bool(n and n["mostrar"]), "oculto": bool(n and n["oculto"])}
    top = [{k: v for k, v in t.items() if k != "pc"} | {"eu": me is not None and t["pc"] == relatorios.pc_hash(pc)} for t in b["top"]]
    return {"dias": days, "top": top, "jogadores": b["total"], "eu": me}


def admin_list(days=30):
    """Para o painel: cada apelido com as horas e a posição do período (o código do PC não sai), do que mais jogou para
    o que menos, e as contas (PCs com partida, com apelido, aparecendo no ranking)."""
    days = days if days in PERIODS else 30
    _table()
    b = _cache.get(("board", days), 60, 600, lambda: _board(days))
    public = {t["pc"]: t["posicao"] for t in b["top"]}
    with relatorios.reading() as c:
        rows = [dict(r) for r in c.execute("SELECT id, pc, apelido, mostrar, oculto, ts FROM jogadores ORDER BY ts DESC LIMIT 2000")]
    out = []
    for r in rows:
        minutes, port = b["per"].get(r["pc"], (0.0, ""))
        out.append({"id": r["id"], "apelido": r["apelido"], "mostrar": r["mostrar"], "oculto": r["oculto"], "ts": r["ts"],
                    "horas": round(minutes / 60, 1), "posicao_geral": b["place"].get(r["pc"]), "posicao": public.get(r["pc"]),
                    "port_nome": relatorios.PORT_NAMES.get(port, port) if port else ""})
    out.sort(key=lambda x: (-x["horas"], -x["ts"]))
    return {"dias": days, "jogadores": out, "com_partidas": b["total"], "com_apelido": len(out),
            "aparecendo": sum(1 for x in out if x["mostrar"] and not x["oculto"] and x["horas"] > 0)}


def admin_hide(id_, hidden):
    _table()
    try:
        i = int(id_)
    except (TypeError, ValueError):
        return 400, {"erro": "id inválido"}
    with relatorios._db_lock:
        c = relatorios.db()
        n = c.execute("UPDATE jogadores SET oculto = ? WHERE id = ?", (1 if hidden else 0, i)).rowcount
        c.commit()
    _cache.clear()
    return (200, {"ok": True}) if n else (404, {"erro": "não existe"})
