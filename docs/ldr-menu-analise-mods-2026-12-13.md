# LDR Menu: segunda rodada de análise dos mods (13/12/2026)

Continua [a análise de 09/12](ldr-menu-analise-mods-2026-12-09.md). Três frentes, sempre lendo o código e não o README:

1. **Mods novos** desde 09/12 no GitHub e no Gitea da comunidade (git.gtahub.st): 23 projetos.
2. **O que mudou** de 08/12 a 13/12 nos 27 que já tínhamos lido (inclusive o Z-ROX de origem).
3. **A lista de mods do PortWatch** (portwatch-vi.xyz/data/mods.json, 113 mods, ~90 listados depois de 09/12): 24 lidos.

O resultado foi para o **LDR Menu 1.5** (branch `claude/laughing-faraday-9bazjl`). Ele compila e passa nos testes de
tradução e do SDK, mas **nada foi testado no jogo**.

## O que entrou no LDR Menu 1.5

| Onde | Recurso | Como | De onde veio a ideia (licença) |
|---|---|---|---|
| Jogador | Destravar personagem | `clear_tasks`, 0,4 m para cima; desliga a câmera livre e a primeira pessoa do menu; devolve a câmera do jogo (RENDER_SCRIPT_CAMS 0x1B6BD1B0CCD7EE98, CLEAR_FOCUS 0x1B6C104179335083); descongela e liga a colisão | WorldSmith Trainer VI `unstick.rs` (GPL-3.0, "worldsmith by worldsmithh") |
| Jogador | Invisível | `set_alpha(0)`, refeito a cada 2 s | lista de 09/12 (SunBurn, gta6master) |
| Jogador | Ninguém te nota | `set_ignored_by_everyone` | lista de 09/12 |
| Jogador | Vida em dobro | `set_max_health` ×2, volta ao desligar | lista de 09/12 |
| Jogador | Efeito do tiro: explosivo, fogo, teleporte, empurrão | IS_PED_SHOOTING + raio da câmera; `add_explosion`, `start_fire`, `teleport`, `apply_force`. Explosão e fogo não saem a menos de 6 m do jogador | Kerosene, plus5, Palmline |
| Jogador | Tirar procurado e a fama com a polícia | 7 comandos: registros da facção LAW, descartar e absolver crimes, ficha, testemunhas, chamados | WorldSmith `wanted.rs` (GPL, crédito); hashes do VISE (MIT) |
| Veículo | Reparo automático | olha a cada 1 s e só conserta abaixo de 97% da vida (o Kerosene teve travadas com reparo 2×/s) | lista de 09/12 |
| Veículo | Me levar até o marcador | `drive_to` com o chão do marcador; para ao chegar ou ao sair do carro | lista de 09/12 |
| Veículo | Nitro infinito, gasolina infinita | HAS_NITROUS 0xCAC43A3DF62352DD, peça 0x587B20F4, SET_NITROUS_LEVEL 0xF8608BD96BB7A1E7, SET_PETROL_LEVEL_FRACTION 0x27AF2B2CB362AC7B | Palmline (GPL, crédito worldsmith) |
| Veículo | Luzes de emergência sem sirene | SET_VEHICLE_HAS_MUTED_SIRENS 0xA8F21F3C1960BF50 + 0x1B9107B9A2DDFF65 | vicenativeels (MIT), lightbar (GPL) |
| Veículo | Entrar em carro trancado; carro criado sem chave | SET_VEHICLE_DOORS_LOCKED(v,1), 0xE0EF4FFB6A7C23C7 e 0xEF7185CF3B34C7C6 com FALSE; nos criados, 1 s e 4 s depois (nunca na hora) | Kerosene `nokey.cpp`, VISE (MIT) |
| Mundo | Revelar o mapa | SET_MINIMAP_FOW_REVEAL_COORDINATE 0xA99134918CCB7BFD no único mapa de névoa do jogo, **0x36548962**, a cada 25 m (~420 mil pontos, 4 ms por quadro), depois 0x0815AC2C9CD55EF4. Pede dois cliques: fica no save e não se desfaz | Kerosene 0.10.1 (MIT; o hash foi achado pelo Kyuhl) |
| Teleporte | Para onde estou olhando | raio da câmera até 400 m, um pouco antes do ponto | Kerosene, Riptide |
| Estabilidade | Veículos que fecharam o jogo | grava o modelo em `criando-veiculo.txt` antes de criar e apaga 4 s depois; se o jogo cair, o modelo não é criado de novo (Configurações limpa a lista) | WorldSmith `spawn.rs` (GPL, crédito) |
| SDK | "Sem ragdoll" funciona de verdade | o hash era o do SET_PED_CAN_ARM_IK; o certo é **0xA95AB1D54ED7C88F**, e a leitura volta pelo estado em 0x050F21C0 +0x4AC | fork Yasmani do Z-ROX, `abe2c1f` (GPL) |

O "Sem ragdoll" do Jogador e o Modo Deus (que o usa) não faziam nada até a 1.4.

O "Revelar o mapa" da primeira versão desta branch usava o SET_MINIMAP_HIDE_FOW. Esse comando não faz nada: o SunBurn o
tirou por isso. Foi trocado pelo método do Kerosene.

Créditos: Configurações > Créditos no menu, e o `mods/zrox/LEIA-ME.txt`. A licença do WorldSmith pede crédito visível.

## O que entrou no LDR Menu 1.6 (13/12, mesmo dia)

Da lista abaixo, foram feitos (só compilado, nada testado no jogo):

- **1. Guarda do SET_ENTITY_HEALTH:** `src/safety.rs`, copiado do plus5 sem mudar o código. Liga no começo e desfaz ao
  desligar. O teste do plus5 que confere os endereços passou com o nosso `zrox-layout`.
- **3. Teleporte a pé ao waypoint:** no nosso SDK (`zrox/src/game.rs`, `finish_teleport`). O personagem fica segurado na
  altura de espera enquanto o chão carrega, até 12 s (antes eram 5 s, e ele caía no meio). Se não carregar, vai para a
  altura do terreno. O do veículo continua igual.
- **5. Busca:** do jeito do nosso menu, não o do plus5. Nova linha Buscar na página principal: acha a opção pelo nome
  ou pela descrição em Jogador, Veículo, Mundo, Teleporte, Configurações e na página principal, e escolher um resultado
  abre a página já na linha. O SDK ganhou `Page::select`.
- **6. Fome e cansaço:** página em Jogador. Mostra o valor que o jogo tem (0 a 100) e põe em 0 ou em 100. Ainda não se
  sabe qual ponta é "sem fome": a página mostra o valor lido de volta.
- **7. Interiores:** Teleporte > Interiores (1.322 pontos, `src/interiores_table.rs`, gerado do open-all-interiors),
  "Abrir portas trancadas" e "Abrir os lugares fechados da história" no Mundo. Os quatro lugares nunca são abertos, e
  as portas a menos de 80 m deles ficam como estão.
- **8. Trocar de personagem:** parceiro, pessoa mais perto e voltar, pelo `switch_player_to` do SDK. Recusa dentro do
  carro, em cena e com o modelo trocado em Personagem.
- **9. Armas em qualquer lugar:** o número do jogador vem do GET_PLAYER_INDEX (0x26A8372BB81C7A4F), como no Palmline.

Não feitos:

- **2. Medir o carro antes de criar:** o GET_MODEL_DIMENSIONS escreve os dois vetores pelo "vector fix-up" do contexto
  de chamada (scripthook-vi, `native_context.h`). O contexto do nosso `call_by_hash` não tem essa área, então chamar
  pode estragar a memória. O número do tipo de veículo (`vehicle_model_kind`) também não está confirmado para este jogo.
- **4. Parar um comando depois de 3 falhas:** o ViceHook pega a falha com SEH. O nosso `call_by_hash` não tem SEH
  (`no_std`), então não dá para saber que falhou.
- **5. Teclas e botões para qualquer linha, e o controle não vazar para o jogo (`binds.rs`, `input_gate.rs`,
  `navmerge.rs`):** mexem no `runtime.rs` do SDK do plus5, que é bem diferente do nosso. Ficam para outra rodada.

## Ficou para uma versão própria (precisa de teste no jogo)

1. **Guarda contra o SET_ENTITY_HEALTH em NPC sendo apagado.**
   - O que acontece: o jogo lê a parte de vida que já sumiu e cai.
   - Quem faz isso hoje: o co-op e os guarda-costas dão `set_health` em NPCs. O Nitrous já tinha avisado do risco.
   - A correção: o Z-ROX "plus5" (recklessfish/Z-ROX--mod-menu-v2, GPL, crédito "Z-ROX by KLVS") desvia as duas
     chamadas (0x04BEFC0A, 0x02882692) para um stub. O stub pula a chamada se o NPC não está vivo no pool ou se não
     tem a parte e recusa partes novas.
   - Os endereços já estão no nosso `zrox-layout` (~linha 896). Falta o `safety.rs`.
   - Por que fica para depois: mexe em código do jogo. Deve ir sozinho numa versão.
2. **Medir o carro antes de criar.**
   - GET_MODEL_DIMENSIONS 0x2FAB58182347222A dá o tamanho do modelo. Hoje o espaço livre na frente é fixo, 2,5 m.
   - O Cookie Trainer (MIT) também congela o carro atual enquanto cria o novo e tenta de novo uma vez depois de 250 ms.
   - Atenção ao buffer de saída: o MKTrainerVI achou um comando que só aceita ponteiro com endereço 8 mod 16.
3. **Teleporte ao waypoint a pé, do jeito do ViceHook.**
   - Segurar o jogador a 150 m de altura e pedir a colisão (0x9D5FCC36F5C8DF0E).
   - Só perguntar o chão depois que HAS_COLLISION_LOADED_AROUND_ENTITY (0xAD4630A3414E9FF6) disser que carregou.
   - No larp, o comando do chão falha enquanto a área não carregou.
4. **Parar de chamar um comando que falhou 3 vezes seguidas** (ViceHook `core.cpp:718-769`), no nosso `call_by_hash`.
5. **Do plus5, prontos para o nosso SDK (é o mesmo 0.2.7):**
   - Busca em qualquer página e tecla ou combinação do controle para qualquer linha (`binds.rs`).
   - O controle não vaza para o jogo com o menu aberto (`input_gate.rs`).
   - Um passo por toque quando o port manda tecla e D-pad juntos (`navmerge.rs`).
6. **Fome e cansaço:**
   - Comandos: `_SET_CHARACTER_STAT_VALUE` 0xC9441974E6FA0BD7 (personagem, 9 fome / 10 cansaço, 0–100). Leitura em
     0x5BEA2E0B99571F5A. O personagem vem de 0x726FFB7950D1EB82 (Jason 0x257E5BAC, Lucia 0x2FE5AF54). Fonte:
     larp-trainer, GPL.
   - Falta saber se 0 é "sem fome" ou "faminto". Ler o valor no jogo antes de fazer.
7. **Abrir portas e interiores:**
   - Fonte: open-all-interiors (GPL), com 1.096 lugares para teleporte.
   - **Nunca destrancar:** prisão 0x9F3676B4, Dept. of Corrections 0x615D6676, casa do Jason 0x4487475F e Watson Bay
     0x1809C4B8. Alguém jogou com a Lucia enquanto a história a tinha na cadeia.
8. **Trocar para o parceiro (Jason↔Lucia) e virar a pessoa mais perto.**
   - Fonte: Palmline `swap.rs`.
   - Sequência: 0xD619914E19AA62DD → 0xCFF4391AEED220A9 → 0x9351E011CE38F58E → CHANGE_PLAYER_PED 0x0AB768C90340657C.
   - Recusar dentro do carro e em cena.
9. **Armas em qualquer lugar.**
   - Comandos: ENABLE_WEAPON_SELECTION 0xF3EC1BE581569450 e DISABLE_PLAYER_FIRING 0x2A060376D68F6D60 a cada quadro.
   - Fonte: Palmline.
   - Falta: precisa do número do jogador, que o SDK não dá.

## Avisos que valem para o código que já temos

- **Comandos num veículo recém-criado:**
  - Um handle todo em uns é de veículo que ainda não existe para os scripts. DOES_ENTITY_EXIST nele derruba o jogo
    (VISE `1a7cd29`).
  - A 1.5 recusa esse handle e só destranca depois de 1 s.
- **Colisão:**
  - Usar SET_ENTITY_COLLISION.
  - O SET_ENTITY_COMPLETELY_DISABLE_COLLISION estraga a física e pode derrubar o jogo ao religar perto de telhados.
    Vale conferir o noclip.
- **STAT_SET_CHEAT_IS_ACTIVE (0xFB5814D79144F589) desliga o salvar.** Nunca chamar.
- **SET_AMMO_IN_CLIP (0x29A34B68232D56CB)** recebe um ponteiro para a arma, não o hash.
- **_SET_TOTAL_PED_DAMAGE_MODIFIER acima de 1** no jogador mata na hora.
- **Seis estrelas** (SunBurn): mostrar 6 no HUD e deixar 5 de verdade. Com 6, a polícia não aparece.
- **Peças de veículo:** ADD/REMOVE_VEHICLE_CUSTOM_ITEM estão trocados no SDK. O fork Yasmani confirmou: 0xF8D9720AB9633C40
  põe e 0xBAF45734DD937C4E tira. O `SWAPPED` de `more.rs` já se ajusta sozinho, então o SDK ficou como estava.
- **Licença do Efeumut0:** o repositório não tem mais licença na raiz. Não copiar código de lá.
- **Repositório do gta6master:** o dliedke/gta6master saiu do ar. O de agora é oakboat/gta6master (MIT).

## Conflitos com o LDR Menu (para o aviso do launcher)

- **Desviam o PLAYER_PED_ID** (o Z-ROX recusa entrar se carregarem antes):
  - WorldSmith Trainer VI e o fork MKTrainerVI
  - ViceX
  - a família do ScriptHook VI: chiev-vi e VIctoryTrainer
  - ViceHook e nanoeray (já sabíamos)
- **Usam o F4:** Dispatch-Life e o VISE.
- **Entram como dxgi.dll** (brigam com o Streamline e o FG dos ports): M0 mod menu.
- **Entra como winmm.dll:** WorldSmith no larp.

## Para o launcher (não é do menu)

- **Backup da pasta de saves a cada vez que o jogo abre, guardando 50 cópias.** O plus5 faz isso no exe dele.
- **Na lista do PortWatch há o ViceCrash** (GPL): um .asi que pega quedas com o DRED do D3D12. Pode ajudar a separar no
  painel as quedas de GPU das do jogo.

## Onde está o Z-ROX de origem

- **O Z-ROX original:** recklessfish/Z-ROX--mod-menu, no git.gtahub.st. A última versão é a 0.2.7 (30/11).
- **O "plus5":** recklessfish/Z-ROX--mod-menu-v2 (06/12).
- **A nossa cópia** (`mods/zrox/upstream`) é a 0.2.7 com parte do plus5 e mudanças nossas. Não tem o SHA de origem
  anotado.
