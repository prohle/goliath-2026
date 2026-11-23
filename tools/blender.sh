#!/usr/bin/env bash
# Run a repo Blender script headless on the Windows Blender 5.3 (RTX GPU) from WSL.
#   tools/blender.sh blender/build_creatures.py -- --ids 11-20
set -uo pipefail
cd "$(dirname "$0")/.." || exit 1
BLENDER="/mnt/c/Program Files/Blender Foundation/Blender 5.3/blender.exe"
SCRIPT="$(wslpath -w "$PWD/$1")"
shift
exec "$BLENDER" -b --python-exit-code 1 --python "$SCRIPT" "$@"
