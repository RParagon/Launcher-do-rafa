#!/usr/bin/env python3
"""O co-op na mesma tela (4 Players Co-op) dentro do pacote do mod menu, para ligar em qualquer port.

    coop4_modmenu.py <pacote oficial do mod .zip> <pasta de saída> <tag>

Do pacote oficial (já conferido pelo SHA-256 no workflow) saem só os arquivos de runtime\\shvi (o ScriptHook VI dele, a
tabela de funções, o plugin e o coop.ini), para <saída>\\shvi\\..., que o launcher põe em <jogo>\\shvi-coop\\shvi\\ e o
Carregador do Rafa liga com LAUNCHERDORAFA_MODMENU=coop4. O larp-coop.exe e os scripts dele ficam de fora (são do port
"4 Players Co-op"). Falha se faltar um arquivo esperado ou vier um que não se conhece.

Da v1.1.0 em diante o pacote ("4PlayersCoop-v1.1.0-Windows-x64.zip") traz também papéis, imagens e um SHA256SUMS.txt, que
confere os quatro arquivos. Os da v2 (vodka-coop.exe) não entram: o autor só os garante no VODKA v0.7.3, com o programa
modificado dele, e o carregador liga este co-op em qualquer port.
"""
import hashlib
import pathlib
import re
import sys
import zipfile

ESPERADOS = {
    "runtime/shvi/coop.ini",
    "runtime/shvi/shvi_core.dll",
    "runtime/shvi/natives/1794606036.json",
    "runtime/shvi/plugins/story_probe.asi",
}
DE_FORA = {"larp-coop.exe", "bin/larp-coop.exe", "Play-Coop.cmd", "scripts/launch-coop.ps1", "LICENSE", "PROVENANCE.json"}
PAPEIS = re.compile(r"[A-Z_]+\.md|docs/[^/]+\.(jpg|png)|licenses/.+")
SOMAS = "SHA256SUMS.txt"


def somas_de(z: zipfile.ZipFile) -> dict:
    """O SHA256SUMS.txt de dentro do pacote (a v1.0.0 não tem): caminho -> SHA-256."""
    if SOMAS not in z.namelist():
        return {}
    pares = (linha.split(None, 1) for linha in z.read(SOMAS).decode("utf-8-sig").splitlines() if linha.strip())
    return {nome.strip().lstrip("*").replace("\\", "/"): soma.lower() for soma, nome in pares}


def main() -> int:
    if len(sys.argv) != 4:
        print(__doc__)
        return 2
    origem, saida, tag = sys.argv[1], pathlib.Path(sys.argv[2]), sys.argv[3]
    achados = set()
    somas = []
    with zipfile.ZipFile(origem) as z:
        if "vodka-coop.exe" in z.namelist():
            print("este pacote do mod é para o VODKA (vodka-coop.exe): o do mod menu é o do larp, até a v1.1.0")
            return 1
        quer = somas_de(z)
        for info in z.infolist():
            nome = info.filename.replace("\\", "/")
            if nome.endswith("/"):
                continue
            if nome in DE_FORA or nome == SOMAS or PAPEIS.fullmatch(nome):
                continue
            if nome not in ESPERADOS:
                print(f"arquivo que não conheço no pacote do mod: {nome}")
                return 1
            if info.file_size > 64 * 1024 * 1024:
                print(f"arquivo grande demais: {nome}")
                return 1
            dados = z.read(info)
            if quer and quer.get(nome) != hashlib.sha256(dados).hexdigest():
                print(f"não confere com o SHA256SUMS.txt do pacote do mod: {nome}")
                return 1
            destino = saida / nome[len("runtime/"):]
            destino.parent.mkdir(parents=True, exist_ok=True)
            destino.write_bytes(dados)
            achados.add(nome)
            somas.append(f"{hashlib.sha256(dados).hexdigest()}  {nome[len('runtime/'):]}")
    if achados != ESPERADOS:
        print("faltou no pacote do mod: " + ", ".join(sorted(ESPERADOS - achados)))
        return 1
    (saida / "LEIA-ME.txt").write_text(
        "CO-OP NA MESMA TELA (4 Players Co-op) - para qualquer port\n"
        "==========================================================\n\n"
        f"Mod: 4 Players Co-op {tag}, de vyksav (https://github.com/vyksav/4PlayersCoop), GPL-3.0-or-later.\n"
        "Aqui estão o ScriptHook VI dele (com a câmera do co-op) e o plugin, sem mudança, tirados do pacote oficial.\n"
        "O Carregador do Rafa liga os dois no port escolhido (no launcher: MOD MENU > CO-OP NA MESMA TELA).\n"
        "O código-fonte está no endereço acima e guardado na release codigo-4playerscoop do Launcher do Rafa.\n\n"
        "SHA-256:\n" + "\n".join(sorted(somas)) + "\n",
        encoding="utf-8",
    )
    print(f"co-op na mesma tela {tag}: {len(achados)} arquivos em {saida}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
