---
name: qa
description: Run the same checks CI runs (warnings-as-errors build, per-project tests, native AOT publish) plus security checks (vulnerable packages, secrets, security code review) on the current changes and report exactly what passed, failed and was not run. Use before opening a pull request or whenever the user asks to check, test or verify the build.
---

# qa: check the change the way CI does

Report facts. Never say "all good" for something that was not run.

## Pick the scope from the diff

Run `git fetch origin` first, then `git diff --name-only origin/main...HEAD` plus uncommitted files. Use `origin/main`, never the
local `main`: in a worktree the local `main` is often stale and the diff shows unrelated changes. Then:

| Changed | Run |
|---|---|
| `src/RommFrontend.Core` | Core tests, Desktop tests (Desktop depends on Core) |
| `src/RommFrontend.Desktop` | Desktop tests, and the AOT publish |
| `src/RommClient.*` | `RommClient.Web.Tests` and/or `RommClient.Api.Tests` for what changed |
| docs only | Skip the build; say so. But if you rendered a screen to check it (a controller screen, for instance), still run the Desktop tests for it |

## Steps (stop the website preview first if the website is built: it locks the program file)

1. Build as CI does:
   ```powershell
   dotnet build RommFrontend.slnx --configuration Release -warnaserror
   ```
2. Test one project at a time, with `-warnaserror`:
   ```powershell
   dotnet test tests/RommFrontend.Tests -warnaserror
   dotnet test tests/RommFrontend.Desktop.Tests -warnaserror
   dotnet test tests/RommClient.Web.Tests -warnaserror
   dotnet test tests/RommClient.Api.Tests -warnaserror
   ```
   Add `ROMM_NETWORK_TESTS=1` only if the change touches emulator download sources.
3. If Desktop changed, check native AOT:
   ```powershell
   dotnet publish src/RommFrontend.Desktop --runtime win-x64 -warnaserror
   ```
   Run it from PowerShell, not Git Bash. The native link step needs `vswhere.exe`, which is not on the Git Bash PATH; if it fails
   with a missing `vswhere`, add `C:\Program Files (x86)\Microsoft Visual Studio\Installer` to PATH and run it again (this fixed it
   in a trial). A change that adds a platform or page text also needs the Web tests (`RommClient.Web.Tests`), which count systems.

Run long commands in the background and read the result when they finish.

## Security checks (every time code or dependencies changed)

1. **Vulnerable packages.** Build first, then:
   ```powershell
   dotnet list RommFrontend.slnx package --vulnerable --include-transitive
   ```
   Report any package with a known advisory, its severity, and whether a fixed version exists. If it needs network access that is
   not available, say the check was not run.
2. **Secrets and personal data.** Search the diff (`git diff origin/main...HEAD`, plus uncommitted and untracked files) for keys, tokens,
   passwords, connection strings, `.env` files, email addresses, and local paths such as a user profile folder.
3. **Code review for security.** Run the `security-review` skill on the diff. If the Skill tool cannot find it, review the diff by hand
   against the list below and say in the report "manual diff review, not the `security-review` skill". Pay particular attention to
   what this app touches:
   - Downloads and archive extraction (zip-slip and path traversal, files written outside the intended folder, unverified hashes,
     downloads over plain HTTP).
   - Launching emulators and processes (arguments built from a ROM name, server data or user input; quoting; shell injection).
   - Handling of the RomM server: credentials and tokens stored or logged, TLS validation switched off, redirects, untrusted
     JSON from the server.
   - The reports API and website: input validation, rate limiting, what a report may contain (no personal data), injection,
     and output encoding in Razor pages.
   - Save sync: overwriting files, paths taken from server data.
   - Logs and error messages that expose tokens or full local paths.

Report each finding with file and line, what an attacker or a bad server response could do, and a suggested fix. Do not fix
security problems silently: list them and let the user decide, unless the fix is a one-line obvious change.

## Line endings

Git prints "LF will be replaced by CRLF the next time Git touches it" on most commands here (`* text=auto` in `.gitattributes`, and
Windows). It is expected and harmless: do not "fix" it, and do not treat it as a failure. One related trap: `git status` can list a file
as modified while `git diff <file>` shows nothing, a line-ending leftover. If you did not edit that file, confirm `git diff <file>` is
empty and run `git checkout -- <file>`; if you did edit it, leave it. Never commit a file whose only change is its line endings.

## Flaky tests

`BackgroundSyncTests` (the sign test), `SoundtrackTests` and `DiscordPresenceTests` (status removal) depend on timing. If one of
them fails alone, re-run it once, and say you did. If it fails again, it is a bug in the test: make it deterministic rather than
re-running further.

## Look at what you draw

If a screen or picture changed, render it and look at it (page tests with `ROMM_SCREENSHOT_DIR`; the controller screen with `ROMM_CONTROLLER_SCREENSHOT`, see
`controller-art`; or the preview server). Passing
tests do not show that it looks right.

## Report

A short table: step (including each security check), result, and "not run" with the reason. List failures with the test name and first useful line of the message.
Name anything that cannot be checked here (a real emulator, a controller, the Linux runner).
