"""O movimento do site (launcherdorafa.netlify.app) e os downloads do launcher no GitHub, para a aba SITE do painel.

Sem cookie e sem guardar IP: o site manda um código aleatório do navegador (guardado no localStorage dele; aqui só o
hash, para contar visitantes únicos por dia), a língua, o sistema, de onde veio e o que foi visto e clicado. O IP só
serve para o país (geo.place) e para o limite por hora, e não é gravado. Quem tem "Não rastrear" ligado no navegador
não manda nada (o site confere).

POST /site/evento (público; o site manda com navigator.sendBeacon, texto JSON, sem preflight do CORS)
  {"t": "visita"|"secao"|"clique", "v": "<32 hex>", "lang": "pt", "nav": "pt", "os": "windows", "mob": false,
   "ref": "google.com", "utm": "discord", "s": "ports", "c": "baixar-windows"}
painel (senha): GET /api/site?dias=30

Os downloads: de hora em hora, o total de cada arquivo das releases launcher-* (LauncherDoRafa.exe e o do Linux) pela
API do GitHub (com o GITHUB_TOKEN). Guarda o total do dia por arquivo: a diferença de um dia para o outro são os
downloads daquele dia (o GitHub só dá o total). Conta também as atualizações automáticas do launcher, que baixam o
mesmo arquivo.
"""

import datetime
import hashlib
import json
import re
import threading
import time
import urllib.request

import geo
import relatorios

TIPOS = {"visita", "secao", "clique"}
VID_RE = re.compile(r"^[0-9a-f]{32}$")
SLUG_RE = re.compile(r"^[a-z0-9][a-z0-9._-]{0,47}$")
HOST_RE = re.compile(r"^[a-z0-9.-]{1,80}$")
LANGS = {"pt", "en", "es", "ru", "fa"}
SISTEMAS = {"windows", "linux", "mac", "android", "ios", "outro"}
NAVEGADORES = {"chrome", "edge", "firefox", "safari", "opera", "samsung", "yandex", "outro"}
POR_IP_HORA = 240
GUARDA_DIAS = 400
ASSETS = {"LauncherDoRafa.exe": "windows", "LauncherDoRafa-linux-x64": "linux"}
DL_A_CADA = 3600

_pronta = False
_pronta_lock = threading.Lock()
_ips = {}
_ips_lock = threading.Lock()
_gh = {"token": "", "repo": "", "atualizado": 0, "erro": ""}


def _db():
    global _pronta
    c = relatorios.db()
    if not _pronta:
        with _pronta_lock:
            if not _pronta:
                with relatorios._db_lock:
                    c.executescript("""
                        CREATE TABLE IF NOT EXISTS site_conta (dia TEXT, tipo TEXT, valor TEXT, n INTEGER,
                                                               PRIMARY KEY (dia, tipo, valor));
                        CREATE TABLE IF NOT EXISTS site_visitante (dia TEXT, v TEXT, PRIMARY KEY (dia, v));
                        CREATE TABLE IF NOT EXISTS site_download (dia TEXT, tag TEXT, sistema TEXT, total INTEGER,
                                                                  PRIMARY KEY (dia, tag, sistema));
                    """)
                    c.commit()
                _pronta = True
    return c


def _dia(ts=None):
    return datetime.datetime.utcfromtimestamp(ts if ts is not None else time.time()).strftime("%Y-%m-%d")


def _permitido(ip):
    hora = int(time.time() // 3600)
    with _ips_lock:
        h, n = _ips.get(ip, (hora, 0))
        if h != hora:
            h, n = hora, 0
        if n >= POR_IP_HORA:
            return False
        _ips[ip] = (h, n + 1)
        if len(_ips) > 50_000:
            for k in [k for k, v in _ips.items() if v[0] != hora]:
                del _ips[k]
    return True


def _slug(x, padrao=""):
    x = str(x or "").strip().lower()[:48]
    return x if SLUG_RE.match(x) else padrao


def _host(x):
    x = str(x or "").strip().lower()
    x = re.sub(r"^https?://", "", x).split("/")[0].split(":")[0]
    if x.startswith("www."):
        x = x[4:]
    return x if HOST_RE.match(x) and "." in x else ""


def evento(d, ip, agente=""):
    """Um evento do site. Devolve (código HTTP, resposta)."""
    if not isinstance(d, dict) or d.get("t") not in TIPOS or not VID_RE.match(str(d.get("v", ""))):
        return 400, {"erro": "pedido inválido"}
    if re.search(r"bot|crawl|spider|slurp|headless|lighthouse|preview", agente or "", re.I):
        return 200, {"ok": True}  # robôs: aceita e não conta
    if not _permitido(ip):
        return 429, {"erro": "muitos eventos"}
    dia = _dia()
    conta = []
    tipo = d["t"]
    if tipo == "visita":
        v = hashlib.sha256(("site:" + d["v"]).encode()).hexdigest()[:20]
        lang = d.get("lang") if d.get("lang") in LANGS else "pt"
        nav = d.get("nav") if d.get("nav") in NAVEGADORES else "outro"
        so = d.get("os") if d.get("os") in SISTEMAS else "outro"
        place = None
        try:
            place = geo.place(ip)
        except Exception:
            pass
        conta = [("visitas", ""), ("lingua", lang), ("navegador", nav), ("sistema", so),
                 ("aparelho", "celular" if d.get("mob") else "computador"),
                 ("origem", _host(d.get("ref")) or "direto"), ("pais", place[0] if place and place[0] else "?")]
        utm = _slug(d.get("utm"))
        if utm:
            conta.append(("campanha", utm))
    elif tipo == "secao":
        s = _slug(d.get("s"))
        if not s:
            return 400, {"erro": "seção inválida"}
        conta = [("secao", s)]
    else:
        c = _slug(d.get("c"))
        if not c:
            return 400, {"erro": "clique inválido"}
        conta = [("clique", c)]
    db = _db()
    with relatorios._db_lock:
        for t, valor in conta:
            db.execute("INSERT INTO site_conta (dia, tipo, valor, n) VALUES (?,?,?,1) "
                       "ON CONFLICT(dia, tipo, valor) DO UPDATE SET n = n + 1", (dia, t, valor))
        if tipo == "visita":
            db.execute("INSERT OR IGNORE INTO site_visitante (dia, v) VALUES (?,?)", (dia, v))
        db.commit()
    return 200, {"ok": True}


# ------------------------------------------------------------------ downloads (GitHub)

def configure(token, repo):
    _gh["token"], _gh["repo"] = token or "", repo or ""


def _releases():
    """Todas as releases do repositório (as do launcher estão no meio dos backups dos ports)."""
    out = []
    for page in range(1, 41):
        req = urllib.request.Request(f"https://api.github.com/repos/{_gh['repo']}/releases?per_page=100&page={page}",
                                     headers={"Accept": "application/vnd.github+json", "User-Agent": "LauncherDoRafaOnline"})
        if _gh["token"]:
            req.add_header("Authorization", f"Bearer {_gh['token']}")
        with urllib.request.urlopen(req, timeout=30) as r:
            lote = json.load(r)
        if not lote:
            break
        out.extend(lote)
        if len(lote) < 100:
            break
    return out


def totais(releases):
    """{(tag, sistema): downloads} das releases launcher-*."""
    t = {}
    for rel in releases or []:
        tag = str(rel.get("tag_name") or "")
        if not tag.startswith("launcher-"):
            continue
        for a in rel.get("assets") or []:
            so = ASSETS.get(a.get("name"))
            if so:
                t[(tag, so)] = t.get((tag, so), 0) + int(a.get("download_count") or 0)
    return t


def guardar_downloads(t, dia=None):
    dia = dia or _dia()
    db = _db()
    with relatorios._db_lock:
        for (tag, so), n in t.items():
            db.execute("INSERT INTO site_download (dia, tag, sistema, total) VALUES (?,?,?,?) "
                       "ON CONFLICT(dia, tag, sistema) DO UPDATE SET total = excluded.total", (dia, tag, so, n))
        db.commit()


def downloads_loop():
    while True:
        if _gh["repo"]:
            try:
                guardar_downloads(totais(_releases()))
                _gh["atualizado"], _gh["erro"] = time.time(), ""
            except Exception as e:
                _gh["erro"] = str(e)[:200]
        try:
            limite = _dia(time.time() - GUARDA_DIAS * 86400)
            db = _db()
            with relatorios._db_lock:
                for tabela in ("site_conta", "site_visitante"):
                    db.execute(f"DELETE FROM {tabela} WHERE dia < ?", (limite,))
                db.commit()
        except Exception:
            pass
        time.sleep(DL_A_CADA)


# ------------------------------------------------------------------ painel

def resumo(dias=30):
    dias = max(1, min(365, int(dias)))
    hoje = datetime.datetime.utcnow().date()
    lista = [(hoje - datetime.timedelta(days=i)).isoformat() for i in range(dias - 1, -1, -1)]
    desde = lista[0]
    db = _db()
    with relatorios._db_lock:
        contas = db.execute("SELECT dia, tipo, valor, n FROM site_conta WHERE dia >= ?", (desde,)).fetchall()
        unicos_dia = dict(db.execute("SELECT dia, COUNT(*) FROM site_visitante WHERE dia >= ? GROUP BY dia", (desde,)).fetchall())
        unicos = db.execute("SELECT COUNT(DISTINCT v) FROM site_visitante WHERE dia >= ?", (desde,)).fetchone()[0]
        dl = db.execute("SELECT dia, tag, sistema, total FROM site_download WHERE dia >= ? ORDER BY dia",
                        ((hoje - datetime.timedelta(days=dias)).isoformat(),)).fetchall()
        ultimo_dia = db.execute("SELECT MAX(dia) FROM site_download").fetchone()[0]
        ultimo = db.execute("SELECT tag, sistema, total FROM site_download WHERE dia = ?", (ultimo_dia,)).fetchall() if ultimo_dia else []
    por_dia = {d: {"dia": d, "visitas": 0, "unicos": unicos_dia.get(d, 0), "baixar": 0} for d in lista}
    top = {}
    for dia, tipo, valor, n in contas:
        if tipo == "visitas":
            if dia in por_dia:
                por_dia[dia]["visitas"] += n
            continue
        if tipo == "clique" and valor.startswith("baixar") and dia in por_dia:
            por_dia[dia]["baixar"] += n
        g = top.setdefault(tipo, {})
        g[valor] = g.get(valor, 0) + n
    visitas = sum(x["visitas"] for x in por_dia.values())
    # downloads por dia: o total de cada arquivo no dia menos o do dia anterior (um arquivo novo conta tudo no dia em
    # que apareceu, menos no primeiro dia guardado, que não tem com o que comparar)
    por_dia_dl, antes, primeiro = {}, {}, None
    for dia, tag, so, total in dl:
        primeiro = primeiro or dia
        k = (tag, so)
        if dia != primeiro:
            ganho = max(0, total - antes.get(k, 0))
            linha = por_dia_dl.setdefault(dia, {"dia": dia, "windows": 0, "linux": 0})
            linha[so] += ganho
        antes[k] = total
    versoes = {}
    for tag, so, total in ultimo:
        v = versoes.setdefault(tag, {"tag": tag, "windows": 0, "linux": 0})
        v[so] += total
    def chave(v):
        return [(0, int(x), "") if x.isdigit() else (1, 0, x) for x in re.split(r"[.-]", v["tag"].replace("launcher-v", "").replace("launcher-", ""))]
    lista_versoes = sorted(versoes.values(), key=chave, reverse=True)
    return {
        "dias": [por_dia[d] for d in lista],
        "totais": {"visitas": visitas, "unicos": unicos, "baixar": sum(x["baixar"] for x in por_dia.values())},
        "top": {k: sorted(v.items(), key=lambda kv: -kv[1])[:20] for k, v in top.items()},
        "downloads": {
            "total": sum(v["windows"] + v["linux"] for v in versoes.values()),
            "windows": sum(v["windows"] for v in versoes.values()),
            "linux": sum(v["linux"] for v in versoes.values()),
            "versoes": lista_versoes[:25],
            "por_dia": [por_dia_dl[d] for d in sorted(por_dia_dl)][-dias:],
            "atualizado": _gh["atualizado"], "erro": _gh["erro"],
        },
    }
