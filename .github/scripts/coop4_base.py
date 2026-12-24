#!/usr/bin/env python3
"""Sobre qual port uma versão do 4 Players Co-op roda, pelo README da tag dela.

    coop4_base.py <tag> < README.md        ->  "larp v1.2.4" ou "vodka v0.7.3"

A v1.0.0 saiu sem dizer (o BUILD.md de depois diz: LarpCity v1.2.4). Da v1.1.0 em diante o README começa pela versão da
base ("for LarpCity 1.2.4", "Stable release for VODKA v0.7.3"): vale a primeira que aparece, porque o README da v2 também
fala do larp, para mandar quem ainda o usa ficar na v1.1.0.
"""
import re
import sys


def base(tag: str, readme: str) -> str:
    if tag == "v1.0.0":
        return "larp v1.2.4"
    achado = re.search(r"\b(LarpCity|VODKA)\**\s+\**v?([0-9]+(?:\.[0-9]+){1,3})\b", readme)
    if not achado:
        sys.exit(f"O README da {tag} não diz sobre qual port o mod roda.")
    return ("larp" if achado[1] == "LarpCity" else "vodka") + " v" + achado[2]


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    print(base(sys.argv[1], sys.stdin.buffer.read().decode("utf-8", "replace")))
