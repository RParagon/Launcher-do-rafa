# Donnie com base larp

Pedido confirmado pelo usuário: adicionar a base larp ao Donnie, para AMD e NVIDIA, mantendo a estética Donnie e as bases atuais disponíveis. Continuar a implementação sem nova rodada de perguntas.

## Abordagem

Adicionar um seletor BASE: Atual / larp na página Donnie, junto da escolha NVIDIA / AMD. O padrão continua sendo Atual; trocar a placa conserva a base escolhida. O larp independente permanece disponível. Não substituir a implementação atual nem misturar os dois motores.

Uma derivação mínima do larp v1.2.0 preserva renderizador, flags, bibliotecas e otimizações upstream. As mudanças no runtime limitam-se à identidade Donnie (cores/textos), mantendo créditos/licenças e os nomes internos LARP_* para evitar renomeações arriscadas. Não há promessa de ganho de FPS sem teste no jogo.

A release v1.2.0 usa revisões diferentes: NVIDIA `05e5f00aa226cfe34a59321f898fce24e9fbbc67`, AMD `e23da0ae27cf804464fc89789bd8dec8e0ba6374`. Cada pacote usa sua própria revisão e dependências FULL correspondentes, verificadas por SHA-256.

## Contrato de integração

- Ports: `donnie-larp` (NVIDIA) e `donnie-larp-amd` (AMD), agrupados sob a marca Donnie.
- Pastas de instalação e LOCALAPPDATA: `donnie-larp` e `donnie-larp-amd`, distintas das quatro bases existentes.
- Executável interno `larp.exe`, CLI `run ... --execute`, menu F10; não executar comandos `play`/F1 do sixmoon.
- Repositório de pacotes: RParagon/Donnie. Prefixos de tags: `donnie-larp-nvidia-` e `donnie-larp-amd-`.
- Assets: `donnie-larp-v1.2.0-windows-nvidia.zip` / `donnie-larp-v1.2.0-windows-amd.zip`.
- Instalações, configurações, versão fixada e relatórios separados por chave. Opções reutilizam a integração larp com dicionários próprios.
- Somente no processo filho Donnie larp: LOCALAPPDATA aponta para a subpasta localappdata do port, TEMP/TMP para temp e LARP_PIPELINE_CACHE_DIR para cache/pipelines; evita herdar mods e arquivos temporários globais do larp/darner. Não mudar o ambiente do launcher ou do Windows.
- Saves antigos não são sobrescritos; a integração de backups/importação deve reconhecer as novas pastas. Nunca considerar diretórios binários como saves.
- Seleção e instalação são bloqueadas enquanto o launcher instala/pré-compila/executa o jogo.
- Publicação e merge ficam como etapa final, com mudanças e testes revisáveis; não substituir releases existentes.

## Alternativas consideradas

Substituir o Donnie atual impediria voltar à base anterior; reutilizar a instalação do larp independente misturaria configurações e identidade. Duas instalações novas com runtime derivado e integração reaproveitada preservam a escolha do usuário.

## Validação

Testar persistência/seleção AMD e NVIDIA, CLI, isolamento de dados/configurações, proteção dos saves e rollback para Atual; compilar launcher e runtime, conferir pacote e checksums, validar layout da seleção e configurações. Medir desempenho exige teste real no jogo, que não será simulado por benchmarks de compilação.
