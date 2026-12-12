"""Monta o pacote do Port Gellhorn: o motor da release engine-v<versão> deles, conferido, com o D3D12 da Microsoft.

  python3 -I gellhorn_runtimes.py <engine-manifest.txt> <launcher/src/engine.rs da tag v<versão>> <zip do motor> <pasta>

O zip do motor deles (port-gellhorn-engine-<versão>-win64.zip) traz o larp.exe, o fsr, o shader-replace e o preset,
mas não o Agility SDK do Direct3D 12: o launcher deles baixa do nuget.org e confere o SHA-256 fixado no engine.rs
(AGILITY e AGILITY_FILES). Aqui é igual: o pacote da Microsoft vem do nuget.org, e cada DLL só entra se o SHA-256 bater
com o do engine.rs daquela versão; vai para D3D12\\ ao lado do larp.exe, onde o launcher deles também põe.

Antes, o zip do motor é conferido com o engine-manifest.txt da mesma release (o tamanho e o SHA-256 do zip, e o de cada
arquivo de dentro, sem nenhum a mais): é o arquivo que eles assinam. A assinatura (engine-manifest.sig) não é conferida
aqui; o manifesto vem da mesma release, pelo GitHub. Se o engine.rs ou o manifesto mudarem de formato, o script para com
erro (o backup falha e avisa) em vez de montar um pacote pela metade.
"""
import hashlib
import io
import pathlib
import re
import sys
import urllib.request
import zipfile

NUGET = "microsoft.direct3d.d3d12"


def sha256(dados):
    return hashlib.sha256(dados).hexdigest()


def manifesto(texto):
    """As chaves (version, size, sha256...) e os arquivos (caminho -> (sha, tamanho)) do engine-manifest.txt."""
    chaves, arquivos = {}, {}
    for linha in texto.replace("\r\n", "\n").split("\n"):
        if not linha:
            continue
        if linha.startswith("file "):
            m = re.fullmatch(r"file ([0-9a-f]{64}) (\d+) (\S+)", linha)
            if not m:
                raise SystemExit(f"linha estranha no manifesto: {linha}")
            arquivos[m.group(3)] = (m.group(1), int(m.group(2)))
        elif "=" in linha:
            k, v = linha.split("=", 1)
            chaves[k] = v
        else:
            raise SystemExit(f"linha estranha no manifesto: {linha}")
    for k in ("version", "size", "sha256", "agility"):
        if k not in chaves:
            raise SystemExit(f"o manifesto não tem {k}=")
    if "larp.exe" not in arquivos:
        raise SystemExit("o manifesto não lista o larp.exe")
    return chaves, arquivos


def agility(fonte):
    """A versão do Agility SDK e as DLLs dele com o SHA-256, como o engine.rs fixa."""
    m = re.search(r'const AGILITY: &str\s*=\s*"([0-9][0-9.]*)";', fonte)
    if not m:
        raise SystemExit("o engine.rs não tem a constante AGILITY")
    lista = re.search(r"const AGILITY_FILES: \[\(&str, &str\); \d+\]\s*=\s*\[(.*?)\];", fonte, re.S)
    if not lista:
        raise SystemExit("o engine.rs não tem a lista AGILITY_FILES")
    pares = re.findall(r'\("([^"]+)",\s*"([0-9A-Fa-f]{64})"\)', lista.group(1))
    if not pares:
        raise SystemExit("a lista AGILITY_FILES do engine.rs veio vazia")
    for nome, _ in pares:
        if not re.fullmatch(r"[A-Za-z0-9_.-]+\.dll", nome):
            raise SystemExit(f"nome estranho em AGILITY_FILES: {nome}")
    return m.group(1), pares


def main(manifest_path, engine_rs, motor, pasta):
    chaves, lista = manifesto(pathlib.Path(manifest_path).read_text(encoding="utf-8"))
    dados = pathlib.Path(motor).read_bytes()
    if len(dados) != int(chaves["size"]) or sha256(dados) != chaves["sha256"].lower():
        raise SystemExit("o zip do motor não é o que o manifesto diz (tamanho ou SHA-256)")
    pasta = pathlib.Path(pasta)
    with zipfile.ZipFile(io.BytesIO(dados)) as z:
        vistos = set()
        for i in z.infolist():
            if i.is_dir():
                continue
            nome = i.filename
            if "\\" in nome or ":" in nome or nome.startswith("/") or ".." in nome.split("/"):
                raise SystemExit(f"caminho estranho no zip do motor: {nome}")
            if nome not in lista:
                raise SystemExit(f"o zip do motor tem um arquivo que o manifesto não lista: {nome}")
            conteudo = z.read(i)
            if (sha256(conteudo), len(conteudo)) != lista[nome]:
                raise SystemExit(f"{nome} não é o que o manifesto diz")
            saida = pasta / nome
            saida.parent.mkdir(parents=True, exist_ok=True)
            saida.write_bytes(conteudo)
            vistos.add(nome)
        if vistos != set(lista):
            raise SystemExit(f"faltam no zip do motor: {sorted(set(lista) - vistos)}")

    versao, dlls = agility(pathlib.Path(engine_rs).read_text(encoding="utf-8"))
    if versao != chaves["agility"]:
        raise SystemExit(f"o engine.rs pede o Agility SDK {versao}, e o manifesto diz {chaves['agility']}")
    url = f"https://api.nuget.org/v3-flatcontainer/{NUGET}/{versao}/{NUGET}.{versao}.nupkg"
    pedido = urllib.request.Request(url, headers={"User-Agent": "backup-gellhorn"})
    with urllib.request.urlopen(pedido, timeout=300) as r:
        pacote = r.read()
    d3d12 = pasta / "D3D12"
    d3d12.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(io.BytesIO(pacote)) as z:
        for nome, sha in dlls:
            conteudo = z.read(f"build/native/bin/x64/{nome}")
            if sha256(conteudo) != sha.lower():
                raise SystemExit(f"SHA-256 de {nome}: {sha256(conteudo)}, e não {sha}")
            (d3d12 / nome).write_bytes(conteudo)
        for licenca in ("LICENSE.txt", "LICENSE-CODE.txt"):
            if licenca in z.namelist():
                (d3d12 / licenca).write_bytes(z.read(licenca))

    (pasta / "RUNTIMES-ORIGEM.txt").write_text(
        f"O motor do Port Gellhorn {chaves['version']} (larp, commit {chaves.get('commit', '?')}), da release engine-v{chaves['version']}\n"
        "deles, conferido arquivo por arquivo com o engine-manifest.txt da mesma release. O D3D12\\ foi posto aqui pelo backup do\n"
        "Launcher do Rafa: o Microsoft DirectX 12 Agility SDK, baixado do nuget.org e conferido com o SHA-256 que o código do\n"
        "Port Gellhorn desta versão fixa (launcher/src/engine.rs). Segue a licença da Microsoft (D3D12\\LICENSE.txt).\n\n"
        f"D3D12\\  {url}\n", encoding="utf-8")


if __name__ == "__main__":
    main(*sys.argv[1:5])
