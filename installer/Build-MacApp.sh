#!/usr/bin/env bash
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repo"
case "${1:-$(uname -m)}" in
    arm64|osx-arm64) runtime=osx-arm64 ;;
    x86_64|osx-x64) runtime=osx-x64 ;;
    *) echo "Usage: bash installer/Build-MacApp.sh [osx-arm64|osx-x64]" >&2; exit 2 ;;
esac

project=src/DocShelf.Desktop/DocShelf.Desktop.csproj
version="$(dotnet msbuild "$project" -nologo -getProperty:Version)"
output="${repo}/artifacts/macos/${runtime}/DocShelf.app"
contents="$output/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources"
dotnet publish "$project" -c Release -r "$runtime" --self-contained true -o "$contents/MacOS"
chmod +x "$contents/MacOS/DocShelf.Desktop"
cp src/DocShelf.Desktop/Assets/DocShelf.icns "$contents/Resources/"
sed "s/@VERSION@/$version/g" installer/DocShelf.Info.plist > "$contents/Info.plist"

if [[ "$(uname -s)" == Darwin ]]; then
    plutil -lint "$contents/Info.plist"
    while IFS= read -r -d '' library; do
        codesign --force --sign - "$library"
    done < <(find "$contents/MacOS" -type f -name '*.dylib' -print0)
    codesign --force --sign - "$output"
fi
printf '%s\n' "$output"
