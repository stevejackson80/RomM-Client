---
name: platform-work
description: "Checklist for adding or changing a platform or emulator in RomM Client: find every place it appears, verify emulator facts against the real core or its docs, draw and look at the controller, and bring the docs in step. Use from develop whenever a platform, emulator, core, firmware file or controller mapping is added or changed."
argument-hint: "[platform or emulator]"
---

# platform-work: a platform touches about ten places

Run this inside `develop`, between writing the code and the checks. File names below were true when this was written; if one no
longer exists, search for what replaced it instead of skipping the row.

## 1. Find every place it appears

Search the repo case-insensitively for each spelling: display name, RomM slug, our slug, core name (`vecx_libretro`), emulator name,
firmware file names. Skip `gamecontrollerdb.txt` and build output. Record each row as **present**, **missing** or **not applicable**
(with a reason).

| Place | What belongs there |
|---|---|
| `PlatformCatalog.cs` (Core/Emulators) | the platform, its core and core name |
| `EmulatorCatalog*.cs`, `FirmwareFolders` | the emulator and its setup; firmware folders if needed |
| `RetroArchFirmware.cs` | firmware, only if the core cannot start without it |
| `PlatformControllers.cs` (Core/Controllers) | the control slots |
| `ControllerArt.cs` (Desktop/Views) | the drawing, one spot per slot |
| `PlatformStyle.cs`, `PlatformGrouping.cs` (Core/Library) | major consoles only; absent is fine for the rest unless its siblings are listed |
| `tests/RommClient.Web.Tests/PageTests.cs` | the platforms page hard-codes the system count; a new row changes it |
| `tests/RommFrontend.Tests/RommParityTests.cs` | an `[InlineData]` for the RomM slug and each older alias RomM has used |
| `Platforms.razor` (Web/Components/Pages) | what to add to RomM, and the limits |
| `README.md`, `docs/CONTROLLERS.md`, `docs/TEST-PLAN.md` (including 19.5b), `docs/TODO.md`, `docs/RELEASE-NOTES-<version>.md` | the platform, what is untried, the known issue |

Then take a **similar platform that is fully done** (same emulator or family) and compare. Whatever it has that this lacks is a
candidate gap. Report the table. A gap is "fine" only with a reason.

## 2. Verify the emulator facts

Memory is not a source. Two wrong "required" claims here came from memory. Check these before they go into code, docs or the site:
firmware names, hashes and folders; required versus optional; folders a core reads; button mappings; a core's name and platforms.

Strongest first:
1. **Run it.** `retroarch.exe -L <core> "<game path>"` with the path in quotes. For "required", try with the file missing and present.
2. **The core's source or docs.** The core's `libretro.c` or input code on GitHub shows the real mapping, extensions and system files.
   Then `docs.libretro.com/library/<core>/` and the emulator's manual. Note the file or URL.
3. Otherwise write it as **unverified**, in the comment, docs and website. Never guess. Do not add a check that blocks a game unless the
   core cannot start without it.

For each fact, record: claim, how it was checked (ran, link, unverified), result. Say plainly what you could not try (no game file, no pad).

## 3. Controller

`PlatformControllers.cs` gives the slots (id, label, RetroPad button). `ControllerArt.cs` draws a spot for every slot id. They must agree.

- List the real controls from a manual, the core's docs or a photo. Slot ids come from the existing vocabulary
  (`a b x y l r l2 r2 l3 r3 start select up down left right`, `ls_up`, `rs_left`…); reuse a similar platform's ids.
- No pad of its own (keyboard and mouse, like DOS)? Say so, leave it out of `ControllerArt`, and add it to the list in
  `Every_platform_has_its_own_controller_and_drawing_except_those_with_no_pad_of_their_own`.
- Add an entry to `ByPlatform` near a similar one: `Make(body, decor, rings, spots…)` on a canvas of about 520 x 340, with
  `C`, `B`, `DPad`, `Stick` spots. Real button colours (`Red Green Blue Yellow Grey Pink`). Share a drawing between platforms with the
  same pad and add aliases, not copies.
- Tests: the "every platform" ones pick it up from the catalog. Add the platform by hand to
  `A_console_with_its_own_controller_does_not_look_like_an_Xbox_pad` and the own-pad slug loop in `ControllerMapTests`. Do not add it to
  `Every_control_of_a_platforms_controller_is_drawn_on_it`.
- **Render it and look.** A pass does not mean it looks right. `A_picture_of_the_screen` (`ControllerConfigTests.cs`) saves
  `controller-<platform>.png` into the folder named by `ROMM_CONTROLLER_SCREENSHOT` (not `ROMM_SCREENSHOT_DIR`). Point it at the
  scratchpad, temporarily change its hard-coded platform list to yours, run it in the background, view the picture with Read, then
  **revert the list** (`git diff` shows no change to that file). Its "xemu doesn't use these choices" line is the helper's fixed
  argument, not your platform.
  Check: it reads as that console's pad, nothing is clipped, every control has a readable label, colours match, and it still looks right
  in the Xbox, PlayStation and Nintendo label styles. Adjust, render, repeat.

## 4. Docs

Plain, honest, short. Say what is untried and what the RomM server needs; never promise what the app does not do. Never move a platform
out of "not yet tried by hand" unless it was played by hand. Keep paired lists in step (19.5b and the controller doc). Write non-ASCII
text (for example "Pokémon") with Write or Edit and search the file for `Ã` afterwards.

## 5. Report

The place table, each fact and how it was checked, what you rendered and looked at, and what was not tried.
