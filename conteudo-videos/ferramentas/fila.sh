#!/bin/bash
# renderiza as composições em sequência: fila.sh id:arquivo id:arquivo ...
cd "$(dirname "$0")/../estudio"
while pgrep -f "remotion render" >/dev/null; do sleep 10; done
for par in "$@"; do
  id=${par%%:*}; arq=${par#*:}
  npx remotion render src/index.ts "$id" "../saida/$arq" --codec=h264 --crf=18 --audio-bitrate=256k > "${TMPDIR:-/tmp}/render-$id.log" 2>&1 && echo "ok $id" || echo "FALHOU $id"
done
