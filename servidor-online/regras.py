"""
Regras de queda pelo painel: uma causa nova descoberta nos reports chega a todos os launchers na hora, sem lançar versão.

Cada regra: as frases que precisam aparecer todas no erro (em minúsculas, sem expressão regular: o launcher só confere
"contém"), os ports em que vale (vazio = todos), o conselho em português (e, se quiser, em inglês, que vale para os
outros idiomas) e, se tiver, o botão de correção (uma das ações que o launcher já sabe fazer).

O launcher confere as regras do painel antes das que vêm dentro dele (assim uma regra daqui também corrige o conselho
de uma de dentro), guarda a última lista que baixou e, sem servidor, usa só as de dentro.

Guardado em DATA_DIR/regras-queda.json: {"versao": n, "ts": ..., "regras": [...]}.
Público: GET /regras-queda (só as ativas). Painel: GET /api/regras e POST /api/regras/salvar (a lista inteira).
"""
import json
import os
import re
import tempfile
import threading
import time

import relatorios

STATE = os.path.join(relatorios.DATA_DIR, "regras-queda.json")
MAX_RULES = 100
MAX_PHRASES = 6
_lock = threading.Lock()

# as ações que o launcher sabe fazer a partir de um aviso de queda (os nomes do enum FixAction)
FIXES = ["", "VirtualMemory", "Antivirus", "Driver", "Versions", "ChangePort", "SmartAppControl", "Hags", "Rollback",
         "PresetPerformance", "Reinstall", "CheckGameFiles", "RepairGameFiles", "GameDvr", "PowerPlan"]
_CODE = re.compile(r"^[a-z0-9_]{2,40}$")
_PORT = re.compile(r"^[a-z0-9_-]{1,40}$")


def _load():
    try:
        with open(STATE, encoding="utf-8") as f:
            d = json.load(f)
        if isinstance(d, dict) and isinstance(d.get("regras"), list):
            return d
    except (OSError, ValueError):
        pass
    return {"versao": 0, "ts": 0, "regras": []}


def _save(d):
    os.makedirs(os.path.dirname(STATE), exist_ok=True)
    fd, tmp = tempfile.mkstemp(dir=os.path.dirname(STATE), suffix=".tmp")
    with os.fdopen(fd, "w", encoding="utf-8") as f:
        json.dump(d, f, ensure_ascii=False, indent=1)
    os.replace(tmp, STATE)


def _text(v, limit):
    """Um texto de uma linha (sem caracteres de controle), cortado no limite."""
    s = re.sub(r"[\x00-\x1f\x7f]+", " ", str(v or "")).strip()
    return s[:limit]


def clean(raw, n):
    """A regra n validada, ou (None, erro)."""
    if not isinstance(raw, dict):
        return None, f"regra {n}: formato inválido"
    code = _text(raw.get("codigo"), 40).lower()
    if not _CODE.match(code):
        return None, f"regra {n}: o código precisa ter de 2 a 40 letras minúsculas, números ou _"
    phrases = raw.get("frases")
    if isinstance(phrases, str):
        phrases = phrases.split("\n")
    phrases = [p for p in (_text(x, 200).lower() for x in (phrases or [])) if len(p) >= 4][:MAX_PHRASES]
    if not phrases:
        return None, f"regra {n} ({code}): precisa de pelo menos uma frase com 4 letras ou mais"
    ports = raw.get("ports")
    if isinstance(ports, str):
        ports = re.split(r"[,\s]+", ports)
    ports = sorted({p for p in (_text(x, 40).lower() for x in (ports or [])) if _PORT.match(p)})
    pt = _text(raw.get("conselho_pt"), 600)
    if len(pt) < 10:
        return None, f"regra {n} ({code}): falta o conselho em português"
    fix = _text(raw.get("correcao"), 40)
    if fix not in FIXES:
        return None, f"regra {n} ({code}): correção desconhecida ({fix})"
    target = _text(raw.get("port_alvo"), 40).lower()
    if target and not _PORT.match(target):
        return None, f"regra {n} ({code}): port alvo inválido"
    return {
        "codigo": code,
        "frases": phrases,
        "ports": ports,
        "conselho_pt": pt,
        "conselho_en": _text(raw.get("conselho_en"), 600),
        "correcao": fix,
        "botao_pt": _text(raw.get("botao_pt"), 40),
        "botao_en": _text(raw.get("botao_en"), 40),
        "port_alvo": target if fix == "ChangePort" else "",
        "ativa": bool(raw.get("ativa", True)),
        "nota": _text(raw.get("nota"), 200),  # só no painel: de onde veio (ex.: "report #253")
    }, None


def admin_list():
    d = _load()
    return 200, {"versao": d["versao"], "ts": d["ts"], "regras": d["regras"], "correcoes": FIXES, "max": MAX_RULES}


def save(data):
    """Troca a lista inteira (o painel manda todas). Nada muda se uma regra tiver erro."""
    rules = (data or {}).get("regras") if isinstance(data, dict) else None
    if not isinstance(rules, list):
        return 400, {"erro": "falta a lista de regras"}
    if len(rules) > MAX_RULES:
        return 400, {"erro": f"no máximo {MAX_RULES} regras"}
    out, seen = [], set()
    for i, raw in enumerate(rules, 1):
        rule, err = clean(raw, i)
        if err:
            return 400, {"erro": err}
        if rule["codigo"] in seen:
            return 400, {"erro": f"código repetido: {rule['codigo']}"}
        seen.add(rule["codigo"])
        out.append(rule)
    with _lock:
        d = _load()
        d = {"versao": d["versao"] + 1, "ts": int(time.time()), "regras": out}
        _save(d)
    return 200, {"ok": True, "versao": d["versao"], "regras": len(out)}


def public():
    """O que os launchers baixam: só as ativas, sem a nota do painel."""
    d = _load()
    keep = ("codigo", "frases", "ports", "conselho_pt", "conselho_en", "correcao", "botao_pt", "botao_en", "port_alvo")
    return {"versao": d["versao"], "regras": [{k: r[k] for k in keep} for r in d["regras"] if r.get("ativa", True)]}


def match(rules, text, port=""):
    """A primeira regra que bate (a mesma conta do launcher): todas as frases no texto e o port na lista (ou lista vazia)."""
    t = (text or "").lower()
    for r in rules:
        if r.get("ports") and port not in r["ports"]:
            continue
        if all(p in t for p in r["frases"]):
            return r
    return None
