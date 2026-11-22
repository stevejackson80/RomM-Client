#!/usr/bin/env bash
# Checks changed-areas.sh against the kinds of change that matter. CI runs this before it trusts the script.
set -u
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
failed=0

# expect "<client> <web>" <file>...
expect() {
  local want="$1"; shift
  local got
  got="$(printf '%s\n' "$@" | bash "$here/changed-areas.sh" | sed 's/client=//; s/web=//' | tr '\n' ' ' | sed 's/ $//')"
  if [ "$got" != "$want" ]; then
    echo "FAIL: [$*] gave [$got], wanted [$want]"
    failed=1
  fi
}

# Documents and files nobody tests: nothing runs.
expect "false false" docs/TODO.md
expect "false false" README.md CLAUDE.md docs/ROADMAP.md
expect "false false" src/RommClient.Web/README.md
expect "false false" installer/windows/RommClient.iss installer/linux/package.sh
expect "false false" deploy/docker-compose.yml
expect "false false" .github/workflows/release.yml
expect "false false" .github/workflows/runner-check.yml
expect "false false" .gitignore .gitattributes
expect "false false" .claude/launch.json

# The desktop app only.
expect "true false" src/RommFrontend.Core/Emulators/EmulatorCatalog.cs
expect "true false" src/RommFrontend.Desktop/Views/ControllerArt.cs
expect "true false" tests/RommFrontend.Tests/EmulatorListTests.cs
expect "true false" tools/AotSmoke/Program.cs
expect "true false" src/RommFrontend.Core/RommFrontend.Core.csproj

# The website only.
expect "false true" src/RommClient.Web/Components/Pages/Platforms.razor
expect "false true" src/RommClient.Web/wwwroot/app.css
expect "false true" src/RommClient.Api/Program.cs
expect "false true" tests/RommClient.Web.Tests/WebTests.cs

# Shared or unknown: both.
expect "true true" src/RommClient.Contracts/ReportLimits.cs
expect "true true" global.json
expect "true true" RommFrontend.slnx
expect "true true" .github/workflows/ci.yml
expect "true true" .github/scripts/changed-areas.sh
expect "true true" .editorconfig
expect "true true" Directory.Build.props
expect "true true" src/SomethingNew/File.cs

# A mix: each side that is touched, and a document alongside code changes nothing.
expect "true true" src/RommFrontend.Core/A.cs src/RommClient.Web/B.razor
expect "true false" docs/TODO.md src/RommFrontend.Core/A.cs
expect "false true" CLAUDE.md src/RommClient.Web/B.razor
expect "false false" docs/TODO.md README.md

# Windows line endings do not matter.
got="$(printf 'docs/TODO.md\r\n' | bash "$here/changed-areas.sh" | tr '\n' ' ')"
[ "$got" = "client=false web=false " ] || { echo "FAIL: a line ending changed the answer: [$got]"; failed=1; }

# An empty list is nothing changed.
got="$(printf '' | bash "$here/changed-areas.sh" | tr '\n' ' ')"
[ "$got" = "client=false web=false " ] || { echo "FAIL: nothing listed gave [$got]"; failed=1; }

if [ "$failed" -eq 0 ]; then echo "changed-areas.sh: all cases pass"; fi
exit "$failed"
