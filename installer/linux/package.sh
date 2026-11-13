#!/usr/bin/env bash
# Builds the Linux download: RomM-Client-<version>-x86_64.AppImage, a single file that runs on its own (no install step).
#   package.sh <folder with the native build> <version> <output folder>
# The app keeps its data in ~/.local/share/RomM-Client (the "installed.marker" file inside the AppImage says so), because the
# AppImage itself is read-only while it runs. Needs appimagetool; it is downloaded (and checked) when not already installed.
set -euo pipefail

BUILD="$1"; VERSION="$2"; OUT="$3"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
NAME="RomM-Client-$VERSION-x86_64.AppImage"

TOOL_VERSION="1.9.1"
TOOL_SHA256="ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0"

STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
APPDIR="$STAGE/RomM-Client.AppDir"
mkdir -p "$APPDIR/usr/bin" "$OUT"

cp -a "$BUILD/." "$APPDIR/usr/bin/"
rm -f "$APPDIR/usr/bin/"*.pdb "$APPDIR/usr/bin/"*.dbg
chmod +x "$APPDIR/usr/bin/RommFrontend"
printf 'Written by the AppImage build: this copy keeps its data in ~/.local/share/RomM-Client.\n' > "$APPDIR/usr/bin/installed.marker"

cp "$ROOT/src/RommFrontend.Desktop/Assets/app-1024.png" "$APPDIR/romm-client.png"
cp "$APPDIR/romm-client.png" "$APPDIR/.DirIcon"
cat > "$APPDIR/romm-client.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=RomM Client
Comment=Fullscreen, controller-friendly client for your RomM server
Exec=RommFrontend
Icon=romm-client
Terminal=false
Categories=Game;Emulator;
DESKTOP
cat > "$APPDIR/AppRun" <<'APPRUN'
#!/bin/sh
HERE="$(dirname "$(readlink -f "$0")")"
exec "$HERE/usr/bin/RommFrontend" "$@"
APPRUN
chmod +x "$APPDIR/AppRun"

TOOL="$(command -v appimagetool || true)"
if [ -z "$TOOL" ]; then
  TOOL="$STAGE/appimagetool"
  curl -fsSL -o "$TOOL" "https://github.com/AppImage/appimagetool/releases/download/$TOOL_VERSION/appimagetool-x86_64.AppImage"
  echo "$TOOL_SHA256  $TOOL" | sha256sum -c - >/dev/null || { echo "appimagetool download does not match the expected checksum" >&2; exit 1; }
  chmod +x "$TOOL"
fi

# --appimage-extract-and-run: no FUSE needed (build machines often lack it).
ARCH=x86_64 "$TOOL" --appimage-extract-and-run --no-appstream "$APPDIR" "$OUT/$NAME" >&2
chmod +x "$OUT/$NAME"
echo "$OUT/$NAME"
