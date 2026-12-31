#!/bin/bash
# Usage: macos-bundle.sh <self-contained publish directory> <destination.app>
set -euo pipefail
src="${1:?missing publish directory}"
app="${2:?missing .app destination}"
test -x "$src/osuld"
if [[ -e "$app" ]]; then echo "Destination already exists: $app" >&2; exit 1; fi
dir="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$src/." "$app/Contents/MacOS/"
cp "$dir/macOS.plist" "$app/Contents/Info.plist"
icons=$(mktemp -d)
trap 'rm -rf "$icons"' EXIT
mkdir "$icons/osuld.iconset"
for size in 16 32 128 256 512; do
  for scale in 1 2; do
    suffix=""
    if [[ $scale == 2 ]]; then suffix="@2x"; fi
    sips -Z $((size * scale)) "$dir/../../osu!stream/icon@1024.png" --out "$icons/osuld.iconset/icon_${size}x${size}${suffix}.png" >/dev/null
  done
done
iconutil -c icns "$icons/osuld.iconset" -o "$app/Contents/Resources/osuld.icns"
codesign --force --deep --sign - "$app"
codesign --verify --deep "$app"
