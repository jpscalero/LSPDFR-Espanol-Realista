#!/usr/bin/env bash
# Creates the two isolated Python 3.12 venvs for voice bank v2 (CUDA 12.8 wheels for RTX 5060 sm_120).
set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
PY="/c/Users/jpsca/AppData/Local/Programs/Python/Python312/python"
export HF_HOME="$HERE/hf_cache"
export PIP_DISABLE_PIP_VERSION_CHECK=1

echo "=== [1/4] venv qwen ==="
"$PY" -m venv "$HERE/.venv_qwen"
"$HERE/.venv_qwen/Scripts/python.exe" -m pip install --upgrade pip
"$HERE/.venv_qwen/Scripts/python.exe" -m pip install torch torchaudio --index-url https://download.pytorch.org/whl/cu128
echo "QWEN_TORCH_RC=$?"
"$HERE/.venv_qwen/Scripts/python.exe" -m pip install qwen-tts soundfile numpy scipy
echo "QWEN_PKGS_RC=$?"

echo "=== [2/4] venv chatterbox ==="
"$PY" -m venv "$HERE/.venv_chatterbox"
"$HERE/.venv_chatterbox/Scripts/python.exe" -m pip install --upgrade pip
"$HERE/.venv_chatterbox/Scripts/python.exe" -m pip install torch torchaudio --index-url https://download.pytorch.org/whl/cu128
echo "CB_TORCH_RC=$?"
"$HERE/.venv_chatterbox/Scripts/python.exe" -m pip install chatterbox-tts huggingface_hub soundfile numpy scipy
echo "CB_PKGS_RC=$?"

echo "=== [3/4] versions ==="
"$HERE/.venv_qwen/Scripts/python.exe" -c "import torch, torchaudio; print('qwen torch', torch.__version__, 'cuda', torch.cuda.is_available(), torch.cuda.get_device_name(0) if torch.cuda.is_available() else '')"
"$HERE/.venv_chatterbox/Scripts/python.exe" -c "import torch, torchaudio; print('cb torch', torch.__version__, 'cuda', torch.cuda.is_available(), torch.cuda.get_device_name(0) if torch.cuda.is_available() else '')"
echo "=== [4/4] DONE ==="
