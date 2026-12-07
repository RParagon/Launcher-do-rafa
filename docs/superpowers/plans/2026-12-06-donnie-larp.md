# Donnie larp Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task.

**Goal:** Escolher a base larp no Donnie AMD/NVIDIA preservando as bases atuais.

**Architecture:** Runtime larp v1.2.0 com mudanças visuais mínimas no repositório Donnie. Launcher agrupa duas novas chaves sob o Donnie e reaproveita o fluxo LarpPort com dados isolados.

**Tech Stack:** C#/Avalonia .NET 8, Rust, Python, GitHub Actions.

**Spec:** docs/superpowers/specs/2026-12-06-donnie-larp-design.md

## Global Constraints

- Preservar bases atuais e larp independente; padrão Atual.
- Contratos de chaves, tags, assets e pastas conforme especificação.
- Não incluir arquivos do jogo ou credenciais; preservar GPL/créditos.
- Não fazer merge/publicar sem autorização específica desta entrega.

## Review Focus

- Troca de base/placa e reabertura não selecionam engine errada.
- CLI, dados, dependências e ajustes larp não recebem opções sixmoon/jaxe.
- Atualização/rollback não apagam saves nem instalações de outra base.
- Runtime mantém alterações cosméticas e source correspondente verificável.
- Dados ausentes, instalação parcial e trocas durante execução falham de forma segura.

## Task 1: Runtime e pacotes Donnie larp (repositório Donnie)

- [ ] Criar teste que verifica fonte upstream fixada, patch visual e dois pacotes completos distintos.
- [ ] Implementar derivação reproduzível do v1.2.0, preservando engine e namespaces internos; criar build/empacotamento com proveniência, licença e fonte.
- [ ] Compilar/testar conforme ambiente disponível; conferir artefatos sem publicar; revisar diff.

## Task 2: Integração e seletor no launcher

- [ ] Testes de CLI, seleção, persistência e isolamento das duas novas chaves.
- [ ] Adicionar DonnieLarp.cs, LarpPort configurável, fontes/instalações/opções/saves/metadados próprios, seletor Atual/larp e marca Donnie.
- [ ] Reutilizar instalação, configuração, execução, relatórios, logs e pré-compilação do larp; preservar caminhos atuais.
- [ ] Compilar e executar testes; cobrir troca de GPU/base e retorno ao atual sem sobrescrever progresso.

## Task 3: Verificação integrada e revisão

- [ ] Validar layout em prévia e funcionamento do seletor; testar as bases atuais e os dois novos pacotes.
- [ ] Revisão independente dos dois repositórios, corrigir problemas materiais e atualizar documentação.
- [ ] Commits e PRs draft revisáveis; relatar limites de teste real no jogo e necessidade de publicação final.
