# Contador de online do Launcher do Rafa

Mostra na barra de cima do launcher, **em tempo real**, quantos estão com o launcher aberto e quantos estão jogando
agora (e, passando o mouse, quantos em cada port), e as **estrelas do GitHub**, iguais para todo mundo.

Cada launcher aberto manda um "estou aqui" com um código anônimo (sorteado na instalação; não leva nome, PC nem nada
da pessoa), o port escolhido e se o jogo está aberto: ao abrir, quando o jogo abre ou fecha, e a cada 25 s. E fica
com uma conexão aberta (`/stream`, Server-Sent Events) por onde o servidor manda a conta nova **na hora** em que
alguém entra, sai, abre ou fecha o jogo. Fechou ou caiu o launcher, a conexão cai e ele sai da conta na hora.
Quem some sem fechar a conexão (versões antigas) sai em 75 s.

As conexões `/stream` compartilham uma thread de envio, com atualizações em até 2 segundos, em vez de manter uma
thread por launcher. Consultas de estatísticas usam conexões de leitura em WAL e cache compartilhado; no máximo duas
contas pesadas e duas atualizações de cache rodam ao mesmo tempo. Assim o resumo do painel não segura o mural e as
gravações de partidas. O mapa e as outras abas com API própria abrem sem esperar o resumo completo.

As estrelas: o servidor pergunta ao GitHub a cada 2 minutos (uma consulta para todo mundo, em vez de cada launcher
gastar as 60 por hora que o GitHub deixa sem login) e manda junto. Opcional: a variável `GITHUB_TOKEN` (um token
sem permissão nenhuma, só leitura pública) sobe o limite para 5000 por hora.

Com o contador ligado, o launcher fica perto do relógio enquanto o jogo roda (para contar quem está jogando) e
sai sozinho quando o jogo fecha.

O servidor é um arquivo só (`online.py`), só com o Python 3, sem banco de dados: tudo fica na memória. Reiniciou,
em segundos a conta volta sozinha (os launchers reconectam).

## Mapa ao vivo (aba MAPA AO VIVO do painel)

De onde estão as pessoas com o launcher aberto agora: um mapa-múndi com os países pintados pela quantidade de gente
online, as cidades como bolinhas (laranja = jogando) e as listas de países e cidades. Atualiza a cada 10 segundos.

- A localização sai do IP que o `/ping` já traz, numa base que fica no próprio servidor: a **DB-IP IP to City Lite**
  (db-ip.com, licença CC BY 4.0, o crédito aparece no painel). Nenhum IP vai para outro serviço nem é gravado.
- O painel recebe só contas: por país, e por cidade só quando ela tem 3 PCs ou mais.
- Na primeira vez, o servidor baixa a base sozinho (~60 MB, vira ~125 MB em `DATA_DIR/geo`, no volume) e troca pela
  do mês novo quando ela sai. Até lá o mapa diz que está preparando. Nada para configurar.
- O desenho do mapa é o `mundo.json` (Natural Earth 1:110m, domínio público), servido em `/painel/mundo.json`.
- `GET /api/mapa[?port=]` (com a senha ou a chave só de leitura) devolve o mesmo em JSON.

## Whiplash (aba WHIPLASH do painel)

O time do Whiplash publica cada build só como código-fonte, num torrent. Na aba **WHIPLASH**: cole o magnet da build
nova (a versão é sugerida pelo nome do torrent, ex.: `2026.12.05-b1`) e clique em **COMPILAR E PUBLICAR**. O servidor
dispara o workflow **Compilar o Whiplash**, que baixa pelo torrent conferindo peça por peça, compila o AMD e o NVIDIA e
publica `whiplash-amd-v<versão>` e `whiplash-nvidia-v<versão>` com o código-fonte e o `.torrent` (o backup: o
`backup-versoes.ps1` guarda essas releases no seu PC, e o `restaurar-versoes.ps1` publica de novo num repositório
novo). A aba mostra as compilações e as versões publicadas. Não dispara se já tem uma rodando, nem uma versão já
publicada (a não ser marcando "compilar de novo"). Precisa do `GITHUB_TOKEN` (o mesmo do vigia dos ports, Actions: leitura e escrita).

## Reports (REPORTAR UM PROBLEMA, com prints)

No launcher (menu **Reports**), a pessoa conta o que aconteceu e anexa até 4 prints (arrastando, colando com Ctrl+V ou
escolhendo). O launcher manda junto o PC (sem nome), o port e a versão, as configurações, as últimas partidas e o fim do
log do jogo (e do mod menu). Tudo cai na aba **REPORTS** do painel: lá dá para ver os prints e o log, **responder** (a
resposta aparece no launcher da pessoa, em MEUS REPORTS), marcar como resolvido, apagar e **bloquear o PC** de quem
abusar. Com `DISCORD_ALERTS_WEBHOOK`, cada report novo avisa no canal (no máximo 10 por hora).

Contra spam (reportes.py): texto mínimo (uma frase), sem letra repetida sem fim nem links demais; o mesmo report do
mesmo PC é recusado por 7 dias; 2 minutos entre envios; 3 por dia por PC (1 para PC que nunca jogou pelo launcher); no
máximo 3 esperando resposta por PC; 6 por hora por internet; 60 por hora no servidor todo e 400 abertos no máximo.
Prints só com o código do report, até 1 hora depois, e só imagem de verdade. Variáveis (opcionais): `REPORT_PER_DAY`
(3), `REPORT_MAX_PRINTS` (4), `REPORT_PRINT_MB` (8), `REPORT_GLOBAL_HOUR` (60), `REPORT_MAX_OPEN` (400).
Os resolvidos há mais de 180 dias saem sozinhos.

## Relatórios: erros e compatibilidade (painel)

O mesmo servidor guarda, num SQLite:

- **os erros**, agrupados por tipo (os iguais viram uma linha, com a conta, os ports, as placas e as versões, e até
  5 logs de exemplo). Os erros que o launcher já reconhece (falta de memória, placa sem mesh shaders, driver que
  travou, arquivo faltando) chegam sem log, só para a conta;
- **as partidas**: funcionou, caiu no meio ou não abriu, com placa, processador, RAM, port, versão, minutos
  jogados, **FPS médio**, **FPS mínimo** (os 10% piores) e, com a geração de quadros ligada, o **FPS com frame gen** (o launcher lê o que o port escreve no título da janela).

E mostra:

- **`/painel`**: entra com a senha (fica guardada num cookie seguro por 30 dias; **SAIR** apaga). Abas:
  **VISÃO GERAL** (números do período, saúde de cada port, versões que mais falham, PCs por dia, erros mais comuns),
  **COMPATIBILIDADE** (por placa: quantos rodaram, não abriram, caíram, FPS em jogo), **CONFIGURAÇÕES** (o FPS de
  cada configuração em cada placa, a melhor primeiro), **VERSÕES** (como terminaram as partidas em cada versão),
  **MOD MENU** (partidas abertas pelo botão MOD MENU: em quantas o menu ligou e abriu, quantas caíram, quem rodou o
  Diagnóstico e as opções que deram erro dentro do jogo) e **ERROS** (iguais agrupados, com a mensagem e os logs). Filtros de período, port e placa valem para tudo; o
  "online agora" no topo é ao vivo. Funciona no celular. Errou a senha 10 vezes: espera 15 minutos;
- **`/api/resumo?key=SUA_SENHA`** (ou com o cookie do painel): o mesmo em JSON (para analisar);
- **`/compat?gpu=...`** (público, só números juntos): o launcher mostra embaixo de "Sua placa".

## Discord

- **Boletim do dia** (`DISCORD_WEBHOOK`, o canal da comunidade): uma mensagem por dia, às 21h de Brasília
  (`BOLETIM_HORA` muda a hora), com as últimas 24 horas: quantos PCs jogaram, partidas e horas de jogo, o pico de
  online, e para cada port quantas partidas rodaram sem cair, o FPS em jogo (e com frame gen) e a versão mais
  estável, mais as placas que mais jogaram. Só números juntos: nada de erro, log ou dado de alguém. Reiniciar ou
  fazer deploy não manda de novo. Para ver como está agora: `/api/boletim?key=SUA_SENHA` (com `&enviar=1`, manda
  no Discord na hora).
- **Alerta de erro novo** (`DISCORD_ALERTS_WEBHOOK`, opcional, num canal **só da equipe**): só quando aparece um
  **tipo de erro novo**, com o log (os repetidos só somam no painel). Sem essa variável, não sai alerta.

### Configurar no Easypanel (uma vez)

No app `online`:

1. **Environment** (variáveis):
   - `ADMIN_KEY` = uma senha comprida, só sua (é a do painel). Sem ela, o painel fica desligado.
   - `DISCORD_WEBHOOK` = o webhook do canal da comunidade (boletim do dia). **Crie um novo** no Discord
     (Configurações do canal → Integrações → Webhooks) e apague o antigo: o antigo ficou no código público do
     launcher. Este fica só aqui.
   - (opcional) `DISCORD_ALERTS_WEBHOOK` = o webhook de um canal só da equipe, para os alertas de erro novo.
   - (opcional) `BOLETIM_HORA` = a hora do boletim, de 0 a 23, horário de Brasília (padrão 21).
   - (opcional) `PAINEL_LEITURA_KEY` = uma chave só de leitura do painel (16 caracteres ou mais, ex.: gerada num
     gerador de senhas). Com ela no cabeçalho `Authorization: Bearer <chave>`, dá para ler o resumo, os reports (com
     os prints e os logs), os logs de erro e a aba WHIPLASH, e mais nada: não responde, não apaga, não publica. Serve
     para o Claude analisar os reports sem a senha do painel. Sem ela (ou mais curta que 16), fica desligada.
   - (recomendado) `GITHUB_TOKEN` = um token **fine-grained** do GitHub só para o repositório Launcher-do-rafa, com a
     permissão **Actions: Read and write** (GitHub → Settings → Developer settings → Fine-grained tokens). Com ele:
     as estrelas nunca batem no limite do GitHub e o vigia dos ports (`WATCH_WORKFLOWS` no online.py) faz cada workflow
     de backup e de compilação rodar no prazo dele (quase todos de hora em hora): o agendamento do próprio GitHub pula
     a maior parte dos horários. Cada workflow só publica se tem versão nova. Sem ele, só o agendamento.
   - (opcional) Vídeos dos ports (`videos.py`, aba VÍDEOS do painel). Os padrões já servem: `VIDEO_MAX_MB` (300),
     `VIDEO_MAX_APPROVED` (0 = sem limite de vídeos por port), `VIDEO_MAX_PENDING` (10 esperando aprovação, somando todos os ports),
     `VIDEO_REPLACE_DAYS` (0 = troca o vídeo quando quiser; ex.: 2 = só a cada 2 dias) e `VIDEO_PIX` (1 = Pix de R$ 1 por envio, com o `MP_ACCESS_TOKEN`; 0 = sem Pix). Os
     arquivos ficam em `/data/videos`: sem limite por port, o espaço cresce com cada vídeo aprovado (até 300 MB cada;
     a fila de 10 soma no máximo uns 3 GB). Para voltar a ter um teto, ponha um número em `VIDEO_MAX_APPROVED`.
   - (opcional) Extras pelo painel (`extras.py`, aba EXTRAS): `EXTRAS_MAX_MB` (2048) por arquivo. Ficam em
     `/data/extras`: o que sobe vai para o rascunho (nenhum launcher vê) e só vai para os launchers ao clicar em
     PUBLICAR. Se o Easypanel recusar um arquivo grande ao subir, aumente o limite de corpo do pedido no domínio dele.
   - (opcional) `OPENROUTER_API_KEY` = a chave do OpenRouter para o assistente de IA do launcher (ver
     [Assistente de IA](#assistente-de-ia-do-launcher-iapy)). Sem ela, o assistente gratuito fica desligado. E
     `IA_LANCADO=1` para lançar o assistente (sem ela, o launcher mostra "em breve").
2. **Mounts** → **Add Volume**: nome `dados`, **Mount Path `/data`**. Sem isso, o banco some a cada deploy.
3. **Deploy**.

## Co-op do LDR Menu (`coop.py`)

As salas do Co-op do launcher. A partida roda no PC do anfitrião: o servidor guarda a lista da sala e apresenta os
launchers, que se ligam direto (UDP, criptografado, sem abrir porta no roteador). O anfitrião e cada amigo recebem o IP um
do outro; dois amigos, não. Em algumas redes a ligação direta não fecha: só essa pessoa manda o estado por aqui (576 bytes,
umas 14 vezes por segundo). Nada é guardado.

- `POST /coop` (corpo `{}`) cria a sala: `codigo`, `chave` (de quem criou) e `link`.
- `GET /coop/CODIGO` é a página do convite, com o botão que abre o launcher (`launcherdorafa://coop/CODIGO`).
- `GET /coop/CODIGO/ws` é o WebSocket do launcher (o Traefik do Easypanel já passa WebSocket, sem configurar nada).
- Cabem 4 por sala. Uma sala vazia dura 24 horas e sobrevive a um deploy (`DATA_DIR/coop-salas.json`: o código e o hash da chave).
- `COOP_MAX_JOGADORES` (padrão 400): quantas pessoas ao mesmo tempo, em todas as salas. Com a ligação direta, cada uma
  gasta só um aviso a cada 10 segundos.
- `COOP_MAX_REPASSE` (padrão 40): quantas podem mandar o estado pelo servidor ao mesmo tempo. Cada amigo sem ligação direta
  gasta de 20 a 50 KB/s, somando entrada e saída, conforme o tamanho da sala. `0` desliga o repasse: quem não conseguir a
  ligação direta não joga junto.

Testes: nesta pasta, `python -m unittest discover -s tests`.

## Assistente de IA do launcher (`ia.py`)

O assistente de suporte do launcher funciona sem cada pessoa configurar uma chave: o launcher manda a conversa para cá
e o servidor repassa para o **OpenRouter** com a chave do servidor, tentando modelos gratuitos em ordem (se um está
sem vaga, fora do ar, demora ou responde vazio, passa para o próximo; se um não aceita ferramentas, tenta uma vez sem
elas). Aba **ASSISTENTE IA** do painel (e `GET /api/ia`, com a senha ou a chave só de leitura): pedidos de hoje, por
modelo, falhas do provedor, barrados pelo limite e os últimos dias.

**Para ligar:**

1. Crie uma conta em openrouter.ai e uma chave em **Keys** (openrouter.ai/keys). Os modelos que terminam em `:free`
   não cobram nada.
2. Pela documentação do OpenRouter na época em que isto foi escrito, os modelos gratuitos têm um limite de pedidos por
   dia por conta, e esse limite sobe bastante depois de comprar pelo menos US$ 10 de créditos uma vez (os créditos não
   são gastos usando só modelos `:free`). Confira os números atuais em openrouter.ai/docs (limites) antes de mexer no
   `IA_LIMITE_GLOBAL_DIA`: ele deve ficar abaixo do limite diário da conta.
3. No Easypanel, app `online` → **Environment**: `OPENROUTER_API_KEY=sk-or-...` e `IA_LANCADO=1` → **Deploy**. A chave
   fica só no servidor (nunca no launcher nem no repositório).

**Mais de um provedor (recomendado com muita gente online):** um só provedor grátis não aguenta centenas de pessoas
(cada um tem limite por minuto e por dia). O servidor aceita várias chaves grátis e usa na ordem; quando um responde
429 (limite) ou cai, fica de lado por um tempo (60 s / 30 s) e os pedidos seguem pelo próximo. Cada uma é só criar
a conta e a chave, sem cartão:

| Variável | Onde criar | Modelos padrão (troque com `IA_MODELOS_<ID>`) |
|---|---|---|
| `GROQ_API_KEY` | console.groq.com/keys | `llama-3.3-70b-versatile`, `openai/gpt-oss-120b` |
| `CEREBRAS_API_KEY` | cloud.cerebras.ai (API Keys) | `gpt-oss-120b`, `llama-3.3-70b` |
| `GEMINI_API_KEY` | aistudio.google.com/apikey | `gemini-2.5-flash`, `gemini-2.5-flash-lite` |
| `OPENROUTER_API_KEY` | openrouter.ai/keys | `IA_MODELOS` (ver abaixo) |
| `MISTRAL_API_KEY` | console.mistral.ai (plano grátis "Experiment") | `mistral-small-latest` |

A ordem padrão é essa (`IA_PROVEDORES=groq,cerebras,gemini,openrouter,mistral` para trocar). Os nomes dos modelos e os
limites grátis mudam: confira na página de cada um e veja no painel (aba Assistente IA → PROVEDORES) qual está
respondendo, batendo no limite ou falhando. Com mais provedores, dá para subir o `IA_LIMITE_GLOBAL_DIA`.

**Lançamento:** sem `IA_LANCADO=1` o assistente ainda não foi lançado: o launcher (4.0.4 em diante) mostra na página
AJUDA o "Assistente de IA — em breve" (o que ele vai fazer) com o selo EM BREVE no menu, esconde a aba do assistente nas
configurações e os botões "Perguntar à IA", e o `POST /api/ia/chat` responde 503 `em_breve` (nem launcher antigo nem
novo usa o repasse antes da hora). Pôr `IA_LANCADO=1` e dar Deploy liga para todo mundo, sem launcher novo (o launcher
confere o status ao abrir e ao entrar na AJUDA, com cache de alguns minutos). Dá para lançar antes de ter a chave: aí a
página abre, mas o assistente gratuito responde `desligado` (quem usar chave própria ou IA no PC já consegue).

**Variáveis** (todas opcionais, menos a chave):

| Variável | Padrão | O quê |
|---|---|---|
| `OPENROUTER_API_KEY` | (vazia = desligado) | a chave do OpenRouter |
| `IA_LANCADO` | (vazia = em breve) | `1` lança o assistente: o launcher troca o "em breve" pelo chat (sem isso o chat responde 503 `em_breve`) |
| `IA_DESLIGADO` | | `1` desliga o assistente na hora (o launcher recebe 503 `desligado`) |
| `IA_MODELOS` | ver abaixo | modelos em ordem, separados por vírgula |
| `IA_LIMITE_HORA` / `IA_LIMITE_DIA` | 20 / 60 | pedidos por PC (código anônimo da instalação) |
| `IA_LIMITE_IP_HORA` / `IA_LIMITE_IP_DIA` | 3× os do PC | pedidos por internet (IP): contra quem inventa códigos de PC |
| `IA_LIMITE_GLOBAL_DIA` | 900 | pedidos por dia para todo mundo (abaixo do limite diário da conta do OpenRouter) |
| `IA_BASE_URL` | `https://openrouter.ai/api/v1` | outro endereço compatível (só para testes) |

Os modelos padrão (em `ia.py`, `MODELOS_PADRAO`): `google/gemma-4-31b-it:free`, `nvidia/nemotron-3.5-super-vl:free`,
`google/gemma-4-26b-a4b-it:free` e, por último, `openrouter/free` (o OpenRouter escolhe um gratuito). Saíram da lista de
modelos gratuitos com ferramentas do OpenRouter em 12/12/2026, mas os gratuitos mudam sempre: **confira em
openrouter.ai/models?q=free** (filtro "Tools") e troque pelo `IA_MODELOS` se algum sumir.

Os limites contam só os pedidos que chegam ao provedor e ficam em `DATA_DIR/ia-contas.json` (o deploy não zera). O
dia vira à meia-noite de Brasília. Cada pedido vai com `max_tokens` 1200 e `temperature` 0.3.

**Contra abuso** (sem isso seria um repasse de IA grátis para qualquer coisa): o servidor põe a própria instrução na
frente da conversa (só suporte do Launcher do Rafa e dos ports de GTA VI no PC; recusa o resto com educação), a do
launcher vai em seguida cortada em 16 KB, e o pedido precisa do código do PC. Pedido até 96 KB, 40 mensagens, 24 KB
por mensagem e 24 ferramentas; no máximo 8 pedidos ao provedor ao mesmo tempo; até 60 s por modelo e 100 s no total.

**Privacidade:** a conversa não é guardada nem vai para o log. O log tem só o modelo, o tempo, o resultado e quantas
mensagens e ferramentas. O arquivo das contas guarda o PC e o IP só em hash.

| Pedido | O quê |
|---|---|
| `GET /api/ia/status` | `{"ativo":true,"lancado":true,"modelos":[...],"limite_hora":20,"limite_dia":60}` (`ativo` false sem chave ou com `IA_DESLIGADO=1`; `lancado` true só com `IA_LANCADO=1`) |
| `POST /api/ia/chat` `{"pc":"<8-64 [A-Za-z0-9-]>","launcher":"4.0.3","idioma":"pt","messages":[...],"tools":[...]}` | `{"choices":[{"message":{"role":"assistant","content":...,"tool_calls":[...]},"finish_reason":...}],"model":"...","restante_hora":19,"restante_dia":59}` (`tool_calls` só quando o modelo chama uma ferramenta) |

Erros: `{"erro":"<mensagem para a pessoa>","codigo":...}`: 400 `pedido_invalido`, 413 `grande_demais`, 429 `limite`
(com `"tentar_em"`: segundos), 503 `em_breve` (sem `IA_LANCADO=1`), 503 `desligado`, 502 `provedor` (nenhum modelo respondeu).

## Caixinha para quem é de fora (link de doação)

O PayPal saiu da caixinha em 14/12/2026: o `/doar/ativo` sempre responde `"paypal": false` (o launcher antigo volta
para o Pix) e o `POST /doar/paypal` responde 410. As doações do PayPal que já tinham caído ficam no banco, mas não
entram em nenhum total (meta, sprint, painel): o dinheiro ficou retido lá (`paypal.py` não consulta mais nada).

Para quem é de fora do Brasil, a caixinha mostra um link de doação (Ko-fi, Stripe, Buy Me a Coffee ou o que for), que
abre no navegador; o valor é escolhido na página dele. No Easypanel, nas variáveis do serviço:

- `DOACAO_LINK`: o endereço (só `https://`), por exemplo `https://ko-fi.com/seu-nome`;
- `DOACAO_LINK_NOME` (opcional): o nome no botão, até 24 letras (por exemplo `Ko-fi` vira "DOAR PELO KO-FI").

Com o launcher em português aparece só o Pix; nos outros idiomas, o link (se um deles estiver desligado, vale o
outro). No site, o link vira a aba "De fora do Brasil". Sem `DOACAO_LINK`, quem é de fora vê o Pix, como antes.
Essas doações não entram no total da caixinha (o servidor não fica sabendo delas).

### Cartão em dólar dentro do launcher e do site (Stripe)

Com o Stripe ligado, quem é de fora paga com cartão sem sair do launcher (o formulário do Stripe abre numa janelinha
por cima da caixinha) nem do site (o formulário aparece na própria aba "De fora do Brasil"). O número do cartão vai
direto para o Stripe; o servidor só cria o pagamento e confere se caiu. Essas doações entram no total, em reais.

No Easypanel, nas variáveis do serviço (as chaves ficam só ali, nunca no código):

- `STRIPE_SECRET_KEY`: a chave secreta (`sk_live_...`, ou uma restrita `rk_live_...` com permissão de escrita em
  Checkout Sessions e de leitura em PaymentIntents, Charges e Balance transactions);
- `STRIPE_PUBLISHABLE_KEY`: a chave publicável (`pk_live_...`), a que vai para o navegador;
- `STRIPE_CURRENCY` (opcional, padrão `usd`): a moeda dos valores;
- `STRIPE_BRL_RATE` (opcional, padrão `5.5`): a cotação usada no total só enquanto o Stripe ainda não disse quanto
  caiu em reais (depois vale o valor e o líquido de verdade da transação).

As duas chaves precisam ser do mesmo modo (as duas `live`, ou as duas `test` para testar com o cartão
`4242 4242 4242 4242`). Com o cartão ligado, ele toma o lugar do `DOACAO_LINK` para quem é de fora (o link fica de
reserva para quando as chaves saírem). Valores de 1 a 500; até 8 pagamentos por hora por IP.

| Rota | O que faz |
|---|---|
| `GET /doar/ativo` | também `"cartao": true`, `"cartao_chave": "pk_..."` e `"moeda_cartao": "usd"` |
| `POST /doar/cartao` `{"valor":5}` | cria o pagamento: `{"id":"cs_...","url":".../doar/cartao/pagar?id=cs_...","segredo":"...","valor":5,"moeda":"usd"}` |
| `GET /doar/cartao/pagar?id=cs_...` | a página com o formulário do Stripe (a que o launcher abre) |
| `GET /doar/cartao/volta?session_id=cs_...` | a página de "obrigado" depois do pagamento |
| `GET /doar/status?id=cs_...` | `approved`, `pending` ou `cancelled` (expirou), como no Pix; `/doar/mensagem` também aceita o `cs_...` |

O servidor confere sozinho, a cada 10 minutos, os pagamentos dos últimos 3 dias (quem fechou a janela antes de o
launcher ver o pagamento também entra no total).

## Publicar no Easypanel (uns 5 minutos)

1. No Easypanel, abra um projeto (ou crie um, por exemplo `launcher`) e clique em **+ Service → App**.
   Nome: `online`.
2. Em **Source**, escolha **GitHub**:
   - Owner: `RParagon` · Repository: `Launcher-do-rafa` · Branch: `main`
   - **Build Path:** `/servidor-online`

   (Se o Easypanel ainda não tiver acesso ao GitHub, ele pede para conectar. Outra opção: **Git** com a URL
   `https://github.com/RParagon/Launcher-do-rafa.git`, que é público.)
3. Em **Build**, escolha **Dockerfile** (o arquivo já está nesta pasta). Salve.
4. Em **Domains**, adicione um domínio:
   - pode ser o que o Easypanel gera (`online-launcher.xxxx.easypanel.host`) ou um seu (ex.: `online.seudominio.com`,
     apontando o DNS para a VPS);
   - **Port: `8787`** · HTTPS ligado.
5. Clique em **Deploy**. Quando ficar verde, abra `https://<seu-domínio>/online` no navegador: tem que aparecer
   algo como `{"online":0,"playing":0,...}`.
6. Mande esse endereço (`https://<seu-domínio>`) para pôr no launcher (`OnlineUrl` no `Config.cs`). A próxima versão
   publicada já mostra os online.

Para atualizar o servidor depois de uma mudança aqui: **Deploy** de novo no Easypanel (ou ligue o deploy automático
em **Source → Auto Deploy**, que aí cada merge no `main` já atualiza sozinho).

## Sem Easypanel (systemd)

```bash
sudo cp online.py /opt/online.py
sudo tee /etc/systemd/system/launcher-online.service >/dev/null <<'EOF'
[Unit]
Description=Contador de online do Launcher do Rafa
After=network.target

[Service]
ExecStart=/usr/bin/python3 /opt/online.py --host 127.0.0.1 --port 8787
Restart=always
DynamicUser=yes

[Install]
WantedBy=multi-user.target
EOF
sudo systemctl enable --now launcher-online
```

E um proxy com HTTPS na frente (Caddy: `online.seudominio.com { reverse_proxy 127.0.0.1:8787 }`).

## O que o servidor responde

| Pedido | O quê |
|---|---|
| `POST /ping` `{"id":"<32 hex>","port":"nvidia\|amd\|sixmoon\|coolfox\|foxhound","playing":true}` | "estou aqui"; devolve as contas |
| `POST /bye` `{"id":"<32 hex>"}` | saiu do launcher |
| `GET /online` | `{"online":248,"playing":97,"ports":{"nvidia":{"online":120,"playing":50},...},"peak":310,"stars":172}` |
| `GET /extras` | os extras publicados pelo painel: `{"versao":3,"arquivos":[{"caminho":"pasta/x.dll","tamanho":123,"sha256":"..."}]}` |
| `GET /v/<id>` | a página de um vídeo aprovado para compartilhar (no Discord vira um cartão com a capa, o PC e o vídeo tocando). O endereço do link vem de `PUBLIC_URL`, se definido (ex.: `https://online.seudominio.com`); senão, do domínio do pedido |
| `GET /extras/arquivo/<sha256>` | um arquivo da lista publicada (com Range: o launcher continua um download parado) |
| `GET /stream?id=<32 hex>` | `text/event-stream`: `data: <o mesmo JSON>` a cada mudança (e `: ka` a cada 15 s para manter viva) |

Proteções: cada IP conta no máximo 8 códigos (uma casa com vários PCs passa; inventar códigos para inflar a conta,
não), pedidos com mais de 1 KB são recusados, conexão parada cai em 20 s, no máximo 5000 conexões abertas, e nenhum IP vai para o disco ou para log.

## Espelho da API do GitHub (`GET /github/...`)

A API do GitHub deixa só 60 consultas por hora por IP sem login, e a operadora pode pôr várias casas no mesmo IP.
Quando estoura, o launcher não acha a versão do port ("Sem conexão com o GitHub"). Agora, se a API falhar, o launcher
pergunta aqui: `GET /github/repos/<dono>/<repo>/releases[?per_page=&page=]`, `.../releases/latest`,
`.../releases/tags/<tag>`, `.../commits/<branch>` e `/github/repos/<dono>/<repo>`. A resposta é a mesma da API.

- Uma consulta para todo mundo: guarda a lista de releases por 2 minutos e cada release pela tag por 1 hora, e usa
  ETag (o 304 não gasta a cota). GitHub fora ou no limite: devolve a última guardada.
- Com o `GITHUB_TOKEN` (o mesmo de sempre), 5000 consultas por hora. Sem ele funciona, mas com as 60 do servidor.
- Só leitura e só os repositórios dos ports (lista em `espelho.py`); qualquer outro caminho dá 400. Port novo de
  outro repositório: acrescente em `REPOS` ou na variável `GITHUB_ESPELHO_EXTRA` ("dono/repo,dono/repo").
