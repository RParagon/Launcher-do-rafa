#!/bin/bash
# Normaliza o áudio dos vídeos de saida/ para -14 LUFS (YouTube/Instagram/TikTok), pico -1,5 dBTP, em duas passadas.
# O vídeo é copiado sem recompressão. Resultado em final/.
set -e
cd "$(dirname "$0")/.."
mkdir -p final
for f in saida/*.mp4; do
  out="final/$(basename "$f")"
  [ "$out" -nt "$f" ] && continue
  m=$(ffmpeg -hide_banner -i "$f" -af loudnorm=I=-14:TP=-1.5:LRA=11:print_format=json -f null - 2>&1 | sed -n '/^{/,/^}/p')
  g() { echo "$m" | python3 -c "import json,sys;print(json.load(sys.stdin)['$1'])"; }
  ffmpeg -v error -y -i "$f" -c:v copy -af "loudnorm=I=-14:TP=-1.5:LRA=11:measured_I=$(g input_i):measured_TP=$(g input_tp):measured_LRA=$(g input_lra):measured_thresh=$(g input_thresh):offset=$(g target_offset):linear=true,aresample=48000" -c:a aac -b:a 256k -movflags +faststart "$out"
  echo "$out: $(ffmpeg -nostats -i "$out" -af ebur128 -f null - 2>&1 | grep -E '^\s+I:' | tail -1)"
done
