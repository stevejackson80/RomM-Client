# RomM Client: notes for Claude

A fullscreen, controller-driven client for a RomM server (Windows and Linux): it syncs the library, downloads games, installs and sets up
the emulators, and keeps saves in step with the server. Read `README.md` for the features, `docs/CONTROLLERS.md` for the controller design,
`docs/TODO.md` for small jobs and `docs/ROADMAP.md` for bigger plans.

## Skills

Project skills live in `.claude/skills/` and agents in `.claude/agents/` (see the skills `README.md`). Use `develop` for any code change; it
calls `platform-work` for a platform or emulator, then loops through `peer-review` (bugs, design and house rules) and `security-review`
(credentials, archives, paths, launching, downloads, packages). Each review is run by its own agent (`peer-reviewer`, `security-reviewer`) in a
fresh context so it can disagree with the author. A reviewer that cannot be found is a failure, never a skipped step. Opening the pull
request, QA runs and releases have no skill yet: follow "How we work" and "Build and test" below by hand.

## Layout

| Folder | What is in it |
|---|---|
| `src/RommFrontend.Core` | The program without a screen: the RomM client, library, cache, emulator catalog and launching, saves, controllers, updates, reports. No UI code. |
| `src/RommFrontend.Desktop` | The Avalonia app (native AOT). Views, dialogs, the play flow (`Services/PlayService.cs`), input. |
| `src/RommClient.*` | The website (`Web`), the reports API, shared contracts, Aspire host. The desktop app does not depend on any of it (`docs/WEBSITE.md`). |
| `tests/` | `RommFrontend.Tests` (Core), `RommFrontend.Desktop.Tests` (headless UI), `RommClient.Web.Tests`, `RommClient.Api.Tests`. |
| `installer/`, `deploy/`, `tools/`, `.github/workflows/` | The Windows installer (Inno Setup) and Linux AppImage script, the website's container files and the install scripts for the build machines (`deploy/build-machines`), small tools, and CI and release. |

## How we work

- **Branches, never `main`.** New work goes on its own branch (`feature/…`, `fix/…`, `docs/…`) and reaches `main` only through a pull request.
  Never commit or push to `main`, and never force-push.
- **New work starts from the latest `main`.** Run `git fetch origin` and branch from `origin/main`, never from another feature branch or from
  the local `main`, which is often behind (`git fetch origin main:main` brings it up to date when no worktree has it checked out).
- **Keep the main checkout on `main` and up to date** (`git pull`). Worktree sessions started from the desktop app read the project's skills
  and settings from the main checkout's root, not from the worktree. If that checkout is on an old branch, or behind, new
  sessions silently run without the skills or with out-of-date ones. After a merge, pull it.
- **Every pull request:** open it, turn on Auto-fix for it right away, and leave the merge to the owner. Say what changed, what was checked, and
  what was not.
- **Always offer the pull request.** When a turn finishes work on a branch (committed, not on `main`, no pull request open for it yet),
  end it with `wrap_up` whose first button is the `create_pr` app action, so the owner can push and open the pull request with one click
  instead of typing it. If the work is not committed yet, offer `commit` first. Never push or open the pull request without that click or an
  explicit request.
- **Releases are pre-releases** unless the owner says it is stable. A release candidate is
  `gh release create vX.Y.Z-rc.N --repo stevejackson80/RomM-Client --target main --title "RomM Client vX.Y.Z-rc.N" --prerelease --generate-notes`.
  Do not cut the final release, or any release, unless asked. The final one uses the hand-written notes in `docs/RELEASE-NOTES-<version>.md`
  (`--notes-file`), and those notes are brought up to date first.
- **Commits and pull requests** end with the attribution lines the session gives. Write commit messages that say what changed and why.
- **Never commit** secrets, keys, tokens, `.env` files, or personal data (names, email addresses, local paths in code or docs).
- **Confirm before** anything that is hard to undo or public: deleting, publishing, posting, or releasing.

## Build and test

- SDK: see `global.json`. Solution: `RommFrontend.slnx`.
- Build the way CI does: `dotnet build RommFrontend.slnx --configuration Release -warnaserror`. **Warnings are errors**, so build with
  `-warnaserror` before pushing. Native AOT publish is checked in CI too (`dotnet publish src/RommFrontend.Desktop --runtime win-x64 -warnaserror`).
- Test a project at a time: `dotnet test tests/RommFrontend.Tests -warnaserror` (then `RommFrontend.Desktop.Tests`, `RommClient.Web.Tests`).
  Set `ROMM_NETWORK_TESTS=1` to also reach the real emulator download sources.
- A few tests depend on timing and have failed once on CI and passed on a re-run: `BackgroundSyncTests` (the sign test), `SoundtrackTests`,
  `DiscordPresenceTests` (status removal). Re-run a failed job before assuming a bug, but say so, and make the test deterministic if it fails again.
- The website preview is `preview_start` with the `web` entry in `.claude/launch.json`. **Stop it before building** the website: it locks the program file.
- CI and release run on GitHub-hosted runners (`windows-latest` and `ubuntu-24.04`). The repository is private, so their minutes count against
  the account's allowance. The self-hosted runners are not in use (README, "The build machines").

## Code standards

- **C#** with nullable references on. Follow `.editorconfig` and the style around you. Format only the lines you change: `dotnet format` reports about a thousand places in files that are
  fine (object initializers are written both ways), so never reformat a whole file. Keep types and methods small and named for what they do.
- **No `var`.** Every local is declared with its type (`List<string> names = new();`, `foreach (RommRom rom in roms)`, `out int count`, `is int index and > 0`).
  The only exception is an anonymous type, which has no name to write. `.editorconfig` makes this a warning and `Directory.Build.props` turns
  that into a build error (`EnforceCodeStyleInBuild`), so it is caught by `-warnaserror`.
- **One type per file, and the file is named for the type** (`RommRom.cs` holds `RommRom`): classes, records, structs, interfaces, enums and delegates.
  Nested types stay inside their parent. A partial type's files are named to say so (`EmulatorManager.Updates.cs`); source-generator partials
  (`[GeneratedRegex]`, `[LibraryImport]`, JSON contexts) are the only partials with one file. Top-level-statement `Program.cs` files and the
  generated EF Core migrations are the other exceptions. A new type gets a new file.
- **`using` statements in code always have braces** (`using (FileStream file = File.OpenRead(path)) { ... }`), never the `using var` form and never
  without a block. The `using` directives at the top of a file are not affected.
- **Every type is documented** with a `/// <summary>` (nested, private and test types too), saying what it is for.
- **Comments** are plain English that say why, not what. Public and internal members get `///` summaries. A rule that is not obvious from the code
  (a core's quirk, a number from documentation) is written next to the code, with where it came from.
- **Native AOT:** no reflection-based serialisation (use the source-generated JSON contexts, `CoreJson` and `ReportJson`), no `Assembly` scanning,
  no trim or AOT warnings. `InvariantGlobalization` is on.
- **One list for everything.** Never copy a list of platforms, emulators or cores. Add to the catalogs and let everything else follow:
  `PlatformCatalog` (platforms, cores, core names), `EmulatorCatalog` (emulators and their setup), `EmulatorList` (what the report menu offers),
  `RetroArchFirmware` and `EmulatorCatalog.FirmwareFolders` (firmware), `PlatformControllers` and `ControllerArt` (pads).
- **Check emulator facts against the real core or its documentation, not memory.** A firmware name, a folder a core reads, a button mapping: look
  it up or run the core (`retroarch.exe -L <core> <game>`, with the game's path in quotes). Several fixes here came from doing that, and two
  wrong "required" claims came from not doing it. Say plainly what has not been tried.
- **Do not block what works.** A check that stops a game (a firmware check, for instance) is only added where the core really cannot start without it.
- **Tests:** xUnit, with names that are sentences (`A_playlist_of_one_disc_launches_that_disc…`). A fix gets a test that fails without it.
  UI tests use `Headless.Run` and the helpers in the test project. Prefer one test that covers every platform or emulator over one per case.
  Do not leave a temporary probe test in the tree.
- **Look at what you draw.** For a screen or a picture, render it and look (the controller tests, `ROMM_SCREENSHOT_DIR`, the preview server), not just assert on it.

## Wording

- Text the player sees is short and plain, in sentence case, with contractions. No "please", no "successfully", no exclamation marks.
  Errors say what happened and what to do, and never show a raw exception. Buttons are a verb. Messages name the exact file or setting.
- The website is plain and honest: it says what is untried and what a system needs from the RomM server, and it never promises what the app does not do.
- Say "RomM" (the server) and "RomM Client" (this app), and never imply the project is official.

## Keep these in step

- A new or changed **platform or emulator:** the catalogs above, the Platforms page data in `src/RommClient.Web/Components/Pages/Platforms.razor`
  (what to add to RomM, and the limits), `docs/CONTROLLERS.md`, `docs/TEST-PLAN.md`, `docs/TODO.md`, and the release notes.
- **Website screenshots** are made by the `WebsiteScreenshots` test (`ROMM_WEBSITE_SCREENSHOTS` for the folder, `ROMM_WEBSITE_REAL_DATA` for real
  covers); look at every picture afterwards. The website needs redeploying by the owner to publish a change.
- **Release notes** (`docs/RELEASE-NOTES-<version>.md`) and the known issues in them, before a final release.

## This machine's traps

- No Python. Bash heredocs that contain quotes break: use the Write tool or a script file.
- **PowerShell 5.1 reads script files as ANSI**, so text like "é" is garbled. Put non-ASCII text in files with the Write or Edit tools, and check
  for `Ã` afterwards. Normalise CRLF before multi-line matches.
- Start a program with a path that has spaces by quoting the path inside the argument string, not as a separate array item.
- The Linux runner's `/tmp` is memory-backed (about 7.6 GB).
