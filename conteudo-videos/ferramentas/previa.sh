#!/bin/bash
# uso: previa.sh <composição> <saída.jpg> quadro1 quadro2 ...  (um quadro por cena, lado a lado)
set -e
cd "$(dirname "$0")/../estudio"
comp=$1; out=$2; shift 2
tmp=$(mktemp -d); i=0; ins=()
for fr in "$@"; do
  npx remotion still src/index.ts "$comp" "$tmp/$i.jpg" --frame="$fr" --scale=0.33 >/dev/null 2>&1 || echo "falhou quadro $fr"
  ins+=(-i "$tmp/$i.jpg"); i=$((i+1))
done
ffmpeg -v error -y "${ins[@]}" -filter_complex "hstack=inputs=$i" "$out"
rm -rf "$tmp"
