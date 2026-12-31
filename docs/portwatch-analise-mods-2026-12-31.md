# Mods do PortWatch (31/12/2026)

O que entrou na página MODS nesta leva e o que ficou de fora. Tudo foi lido no README, no código e no script de release de
cada autor. **Nada foi testado no jogo.** A parte 5 do `--windows-e2e` baixa e instala os pacotes de verdade no Actions e
escreve AVISO no log quando um deles não bate com a receita.

## Entraram

| Mod | Onde fica | Funciona em | Cuidado |
|---|---|---|---|
| Vice Living (pictoe) | plugins + scripts, com VISE | família larp/VODKA | milhares de fotos; compras em `plugins/ViceLiving`; cópia diária em `Documentos\Vice Living\backup` |
| ExtendedShops (iMex6K) | plugins + scripts, com VISE | família larp/VODKA | antes de remover, tirar os estilos do Jason e da Lucia no menu dele e salvar |
| DriveHUD (evaildev) | mods | família larp/VODKA | |
| Vice Patch (HexAbyss) | mods | larp/VODKA e Darner | não junto com o Native Quit; procura versão nova sozinho e pergunta |
| VI-CopBlips (IkBrian) | plugins, com VISE | larp/VODKA e Darner | usar só o `.asi`, nunca com o `.dll` |
| RealDeath (itzdaimy) | plugins, com VISE | larp/VODKA e Darner | o autor pede o VISE 1.2.0 ou mais novo |

O **Local Achievements** virou **Local-Interactive** (repositório e zip com outro nome): a receita aceita os dois nomes. O
pacote de fotos (`local_achievements.pak`, uns 380 MB) continua à parte.

## Consertados: o autor mudou o pacote

O `--windows-e2e` mostrou que estes não instalavam mais (o arquivo que a receita procurava sumiu da release):

- **Protagonist Swap 3.x:** um `protagonist-swap.dll` só, na `mods`, menu no Page Up. Não há mais o do Darner: lá só aparece
  para quem já tem.
- **BetterSettings VI 0.5:** virou plugin do VISE (`.asi`). Ele mesmo traz as imagens e músicas da versão antiga.
- **Spotify Radio:** virou ViceWave (pacote Kerosene-Workshop).
- **LarpFPV:** a receita pegava o zip do código-fonte; agora pega o do Windows.
- **Prone Firing e VISE Street Scene:** o repositório não abre mais. Só aparecem para quem já tem, para poder remover.

## Ficaram de fora

- **Real Car Logos:** tem instalador próprio, que muda arquivos do jogo.
- **Mission Replay:** pede scripts instalados à mão.
- **HUD Meters e Pet Menu:** precisam de um ViceHook na `mods`, que o launcher não instala.
- **Leonida Exchange:** o autor pede que os launchers rodem o instalador dele, que também conserta saves.

## Para lembrar

- O VISE roda no máximo 32 scripts, a não ser que `max_scripts` suba no `vise.ini`.
- O Vice Living fica na `plugins` porque o ViceHook daqui é o do VISE. Se um dia houver um ViceHook na `mods`, o README dele
  manda pôr o mod lá.
- Seis mods que já temos saíram da lista do PortWatch (spotify-radio, hvt-contracts, street-scene, rent-mod, overkill e
  load-where-saved). As páginas deles não foram conferidas.
