#!/usr/bin/env bash
# Põe o larp-leve.zip e o larp-leve.json nas 2 versões mais novas de cada prefixo que ainda não têm.
#   publicar_leve.sh <prefixo> <parte do nome do pacote completo> [<prefixo> <parte do nome> ...]
# Uma falha aqui só deixa a versão sem o pacote leve: o launcher baixa o completo.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
failed=0
while [ $# -ge 2 ]; do
  prefix="$1" part="$2"; shift 2
  tags=$(gh release list -R "$GITHUB_REPOSITORY" --limit 1000 --json tagName \
    -q ".[] | select(.tagName | startswith(\"$prefix\")) | .tagName" | sort -V -r | head -n 2)
  for tag in $tags; do
    names=$(gh release view "$tag" -R "$GITHUB_REPOSITORY" --json assets -q '.assets[].name')
    if grep -qx 'larp-leve.json' <<< "$names" && grep -qx 'larp-leve.zip' <<< "$names"; then echo "$tag: já tem o pacote leve."; continue; fi
    full=$(grep -F -- "$part" <<< "$names" | head -n 1 || true)
    if [ -z "$full" ]; then echo "$tag: sem o pacote completo ($part)."; continue; fi
    work=$(mktemp -d); mkdir "$work/out"
    if gh release download "$tag" -R "$GITHUB_REPOSITORY" -p "$full" -D "$work" \
       && python3 -I "$here/pacote_leve.py" "$work/$full" "$work/out" \
       && gh release upload "$tag" "$work/out/larp-leve.zip" -R "$GITHUB_REPOSITORY" --clobber \
       && gh release upload "$tag" "$work/out/larp-leve.json" -R "$GITHUB_REPOSITORY" --clobber; then
      echo "$tag: pacote leve de $(stat -c %s "$work/out/larp-leve.zip") bytes (o completo tem $(stat -c %s "$work/$full"))."
    else
      echo "::warning::O pacote leve de $tag falhou"; failed=1
    fi
    rm -rf "$work"
  done
done
exit $failed
