#!/usr/bin/env bash
set -euo pipefail
ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if [[ ! -x "$ROOT_DIR/.ai-venv/bin/python" ]]; then
    PYTHON_BIN="${CUBEGAME_SETUP_PYTHON:-}"
    if [[ -z "$PYTHON_BIN" ]]; then
        for candidate in python3.13 python3.12 python3.11; do
            if command -v "$candidate" >/dev/null 2>&1; then
                PYTHON_BIN="$(command -v "$candidate")"
                break
            fi
        done
    fi
    if [[ -z "$PYTHON_BIN" ]]; then
        echo "Python 3.11–3.13을 설치한 후 다시 실행하세요." >&2
        exit 1
    fi
    "$PYTHON_BIN" -m venv "$ROOT_DIR/.ai-venv"
fi
"$ROOT_DIR/.ai-venv/bin/python" -m pip install -r "$ROOT_DIR/ai/requirements.txt"
"$ROOT_DIR/.ai-venv/bin/python" "$ROOT_DIR/ai/prepare_model.py"
echo "AlphaCube local model is ready."
