"""Monta o pacote do Yotikz para o launcher: o zip da release deles, com o DLSS, o Streamline e o FSR em bin\\.

  python3 -I yotikz_pacote.py <yotikz-vX-windows-x64.zip> <apps/launcher/src/libraries.rs da mesma tag> <pacote.zip>

O zip deles traz o app (Yotikz.exe, na raiz) e a camada em bin\\ (bin\\yotikz.exe, a shader-replace, as pipeline-lists,
o D3D12 da Microsoft e o SDL3), mas não o DLSS, o Streamline e o FSR: o app deles baixa dos GitHub da NVIDIA e da AMD,
cada arquivo conferido pelo SHA-256 fixado no libraries.rs (SETS). Aqui é igual: os mesmos endereços e as mesmas
contas, lidos do libraries.rs daquela tag, para bin\\dlss, bin\\streamline e bin\\fsr, onde o app deles põe. Do
Streamline (só sai dentro do zip da release dele), o zip é conferido e só os arquivos listados entram.

O Yotikz.exe deles sai do pacote: o Launcher do Rafa abre o bin\\yotikz.exe direto, e no Windows os dois têm o mesmo
nome. Se o libraries.rs mudar de formato, ou um arquivo não bater, o script para com erro (o backup falha e avisa) em
vez de montar um pacote pela metade. As licenças da NVIDIA e da AMD vão junto, quando o repositório delas tem.
"""
import hashlib
import io
import pathlib
import re
import sys
import urllib.request
import zipfile

PRECISA = ("bin/yotikz.exe", "bin/D3D12/D3D12Core.dll", "bin/SDL3.dll")


def sha256(dados):
    return hashlib.sha256(dados).hexdigest()


def bibliotecas(texto):
    """Os SETS do libraries.rs: [{name, files: [(arquivo, sha)], base | (url, sha256, inside)}]."""
    i = texto.find("pub const SETS")
    if i < 0:
        raise SystemExit("o libraries.rs não tem o SETS")
    corpo = texto[i:]
    sets = []
    for m in re.finditer(r"Set\s*\{(.*?)files:\s*&\[(.*?)\],\s*\}", corpo, re.S):
        cab, arqs = m.group(1), m.group(2)
        nome = re.search(r'name:\s*"([a-z0-9_-]+)"', cab)
        if not nome:
            raise SystemExit("um Set do libraries.rs sem name")
        s = {"name": nome.group(1), "files": re.findall(r'\(\s*"([^"/\\]+)"\s*,\s*"([0-9a-f]{64}|)"\s*\)', arqs)}
        if b := re.search(r'Source::Files\s*\{\s*base:\s*"(https://[^"]+)"', cab):
            s["base"] = b.group(1)
            if any(not h for _, h in s["files"]):
                raise SystemExit(f"o {s['name']} tem arquivo sem SHA-256")
        elif a := re.search(r'Source::Archive\s*\{\s*url:\s*"(https://[^"]+)",\s*sha256:\s*"([0-9a-f]{64})",\s*inside:\s*"([^"]*)"', cab):
            s["url"], s["sha256"], s["inside"] = a.groups()
        else:
            raise SystemExit(f"o {s['name']} tem uma origem que o script não conhece")
        if not s["files"]:
            raise SystemExit(f"o {s['name']} não lista arquivos")
        sets.append(s)
    # o mfg (v4: o MFG Unlocker, de outro autor, que o app deles liga nas RTX 40) fica de fora: o launcher não o carrega
    if {s["name"] for s in sets} - {"mfg"} != {"dlss", "streamline", "fsr"}:
        raise SystemExit("o libraries.rs não tem o dlss, o streamline e o fsr: " + ", ".join(s["name"] for s in sets))
    return [s for s in sets if s["name"] != "mfg"]


def baixar_web(url):
    with urllib.request.urlopen(url, timeout=300) as r:
        return r.read()


def licenca(base, baixar):
    """A licença do repositório de um github.com/<dono>/<repo>/raw/<commit>/..., ou None."""
    m = re.match(r"(https://github\.com/[^/]+/[^/]+/raw/[0-9a-f]{7,40})/", base)
    if not m:
        return None
    for nome in ("LICENSE.txt", "LICENSE.md", "LICENSE", "license.txt"):
        try:
            return nome, baixar(f"{m.group(1)}/{nome}")
        except Exception:  # noqa: BLE001 - só não tem esse nome
            continue
    return None


def extrair(zip_deles):
    """{caminho: bytes} do zip deles, sem a pasta de cima (se tudo vier dentro de uma só)."""
    with zipfile.ZipFile(zip_deles) as z:
        itens = {i.filename: z.read(i) for i in z.infolist() if not i.is_dir()}
    for nome in itens:
        if "\\" in nome or ":" in nome or nome.startswith("/") or ".." in nome.split("/"):
            raise SystemExit(f"caminho estranho no pacote: {nome}")
    if "bin/yotikz.exe" not in itens:
        topos = {n.split("/", 1)[0] for n in itens}
        if len(topos) != 1 or f"{next(iter(topos))}/bin/yotikz.exe" not in itens:
            raise SystemExit("O pacote não tem o bin/yotikz.exe (nem numa pasta só).")
        cortar = len(next(iter(topos))) + 1
        itens = {n[cortar:]: d for n, d in itens.items()}
    return itens


def montar(zip_deles, libraries_rs, destino, baixar=baixar_web):
    itens = extrair(zip_deles)
    for p in PRECISA:
        if p not in itens:
            raise SystemExit(f"Faltou o {p} no pacote deles.")
    if not any(n.startswith("bin/shader-replace/") for n in itens):
        raise SystemExit("A shader-replace veio vazia.")
    # o app deles (Yotikz.exe na raiz): o launcher abre a camada direto, e no Windows os dois têm o mesmo nome
    for n in [n for n in itens if "/" not in n and n.lower() == "yotikz.exe"]:
        del itens[n]
    for s in bibliotecas(libraries_rs):
        pasta = f"bin/{s['name']}/"
        if "base" in s:
            for arq, h in s["files"]:
                dados = baixar(f"{s['base']}/{arq}")
                if sha256(dados) != h:
                    raise SystemExit(f"O {arq} ({s['name']}) não bate com o SHA-256 do libraries.rs.")
                itens[pasta + arq] = dados
            if lic := licenca(s["base"], baixar):
                itens[pasta + lic[0]] = lic[1]
        else:
            dados = baixar(s["url"])
            if sha256(dados) != s["sha256"]:
                raise SystemExit(f"O zip do {s['name']} não bate com o SHA-256 do libraries.rs.")
            with zipfile.ZipFile(io.BytesIO(dados)) as z:
                nomes = set(z.namelist())
                for arq, _ in s["files"]:
                    if s["inside"] + arq not in nomes:
                        raise SystemExit(f"O zip do {s['name']} não tem o {s['inside']}{arq}.")
                    itens[pasta + arq] = z.read(s["inside"] + arq)
                for n in nomes:  # a licença dele, na raiz do zip
                    if "/" not in n.rstrip("/") and re.fullmatch(r"(?i)license(\.txt|\.md)?", n):
                        itens[pasta + n] = z.read(n)
    if len({n.lower() for n in itens}) != len(itens):
        raise SystemExit("o pacote ficou com arquivos repetidos")
    with zipfile.ZipFile(destino, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for n in sorted(itens):
            z.writestr(n, itens[n])
    return sorted(itens)


if __name__ == "__main__":
    nomes = montar(sys.argv[1], pathlib.Path(sys.argv[2]).read_text(encoding="utf-8"), sys.argv[3])
    print(f"{len(nomes)} arquivos no pacote: " + ", ".join(n for n in nomes if n.count("/") <= 2 and not n.startswith(("bin/shader-replace/", "bin/pipeline-lists/"))))
