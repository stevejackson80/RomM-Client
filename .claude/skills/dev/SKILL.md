---
name: dev
description: Do the primary coding work on RomM Client (features, fixes, refactors, new platforms or emulators) following the project's rules. Use for any request to implement or change code here. It writes code and tests on a branch, then hands off to qa, style-review and open-pr; it does not open pull requests itself.
---

# dev: implement the change

You write the code. Other skills do the rest: `qa` (build and test), `style-review` (diff against the house rules),
`emulator-fact-check` (emulator facts), `website-screenshots`, `open-pr`. Do not do their jobs here; invoke them at the end.

## 1. Start clean

0. `git fetch origin`, and base new work on `origin/main`, not the local `main`, which is often stale in a worktree (a session started
   from a stale `main` will not have these skills). If a skill named here (`qa`, `controller-art`, and so on) is not found by the
   Skill tool, read its file in `.claude/skills/<name>/SKILL.md` and follow it; do not skip it.
1. `git status` and `git branch --show-current`. Never work on `main`. If on `main`, branch first: `feature/…`, `fix/…` or `docs/…`.
2. Read what the change touches: `CLAUDE.md` is already loaded; read `docs/CONTROLLERS.md` for pad work, `docs/TODO.md` for the item
   if there is one, `docs/WEBSITE.md` for website work.
3. **Search for existing support before writing anything.** For a platform or emulator, grep the whole repo (case-insensitive, by name,
   slug and core name, e.g. `vectrex` and `vecx_libretro`) and list every place it already appears: `PlatformCatalog`, `EmulatorCatalog`,
   `PlatformControllers`, `ControllerArt`, `PlatformStyle`, `PlatformGrouping`, `RetroArchFirmware`, `Platforms.razor`, `README.md`,
   `docs/`, tests. Compare against a similar platform that is fully done to find what is missing. The task is often "finish and verify",
   not "add".
4. **If the request does not match what the repo shows** (it already exists, only part exists, or "implement" could mean code or a
   hands-on trial), say what you found and ask one question before changing anything.
   **No platform named?** ("add a platform we do not support yet") Find candidates yourself: take the systems RomM supports (its
   documentation's platform table, and the slugs in `Platforms.razor`) and compare them with `PlatformCatalog.cs`; keep the ones that
   are missing and have a libretro core. Check each candidate's slug and core against a source before choosing, state which you
   chose and why, and ask one question if none is clear.
5. Find the existing pattern nearest to the change and copy its shape. Core has no UI code; the Desktop app does not depend on the website.

## 2. Write the code

Hold to the rules in `CLAUDE.md`. The ones that get missed:

- No `var`; `using` statements always with braces; one type per file, named for the type; `/// <summary>` on every type.
- Native AOT: source-generated JSON (`CoreJson`, `ReportJson`), no reflection.
- One list for everything: add to `PlatformCatalog`, `EmulatorCatalog`, `EmulatorList`, `RetroArchFirmware`,
  `EmulatorCatalog.FirmwareFolders`, `PlatformControllers`, `ControllerArt`. Never copy a list.
- Do not add a check that blocks a game unless the core truly cannot start without it.
- Player-facing text: short, plain, sentence case, contractions; no "please", "successfully" or exclamation marks; errors say what
  happened and what to do; name the exact file or setting.
- Comments say why, not what.

For any emulator fact (firmware name, folder, button mapping, "required"), run the `emulator-fact-check` skill before writing it.

## Controller outline: always part of a new platform or emulator

Every new or changed platform or emulator needs its controller considered, never skipped or left to the Xbox pad fallback. Run the
`controller-art` skill for the detail of how to build and render it; the checklist is:

1. **The controls:** an entry in `PlatformControllers` (the slots, their labels, and how each maps to a RetroPad button or the
   emulator's own binding). Check the mapping against the core or its docs (`emulator-fact-check`) and put the source in a comment.
2. **The outline:** an entry in `ControllerArt` that draws that console's own controller (stick, D-pad, buttons, shoulders) with a
   place for every control, not a generic pad.
3. **Tests:** add the platform to the explicit lists in `ControllerArtTests` and `ControllerMapTests` (every slot has a place; every
   control is something RetroArch can be told about). The tests that loop over every platform need no edit, and the older-console
   theory `Every_control_of_a_platforms_controller_is_drawn_on_it` is not for new platforms; `controller-art` has the detail.
4. **Look at it:** render the controller screen and view the picture. Check the outline looks like the real controller, every
   control has a place, and pressing a button highlights the right one.
5. **Docs:** `docs/CONTROLLERS.md` and test plan item 19.5b list it.

If the platform really has no controller (or uses the keyboard only), say so explicitly and why; do not leave it silently missing.

## 3. Write the test

A fix gets a test that fails without it (confirm that by running it before the fix when practical). xUnit, sentence names,
`Headless.Run` for UI. Prefer one test that covers every platform or emulator over one per case. Leave no probe tests behind.

## 4. Keep things in step

Run the `docs-sync` skill for a new or changed platform or emulator: it searches for every place that should mention it and reports
what is missing. If the change is a new or changed platform or emulator, update: the catalogs, the controller entries and outline (above),
`PlatformStyle` and `PlatformGrouping` only for a major console (they list just those; smaller platforms such as Intellivision, Vectrex
and Pokémon Mini use the server's family and a generated colour, so do not add one platform alone), `Platforms.razor`, `README.md` if it lists platforms,
`docs/CONTROLLERS.md`, `docs/TEST-PLAN.md`, `docs/TODO.md`, and the release notes. If it changes a screen, render it and look (`ROMM_SCREENSHOT_DIR` for pages, `ROMM_CONTROLLER_SCREENSHOT` for the controller screen,
the controller tests, or the preview server).

## 5. Hand off

Do not commit or push unless asked. Finish by telling the user what changed and suggesting the next skills in order:
`qa`, then `style-review`, then `open-pr`. Say plainly anything you did not try.
