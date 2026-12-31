"""Espelho da API do GitHub para os launchers (GET /github/<caminho da API>).

A API do GitHub deixa só 60 consultas por hora por IP sem login, e a operadora pode pôr várias casas no mesmo IP.
Estourou: o launcher não acha a versão do port e mostra "Sem conexão com o GitHub" (Discord, 07/12: "não consigo mais
jogar nas versões antigas"). Aqui o servidor pergunta uma vez por todo mundo, com o GITHUB_TOKEN (5000 por hora; um
token fine-grained lê qualquer repositório público), guarda a resposta e devolve igual à da API.

Só leitura e só o que o launcher usa: releases (lista, latest, tags/<tag>), commits/<branch> e o próprio repositório,
dos repositórios dos ports. Qualquer outro caminho: 400. GitHub fora ou no limite: devolve a última guardada.
"""

import re
import threading
import time
import urllib.error
import urllib.request

# os repositórios que o launcher consulta (Config.cs, XenEngine.cs, Xmem.cs). GITHUB_ESPELHO_EXTRA (no ambiente) soma
# outros, separados por vírgula ("dono/repo,dono/repo").
REPOS = {
    "rparagon/launcher-do-rafa", "rparagon/donnie", "trustno1-coder/victory-nvidia", "crossducking/razda4a-xen",
    "srmooon/sixmoon", "tyr0nsur/darner", "doubleghosty/cool_fox", "readmet3xt-lab/foxhound", "eikkapine/jaxe",
    "eikkapine/victory-amd", "zigzagboi1/scarlettport", "bymsec/victory-rx580",
    "gamingwithhomie/larp", "larpcity/larp", "androtim/minivi", "androtim/minixs", "iceboerg00/larp-amd", "ricerboy/dropitlikeitshot", "skuza-oss/vodka", "recompdev/tequila", "ka1qux/clancy-larp", "luannzin/port-gellhorn", "lyrio4148-code/sherex-amd", "vglalala/vodka-rdna", "nerofrizzy/whiskey", "wagnur/project-kovak", "kosko4578/yotikz", "dismalwraps/palmline", "larp-more-better/larp-more-better", "fablinoo/kelvaroq", "motatech2009/radeoncity", "vyksav/4playerscoop", "bybogdy/victory-bogdy", "airkyzzz/victory-turing",
    "reterrydavis/revictory", "tshadofr/leila", "projectleonida/mandy", "lobomfz/victory-xmem",
}

PATH_RE = re.compile(r"^repos/([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+)"
                     r"(?:/releases(?:/latest|/tags/[A-Za-z0-9_.+%-]+)?|/commits/[A-Za-z0-9_./-]+)?$")

FRESH_LIST = 120          # lista de releases, latest, commits e o repositório: 2 minutos
FRESH_TAG = 60 * 60       # uma release pela tag quase não muda: 1 hora
FRESH_MISSING = 120       # 404: confere de novo em 2 minutos (a release pode sair daqui a pouco)
MAX_ENTRIES = 3000

_token = ""
_cache = {}               # chave -> {"status", "body", "etag", "at"}
_lock = threading.Lock()
_key_locks = {}


def configure(token, extra=""):
    global _token
    _token = token or ""
    for r in (extra or "").split(","):
        if "/" in r.strip():
            REPOS.add(r.strip().lower())


def _key(path, query):
    """A chave do cache e o endereço na API. None = pedido fora do que o launcher usa."""
    path = path.strip("/")
    m = PATH_RE.match(path)
    if not m or f"{m.group(1)}/{m.group(2)}".lower() not in REPOS or ".." in path:
        return None
    params = []
    for name in ("per_page", "page"):
        v = (query.get(name) or [""])[0]
        if v:
            if not v.isdigit() or not 0 < int(v) <= 100:
                return None
            params.append(f"{name}={int(v)}")
    return path + ("?" + "&".join(params) if params else "")


def _fresh_for(key, status):
    if status == 404:
        return FRESH_MISSING
    return FRESH_TAG if "/releases/tags/" in key else FRESH_LIST


def get(path, query):
    """(status, corpo em bytes). 400 = pedido não permitido; 502 = GitHub sem resposta e nada guardado."""
    key = _key(path, query)
    if key is None:
        return 400, b'{"erro":"caminho nao permitido"}'
    with _lock:
        klock = _key_locks.setdefault(key, threading.Lock())
    with klock:  # um pedido por vez para cada endereço: 400 launchers abrindo juntos = 1 consulta
        had = _cache.get(key)
        if had and time.time() - had["at"] < _fresh_for(key, had["status"]):
            return had["status"], had["body"]
        req = urllib.request.Request("https://api.github.com/" + key,
                                     headers={"Accept": "application/vnd.github+json", "User-Agent": "LauncherDoRafaOnline"})
        if _token:
            req.add_header("Authorization", f"Bearer {_token}")
        if had and had.get("etag") and had["status"] == 200:
            req.add_header("If-None-Match", had["etag"])  # 304 não gasta a cota
        try:
            with urllib.request.urlopen(req, timeout=20) as r:
                entry = {"status": 200, "body": r.read(), "etag": r.headers.get("ETag", ""), "at": time.time()}
        except urllib.error.HTTPError as e:
            if e.code == 304 and had:
                had["at"] = time.time()
                return had["status"], had["body"]
            if e.code in (404, 410, 451):
                entry = {"status": 404, "body": b'{"message":"Not Found"}', "etag": "", "at": time.time()}
            elif had:
                return had["status"], had["body"]  # limite / GitHub fora: a última guardada
            else:
                return 502, b'{"erro":"GitHub sem resposta"}'
        except Exception:
            if had:
                return had["status"], had["body"]
            return 502, b'{"erro":"GitHub sem resposta"}'
        with _lock:
            _cache[key] = entry
            if len(_cache) > MAX_ENTRIES:
                for old in sorted(_cache, key=lambda k: _cache[k]["at"])[: len(_cache) - MAX_ENTRIES]:
                    _cache.pop(old, None)
                    _key_locks.pop(old, None)
        return entry["status"], entry["body"]
