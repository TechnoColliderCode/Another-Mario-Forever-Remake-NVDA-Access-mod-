#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/src/AmfrAccess"
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -p:DebugType=none -p:DebugSymbols=false -o ../../dist/win-x64
echo "Done: dist/win-x64/AmfrAccess.exe"
