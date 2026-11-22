#!/usr/bin/env bash
# Reads the paths of the files a change touched (one per line, on standard input) and says which parts of the repository CI has to check:
#
#   client=true|false   the desktop app: its core library, the app, their tests, the tools, the native builds
#   web=true|false      the website and the reports service, and their tests
#
# A file nobody builds or tests (documents, the installer scripts, the release workflows) is neither. A file of the desktop app is
# `client`, a file of the website is `web`, and anything else (the shared contracts, the solution, the SDK version, this workflow, a file
# this script has never heard of) is both, so that a mistake here runs too much and never too little.
# Run by hand to try it: printf 'docs/TODO.md\n' | bash .github/scripts/changed-areas.sh
set -u

client=false
web=false

while IFS= read -r file; do
  file="${file%$'\r'}"
  [ -z "$file" ] && continue
  case "$file" in
    # Nothing here is built or tested by this workflow.
    *.md|docs/*|.claude/*|LICENSE*|.gitignore|.gitattributes|installer/*|deploy/*|\
    .github/workflows/release.yml|.github/workflows/update-list.yml|.github/workflows/emulator-sources.yml|\
    .github/workflows/artifact-retention.yml|.github/workflows/runner-check.yml|.github/dependabot.yml|.github/ISSUE_TEMPLATE/*)
      ;;
    # The website and the reports service (RommClient.Contracts is shared, so it is not here).
    src/RommClient.Web/*|src/RommClient.Api/*|src/RommClient.AppHost/*|src/RommClient.ServiceDefaults/*|tests/RommClient.*)
      web=true
      ;;
    # The desktop app.
    src/RommFrontend.*|tests/RommFrontend.*|tools/*)
      client=true
      ;;
    # Shared, or not known: check both.
    *)
      client=true
      web=true
      ;;
  esac
done

echo "client=$client"
echo "web=$web"
