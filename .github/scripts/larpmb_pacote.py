#!/usr/bin/env python3
"""O pacote do Larp More Better para o backup-larpmb.yml.

    larpmb_pacote.py lista <releases.json>            as releases com o pacote do Windows, uma por linha (colunas abaixo)
    larpmb_pacote.py monta <pacote deles> <saida.zip>  confere cada arquivo e tira a pasta de cima

O nome do pacote deles já mudou uma vez:
    v0.6.x   larp-more-better-v0.6.3-universal.zip, inteiro ou em partes (.zip.001, .002...); SHA256SUMS.txt na raiz
    v0.8     LarpMoreBetter-0.8.1.zip, com o larp-launcher.exe e o F10 no lmb.toml; SHA256SUMS.txt dentro da bin\\

Colunas do "lista", separadas por tab: tag, pré-lançamento (true/false), nome do zip, tamanho, partes (endereços na ordem,
separados por espaço), SHA256SUMS da release ("-" = não tem), sha256 do GitHub ("-" = não tem).
"""
import hashlib
import json
import re
import sys
import zipfile

EXE = "bin/larp.exe"
TAG = re.compile(r"v[0-9]+(\.[0-9]+)+")
# o "dropin" (a atualização por cima de outro larp), o código-fonte e as versões de teste (-rc1) não entram
ZIP = re.compile(r"(larp-more-better-v[0-9.]+-(shaders-)?universal|LarpMoreBetter-v?[0-9]+(\.[0-9]+)+)\.zip")
PARTE = re.compile(r"\.[0-9]{3}$")


def escolhe(releases: list) -> list:
    """De cada release pública, o pacote do Windows: (tag, pré, zip, tamanho, partes, somas, sha256)."""
    achados = []
    for r in releases:
        if r.get("draft") or not TAG.fullmatch(r["tag_name"]):
            continue
        anexos = r.get("assets") or []
        somas = next((a["browser_download_url"] for a in anexos if a["name"].endswith("SHA256SUMS.txt")), "-")
        grupos: dict = {}
        for a in anexos:
            nome = PARTE.sub("", a["name"])
            if ZIP.fullmatch(nome):
                grupos.setdefault(nome, []).append(a)
        # o pacote inteiro ou todas as partes dele; o "universal" antes do "shaders-universal"
        bons = [(n, sorted(p, key=lambda a: a["name"])) for n, p in grupos.items()
                if len(p) == 1 or all(PARTE.search(a["name"]) for a in p)]
        if not bons:
            continue
        nome, partes = min(bons, key=lambda g: ("shaders" in g[0], g[0]))
        sha = (partes[0].get("digest") or "").removeprefix("sha256:") if len(partes) == 1 else ""
        achados.append((r["tag_name"], "true" if r.get("prerelease") else "false", nome, str(sum(a["size"] for a in partes)),
                        " ".join(a["browser_download_url"] for a in partes), somas, sha or "-"))
    return achados


def monta(origem: str, saida: str) -> str:
    with zipfile.ZipFile(origem) as z:
        infos = [i for i in z.infolist() if not i.is_dir()]
        for i in infos:
            n = i.filename
            if "\\" in n or ":" in n or n.startswith("/") or ".." in n.split("/"):
                sys.exit(f"caminho estranho no pacote: {n}")
        achados = sorted((i.filename for i in infos if i.filename == EXE or i.filename.endswith("/" + EXE)), key=len)
        if not achados:
            sys.exit(f"o pacote não tem o {EXE}")
        cima = achados[0][: -len(EXE)]
        arquivos = {i.filename[len(cima):]: i for i in infos if i.filename.startswith(cima)}
        # a lista de dentro: na raiz (v0.6.x) ou na bin (v0.8); os caminhos dela contam da raiz do pacote nas duas
        lista = next((n for n in ("SHA256SUMS.txt", "bin/SHA256SUMS.txt") if n in arquivos), None)
        if lista is None:
            sys.exit("o pacote não tem o SHA256SUMS.txt de dentro")
        quer = {}
        for linha in z.read(arquivos[lista]).decode("utf-8-sig").splitlines():
            if linha.strip():
                soma, _, nome = linha.strip().partition("  ")
                quer[nome.lstrip("*").replace("\\", "/").removeprefix("./")] = soma.lower()
        if EXE not in quer:
            sys.exit(f"o {lista} de dentro não traz o {EXE}")
        falta = [n for n in quer if n not in arquivos]
        if falta:
            sys.exit("faltam no pacote: " + ", ".join(falta[:10]))
        with zipfile.ZipFile(saida, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as novo:
            for nome in sorted(arquivos):
                dados = z.read(arquivos[nome])
                if nome in quer and hashlib.sha256(dados).hexdigest() != quer[nome]:
                    sys.exit(f"{nome} não confere com o {lista} de dentro")
                novo.writestr(zipfile.ZipInfo(nome, arquivos[nome].date_time), dados, zipfile.ZIP_DEFLATED, 9)
    return f"{len(arquivos)} arquivos, {len(quer)} conferidos pelo {lista} de dentro (pasta de cima: {cima or 'nenhuma'})"


def main() -> None:
    if len(sys.argv) == 3 and sys.argv[1] == "lista":
        with open(sys.argv[2], encoding="utf-8") as f:
            saida = "".join("\t".join(c) + "\n" for c in escolhe(json.load(f)))
        sys.stdout.buffer.write(saida.encode())
    elif len(sys.argv) == 4 and sys.argv[1] == "monta":
        print(monta(sys.argv[2], sys.argv[3]))
    else:
        sys.exit(__doc__)


if __name__ == "__main__":
    main()
