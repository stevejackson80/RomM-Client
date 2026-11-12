#!/usr/bin/env bash
# Dev check (run inside Linux with a display): for each platform, install the emulator the way the app does, start it on an
# empty game file, ask it to close, then report what it wrote outside its install (it must not touch the real home).
#   run_all.sh <repo copy> <platforms...>
export DISPLAY=:0
# a persistent folder, not /tmp: RPCS3 refuses to run from a temporary location
export SMOKE_ROOT="${SMOKE_ROOT:-/root/romm-smoke}"
REPO="$1"; shift
cd "$REPO"
dotnet build tools/LinuxPlaySmoke -c Release -v q 2>&1 | grep -E "error|Warn|Error" | head -3
DLL="$REPO/tools/LinuxPlaySmoke/bin/Release/net10.0/LinuxPlaySmoke.dll"
head -c 4096 /dev/zero > /root/fake.bin
for p in "$@"; do
  echo "=================== $p"
  FH="/root/fakehome_$p"; rm -rf "$FH"; mkdir -p "$FH"
  rm -rf "$SMOKE_ROOT"
  HOME="$FH" dotnet "$DLL" "$p" /root/fake.bin 15 2>&1 | tail -14
  echo "--- files written under the (fake) real home:"; find "$FH" -mindepth 1 | head -8
  echo "--- install dir top level:"; ls -A "$SMOKE_ROOT"/emulators/* 2>/dev/null | head -14
  pkill -9 -x AppRun 2>/dev/null; sleep 1
done
