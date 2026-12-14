# Site do Launcher do Rafa

Site estático (HTML, CSS e JS puros, sem build) publicado pela Netlify a partir desta pasta. A configuração está no `netlify.toml` da raiz do repositório.

## Publicar na Netlify

1. Na Netlify: **Add new site → Import an existing project → GitHub** e escolha `RParagon/Launcher-do-rafa`.
2. Branch: `main`. Os outros campos já vêm do `netlify.toml` (pasta `site`, sem build).
3. Depois do primeiro deploy, troque o nome do site em **Site configuration → Change site name** (ex.: `launcherdorafa.netlify.app`) ou ligue um domínio próprio.

O build só troca `__SITE_URL__` pelo endereço do site (o link e a imagem que aparecem ao compartilhar no Discord e no WhatsApp). Commits que não mexem em `site/` nem no `netlify.toml` não gastam build.

Atalhos: `/baixar` (o .exe mais novo), `/linux`, `/discord` e `/doar`.

## O que é ao vivo

Sem precisar publicar de novo:

- jogando agora, online e por port: `/online` do servidor do launcher;
- PCs no último mês, a meta e o total da caixinha: `/doar/meta`;
- mural: `/doar/mural`; o Pix usa os mesmos `/doar`, `/doar/status` e `/doar/mensagem` do launcher, e a aba "De fora do Brasil" mostra o formulário do Stripe ali mesmo (`/doar/cartao`, com a `cartao_chave` do `/doar/ativo`; o script do Stripe só carrega quando alguém vai pagar) ou, sem o cartão, abre o `link` do `/doar/ativo` (o PayPal saiu em 14/12/2026);
- "Qual port vai melhor na sua placa?": `/compat?gpu=`;
- estrelas e a versão mais nova: API do GitHub;
- novidades: as 3 últimas versões do `NOVIDADES.md` da `main`.

## O que é à mão

- `data/ports.json`: a lista de ports (nome, autor, tags, texto, cor). Ao entrar ou sair um port do launcher, atualizar aqui (a chave tem que ser a mesma do launcher e do servidor). `group`: `donnie` (o cartão do Donnie), `main` ou `old` (os que começam recolhidos).
- `assets/img/telas/`: capturas do Preview do launcher em 1470x870, convertidas para WebP:
  `dotnet run --project Preview -- <pasta> 1470 870` com `LAUNCHERDORAFA_STATES=library,ready,larpsettings,pccheck,saves,coop,videos,install,pickports`.

## Idiomas

O site abre na língua do navegador (pt, en, es, ru, fa; fa da direita para a esquerda) e tem o seletor no menu. O HTML continua em português: `assets/js/i18n.js` troca cada bloco de texto pelo que está em `i18n/<lingua>.json` (a chave é o texto em português, com as tags). O que não tiver tradução fica em português.

Ao mudar um texto do site (HTML, `t("...")` do `site.js`, `data/ports.json` ou `data/mods.json`):

1. `node tools/site-i18n/extrair.js` (com o Playwright): lista os textos em `tools/site-i18n/strings.json`.
2. Traduza os novos em cada `i18n/<lingua>.json`.
3. `python3 tools/site-i18n/conferir.py`: aponta o que falta e tags ou `{0}` trocados.

## Contagem de visitas

O `site.js` manda para `/site/evento` do servidor a visita (origem, idioma, navegador, sistema), as seções vistas e os cliques (baixar, Discord, GitHub, doar). Sem cookie e sem IP guardado: só um número aleatório no `localStorage` para contar pessoas; Do Not Track desliga. Aparece no painel em **Site**, com os downloads de cada versão lidos do GitHub.
