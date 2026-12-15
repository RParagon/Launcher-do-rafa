"""Gera a narração de cada frase (edge-tts, voz neural pt-BR) com o tempo de cada palavra.

Saída: estudio/public/voz/<video>/<n>.mp3 e estudio/src/dados/voz-<video>.json
uso: python narrar.py [video ...]
"""
import asyncio
import json
import os
import ssl
import subprocess
import re
import sys

import edge_tts
import edge_tts.communicate as c

c.SSL_CTX = ssl.create_default_context(cafile="/root/.ccr/ca-bundle.crt")
VOZ = "pt-BR-AntonioNeural"
RATE = "+6%"
AQUI = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.dirname(AQUI)
PROXY = os.environ.get("HTTPS_PROXY") or os.environ.get("https_proxy")


async def uma(texto, saida):
    com = edge_tts.Communicate(texto, VOZ, rate=RATE, proxy=PROXY, boundary="WordBoundary")
    palavras = []
    with open(saida, "wb") as f:
        async for ch in com.stream():
            if ch["type"] == "audio":
                f.write(ch["data"])
            elif ch["type"] == "WordBoundary":
                palavras.append({"w": ch["text"], "t": ch["offset"] / 1e7, "d": ch["duration"] / 1e7})
    dur = float(subprocess.check_output(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", saida]))
    return palavras, dur


MARCA = re.compile(r"\[([^|\]]+)\|([^\]]+)\]")


def _norm(w):
    return re.sub(r"[^\wà-ú]", "", w.lower())


def juntar(palavras, texto):
    """Troca as palavras faladas de cada [mostrado|falado] pelo que aparece na legenda."""
    for mostrado, falado in MARCA.findall(texto):
        alvo = [_norm(x) for x in falado.split() if _norm(x)]
        i = 0
        while i <= len(palavras) - len(alvo):
            if [_norm(p["w"]) for p in palavras[i:i + len(alvo)]] == alvo:
                fim = palavras[i + len(alvo) - 1]
                palavras[i:i + len(alvo)] = [{"w": mostrado, "t": palavras[i]["t"], "d": fim["t"] + fim["d"] - palavras[i]["t"]}]
                break
            i += 1
        else:
            print("  aviso: não achei", falado, "em", [p["w"] for p in palavras])
    return palavras


async def main():
    roteiros = json.load(open(os.path.join(AQUI, "roteiros.json"), encoding="utf-8"))
    alvo = sys.argv[1:] or list(roteiros)
    os.makedirs(os.path.join(RAIZ, "estudio", "src", "dados"), exist_ok=True)
    for v in alvo:
        pasta = os.path.join(RAIZ, "estudio", "public", "voz", v)
        os.makedirs(pasta, exist_ok=True)
        linhas = []
        for i, texto in enumerate(roteiros[v]):
            arq = os.path.join(pasta, f"{i:02d}.mp3")
            for tent in range(4):
                try:
                    palavras, dur = await uma(MARCA.sub(lambda m: m.group(2), texto), arq)
                    palavras = juntar(palavras, texto)
                    break
                except Exception as e:  # rede instável: tenta de novo
                    print("tentando de novo:", e)
                    await asyncio.sleep(2 + tent * 3)
            linhas.append({"texto": MARCA.sub(lambda m: m.group(1), texto), "arquivo": f"voz/{v}/{i:02d}.mp3", "dur": dur, "palavras": palavras})
            print(v, i, round(dur, 2), texto[:50])
        json.dump(linhas, open(os.path.join(RAIZ, "estudio", "src", "dados", f"voz-{v}.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)


asyncio.run(main())
