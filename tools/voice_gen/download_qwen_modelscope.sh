#!/usr/bin/env bash
# Downloads Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign from ModelScope (hf.co CDN is DNS-blocked here).
set -eu
HERE="$(cd "$(dirname "$0")" && pwd)"
DEST="$HERE/models_qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign"
mkdir -p "$DEST/speech_tokenizer"
BASE="https://www.modelscope.cn/api/v1/models/Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign/repo?Revision=master&FilePath="
fetch() {
  local rel="$1"
  local out="$DEST/$rel"
  mkdir -p "$(dirname "$out")"
  if [ -s "$out" ]; then echo "skip $rel"; return 0; fi
  echo "get  $rel"
  curl -sL --retry 5 --retry-delay 2 "$BASE$rel" -o "$out"
  ls -l "$out"
}
for f in config.json configuration.json generation_config.json merges.txt model.safetensors preprocessor_config.json tokenizer_config.json vocab.json; do
  fetch "$f"
done
for f in speech_tokenizer/config.json speech_tokenizer/configuration.json speech_tokenizer/model.safetensors speech_tokenizer/preprocessor_config.json; do
  fetch "$f"
done
echo "DONE $(du -sh "$DEST")"
