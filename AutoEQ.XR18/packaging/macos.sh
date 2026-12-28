#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
case "$(uname -m)" in
  arm64) rid=osx-arm64 ;;
  x86_64) rid=osx-x64 ;;
  *) exit 2 ;;
esac
mkdir -p bin
stage="$(mktemp -d "$PWD/bin/pkg.XXXXXX")"
app="$stage/SoundMan AI.app"
mkdir -p "$app/Contents/MacOS"
dotnet publish src/AutoEQ.App -c Release -r "$rid" --self-contained true -o "$app/Contents/MacOS"
cp src/AutoEQ.App/Info.plist "$app/Contents/Info.plist"
test -x "$app/Contents/MacOS/AutoEQ.App"
test -f "$app/Contents/MacOS/libAutoEQCapture.dylib"
test -d "$app/Contents/MacOS/Yamnet"
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"
pkgbuild --component "$app" --install-location /Applications \
  --identifier local.soundman.autoeq.xr18 --version 0.83.0 "bin/SoundManAI-0.83.0-$rid.pkg"
