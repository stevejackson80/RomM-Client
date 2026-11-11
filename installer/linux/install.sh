#!/usr/bin/env bash
# Installer for RomM Client on Linux (including SteamOS / Steam Deck desktop mode).
# Needs no root: everything goes under your home folder, so it also works where the system folders are read-only (SteamOS).
#
#   ./install.sh                  normal install: program in ~/.local/opt/RomM-Client, a menu entry, and your data
#                                 (settings, library, games, saves) in ~/.local/share/RomM-Client
#   ./install.sh --portable [DIR] one folder (default ~/Games/RomM-Client) holds the program and a "data" folder; no menu
#                                 entry, nothing outside it is touched. Delete the folder to remove it
#   ./install.sh --uninstall      removes a normal install (asks before deleting your data)
set -euo pipefail

APP_NAME="RomM Client"
SRC="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PAYLOAD="$SRC/app"
DATA_HOME="${XDG_DATA_HOME:-$HOME/.local/share}"
INSTALL_DIR="$HOME/.local/opt/RomM-Client"
DESKTOP_FILE="$DATA_HOME/applications/romm-client.desktop"
USER_DATA="$DATA_HOME/RomM-Client"

say() { printf '%s\n' "$*"; }
die() { printf 'Error: %s\n' "$*" >&2; exit 1; }

refresh_menus() {
  command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$DATA_HOME/applications" >/dev/null 2>&1 || true
  command -v kbuildsycoca6 >/dev/null 2>&1 && kbuildsycoca6 >/dev/null 2>&1 || true
}

uninstall() {
  [ -d "$INSTALL_DIR" ] || say "No normal install found in $INSTALL_DIR."
  rm -rf "$INSTALL_DIR"
  rm -f "$DESKTOP_FILE"
  refresh_menus
  say "$APP_NAME was removed."
  if [ -d "$USER_DATA" ]; then
    local answer="n"
    if [ -t 0 ]; then
      read -r -p "Also delete your settings, library, downloaded games, saves and emulators in $USER_DATA ? [y/N] " answer || answer="n"
    fi
    case "$answer" in
      y|Y|yes|YES) rm -rf "$USER_DATA"; say "Your data was deleted." ;;
      *) say "Your data was kept in $USER_DATA." ;;
    esac
  fi
}

install_normal() {
  rm -rf "$INSTALL_DIR"
  mkdir -p "$INSTALL_DIR" "$(dirname "$DESKTOP_FILE")"
  cp -a "$PAYLOAD/." "$INSTALL_DIR/"
  chmod +x "$INSTALL_DIR/RommFrontend"
  # Tells the app to keep its data in ~/.local/share/RomM-Client instead of next to the program.
  printf 'Written by the installer: this copy keeps its data in %s.\n' "$USER_DATA" > "$INSTALL_DIR/installed.marker"
  [ -f "$SRC/romm-client.png" ] && cp "$SRC/romm-client.png" "$INSTALL_DIR/romm-client.png"
  cp "$SRC/install.sh" "$INSTALL_DIR/install.sh"
  cat > "$DESKTOP_FILE" <<EOF
[Desktop Entry]
Type=Application
Name=$APP_NAME
Comment=Fullscreen, controller-friendly client for your RomM server
Exec="$INSTALL_DIR/RommFrontend"
Path=$INSTALL_DIR
Icon=$INSTALL_DIR/romm-client.png
Terminal=false
Categories=Game;Emulator;
EOF
  chmod +x "$DESKTOP_FILE"
  refresh_menus
  say "$APP_NAME is installed."
  say "  Program: $INSTALL_DIR"
  say "  Data:    $USER_DATA"
  say "Start it from the applications menu (Games), or run: $INSTALL_DIR/RommFrontend"
  if [ -d /home/deck ] || grep -qi steamos /etc/os-release 2>/dev/null; then
    say ""
    say "Steam Deck: in desktop mode, right-click \"$APP_NAME\" in the menu and choose \"Add to Steam\" to start it from Game Mode."
  fi
  say "To remove it later: $INSTALL_DIR/install.sh --uninstall"
}

install_portable() {
  local dir="${1:-$HOME/Games/RomM-Client}"
  mkdir -p "$dir"
  cp -a "$PAYLOAD/." "$dir/"
  chmod +x "$dir/RommFrontend"
  rm -f "$dir/installed.marker"   # no marker: the app keeps its data in ./data next to the program
  say "$APP_NAME is installed in $dir (portable: its data goes in $dir/data)."
  say "Start it with: $dir/RommFrontend"
  say "To remove it, delete that folder."
}

case "${1:-}" in
  "" ) [ -d "$PAYLOAD" ] || die "The program files are missing: run this script from the extracted folder."; install_normal ;;
  --portable) [ -d "$PAYLOAD" ] || die "The program files are missing: run this script from the extracted folder."; install_portable "${2:-}" ;;
  --uninstall) uninstall ;;
  -h|--help) sed -n '2,11p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//' ;;
  *) die "Unknown option: $1 (use --help)" ;;
esac
