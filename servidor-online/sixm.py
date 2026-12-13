"""
Os servidores do sixm (o multiplayer do larp, de traidy2222) vistos do painel, ao vivo: quais têm gente do launcher, quem
é cada um e desde quando está lá.

De onde vem cada coisa:
- quem está em qual servidor: o "server" do /ping (o certificado do servidor em que a pessoa entrou pelo launcher, só
  com o jogo aberto). online.py guarda desde quando (sixm_since).
- o nome, o endereço e quantos jogam no servidor ao todo: a lista pública do sixm (a mesma da página SERVIDORES do
  launcher), relida no máximo a cada LIST_EVERY segundos. Fora do ar: os nossos continuam aparecendo, pelo certificado.
- o nome de cada um dos nossos: o apelido do ranking, só de quem escolheu aparecer (jogadores.public_names). Os outros
  aparecem como "Jogador" e o começo do código anônimo do PC.

Só para o painel (GET /api/sixm, com a senha).
"""
import json
import threading
import time
import urllib.request

import jogadores
import relatorios

LIST_URL = "https://sixm-servers.vercel.app/api/servers"
LIST_EVERY = 30      # segundos entre duas leituras da lista pública
LIST_TIMEOUT = 5
MAX_SERVERS = 300

_lock = threading.Lock()
_cache = {"at": 0.0, "ok_at": 0.0, "servers": {}, "error": ""}


def _text(v, limit):
    return str(v).strip()[:limit] if isinstance(v, (str, int, float)) and not isinstance(v, bool) else ""


def parse_list(data):
    """A resposta da lista pública -> {certificado: {nome, descricao, endereco, jogadores, max}}. Ignora o que vier torto."""
    out = {}
    servers = data.get("servers") if isinstance(data, dict) else None
    for s in servers if isinstance(servers, list) else []:
        if not isinstance(s, dict):
            continue
        fp = _text(s.get("fingerprint"), 64).lower()
        if len(fp) != 64 or any(ch not in "0123456789abcdef" for ch in fp):
            continue
        players = [_text(p, 40) for p in s.get("players") or [] if _text(p, 40)] if isinstance(s.get("players"), list) else []
        out[fp] = {
            "nome": _text(s.get("name"), 80) or "Sem nome",
            "descricao": _text(s.get("description"), 160),
            "endereco": _text(s.get("join"), 80),
            "jogadores": players[:200],
            "total": len(players),
            "max": s.get("max_players") if isinstance(s.get("max_players"), int) and s.get("max_players") > 0 else None,
        }
        if len(out) >= MAX_SERVERS:
            break
    return out


def _fetch():
    req = urllib.request.Request(LIST_URL, headers={"User-Agent": "launcher-do-rafa-painel", "Accept": "application/json"})
    with urllib.request.urlopen(req, timeout=LIST_TIMEOUT) as r:
        return parse_list(json.loads(r.read(4_000_000).decode("utf-8")))


def public_list(now=None, fetch=None):
    """A lista pública (da memória se tem menos de LIST_EVERY s). Devolve (servidores, lida em, erro)."""
    now = now or time.time()
    with _lock:
        if now - _cache["at"] < LIST_EVERY:
            return _cache["servers"], _cache["ok_at"], _cache["error"]
        _cache["at"] = now  # um pedido só por vez vai buscar; os outros usam a de antes
    try:
        servers, error = (fetch or _fetch)(), ""
    except Exception as e:  # sem internet, a Vercel fora, JSON torto: fica a última boa
        servers, error = None, f"a lista pública do sixm não respondeu ({type(e).__name__})"
    with _lock:
        if servers is not None:
            _cache.update(servers=servers, ok_at=now)
        _cache["error"] = error
        return _cache["servers"], _cache["ok_at"], _cache["error"]


def snapshot(people, now=None, fetch=None):
    """people: [(pc_id, port, certificado, desde)] de quem está jogando num servidor do sixm agora."""
    now = now or time.time()
    servers, list_at, error = public_list(now, fetch)
    hashes = {uid: relatorios.pc_hash(uid) for uid, *_ in people}
    names = jogadores.public_names(hashes.values())
    ours = {}
    for uid, port, fp, since in people:
        h = hashes[uid]
        ours.setdefault(fp, []).append({
            "nome": names.get(h) or f"Jogador {h[:4]}",
            "apelido": h in names,
            "port": port,
            "port_nome": relatorios.PORT_NAMES.get(port, port),
            "desde": since,
        })
    out = []
    for fp in set(servers) | set(ours):
        s = servers.get(fp)
        mine = sorted(ours.get(fp, []), key=lambda p: p["desde"])
        out.append({
            "fp": fp,
            "nome": s["nome"] if s else "Fora da lista pública",
            "descricao": s["descricao"] if s else "",
            "endereco": s["endereco"] if s else "",
            "na_lista": s is not None,
            "total": s["total"] if s else None,
            "max": s["max"] if s else None,
            "jogadores_do_servidor": s["jogadores"] if s else [],
            "nossos": mine,
        })
    out.sort(key=lambda x: (-len(x["nossos"]), -(x["total"] or 0), x["nome"].lower()))
    return {
        "agora": now,
        "nossos": len(people),
        "servidores_com_nossos": sum(1 for x in out if x["nossos"]),
        "servidores": len(servers),
        "jogadores_nos_servidores": sum(s["total"] for s in servers.values()),
        "lista_lida": list_at or None,
        "erro_lista": error,
        "lista": out,
    }
