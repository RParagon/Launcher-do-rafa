#!/usr/bin/env python3
"""Monta o pacote do 4 Players Co-op (github.com/vyksav/4PlayersCoop) que o launcher instala.

    coop4_pacote.py <larp-vX-windows-nvidia-FULL.zip> <4PlayersCoop-...-Release.zip> <saida.zip> <tag do mod> <versão do larp>

O pacote é o do larp daquela versão (sem a pasta de cima "Larp/"), com o que a release do mod traz por cima:
    bin/larp-coop.exe                o larp com as mudanças do co-op (o launcher abre este, e não o larp.exe)
    runtime/shvi/...                 o ScriptHook VI do mod, a tabela de comandos do jogo e o plugin story_probe.asi
    LEIA-ME-4PlayersCoop.md          o README da release deles
    COOP-ORIGEM.txt                  de onde veio cada parte, com o SHA-256
O Play-Coop.cmd e o scripts/launch-coop.ps1 deles ficam de fora: quem abre o jogo é o launcher, do mesmo jeito.
Nenhum arquivo do jogo entra.
"""
import hashlib
import pathlib
import sys
import zipfile

# o que a release do mod precisa trazer (os nomes dela usam "\" no zip da v1.0.0)
PRECISA = ["larp-coop.exe", "runtime/shvi/shvi_core.dll", "runtime/shvi/plugins/story_probe.asi"]
DE_FORA = ("play-coop.cmd", "scripts/")


def limpo(nome: str) -> str:
    nome = nome.replace("\\", "/")
    if nome.startswith("/") or ":" in nome or ".." in nome.split("/"):
        sys.exit(f"caminho estranho no pacote: {nome}")
    return nome


def sha(dados: bytes) -> str:
    return hashlib.sha256(dados).hexdigest()


def main() -> None:
    if len(sys.argv) != 6:
        sys.exit(__doc__)
    larp_zip, mod_zip, saida, tag, larp_ver = sys.argv[1:]
    arquivos: dict[str, bytes] = {}
    with zipfile.ZipFile(larp_zip) as z:
        nomes = [limpo(i.filename) for i in z.infolist() if not i.is_dir()]
        cima = ""
        if "bin/larp.exe" not in nomes:
            tops = {n.split("/", 1)[0] for n in nomes}
            if len(tops) != 1 or f"{next(iter(tops))}/bin/larp.exe" not in nomes:
                sys.exit("O pacote do larp não tem a bin/larp.exe (nem numa pasta só).")
            cima = next(iter(tops)) + "/"
        for i in z.infolist():
            if i.is_dir():
                continue
            arquivos[limpo(i.filename)[len(cima):]] = z.read(i)
    origem = [f"4 Players Co-op {tag} (https://github.com/vyksav/4PlayersCoop/releases/tag/{tag}), GPL-3.0-or-later",
              f"sobre o larp {larp_ver} (https://github.com/larpcity/larp/releases/tag/{larp_ver}), GPL-3.0-or-later",
              "O código-fonte está anexado a esta release, e os repositórios inteiros nas releases \"codigo-4playerscoop\" e \"larp-" + larp_ver + "\" daqui.",
              "", "SHA-256 do que veio da release do mod:"]
    with zipfile.ZipFile(mod_zip) as z:
        mod = {limpo(i.filename): z.read(i) for i in z.infolist() if not i.is_dir()}
    falta = [p for p in PRECISA if p not in mod]
    if falta:
        sys.exit("A release do mod não tem: " + ", ".join(falta))
    for nome, dados in sorted(mod.items()):
        if nome.lower().startswith(DE_FORA):
            continue
        if nome == "larp-coop.exe" or nome.lower() == "bin/larp-coop.exe":
            destino = "bin/larp-coop.exe"  # o README deles: dentro da bin\, senão o jogo fecha com código 1
        elif nome.lower() == "readme.md":
            destino = "LEIA-ME-4PlayersCoop.md"
        elif nome.startswith("runtime/") or nome.lower().startswith("licenses/") or nome.upper() in ("LICENSE", "THIRD_PARTY_NOTICES.MD", "SHA256SUMS.TXT"):
            destino = nome
        else:
            sys.exit(f"arquivo novo na release do mod, que este script não sabe onde pôr: {nome}")
        if destino in arquivos and destino != "bin/larp-coop.exe":
            sys.exit(f"a release do mod trocaria um arquivo do larp: {destino}")
        arquivos[destino] = dados
        origem.append(f"{sha(dados)}  {destino}")
    if arquivos["bin/larp-coop.exe"][:2] != b"MZ" or arquivos["runtime/shvi/shvi_core.dll"][:2] != b"MZ":
        sys.exit("O larp-coop.exe ou o shvi_core.dll não é um programa do Windows.")
    arquivos["COOP-ORIGEM.txt"] = ("\n".join(origem) + "\n").encode()
    with zipfile.ZipFile(saida, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for nome in sorted(arquivos):
            z.writestr(zipfile.ZipInfo(nome, (2026, 1, 1, 0, 0, 0)), arquivos[nome], zipfile.ZIP_DEFLATED, 9)
    print(f"{saida}: {len(arquivos)} arquivos, larp-coop.exe {sha(arquivos['bin/larp-coop.exe'])[:16]}")


if __name__ == "__main__":
    main()
