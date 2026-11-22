#!/usr/bin/env bash
# Installs the software a Debian build machine needs for this repository's CI and release jobs.
#
#   sudo bash install-linux.sh [--runner-user NAME] [--check]
#
# Installs, when they are not already there:
#   - clang, the C library headers and zlib headers (native AOT builds), and make
#   - git, curl, jq, unzip, xz-utils, tar (the jobs and the AppImage script use them)
#   - the GitHub CLI (gh), from GitHub's own package repository (the release jobs use it)
#   - the libraries the GitHub Actions runner itself needs (ICU, OpenSSL, Kerberos)
#   - fontconfig, a font, and the audio, udev and X11 libraries the headless UI tests and the sound and controller checks load
#   - the QEMU guest agent, so that Unraid can shut the machine down cleanly and see its address
#
# It does not install the .NET SDK (actions/setup-dotnet installs the version global.json asks for on every run) or the
# GitHub Actions runners (each is set up by hand with its own folder; see the README, "The build machines").
# It can be run again: what is already installed is left alone.
#
#   --runner-user NAME   also create the user NAME (no password, no sudo) to own the runners. The runner refuses to run as root.
#   --check              only report what is installed and what is missing; change nothing and need no root.
set -euo pipefail

CHECK_ONLY=0
RUNNER_USER=""

while [ $# -gt 0 ]; do
  case "$1" in
    --check) CHECK_ONLY=1 ;;
    --runner-user) RUNNER_USER="${2:?--runner-user needs a name}"; shift ;;
    -h|--help) sed -n '2,19p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "Unknown option: $1 (try --help)" >&2; exit 2 ;;
  esac
  shift
done

say() { printf '\n== %s\n' "$*"; }
warn() { printf 'WARNING: %s\n' "$*" >&2; }

if [ "$CHECK_ONLY" -eq 0 ] && [ "$(id -u)" -ne 0 ]; then
  echo "Run this as root (sudo bash $0), or use --check to just see what is installed." >&2
  exit 1
fi

# shellcheck disable=SC1091
. /etc/os-release
echo "Build machine: $(hostname), ${PRETTY_NAME:-unknown system}, $(nproc) CPUs, $(awk '/MemTotal/ {printf "%.0f", $2/1048576}' /proc/meminfo) GB memory"
if [ "${ID:-}" != "debian" ] && [ "${ID_LIKE:-}" != "debian" ]; then
  warn "Written for Debian; ${PRETTY_NAME:-this system} may need other package names."
fi
[ "$CHECK_ONLY" -eq 1 ] && echo "Check only: nothing will be installed."

export DEBIAN_FRONTEND=noninteractive
missing=()

# The SDL3 library the app bundles needs glibc 2.38 or newer, and the app is built against this machine's glibc. Debian 12 has 2.36, so
# SDL3 cannot load there and the controller check fails: use Debian 13 (2.41) or Ubuntu 24.04 (2.39).
glibc="$(getconf GNU_LIBC_VERSION | awk '{print $2}')"
glibc_old=0
if [ "$(printf '%s\n%s\n' 2.38 "$glibc" | sort -V | head -1)" != "2.38" ]; then
  glibc_old=1
  warn "This system has glibc $glibc. The app's SDL3 library needs 2.38 or newer, so the Linux native build's controller check will fail here. Use Debian 13 (or Ubuntu 24.04), not Debian 12."
  missing+=("glibc 2.38 or newer (this has $glibc)")
fi

installed() { dpkg-query -W -f='${Status}' "$1" 2>/dev/null | grep -q "install ok installed"; }
available() { apt-cache show "$1" >/dev/null 2>&1; }

# The first of the given package names that exists in this release (names changed with Debian 13's 64-bit time_t move).
first_available() { local p; for p in "$@"; do if available "$p"; then echo "$p"; return 0; fi; done; return 1; }

# The newest libicuNN there is (its number changes with each Debian release).
latest_icu() { apt-cache search --names-only '^libicu[0-9]+$' | awk '{print $1}' | sort -V | tail -1; }

if [ "$CHECK_ONLY" -eq 0 ]; then
  say "Package lists"
  apt-get update -y
fi

# --- ordinary packages -------------------------------------------------------------------------------------------------------
say "Build tools, utilities and libraries"
packages=(
  ca-certificates curl git jq unzip xz-utils tar gnupg make
  clang build-essential zlib1g-dev
  libkrb5-3 zlib1g
  fontconfig libfontconfig1 libfreetype6 fonts-dejavu-core
  libudev1 libx11-6 libxext6 libxcursor1 libxi6 libxrandr2 libxkbcommon0
  qemu-guest-agent
)
if [ "$CHECK_ONLY" -eq 0 ]; then
  # These change name between releases: pick the one this release has.
  icu="$(latest_icu)"; [ -n "$icu" ] && packages+=("$icu")
  ssl="$(first_available libssl3t64 libssl3)" && packages+=("$ssl")
  asound="$(first_available libasound2t64 libasound2)" && packages+=("$asound")
else
  icu="$(dpkg-query -W -f='${Package}\n' 'libicu[0-9]*' 2>/dev/null | sort -V | tail -1 || true)"; [ -n "${icu:-}" ] && packages+=("$icu") || missing+=("libicu")
  ssl="$(for p in libssl3t64 libssl3; do installed $p && echo $p && break; done || true)"; [ -n "${ssl:-}" ] && packages+=("$ssl") || missing+=("libssl3")
  asound="$(for p in libasound2t64 libasound2; do installed $p && echo $p && break; done || true)"; [ -n "${asound:-}" ] && packages+=("$asound") || missing+=("libasound2")
fi

to_install=()
for p in "${packages[@]}"; do
  if installed "$p"; then :; else to_install+=("$p"); fi
done
if [ ${#to_install[@]} -eq 0 ]; then
  echo "   all installed"
elif [ "$CHECK_ONLY" -eq 1 ]; then
  echo "   MISSING: ${to_install[*]}"
  missing+=("${to_install[@]}")
else
  echo "   installing: ${to_install[*]}"
  apt-get install -y --no-install-recommends "${to_install[@]}"
fi

# --- the GitHub CLI, from GitHub's own repository ---------------------------------------------------------------------------
say "GitHub CLI (gh)"
if command -v gh >/dev/null 2>&1; then
  echo "   already installed: $(command -v gh)"
elif [ "$CHECK_ONLY" -eq 1 ]; then
  echo "   MISSING"
  missing+=("gh")
else
  install -d -m 0755 /etc/apt/keyrings
  curl -fsSL https://cli.github.com/packages/githubcli-archive-keyring.gpg -o /etc/apt/keyrings/githubcli-archive-keyring.gpg
  chmod go+r /etc/apt/keyrings/githubcli-archive-keyring.gpg
  echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/githubcli-archive-keyring.gpg] https://cli.github.com/packages stable main" \
    > /etc/apt/sources.list.d/github-cli.list
  apt-get update -y
  apt-get install -y gh
fi

# --- the runner's user ------------------------------------------------------------------------------------------------------
if [ -n "$RUNNER_USER" ]; then
  say "Runner user: $RUNNER_USER"
  if id "$RUNNER_USER" >/dev/null 2>&1; then
    echo "   already exists"
  elif [ "$CHECK_ONLY" -eq 1 ]; then
    echo "   MISSING"
    missing+=("user $RUNNER_USER")
  else
    useradd --create-home --shell /bin/bash "$RUNNER_USER"
    echo "   created (no password, no sudo)"
  fi
fi

[ "$CHECK_ONLY" -eq 0 ] && systemctl enable --now qemu-guest-agent >/dev/null 2>&1 || true

# --- /tmp: the AppImage job builds in it, and a memory-backed /tmp has run out of room before ------------------------------------
say "Temporary space"
if [ "$(findmnt -n -o FSTYPE --target /tmp)" = "tmpfs" ]; then
  tmp_gb="$(df -BG --output=size /tmp | tail -1 | tr -dc '0-9')"
  echo "   /tmp is held in memory: ${tmp_gb} GB"
  if [ "${tmp_gb:-0}" -lt 8 ]; then
    warn "/tmp is smaller than 8 GB, and the AppImage job once ran out of space. Make it bigger (a tmpfs size= option in /etc/fstab or a tmp.mount override) or keep /tmp on disk."
  fi
else
  echo "   /tmp is on disk: $(df -h --output=avail /tmp | tail -1 | tr -d ' ') free"
fi

# --- summary -------------------------------------------------------------------------------------------------------------
say "Summary"
row() { printf '%-22s %s\n' "$1" "${2:-NOT FOUND}"; }
row "clang"     "$(command -v clang >/dev/null && clang --version | head -1)"
row "make"      "$(command -v make >/dev/null && make --version | head -1)"
row "zlib headers" "$([ -f /usr/include/zlib.h ] && echo /usr/include/zlib.h)"
row "git"       "$(command -v git >/dev/null && git --version)"
row "curl"      "$(command -v curl >/dev/null && curl --version | head -1 | cut -d' ' -f1-2)"
row "jq"        "$(command -v jq >/dev/null && jq --version)"
row "GitHub CLI" "$(command -v gh >/dev/null && gh --version | head -1)"
row "fontconfig" "$(command -v fc-list >/dev/null && echo "$(fc-list | wc -l) fonts")"
row "glibc"     "$glibc$([ "$glibc_old" -eq 1 ] && echo " (TOO OLD: the app needs 2.38 or newer)")"

if [ "$CHECK_ONLY" -eq 1 ]; then
  if [ ${#missing[@]} -gt 0 ]; then printf '\nMissing: %s\n' "${missing[*]}"; exit 1; fi
  exit 0
fi

if [ "$glibc_old" -eq 1 ]; then
  echo
  warn "Everything is installed, but this system's glibc ($glibc) is too old for the app's SDL3 library. Rebuild the machine on Debian 13."
  exit 1
fi

echo
echo "Next: install the GitHub Actions runners by hand (README, \"The build machines\"), each as ${RUNNER_USER:-a normal user (not root)} in its own folder."
