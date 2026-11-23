---
name: docs-sync
description: For a platform or emulator, list every place in the code, tests, website and docs where it appears and where it is missing, compared against a finished platform, then fix the docs. Use when adding or changing a platform or emulator, before opening a pull request, or when asked what is missing for one.
---

# docs-sync: everything that should mention a platform or emulator

A platform touches about ten places and it is easy to miss one. This skill finds them by searching, not from memory.

## 1. Search

Grep the whole repo, case-insensitively, for every spelling: the display name, the slug (`vectrex`, `philips-cd-i`), the core name
(`vecx_libretro`), the emulator's name, and any firmware file names. Exclude `gamecontrollerdb.txt` and build output.

Check each place and record **present / missing / not applicable** (with a reason for the last):

| Place | What belongs there |
|---|---|
| `src/RommFrontend.Core/Emulators/PlatformCatalog.cs` | the platform, its core, its core name |
| `src/RommFrontend.Core/Emulators/EmulatorCatalog*.cs` | the emulator and its setup, and `FirmwareFolders` if it needs firmware |
| `src/RommFrontend.Core/Emulators/RetroArchFirmware.cs` | firmware files, only if the core truly cannot start without them |
| `src/RommFrontend.Core/Emulators/EmulatorList` | built from the catalogs, so it needs no edit; only check the report menu still shows the platform |
| `tests/RommClient.Web.Tests/PageTests.cs` | the platforms page test hard-codes the number of systems (`Assert.Equal(<n>, …)` twice, and the page heading); a new platform row changes it, so bump both |
| `tests/RommFrontend.Tests/RommParityTests.cs` | the slug parity test: add an `[InlineData("<romm slug>", "<our canonical slug>")]` for the platform's RomM slug and for each older alias RomM has used (check RomM's `backend/utils/platform_slugs.py` and its slug migration) |
| `src/RommFrontend.Core/Controllers/PlatformControllers.cs` | the controls (see `controller-art`) |
| `src/RommFrontend.Desktop/Views/ControllerArt.cs` | the outline (see `controller-art`) |
| `src/RommFrontend.Core/Library/PlatformStyle.cs`, `PlatformGrouping.cs` | accent colour and group. These list only the major consoles; most platforms are meant to be absent (the server's family and a generated colour are used), so report "absent" as fine unless the platform's siblings are listed |
| `src/RommClient.Web/Components/Pages/Platforms.razor` | what to add to RomM, and the limits |
| `README.md` | the platform list, if it lists them |
| `docs/CONTROLLERS.md` | the controller design |
| `docs/TEST-PLAN.md` | test items, including 19.5b for controllers |
| `docs/TODO.md` | the "not yet tried" entry, or the follow-up |
| `docs/RELEASE-NOTES-<version>.md` | what is new, and the known issue if it is untried |
| tests | the controller and catalog tests, and any "every platform" test |

Then pick a **similar platform that is fully done** (same emulator or same family) and compare against it. Anything it has that the
subject lacks is a candidate gap.

## 2. Report

A table: place, state, and for each gap whether it is a real gap or fine (e.g. no firmware needed). Do not claim a gap is fine
without a reason.

## 3. Fix the docs

Docs and the website page can be fixed here; code gaps go to `dev` (and `controller-art` for the pad). In docs:

- Follow the wording rules: plain, honest, short. Say what is untried and what the RomM server needs; never promise what the app
  does not do. Say "RomM" for the server and "RomM Client" for the app.
- Never move a platform out of "not yet tried by hand" unless it was played by hand. If it was not, leave the entry and say so.
- Keep the two lists in a document consistent (for instance the platforms named in test plan 19.5b and the controller doc).
- Write non-ASCII text (such as "Pokémon") with the Write or Edit tools, and search the file for `Ã` afterwards.

## 4. Finish

Report what you found, what you changed, and what remains for code. Suggest `qa` if code changed.
