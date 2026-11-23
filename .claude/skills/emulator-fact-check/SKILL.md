---
name: emulator-fact-check
description: Verify an emulator or RetroArch core fact (firmware file names, folders a core reads, button mappings, whether something is required) against the real core or its documentation before it goes into code, docs or the website. Use whenever writing or changing such a claim.
---

# emulator-fact-check

Two wrong "required" claims in this project came from memory. Do not rely on memory for any fact below.

## Facts that must be checked

- A firmware or BIOS file name, hash, or folder (`RetroArchFirmware`, `EmulatorCatalog.FirmwareFolders`).
- Whether a file is required or only optional.
- A folder a core reads (system, saves, states, game dir).
- A button or controller mapping (`PlatformControllers`, `ControllerArt`, `docs/CONTROLLERS.md`).
- A core's name or the platforms it supports (`PlatformCatalog`).

## How to check, strongest first

1. **Run it.** `retroarch.exe -L <core> "<game path>"` (the game path in quotes), and read the log or the result. Test with the
   file missing and present when the claim is about "required".
2. **The core's own source or documentation.** The quickest strong source is often the core's source file (for libretro cores,
   `libretro.c` or the input code, on GitHub): it shows the real button mapping, extensions and which system files are read and
   whether the core starts without them. The libretro docs page (`docs.libretro.com/library/<core>/`) and the emulator's manual come
   next. Fetch it and cite where the fact came from (file or URL).
3. If neither is possible, **say it is unverified** and write it that way in the code comment, docs and website. Do not guess.

## Output

For each fact: the claim, how it was checked (ran / docs link / unverified), and the result. Put the source next to the code in a
comment. If a check could not be done (no game file, no pad), state plainly what was not tried. Do not add a check that blocks a
game unless the core cannot start without the file.
