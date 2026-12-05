# LDR CLI

A ferramenta de terminal do Launcher do Rafa para **melhorar o Donnie aos poucos e com segurança**. Testers instalam
versões de teste lado a lado (sem mexer na do launcher), jogam com experimentos A/B às cegas e mandam o resultado; devs
e agentes leem o painel, conferem uma versão antes de publicar e acompanham o que a comunidade dos ports está fazendo.

Só a biblioteca padrão do Python 3.11+: roda no Windows dos testers (`ldr.exe`, um arquivo só) e no Linux dos agentes.

## O caminho de uma mudança

```
código            experimento          versão de teste          testers                 decisão              estável
asked_for!   ──►  .ldr/experimentos ──► donnieteste-v0.2.2  ──►  ldr jogar --auto  ──►  ldr experimento  ──►  donnie-v0.2.2
(desligada)       ldr experimento novo  (o launcher não vê)      A/B às cegas            resultado            (só essa mudança)
                  ldr release checar                             tabela própria          aprovar/reprovar     ldr avaliar
```

1. A mudança entra no Donnie atrás de uma chave nova e **desligada** (`asked_for!("DONNIE_X")`).
2. `ldr experimento novo` cria `.ldr/experimentos/<id>.toml` (lado A = como hoje, lado B = a mudança).
3. `ldr release checar` confere a regra (uma mudança de comportamento por versão, medição nunca junto) e o Rafa publica
   a versão de **teste** (`donnieteste-v*`): o launcher procura `donnie-v`, então só os testers veem.
4. Os testers jogam com `ldr jogar --auto`: o LDR escolhe o lado que o PC jogou menos e **não diz qual foi**. A partida
   vai para uma tabela só dos testes no servidor, fora do `/recomenda` e das contas públicas do painel.
5. `ldr experimento resultado` junta PC a PC só quem jogou os dois lados e diz `aprovar`, `reprovar`, `atencao` ou
   `faltam_dados`.
6. Aprovada, a chave vira padrão numa versão estável que muda **só isso**; um dia depois, `ldr avaliar` confere nos
   mesmos PCs do painel.

## Para testers

Baixe o `ldr.exe` da release `ldr-v*` (ou rode pelo código: `ldr.cmd`, com Python 3.11+) e:

```bat
ldr inicio --papel tester --instalar   :: acha o jogo (o mesmo do launcher) e a placa, instala a versão de teste
ldr jogar --auto                       :: joga um experimento às cegas; no fim, uma nota de 1 a 5 (Enter pula)
ldr atualizar                          :: a versão de teste mais nova
ldr usar 0.2.1                         :: voltar para outra versão é instantâneo
ldr doutor                             :: algo errado? confere o PC, o jogo e a conexão
```

- **Seus saves ficam seguros**: antes de cada partida o LDR copia os saves (`%LOCALAPPDATA%\ldr\saves`, as 10 últimas).
- **A instalação do launcher não muda**: as versões do LDR ficam em `%LOCALAPPDATA%\ldr\versoes`, cada uma na sua pasta.
  O cache de shaders e as configurações do F1 são os mesmos do Donnie do launcher.
- **O que vai para o painel** (só com a sua permissão, perguntada uma vez): placa, memória, processador, Windows,
  versão, FPS, se caiu e a linha do erro. Um código aleatório do PC (o servidor guarda o hash) junta os seus dois
  lados. Nada pessoal. `ldr config enviar nao` desliga; sem internet, `ldr enviar` manda depois.

## Para devs e agentes

Com o checkout do [Donnie](https://github.com/RParagon/Donnie) (`--repo <pasta>` ou `ldr config repo_donnie <pasta>`)
e, para ler o painel, a chave só de leitura em `LDR_PAINEL_CHAVE`:

| Comando | O que faz |
|---|---|
| `ldr contexto` | a página que um agente lê antes de mexer no Donnie: regras, versões, PRs, painel, experimentos, planos |
| `ldr painel versoes` | cada versão: PCs, partidas, caiu, não abriu, 10 min+, FPS, RAM, VRAM |
| `ldr avaliar 0.2.1` | a versão contra a anterior **nos mesmos PCs**, com intervalos de 95% e veredito; ignora o "caiu" através das mudanças de medição de `.ldr/medicao.toml` |
| `ldr painel erros` / `placas` | os erros que mais aparecem; como cada placa roda |
| `ldr chaves listar --filtro THIN` | as chaves `DONNIE_*` com o padrão de cada uma (ligada/desligada/valor), o valor do `donnie play` e se estão no F1 |
| `ldr chaves diff donnie-v0.2.0 HEAD` | chaves novas, removidas e padrões trocados |
| `ldr release checar --versao 0.2.2` | as travas antes de publicar (o workflow `LDR` do Donnie roda em todo PR) |
| `ldr release preparar --versao 0.2.2` | o comando do workflow para publicar a versão de teste; **não roda nada** |
| `ldr experimento novo\|validar\|resultado` | os experimentos A/B |
| `ldr forks status` / `novidades --desde 7d` | os forks do VIctory: quem está no ar, versões novas, commits de interesse primeiro |
| `ldr forks portar dono/repo sha` | um commit de um fork pronto para trazer, com o crédito `(From dono/repo sha)` |
| `ldr backup verificar` | o backup completo do código de cada port (`codigo-<port>`) |
| `ldr log <arquivo>` | lê o log de uma partida: resultado, linha da queda, endereço conhecido (`docs/crash-addresses.md`), FPS |

Todo comando aceita `--json`. Código de saída: 0 ok, 1 `falhou`/`reprovar`, 2 erro de uso, 3 rede, 4 arquivo que não confere.

### MCP

`ldr mcp` é um servidor MCP (stdio) com as ferramentas de leitura e de checagem (nada que publique, instale ou jogue):

```sh
claude mcp add ldr -- python -m ldr mcp          # pelo código, dentro de ldr-cli/
claude mcp add ldr -- C:\caminho\ldr.exe mcp      # pelo ldr.exe
```

## As regras que o LDR aplica (combinadas depois da 0.1.6)

- **Uma mudança de comportamento por versão**, cada uma com a sua chave. Contam: chave nova ligada, padrão trocado,
  opção do `donnie play`, modos ou recomendação do F1. Desligar várias chaves de uma vez para voltar ao que funcionava
  conta como uma reversão só. Pelas travas, a 0.1.6 (cinco chaves ligadas mais a mudança do log de queda) e a 0.2.0
  (o modo Qualidade novo mais o `DONNIE_WINDOW_GROW`) não passariam; a 0.1.7 e a 0.1.8 passam.
- **Nunca mudar a medição junto** (o que o launcher lê para contar quedas e FPS).
- **Decidir pelas métricas que não dependem da medição**: partidas de 10 min ou mais, FPS no mesmo PC.
- **Nada é publicado pelo LDR**: publicar e fazer merge são decisões do Rafa, a cada vez.

## Desenvolvimento

```sh
cd ldr-cli
python -m unittest discover -s tests -t .      # os testes (sem rede, sem jogo)
python -m ldr --help
```

O workflow **LDR CLI** roda os testes no Linux e no Windows e monta o `ldr.exe`; com `publicar`, sai a release
`ldr-v<versão>`, de onde o `ldr atualizar --ldr` se atualiza. O lado do servidor é o `servidor-online/testes.py`
(`POST /teste` público, `GET /api/testes` e `/api/testes/lista` com a chave de leitura).
