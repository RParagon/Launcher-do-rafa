# Pente fino nos mods do PortWatch (18/12/2026)

A lista do PortWatch (portwatch-vi.xyz/data/mods.json) tinha **239 mods** em 18/12/2026, contra 113 na análise de 13/12.
O launcher já instala 19 deles na página MODS. Este relatório diz o que vale adicionar e o que fazer com a sincronização
de save do Xbox.

## Como foi feito

- Os 239 foram triados pelos dados do PortWatch (categoria, curtidas, estrelas, votos de "funciona").
- 45 são launchers e 17 são plataformas de multiplayer: não são mods de um clique e ficaram de fora.
- **71 repositórios foram clonados e lidos** (README, código, scripts de release). Nada foi compilado nem rodado.
- **Limite:** as páginas de release do GitHub não abrem daqui. Os nomes dos arquivos de release vêm do README e dos
  scripts de cada repositório; é preciso conferir cada um na hora de escrever a receita.
- **Os votos do PortWatch são fracos:** quase todos os "funciona 1/1" são o voto do próprio autor. Só Meritline,
  SumoNoir, VISE, Menyoo e Kerosene têm votos de muita gente.
- Nada aqui foi testado no jogo.

Sobre o esforço: o `ExtraMods.cs` já aceita nome de arquivo com versão (expressão regular) e pasta dentro de `mods`
(o LarpFPV já faz isso). Então "zip com pasta" ou "nome com versão" não pedem código novo, só a receita.

---

## 1. Save do Xbox na página SAVES

Há **dois** projetos que falam com a nuvem do Xbox. Os dois usam o mesmo truque: rodam um script dentro do app Xbox
do Windows, que assina os pedidos com o login que já está lá. Nenhum pede senha nem guarda token. Os ports usam o mesmo
formato de save do Xbox, então nada é convertido, e o layout de pastas é o do nosso `SaveLayout.cs`.

| | lukemarshburn/xbox-save-sync | Noamb15/gta6-save-to-anything |
|---|---|---|
| O que é | Programa de bandeja: puxa antes de jogar, manda de volta ao fechar | Programa de conversão: Xbox, PS5 e 22 ports, mais linha de comando |
| Versão lida | v1.5.0 (17/12) | v3.6.0 (18/12) |
| Linguagem | C# (.NET, WinForms), ~4.000 linhas | Rust, ~10.000 linhas |
| Licença | **GPL-3.0** | **MIT** (a do launcher) |
| Xbox → PC | Usado numa conta real (autor) | README: 10 saves de um Series S carregados no VODKA, mais 4 testadores |
| PC → Xbox | **Só testado em nuvem simulada** (autor) | README: 2 testadores mandaram e carregou no Xbox |
| Proteções | Modo de teste ligado de fábrica, backup dos dois lados, pergunta quando o outro lado é mais novo | Backup de todos os saves da nuvem antes de mandar, envio com trava e conferência |
| Extras | Atualiza sozinho; pode abrir com o Windows | Lê nome, % e validade do save; importa save de PS5 |

Lido no código do xbox-save-sync: o script só aceita pedidos para o armazenamento deste jogo (`7952987a`) na conta
logada, e só `DELETE` para soltar a trava. Os scripts vêm do Save Garage (LotteWS, GPL-3.0).

### Riscos que valem para qualquer caminho

- É uso **não oficial** do Xbox Live. A Microsoft pode quebrar isso, e não dá para afirmar que não há risco para a conta.
- Mandar para o Xbox **troca os saves de lá**. Se der errado, o console pode não carregar.
- Os dois exigem o app Xbox instalado e logado na conta em que a pessoa joga.

### Três caminhos

**A. Ponte para o xbox-save-sync.** Botão "Sincronizar com o Xbox" na SAVES: baixa o `XboxSaveSync.exe` do autor,
confere o `SHA256SUMS.txt`, grava a pasta de saves do port em `%LOCALAPPDATA%\XboxSaveSync\settings.json` (`DataDir`, e
`GameProcess` para os ports com .exe de nome diferente) e abre.
- A favor: pequeno; a licença não encosta no launcher; o modo de teste protege quem está começando.
- Contra: janela à parte, em inglês; ele se atualiza sozinho (sai do SHA que o launcher conferiu); uma pasta por vez.

**B. Ponte para o gta6save (linha de comando).** "Puxar do Xbox" na SAVES roda o `gta6save.exe` baixado e conferido,
e o resultado entra pelo nosso importar (com backup e `Normalize`).
- A favor: fica dentro da nossa tela e em português; puxar só lê a nuvem; serve também para importar save de PS5.
- Conferido no `src/cli.rs`: a linha de comando faz os dois sentidos (`gta6save xbox <port> [pasta do backup] [onde
  salvar]` e `gta6save <port> xbox`), e sempre faz o backup da nuvem antes.
- Contra: é preciso mapear os nossos ports para as chaves dele (ou passar a pasta); o programa não é assinado; mandar
  para o Xbox ficaria para depois.

**C. Nativo.** Reescrever o protocolo no launcher.
- A favor: melhor experiência.
- Contra: passamos a responder pelo envio para a conta da pessoa. O código do xbox-save-sync é GPL (obrigaria o
  launcher a virar GPL ou a ter um programa auxiliar separado). O do save-to-anything é MIT, mas o script de login dele
  segue o método do Save Garage, que é GPL: a origem dessa parte precisa ser conferida antes de copiar.

**Recomendação:** começar pelo **A**, que é o mod que o usuário viu e o que tem as travas mais conservadoras, com o texto
do botão dizendo que é não oficial e que o envio é novo. Em paralelo, conferir o **B** para o "Puxar do Xbox" dentro da
nossa tela. O **C** só depois de os dois projetos amadurecerem.

### Ideias de save que não dependem do Xbox

Vêm do código do save-to-anything, do rotating-quicksave e do SafeExit, e podem ser feitas no launcher sem mod nenhum:

1. **Não copiar save pela metade.** O jogo grava numa pasta `v<N>.new` e renomeia. Backup, "trazer de outro port" e
   troca de jogador devem pular (ou esperar) quando existe `.new`.
2. **Arquivo `blobs` por port.** LarpCity e Clancy gravam um arquivo `blobs` na pasta do save; VODKA e ReVictory-RDNA3
   não. Conferir se o nosso `Normalize` trata isso ao levar save de um port para outro.
3. **Save válido ou corrompido.** O cabeçalho tem uma soma de verificação em 0x160 que não precisa de chave. Dá para
   marcar na lista o save que não vai carregar.
4. **Número do slot.** `SARC0000` a `SARC0014` são os 15 slots manuais e `SARC0015` é o autosave: mostrar "Slot 3" e
   "Autosave" ao lado da missão e da porcentagem que já mostramos.
5. **Importar save de PS5.** Mesmo conteúdo cifrado; só mudam a versão do cabeçalho, a soma e o final. Código MIT.
6. **"O jogo fechou sem salvar desde as HH:MM".** Olhar a data do arquivo mais novo em `saves` ao fechar o jogo.

**Como ficou (18/12, depois de ler o código do launcher):**

- 1, 2 e 4 já estavam cobertos: o `SaveLayout` ignora as pastas `v<N>.new`, `.new` e `.gone` e confere o arquivo `blobs`
  quando ele existe (sem ele, o save vale), e os cartões já mostram "espaço N" e "automático".
- 3 e 6 foram feitos: o cartão marca o save danificado (a soma do cabeçalho foi conferida nos 83 arquivos dos saves
  prontos do launcher, todos batendo) e o save de PS5; e a última partida avisa "nada foi salvo" depois de 10 minutos
  jogados sem o jogo gravar save nenhum.
- 5 não foi feito: converter um save de PS5 exige refazer o final de integridade do arquivo, e para isso o launcher
  teria que levar embutidas a chave e os valores de integridade do jogo. Fica com o programa de fora; o launcher
  reconhece o save de PS5 e diz que ele precisa ser convertido.

---

## 2. Mods que valem entrar na página MODS

### Leva 1: baixo risco, receita simples

| Mod | O que faz | Precisa de | Vai para | Licença | Atenção |
|---|---|---|---|---|---|
| Alexr03/x3GPS | GPS melhor (contramão, distância) e zoom do minimapa | nada | `mods\x3GPS.dll` | MIT | Menu na tecla Home |
| IkBrian/VI-Presence | Mostra no Discord a missão, o veículo e as estrelas | nada | `mods\VI-Presence.dll` | MIT | Votos só no VODKA: testar num larp |
| Nagatito/bsvi | Papel de parede e toque próprios no celular do jogo (tem PT-BR) | nada | `mods\BetterSettings.dll` | GPL-3.0 | Tem atualizador próprio, acionado pela pessoa |
| keiranross/nofilter | Tira a vinheta escura e o tom amarelo-verde da imagem | VISE | `scripts\nofilter.luau` | GPL-3.0 | Tecla U compara |
| keiranross/SorryOfficer | A polícia para você por velocidade e sinal vermelho | VISE | `scripts\sorryofficer.luau` | GPL-3.0 | Multa sai do dinheiro do jogo; sem votos ainda |
| garuspl/gta6-gps-hud | Desenha a rota do GPS em setas no asfalto | VISE | `plugins\GpsArrows.asi` | sem licença | Liga no **F7**, o mesmo do Menyoo e do Local Achievements |
| 0xAuro/NativeFirstPerson | Primeira pessoa nativa do jogo, com FOV de 70 a 120 | VISE | `plugins\` (.asi + .ini) | GPL-3.0 | Não faz nada no larp original; consulta o GitHub ao abrir |
| 0xAuro/NativeQuit | "Sair do jogo" no menu de pausa | VISE | `plugins\` (.asi + .ini) | GPL-3.0 | Repositório de um dia; consulta o GitHub ao abrir |
| kunaiss/GTA-6-Custom-Radio-Station | Rádio "Custom": arquivos, YouTube, Spotify, Plex | VISE | `plugins\` (.asi + pasta) | sem licença | Ver abaixo |
| paulohenriquekavasouza/vicenativeels | Luzes e sirene de emergência completas, com controle | ViceHook | `mods\ViceNativeELS.asi` | MIT | Briga com o Lightbar; teclas J K L I U O Y fixas |
| paulohenriquekavasouza/viceunbound | Tira o teto de altitude e o limite do mapa | ViceHook | `mods\ViceUnbound.asi` | MIT | O jogo pode cair muito longe do mapa |
| hamzahadu/SafeExit | Alt+F4 abre "Salvar e sair / Sair sem salvar" | ViceHook | `mods\SafeExit.dll` | MIT | Escolher este ou o NativeQuit, não os dois |
| 0x-denzel/LeonidaFPV | Drone FPV com rádio ou controle (tem PT-BR) | nada | `mods\` (.dll + pasta) | GPL-3.0 | F2, F3 e F12 batem com outros mods |

Notas:

- **Custom Radio** é o mais usado da lista fora dos frameworks (101 estrelas). Na primeira vez que a pessoa usa o
  YouTube ele baixa `yt-dlp`, Deno e FFmpeg sem conferir hash, e guarda a senha do Plex/Subsonic em texto puro. Ele
  cobre o que os dois "Spotify Radio" do catálogo fazem. Copiar só a pasta `plugins/` do zip, nunca o `.cmd`.
- **ViceHook** só chega hoje junto com o Kerosene. Para os três que precisam dele, a receita teria que exigir o
  Kerosene (`Requires`) ou o launcher passaria a instalar o ViceHook sozinho.
- **Sem licença** (gps-hud, Custom Radio): o launcher só baixa da release do autor, o que não é redistribuir. Mesmo
  assim vale pedir o OK deles.

### Leva 2: valem, mas pedem uma decisão ou mais cuidado

| Mod | O que faz | O que pesa |
|---|---|---|
| iamdopamine/Meritline | Conquistas com visual de console (tem PT-BR) | **O mais votado da lista (51 de 53).** Sem licença, se atualiza sozinho, mexe fundo no jogo, usa o mesmo `Achievements.dll` do SumoNoir |
| Sumo1433/SumoNoir-Achievements | Conquistas, lista e os 100% (tem PT-BR) | MIT, sem rede, um arquivo. Votos divididos (14 de 26) |
| dimouch-design/Leonida-Map-Tracker | Colecionáveis no mapa do próprio jogo, marcados sozinhos | ViceHook; só testado no VODKA; tecla de teleporte; dados de mapas de terceiros |
| bigFloofster/completionistVI | Menu dos 100% com rotas até o que falta | VISE; a release também traz um `.elf` de PS5 que a receita precisa ignorar |
| iMex6K/ExtendedShops | Todo cabelo, barba, tatuagem e unha nas lojas do jogo | Licença proíbe reenviar (pedir OK ao autor); se atualiza sozinho; grava no save |
| v3ry/taxi-leonida | Carreira de taxista | VISE 0.8.0; não apagar o `.json` da pessoa ao atualizar; dá dinheiro do jogo |
| null-pointer-it/vise-street-scene | Rachas de rua, apostas e encontros | VISE, MIT; aposta mexe no dinheiro do jogo |
| JiggsNephron/rotating-quicksave | F6 salva num rodízio de slots | Só VODKA e LarpCity; pode sobrescrever slot manual se a pessoa desligar a proteção |
| kipavy/gta6-wheel | Volante com force feedback | Só VODKA; pouco teste com volante de verdade |
| affifuddin-hazam/persistent-cars e persistent-bodyguard | Carros e seguranças que voltam a cada carregamento | ViceHook 0.10+; versões de poucos dias |
| noburuboer/gta6-no-honor | Trava o perfil criminal em "Profissional" | **Muda o save para sempre**, mesmo depois de remover |
| sweetbellly/heavy-weight-kerosene | Mais estágios de peso para os personagens | Addon do Kerosene; briga com o Modmee |
| HexAbyss/vice-patch | Correções para o VODKA (sair, filtros, pular abertura) | Só um .exe do VODKA; se atualiza sozinho (criar `hexabyss-update.off`) |
| rubidadium/show-me-the-logos | Logo do bairro aparece sempre | Sem licença; só testado em VODKA e Kelvaroq |

Sobre conquistas: o catálogo já tem o Local Achievements. Vale **uma** opção com visual de console, e as três precisam
ser marcadas como conflitantes entre si. O Meritline é o que as pessoas mais querem; o SumoNoir é o mais limpo.

### Hospedados fora do GitHub

- **WorldSmith Trainer VI** (14 curtidas, funciona em 6 ports) e **Sprint Indoors & Hotel Fast Travel** (votos em 5 ports)
  estão no GitLab. O launcher só baixa do GitHub. Adicionar os dois pede uma fonte de download nova.

---

## 3. O que não entra, e por quê

| Mod | Motivo |
|---|---|
| Qu34tin/VI-Larp-UED-VVC-Unlocker | Libera conteúdo pago, altera o .exe dos ports, DLL sem código |
| RavenLorr/storewatch-rs | Mesma finalidade (pela descrição); fora do GitHub, não deu para ler |
| psd8p9czyk-lang/AllGarages99 | Só binário, sem código; o save pode ficar dependente do mod |
| Geovannisz/leonida-exchange | Sem código; traz um VISE próprio e grava no save |
| dkznnsx/yt-playlist-radio | Cópia fechada do Custom Radio, com o mesmo nome de arquivo |
| Luckyyx02/After-Hours-Save-Editor | Só README e binário; baixa a chave pela internet |
| ssyst3mfr/leonida-undead | Troca o `ViceHook.dll` por um modificado, baixa programas escondido, abre porta no roteador |
| Zockernext/leonida-patrol | Release é só um instalador; vozes clonadas dos personagens |
| ItsMK1/florinida-fr | Só instalador; troca a versão do ViceHook |
| Matotoru/LootGoblinTracker | Programa à parte que instala o próprio `xinput1_4.dll` e abre servidor na rede |
| evaildev/vodka-evail | Substitui o `vodka.exe` |
| ThiagoTodeschini/radio-swap-vi | Reescreve o `audio.rpf` do jogo |
| tpheremk/frame-generation-but-better, franforloic93-code/Vodka-RDNA-XeFG-x4x6 | Instaladores para o que o launcher já controla (ver a ideia abaixo) |
| Cosatal/Mandy-love, Cosatal/Vicky-Love | Sem release; pedaço do Protagonist Swap, que já temos |
| AvixWinner/ai-npcs, trevaun23/ViceNET | Pedem chave de IA paga e programa à parte; o ViceNET tem 0 de 6 votos |
| ssyst3mfr/leonida-voices | O melhor dos três de IA, mas não faz nada sem a pessoa criar uma chave do Gemini ou Groq |
| xdyujx/vise-skate | Exige a imagem de disco de outro jogo e gera 5 GB |
| jackonick/Manual-6 | É um patch no código do port, sem release |
| frenchievi/french-touch | Dublagem em francês, 1% pronta |
| jimokulou2-ops/gamesub-overlay | Programa à parte com 7 GB de dados |
| sov87/hdr-larp | Precisa do ReShade como `dxgi.dll`, que briga com o Menyoo e o OptiScaler |
| thyaguster/gta-vi-controller-icons-mod | Outro `dxgi.dll`, com vários passos de renomear |
| SpurgtFuglen/Radio-Volume-Control | Só funciona num port, numa versão |
| SIEMIPIER/Bank-Heist-Mod | Exige o VISE 0.7.1 exato; o launcher instala o mais novo |
| pictoe/vice-living | Depende do phone-kit, que não temos, e altera arquivo de outro mod |
| Sylvester404/VICEHUSTLING | Desliga o teclado e mouse do VISE no VODKA; zero votos |
| IkBrian/VI-CopBlips | Não funciona junto com o VISE |
| bwcon/vice-mission-replay | Sem release estável; mexe no autosave |
| bwcon/vice-hud-meters | Altera valores que ficam no save |
| Dev-gu/Riptide | Fork do Kerosene com atualizador próprio e `ViceHook.dll` próprio |
| PEVsufferer/ViceCrash | Dois arquivos de release; o próprio autor diz que não testou num jogo |
| luciadesanta/vodka-simulation-patch | Programa externo que escreve na memória do jogo; sem licença |

---

## 4. Ideias para o próprio launcher

- **Geração de quadros x4 a x6 no VODKA RDNA.** Os dois instaladores usam a mesma receita (OptiScaler + MFG Unlocker
  com SHA fixo). Se interessar, fazer na nossa tela de vídeo. O autor avisa que não serve para placas de 8 GB ou menos.
- **Câmera lenta abaixo de 15 fps.** O vodka-simulation-patch mostra que é um teto de passo de simulação; a origem é o
  mahmoud247/foxpatch.
- **Conflitos de tecla na página MODS.** A lista cresceu e as teclas se repetem: F2, F3, F4, F7, F12 e Home aparecem em
  vários mods. Vale avisar na hora de instalar quando dois mods ligados usam a mesma tecla.
- **Conflitos de arquivo.** `dxgi.dll` (Menyoo, ReShade, OptiScaler, ícones), `winmm.dll` (Protagonist Swap, WorldSmith,
  Radio Volume) e `Achievements.dll` (Meritline, SumoNoir).
- **Mods que se atualizam sozinhos** (Meritline, ExtendedShops, vice-patch, Riptide, bsvi) saem do SHA-256 que o
  launcher conferiu. Vale um aviso no cartão.

## 5. Sobras

- 168 mods não foram lidos: os 62 launchers e multiplayer, e os de pouca sinalização (zero ou uma curtida, sem votos,
  traduções para um idioma só, menus derivados do Kerosene).
- Três repositórios trazem texto dirigido a assistentes de IA (`AI-INSTALL.md` no Manual-6, `AGENTS.md` no dos ícones,
  uma nota de crédito nos da Cosatal e no WorldSmith). Foi tratado como texto, e nada foi feito por causa dele.
