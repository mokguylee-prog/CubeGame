#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT="$ROOT_DIR/CubeGame.Avalonia/CubeGame.Avalonia.csproj"

# The user-local SDK allows macOS installations with only .NET 10 globally.
if [[ -x "$HOME/.local/share/dotnet9/dotnet" ]]; then
    export DOTNET_ROOT="$HOME/.local/share/dotnet9"
    export PATH="$DOTNET_ROOT:$PATH"
fi

cd "$ROOT_DIR"

python3 scripts/build-version.py prepare

echo "Building CubeGame.Avalonia..."
dotnet build "$PROJECT" /property:GenerateFullPaths=true /consoleloggerparameters:NoSummary

python3 scripts/build-version.py commit

echo "Launching CubeGame.app..."
open -n "$ROOT_DIR/CubeGame.app"
