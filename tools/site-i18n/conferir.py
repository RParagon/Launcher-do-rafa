"""Confere site/i18n/<lingua>.json contra strings.json: python3 tools/site-i18n/conferir.py [en es ru fa]
Cada texto precisa estar lá, com as mesmas tags HTML (e atributos) e os mesmos {0}, {1}..."""
import json, os, re, sys
AQUI = os.path.dirname(os.path.abspath(__file__))
SITE = os.path.join(AQUI, "..", "..", "site", "i18n")
textos = json.load(open(os.path.join(AQUI, "strings.json"), encoding="utf-8"))
TAG = re.compile(r"<[^>]+>")
PH = re.compile(r"\{\d+\}")
ruim = 0
for l in sys.argv[1:] or ["en", "es", "ru", "fa"]:
    d = json.load(open(os.path.join(SITE, l + ".json"), encoding="utf-8"))
    falta = [s for s in textos if s not in d]
    sobra = [k for k in d if k not in textos]
    erros = []
    for s in textos:
        if s not in d:
            continue
        v = d[s]
        if not isinstance(v, str) or not v.strip():
            erros.append(("vazio", s))
        elif sorted(TAG.findall(s)) != sorted(TAG.findall(v)):
            erros.append(("tags", s))
        elif sorted(PH.findall(s)) != sorted(PH.findall(v)):
            erros.append(("{n}", s))
    print(f"{l}: {len(d)} textos, faltam {len(falta)}, sobram {len(sobra)}, com erro {len(erros)}")
    for s in falta[:10]:
        print("  falta:", s[:120])
    for s in sobra[:5]:
        print("  sobra:", s[:120])
    for k, s in erros[:10]:
        print(f"  {k}:", s[:120])
    ruim += len(falta) + len(erros)
sys.exit(1 if ruim else 0)
