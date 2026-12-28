#!/usr/bin/env bash
# Downloads Chatterbox es-ES checkpoints (base + es-es) from hf-mirror.net (huggingface.co CDN DNS is blocked here).
set -eu
HERE="$(cd "$(dirname "$0")" && pwd)"
DEST="$HERE/models_chatterbox_es_es"
mkdir -p "$DEST"
fetch() {
  local url="$1"
  local name="$2"
  local out="$DEST/$name"
  if [ -s "$out" ]; then echo "skip $name"; return 0; fi
  echo "get  $name"
  curl -sL --retry 5 --retry-delay 2 "$url" -o "$out"
  ls -l "$out"
}
fetch "https://hf-mirror.net/ResembleAI/chatterbox/resolve/main/ve.pt" "ve.pt"
fetch "https://hf-mirror.net/ResembleAI/chatterbox/resolve/main/grapheme_mtl_merged_expanded_v1.json" "grapheme_mtl_merged_expanded_v1.json"
fetch "https://hf-mirror.net/ResembleAI/chatterbox/resolve/main/conds.pt" "conds.pt"
fetch "https://hf-mirror.net/ResembleAI/Chatterbox-Multilingual-es-es/resolve/main/t3_es_es.safetensors" "t3_es_es.safetensors"
fetch "https://hf-mirror.net/ResembleAI/Chatterbox-Multilingual-es-es/resolve/main/s3gen_v3.pt" "s3gen_v3.pt"
echo "DONE $(du -sh "$DEST")"
