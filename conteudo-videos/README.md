# Conteúdo em vídeo do Launcher do Rafa

Seis vídeos verticais (1080×1920, 30 fps, para Shorts, Reels e TikTok) feitos de ponta a ponta por código, com dados reais do painel
e gravações reais enviadas pelos jogadores. Nenhuma cena do jogo é gerada por IA: a IA faz roteiro, narração, legenda e montagem.

| # | Vídeo | Duração | Do que é feito |
|---|---|---|---|
| 1 | Boletim dos Ports | ~60 s | boletim das últimas 24 h + 30 dias do painel |
| 2 | Tem RTX 4060? | ~57 s | FPS médio por port na RTX 4060 (pódio) + 2 gravações de jogadores com 4060 |
| 3 | Vocês pediram | ~61 s | 3 recados reais do mural → o que aconteceu depois |
| 4 | Autópsia de um crash | ~56 s | a linha de log real do Old Wolf, o aviso e o botão do launcher, erros conhecidos e o "fechou cedo" |
| 5 | Árvore dos ports | ~53 s | linhagem VIctory / larp / VODKA |
| 6 | Mesma placa, três ports | ~45 s | 3 jogadores com RTX 3060 lado a lado + média de todos |

Os vídeos prontos para postar ficam em `final/` (áudio a -14 LUFS). `saida/` tem o render direto.
`final/`, `saida/`, `brutos/`, `dados/`, os clipes e os áudios gerados **não vão para o git**: têm gravações de terceiros e dados do painel.

## Como refazer (ex.: boletim da semana que vem)

```bash
# 1. dados do painel (servidor-online): resumo, boletim, mural, vídeos
H=https://automate-online.hr91bv.easypanel.host
for p in resumo videos ranking mural boletim; do curl -s "$H/api/$p" -o dados/$p.json; done
# 2. números que aparecem na tela (estudio/src/dados/painel.json)
python3 ferramentas/dados.py
# 3. roteiro: edite ferramentas/roteiros.json ([mostrado|falado] = o que a legenda mostra | como a voz fala)
python ferramentas/narrar.py boletim          # precisa de: pip install edge-tts
python ferramentas/trilha.py estudio/public/audio/trilha-boletim.wav 61 104 45 pulso   # numpy + scipy
# 4. render e masterização
cd estudio && npm install && npx remotion render src/index.ts boletim ../saida/01-boletim-dos-ports.mp4 --codec=h264 --crf=18
cd .. && ferramentas/masterizar.sh
```

Para ver e ajustar ao vivo: `cd estudio && npx remotion studio`.

- Gravações dos jogadores: `GET /api/videos/arquivo?id=` (painel) → `brutos/<id>.mp4`; o estúdio usa cópias 720p em `estudio/public/clips/`
  (`ffmpeg -i brutos/ID.mp4 -vf "scale=1280:720:force_original_aspect_ratio=decrease,pad=1280:720:(ow-iw)/2:(oh-ih)/2,fps=30" -c:v libx264 -crf 20 -g 15 -c:a aac estudio/public/clips/ID.mp4`).
- Voz: edge-tts, `pt-BR-AntonioNeural`. Trilha: sintetizada em `ferramentas/trilha.py` (sem samples de terceiros).
- Visual: `estudio/src/tema.ts` (cores do launcher, Inter / Inter Display / JetBrains Mono) e `estudio/src/comp/base.tsx`
  (legenda karaokê, contadores, barras, crédito de quem gravou, moldura, encerramento).

## Cuidados que os vídeos seguem

- **Só FPS entre ports, nunca % de quedas**: cada port escreve a queda de um jeito no log, então o "caiu" não se compara entre eles.
- **Gameplay sempre real e com crédito** (nick, placa, versão e FPS da gravação). Quando a imagem não é da placa do vídeo, a tela diz.
- **Sem o nome nem a capa do jogo**; o link é o do site, não de download direto.
