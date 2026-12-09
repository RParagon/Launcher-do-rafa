# LDR Menu: o que absorver dos outros mods (análise de 09/12/2026)

Foram lidos 27 projetos de código aberto, todos para a build 1.0.2.1 (Xbox, 930.048.020): os mesmos que o launcher já
oferece (Kerosene, VISE, Menyoo DX12, ScriptHook VI, Protagonist Swap, WelcomeToVice, Ignition) e os novos achados no
GitHub. Cada recurso foi comparado com o LDR Menu (textos de `mods/zrox/lrafa-menu/src/i18n_table.rs`) e com o SDK do
Z-ROX (`mods/zrox/upstream/crates/zrox/src`), conferindo o código e não o README. Ficaram de fora repositórios com
cara de propaganda de "cheat" sem código de verdade.

## O que muda o jogo

1. **`Game::call_by_hash` (commands.rs:69) já chama qualquer comando do jogo**, não só os 207 que o Z-ROX embrulha. O
   LDR já usa em `coop_extra.rs`. Os hashes e a forma dos argumentos estão documentados no VISE
   (`docs/natives-verified-1.0.2.1.md`, `plugins/vise-menu/src/natives.hpp`, MIT) e na NativeDB do ScriptHook VI
   (CC BY 4.0). A função é `unsafe`: argumento errado derruba o jogo, então cada comando novo entra com teste.
2. **Os três "não dá" de 06/12 caem:**
   - *Carro trancado:* `SET_VEHICLE_DOORS_LOCKED` 0xF8A2AA2669087595 (veículo, i32; conferido no disassembly pelo VISE)
     e `_SET_VEHICLE_NEEDS_KEYS` 0xE0EF4FFB6A7C23C7 antes de entrar. O VISE faz assim (`scarlett_runtime.cpp:1582`).
   - *Nomes de NPC:* o modelo é o MurmurHash3_x64_128 (semente 0, 64 bits baixos) do nome em minúsculas. Conferido:
     `cs_mandy` = 0x95460BFDB3907738 e `player_story000_00` = 0x6B13B6B43F959856, os de `lib.rs`. Listas:
     `Kerosene/data/peds.txt` (2.536 nomes, MIT), `vehicles.txt` (327, MIT), `wardrobe_catalog.inc` (6.311 roupas, MIT).
   - *Névoa do mapa:* `SET_MINIMAP_HIDE_FOW` 0x1B95E258670B3C14 (bool), confiança média, nenhum menu usa ainda. Testar.
3. **`zrox::hooks` (zrox-rt/src/hooks.rs) faz patch em tempo real** com conferência dos bytes originais, o mesmo
   método dos ASIs do sebastttt (GPL-3.0). Abre recursos visuais como "sem vinheta".

## Estabilidade (o painel mostra estes problemas)

| Problema no painel | O que fazer | De onde |
|---|---|---|
| "Criar veículo" e "Marca" são a última opção antes de ~38 quedas em 7 dias | pedir colisão no ponto (`request_collision_at`), recusar com o pool de veículos quase cheio (`pool_stats`), não criar dentro de parede (`raycast`), e apagar o carro criado antes (limite de carros criados) | gta6master `vehicle_spawn.cpp:895-1010` (MIT); Kerosene `vehicles.cpp:640-664` (MIT). O KillianG chegou a esconder o spawn pelo mesmo sintoma |
| "Entrar no veículo mais perto" senta sem `is_ready()` | checar `is_ready()` ou usar a tarefa de entrar | Nitrous larp-trainer (README, "Freeze on Enter nearest vehicle") |
| Waypoint dentro do carro desiste ("the ground hasn't loaded") | usar `teleport_vehicle_to_waypoint` do SDK (espera a colisão até 5 s); pouso seguro também nos lugares salvos | gta6master `trainer_features.cpp:641-671`; Kerosene `teleport.cpp` |
| Carteira cheia (216 falhas), sem conta no banco | limitar o valor antes de chamar e esconder a opção quando não cabe | Efeumut0 `mod.cpp:488-549` (MIT) |
| "Jogador 17": inventário sem lugar para o item | conferir `item_limits`/`count_in_group` antes e esconder a opção | Efeumut0 `mod.cpp:908-930` |
| `set_health` em NPC (co-op, guarda-costas) | candidato a queda segundo o Nitrous; vigiar | Nitrous README |

## Recursos novos, por valor e esforço

| # | Recurso | Como no Z-ROX | Fonte (licença) | Risco |
|---|---|---|---|---|
| 1 | Favoritos, busca no menu inteiro, mudar valor com esquerda/direita | mudança pequena no `menu.rs` do SDK | Yasmani, fork do Z-ROX (GPL-3.0: dá para copiar) | Baixo |
| 2 | Gerar NPC e virar qualquer modelo, com nomes, e animais | `spawn_ped_dressed`, `set_player_model`, `ped_models` + peds.txt | Kerosene (MIT), Yasmani `ped_names.rs` (GPL) | Médio |
| 3 | Entrar em carro trancado | call_by_hash (destrancar, tirar chave) | VISE (MIT) | Baixo |
| 4 | Lugares: busca, mais perto, recentes, coordenadas, ir para onde olha | Rust puro, `raycast` | Kerosene, Riptide (MIT) | Baixo |
| 5 | Visuais próprios do modelo | `model_outfits` + `set_player_model_outfit` | Kerosene `wardrobe.cpp` (MIT) | Baixo |
| 6 | Dar consumíveis e equipamentos (bandagem, adrenalina, paraquedas, rádio) | `give_item`, `item_count` | Efeumut0 (MIT) | Baixo |
| 7 | Destravar personagem (para as tarefas) | `clear_tasks` | gta6master (MIT) | Baixo |
| 8 | Modos de arma: explosiva, fogo, teleporte, empurrar | `raycast`, `add_explosion`, `start_fire`, `apply_force` | Kerosene, Yasmani (GPL) | Médio |
| 9 | Inspetor de NPC (fugir, atacar, seguir, clonar, recrutar) | `tasks.rs`, `groups.rs` | Kerosene, Riptide (MIT) | Baixo |
| 10 | Sem recuo/mira perfeita, vida máxima, invisível, ninguém te nota | `set_accuracy`, `set_max_health`, `set_alpha`, `set_ignored_by_everyone` | SunBurn, gta6master (MIT) | Baixo |
| 11 | Nomes das roupas no lugar do hex | catálogo de roupas | Kerosene (MIT) | Baixo |
| 12 | Mundo: gravidade, vento, sem polícia aleatória, densidade de pedestres, motim | call_by_hash | ViceHook (MIT) + NativeDB (CC BY 4.0) | Médio |
| 13 | Veículo: consertar pneus, reparo automático, faróis, nitro, piloto automático até o marcador | SDK + call_by_hash; `drive_to` | Kerosene, Yasmani, VISE | Baixo/Médio |
| 14 | Revelar o mapa | call_by_hash `SET_MINIMAP_HIDE_FOW` | VISE (MIT) | Médio (não testado) |
| 15 | Sem vinheta | `zrox::hooks` com 5 pontos | sebastttt/NoVignette (GPL-3.0) | Baixo |
| 16 | Distância da câmera Perto/Médio/Longe | `zrox::hooks` | sebastttt/CameraViewCycle (GPL-3.0) | Médio |
| 17 | Animações e cenários (1.424) | call_by_hash `TASK_START_SCENARIO_IN_PLACE_HASH` | Kerosene `animations_data.inc` (MIT) | Médio |
| 18 | Prévia transparente nos spawners e editor de objetos | `set_alpha` + call_by_hash (congelar, colisão) | Riptide (MIT), Yasmani `spooner.rs` (GPL) | Médio |
| 19 | Backup dos saves antes de mexer em dinheiro; "desligar tudo"; restaurar ao abrir | `storage.rs` | Riptide, Vice Suite (só a ideia) | Baixo |
| 20 | "Modo polícia" leve (chamados com pedestres que já estão no mapa) | `tasks.rs`, `groups.rs`, `hud.rs` | VCPDFR (GPL-3.0) | Médio, esforço alto |

## Não absorver (por enquanto)

- Câmera de veículo sem voltar sozinha: já é o `vehicle_auto_center` do F10 do larp/Donnie Alpha, na mesma memória.
- Controles de carro e avião estilo GTA V: é remapeamento de entrada, papel do launcher; brigaria com o port.
- ESP, hitboxes e radar desenhado: precisam de overlay por cima da tela, que o Z-ROX não tem.
- Oficina, estatísticas e "heat": endereços novos e risco de estragar o save.
- Vice Suite (CC BY-NC-SA) e o núcleo do Menyoo DX12 (fechado desde a 3.1.9): só ideias.

## Convivência com outros mods

- Vários desviam o PLAYER_PED_ID (ViceHook, nanoeray). O Z-ROX confere esses bytes: se um deles carregar antes, o LDR
  recusa entrar. Vale o launcher avisar quando os dois estiverem instalados.
- O F4 é usado pelo LDR, pelo VISE, pelo ViceHook e pelo nanoeray.
- O Protagonist Swap mexe na mesma aparência que as roupas e a troca de modelo do LDR.

## Atribuições necessárias se copiar

MIT (Kerosene, Riptide, SunBurn, gta6master, Efeumut0, VISE, ViceHook): manter o aviso de copyright. CC BY 4.0
(NativeDB do ScriptHook VI): citar a fonte. GPL-3.0 (Yasmani, sebastttt, VCPDFR, Protagonist Swap): compatível com o
LDR (GPL-3.0-or-later).
