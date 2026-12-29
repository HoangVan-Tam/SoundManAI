#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
if [[ -x ../.dotnet/dotnet ]]; then
  export DOTNET_ROOT="$(cd ../.dotnet && pwd)"
  export DOTNET_CLI_HOME="$DOTNET_ROOT"
  export PATH="$DOTNET_ROOT:$PATH"
fi
app="$PWD/bin/SoundMan AI 1.1.1.app"
dotnet build src/AutoEQ.App -c Release --no-restore -m:1 -p:UseSharedCompilation=false
mkdir -p "$app/Contents/MacOS"
cp src/AutoEQ.App/Info.plist "$app/Contents/"
mkdir -p "$app/Contents/Resources"
for file in src/AutoEQ.App/bin/Release/net10.0/*; do
  base="$(basename "$file")"
  case "$base" in
    runtimes)
       mkdir -p "$app/Contents/Resources/runtimes"
       ditto "$file/osx" "$app/Contents/Resources/runtimes/osx"
       ditto "$file/osx-$(uname -m | sed 's/x86_64/x64/')" "$app/Contents/Resources/runtimes/osx-$(uname -m | sed 's/x86_64/x64/')"
       arch="$(uname -m | sed 's/x86_64/x64/')"
       ditto "$file/macos-$arch" "$app/Contents/Resources/runtimes/macos-$arch"
       ln -sfn ../Resources/runtimes "$app/Contents/MacOS/runtimes" ;;
    AutoEQ.App|*.dylib) cp "$file" "$app/Contents/MacOS/" ;;
    *) ditto "$file" "$app/Contents/Resources/$base"
       ln -sfn "../Resources/$base" "$app/Contents/MacOS/$base" ;;
  esac
done
ln -sfn ../MacOS/libAutoEQCapture.dylib "$app/Contents/Resources/libAutoEQCapture.dylib"
codesign --force --sign - "$app"
case "${1:-}" in
  --build-only) ;;
  --bench-read) exec "$app/Contents/MacOS/AutoEQ.App" "$@" ;;
  "") exec open "$app" ;;
  *) exec open "$app" --args "$@" ;;
esac
