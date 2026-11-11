#!/usr/bin/env bash
# Builds the Linux download: RommClient-<version>-linux-x64.tar.gz holding install.sh, the icon and the native app.
#   package.sh <folder with the native build> <version> <output folder>
set -euo pipefail

BUILD="$1"; VERSION="$2"; OUT="$3"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
NAME="RomM-Client-$VERSION-linux-x64"

STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
mkdir -p "$STAGE/$NAME/app" "$OUT"
cp -a "$BUILD/." "$STAGE/$NAME/app/"
rm -f "$STAGE/$NAME/app/"*.pdb "$STAGE/$NAME/app/"*.dbg
cp "$HERE/install.sh" "$STAGE/$NAME/install.sh"
cp "$ROOT/src/RommFrontend.Desktop/Assets/app-1024.png" "$STAGE/$NAME/romm-client.png"
chmod +x "$STAGE/$NAME/install.sh" "$STAGE/$NAME/app/RommFrontend"

tar -C "$STAGE" -czf "$OUT/$NAME.tar.gz" "$NAME"
echo "$OUT/$NAME.tar.gz"
