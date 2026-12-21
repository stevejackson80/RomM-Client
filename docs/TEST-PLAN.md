# RomM Client — Windows test plan

Covers everything added since v0.4.0 (the Playing dialog, choosing the emulator and core, emulator options and text
arguments, Azahar graphics/sound options, the in-app update check, the Linux AppImage release) plus a regression pass over
what shipped earlier (resume points, save sync, controller setup). Linux items are at the end for when that machine is ready.

Tick the boxes as you go (`- [x]`). Anything that fails: note the step number, what you expected, what happened, and attach the
log (see **Reporting**).

---

## 0. Before you start

**Build.** Test the build you intend to release: either the v0.5.0 installer, or a local Release build
(`dotnet publish src/RommFrontend.Desktop -c Release -r win-x64`). A plain `dotnet build` is fine for the dev checks, but the
update check (section 8) needs a real installed release.

**Where your data lives** (call it `DATA` below):

| How it was installed | `DATA` |
|---|---|
| Installer, "Normal" | `%LOCALAPPDATA%\RomM-Client` |
| Installer, "Portable" | `data` next to `RommFrontend.exe` |
| Run from `bin\Release\net10.0` | `data` next to the exe |
| Any, if `ROMM_DATA_DIR` is set | that folder |

Useful files inside `DATA`:

| File / folder | What it is |
|---|---|
| `settings.json` | Everything you choose: options, text arguments, emulator choices, resume choices |
| `logs\` | The app's log |
| `emulators\<id>\` | Each installed emulator (`retroarch`, `duckstation`, `pcsx2`, `dolphin`, `azahar`, `melonds`, `ppsspp`, `cemu`, `xemu`, `rpcs3`, `xenia`) |
| `saves\`, `states\` | Saves and resume states the app keeps per game |
| `saves-sync.json` | The app's record of what it has synced |

The emulator settings files the app writes into (to check an option really changed):

| Emulator | File under `DATA\emulators\<id>\` |
|---|---|
| RetroArch | `retroarch.cfg` |
| DuckStation | `settings.ini` |
| PCSX2 | `inis\PCSX2.ini` |
| PPSSPP | `memstick\PSP\SYSTEM\ppsspp.ini` |
| melonDS | `melonDS.toml` |
| Azahar | `user\config\qt-config.ini` |
| Cemu | `portable\settings.xml` |
| xemu | `xemu.toml` |
| RPCS3 | `config\config.yml` |
| Dolphin, Xenia | none: their options are command-line switches (see "Seeing the command line" below) |

**Protect your data first.**
- [ ] Copy `DATA\settings.json`, `DATA\saves-sync.json` and `DATA\saves` and `DATA\states` somewhere safe.
- [ ] Note which games already have saves on the server (RomM → the game → Saves / States), so you can tell new from old.

**Seeing the command line.** To confirm a command-line option reached an emulator, start the game, then in Task Manager →
Details, right-click the emulator's process → *Properties* does not show it; use PowerShell instead:
`Get-CimInstance Win32_Process -Filter "Name like '%dolphin%'" | Select-Object CommandLine`
(replace the name for other emulators). The options appear before the game path.

**Games to have ready** (one per row is enough; ideally ones that have a save you can recognise):

| Platform | Emulator | Suggested use |
|---|---|---|
| Mega Drive / Genesis (or Master System, Sega CD) | RetroArch | Core choice, per-core saves, resume |
| SNES or NES | RetroArch | Resume, RetroArch options |
| PlayStation | DuckStation | Resume, options |
| PlayStation 2 | PCSX2 | Resume, options |
| Nintendo DS | melonDS | Controller, user name, options |
| Nintendo 3DS | Azahar | Performance options, save row |
| GameCube | Dolphin | Save sync, options |
| Wii | Dolphin | Wii Remote, pointer, options |
| PSP | PPSSPP | Options, saves |
| Wii U | Cemu | Options, saves |
| Xbox / Xbox 360 | xemu / Xenia | Options |
| PlayStation 3 | RPCS3 | Options, controller |

---

## 1. Smoke test (5 minutes)

If any of these fail, stop and report before going further.

- [x] 1.1 The app starts, shows the library, no error dialog.
- [x] 1.2 Library → *Sync library* works and the "last synced" time updates. While it runs a turning icon and *Syncing* show at the top, left of your account (no message covers the screen, and you can browse meanwhile); clicking it asks *Stop syncing?*. With an empty library the pages say *Syncing your library…*. A failed sync you asked for shows *Sync failed* (the icon is already gone); a failed start-up sync is silent.
- [x] 1.3 Open a platform, open a game, the page shows cover, details and the soundtrack button if it has one.
- [x] 1.4 Search (X / F3) finds a game by typing; the on-screen keyboard works with a controller.
- [x] 1.5 Start a RetroArch game (an already-installed one): the Playing dialog appears (section 2), the game runs, closing it returns to the app.
- [x] 1.6 About → **Quit** asks "Quit or Stay" and quits.
- [x] 1.7 **Pointer and controller:** rest the mouse pointer on a button or menu row, then use only the controller. The pointer disappears as soon as you press a controller button; the highlight still moves between buttons/rows (menus, dialogs, the on-screen keyboard), including the one under the resting pointer. Moving the mouse brings the pointer back and the highlight follows it; a tiny nudge does not.

---

## 2. The Now playing screen

**Start and stages**
- [x] 2.1 Press play on an installed game. The window does **not** minimise; a full-window screen appears at once showing the game's name, a letter tile (the cover replaces it when it has loaded), *Starting <emulator>…*, a moving bar, and the stage line with the first stage active.
- [x] 2.2 When the emulator window appears, the heading changes to *Now playing in <emulator>*, the first stage shows a tick (*<emulator> started*), *Playing* is active, the cover ring gently breathes, the bar is replaced by moving bars, and the *This session* clock counts up.
- [x] 2.3 The emulator window opens **in front** of the app (not behind it) and has keyboard/controller focus without clicking. Repeat with RetroArch, Dolphin, PCSX2 and one more.
- [x] 2.4 The soundtrack (if one was playing) stopped when the game started.
- [x] 2.5 The chips are right: platform, emulator and core (for RetroArch, e.g. `RetroArch · PicoDrive`), *Resuming where you left off* when a resume point exists (or *Resume point on* / *off*; nothing for emulators without resume), and *Saves sync to your server* when connected.
- [x] 2.6 The tiles show this session's clock, the game's total played time and when it was last played (compare with the server's play stats).
- [x] 2.7 The quit hint names the right buttons for your controller (Back + Start, or Share + Options on a PlayStation pad).

**Closing**
- [x] 2.8 Quit the game from inside the emulator. The heading becomes *Game closed*, the stages show ticks for *closed* and *Played <time>*, the third stage is active (*Saving progress…*, then *Sending your progress to the server…*), the session clock stops, **Stop game** disappears, and the screen goes away by itself when done.
- [x] 2.9 The play counts / "Continue playing" row updated and the game's saves were pushed (check the server).
- [x] 2.10 **Stop game** button (mouse): the game closes, and the same closing sequence follows.
- [x] 2.11 Controller quit: hold **Back + Start** (Share + Options on a PlayStation pad) together: the game closes.

**While it runs**
- [x] 2.12 With the screen up, controller buttons and keys do nothing in the app, and the game still gets every button.
- [x] 2.13 Alt-Tab to the app while a game runs: the screen is still there and nothing can be changed.
- [x] 2.14 App fullscreen and app windowed: the emulator still opens above it.

**Failure cases**
- [x] 2.15 Make a game fail to start by renaming the emulator's exe in `emulators\<id>\` temporarily (for example `retroarch.exe` to `retroarch.exe.dead_test`). The app sees the emulator is missing and shows the *Emulator required* dialog (Install / Cancel) instead of starting; no Now playing screen appears and nothing is left stuck on screen. Cancel returns to the game. Restore the name afterwards.
- [x] 2.16 A game whose emulator closes at once (for example set the game's text arguments to `--version` for RetroArch) closes the Now playing screen by itself and shows *<emulator> closed unexpectedly* with the exit code, anything the emulator printed and the common causes. Pressing *Stop game* never shows this. Clear the argument afterwards.

---

## 3. Choosing the emulator

**What is offered** (Y / F4 / Triangle on a platform opens its manager page, *Emulators that can play it*; on a game → *Emulator*)
- [x] 3.1 Mega Drive: *Genesis Plus GX* (marked default), *PicoDrive*, *BlastEm*, all as `RetroArch · <core>`.
- [x] 3.2 Master System, Game Gear, Sega CD: Genesis Plus GX and PicoDrive only. Sega 32X: PicoDrive only.
- [ ] 3.2b SG-1000: PicoDrive (marked default) and Genesis Plus GX. SC-3000: PicoDrive only. A `.sc` game starts in PicoDrive; a `.sg` game starts in either. A `.sc` game with Genesis Plus GX chosen is not started and says which file it can't open.
- [x] 3.3 Wii and GameCube: only Dolphin. PlayStation: only DuckStation. PlayStation 2: only PCSX2. DS: only melonDS.
- [x] 3.4 No emulator (for example a system the app doesn't support) shows "No emulator available", not an empty list.
- [x] 3.5 The list never contains an emulator that can't play that system.

**Platform and game levels**
- [x] 3.6 On a platform's manager page: choose PicoDrive → *Use for <platform>* (the page marks it *In use*). The Platforms page row shows `RetroArch · PicoDrive`. A game on it shows `RetroArch · PicoDrive · from the platform`.
- [x] 3.7 On one game: choose BlastEm. Its row shows `… · this game`; another game on the platform still follows the platform.
- [x] 3.8 In the game's list the first entry is `Same as the platform (<name>)`; choosing it removes the game's own choice.
- [x] 3.9 Play each of the three cores on one Mega Drive game. Each really starts (core downloads the first time, after asking). The core's name appears in the Playing dialog's emulator line.

**Saves and the warning** (use a game that already has progress)
- [x] 3.10 Make progress with the default core (a save in-game, or just play a minute so a resume point exists), quit, let it sync.
- [x] 3.11 Change that game to PicoDrive: a **Change emulator?** box says the game has saved progress, that PicoDrive starts without it, and that nothing is deleted. It starts on **Cancel**.
- [x] 3.12 **Cancel**: nothing changes. **Switch**: the row changes.
- [x] 3.13 Play it under PicoDrive: it starts fresh (no save, no resume point). Make a different save there, quit.
- [x] 3.13a After switching a game to another core, the **Saved progress** question does not appear for the other core's server save: it starts fresh. Server saves and resume points of the earlier core are left alone.
- [x] 3.13b A downloaded game's **Options** menu has **Delete local save** (only when this computer has progress for it) and **Remove downloaded game**. Delete local save asks first, keeps a backup (`save-backups`), and the game then starts fresh (or offers the server's save). Remove downloaded game asks first, frees the space and the game shows as not downloaded; its saves stay.
- [x] 3.14 Server: every core files its progress under its own name, the one RomM's web player uses: `genesis_plus_gx`, `picodrive` and so on (`retroarch-genesis_plus_gx` and the like are what earlier versions used) (older versions used plain `retroarch` for the usual core; those are still recognised). The server keeps one resume point per game file name, so after you play a second core its resume point replaces the first core's on the server (the first core's stays on this computer).
- [x] 3.15 Switch back to Genesis Plus GX: the first progress is back (resume point and save).
- [x] 3.16 Choosing the core the game already uses (explicitly) or "Same as the platform" never shows the warning.
- [x] 3.17 A game with no progress changes with no warning.
- [x] 3.18 On a platform: if any game on it has been played, changing the platform's emulator warns ("N games here have been played…"); a game with its own choice is not counted.
- [x] 3.19 Local files: `saves\retroarch\<gameId>\` is used by the default core; another core uses `saves\retroarch\<core>\<gameId>\` (same for `states\`).
- [x] 3.20 Conflict dialog ("Saved progress"): with two cores' saves present, the dialog only talks about the core you are about to play.
- [x] 3.21 An old setting still works: in `settings.json` set `"EmulatorOverrides": { "<platform slug>": "retroarch" }` — the default core is used. Set one to an emulator that can't play it (for example `dolphin` on Genesis): it is ignored and the default is used.

---

## 4. Emulator options and text arguments

**Where:** Y / F4 / Triangle on a platform (its manager page; applies to every game there) or on a game (that game only) → **Emulator options** and **Extra arguments**.

**The screens**
- [x] 4.1 *Emulator options* lists the emulator's options, each with a value. An untouched option reads `Default: <value>` (for example `Default: 1x (native)`), or plain `Default` when the default isn't known (Dolphin's graphics backend and anisotropic filtering, PCSX2 and DuckStation fast boot).
- [x] 4.2 Opening an option lists its choices; the default is marked `· default`; the current one is ticked; the note underneath explains it and names the default.
- [x] 4.3 On a game, the first entry is `Same as the platform (…)`.
- [x] 4.4 **Inheritance:** set an option on a platform to value A. A game on it shows `A · from the platform`. Set the game to value B: `B · this game (platform: A)`. Set the game to A: `A · this game (same as the platform)`. Set the platform back to default and the game to the emulator's default value: `… (same as the default)`.
- [x] 4.5 The options row summary says "N set" (platform) or "N for this game, N from the platform" (game).
- [x] 4.6 Menus are wide enough: no value or label is cut off (check the longest: `Hybrid ubershaders (no stutter)`, `Accurate, on its own processor core (LLE multithreaded)`, a long value like `4x · this game (platform: 2x)`).
- [x] 4.7 The highlighted row's value stays readable (dark text on the blue bar).

**Text arguments**
- [x] 4.8 *Extra arguments* opens the on-screen keyboard titled with the emulator and platform/game. It starts with what is saved.
- [x] 4.9 The keyboard has `=`, `-`, `"` and `\` keys. Shift turns the quote and backslash keys into `(` and `)`.
- [x] 4.10 A long argument string wraps onto more lines instead of running off the screen.
- [x] 4.11 Type `--verbose` for a RetroArch platform, play a game, and confirm in PowerShell (see section 0) that it is on the command line **before** the game path. Clearing the text removes it.
- [x] 4.12 Quotes: enter `--some-option="C:\My Games\x.ini"` for any emulator: the command line shows it unchanged (including the spaces inside the quotes) and the game path is still last.
- [x] 4.13 Order: set text at platform and game level (`--a`, then `--b`): the command line shows `--a` then `--b`.

**Do the options really take effect?** For each emulator below, set the option on **one game**, start it, and check the effect. Then start a **different** game on the same emulator that has nothing set and check it went back to the default (the app puts the emulator's default back).

| Emulator | Try | How to confirm |
|---|---|---|
| Dolphin (GC/Wii) | *Show frame rate* = On; *Internal resolution* = 2x/4x; *Widescreen hack*; *Graphics backend* | FPS counter appears; picture sharper; command line contains `-C Graphics.Settings.…` |
| Xenia | *Wait for vertical sync*, *Render resolution* 2x, *Frame rate limit* 30 | Command line has `--vsync=false`, `--draw_resolution_scale_x=2`, `--framerate_limit=30` |
| Xenia | *Controller input* SDL, *Stick dead zone* Medium, *Controller vibration* Off | Command line has `--hid=sdl`, `--left_stick_deadzone_percentage=0.1 --right_stick_deadzone_percentage=0.1`, `--vibration=false`. With Steam running and a PlayStation pad, SDL or XInput (not Automatic) stops the doubled steering input. |
| PCSX2 | *Internal resolution* 2x, *Aspect ratio* 16:9, *Fast boot* | `PCSX2.ini` `[EmuCore/GS]` `upscale_multiplier`, `AspectRatio`; command line `-fastboot` |
| DuckStation | *Internal resolution* 3x, *Geometry correction (PGXP)* | `settings.ini` `[GPU]` `ResolutionScale`, `PGXPEnable`; visible in the game |
| RetroArch | *Smooth the picture*, *Whole-number scaling*, *Rewind*, *Detailed log* | `retroarch.cfg` `video_smooth`, `video_scale_integer`, `rewind_enable`; command line `--verbose` |
| Azahar | *Internal resolution* 2x; *Swap the screens* | `qt-config.ini` `[Renderer] resolution_factor`, `[Layout] swap_screen` (and `…\default=false`) |
| melonDS | *Screen layout* Side by side; *JIT* On; *3D renderer* OpenGL | `melonDS.toml` `[Instance0.Window0] ScreenLayout`, `[JIT] Enable`, `[3D] Renderer` + `[Screen] UseGL` |
| PPSSPP | *Rendering resolution* 4x; *Sound* Off | `ppsspp.ini` `[Graphics] InternalResolution`, `[Sound] Enable`; no audio |
| Cemu | *Graphics API* OpenGL/Vulkan; *Upscaling filter* | `portable\settings.xml` `<Graphic><api>`, `<UpscaleFilter>`; other elements in the file untouched |
| xemu | *Aspect ratio* 16:9; *Render resolution* 2x | `xemu.toml` `[display.ui] aspect_ratio = '16x9'`, `[display.quality] surface_scale = 2` |
| RPCS3 | *Resolution scale* 200%; *Anisotropic filtering* 16x | `config\config.yml` `Video:` `Resolution Scale`, `Anisotropic Filter Override` |

- [ ] 4.14 Every emulator in the table: the option was applied.
- [ ] 4.15 **Reset:** after a game with 2x, a game with nothing set gets the emulator's default value back in the file (for example `ResolutionScale = 1`).
- [ ] 4.16 **Left alone:** change a setting *inside the emulator's own window* that the app has never set (and that no game has chosen), then start any game: your change is still there.
- [ ] 4.17 `settings.json` contains `OptionsByPlatform`, `OptionsByGame`, `ExtraArgsByPlatform`, `ExtraArgsByGame` and `AppliedConfigOptions` entries matching what you set; clearing an option removes its entry.

---

## 5. Azahar performance (the reason for the new options)

Use the game that ran badly.

- [ ] 5.1 *Emulator options* shows *Graphics API* (OpenGL default), *Sound emulation*, *Sound output*, *Stretch sound when the game runs slowly*, *Keep sound at full speed*, *Draw to the screen on a separate thread*, *Accurate shader maths* before the resolution options.
- [ ] 5.2 Set *Graphics API* to Vulkan: the game starts; `qt-config.ini` has `graphics_api=2` and `graphics_api\default=false`. Compare speed with OpenGL (`graphics_api=1`). Note which is faster.
- [ ] 5.3 *Sound output* = No sound: is the slowdown gone? (That tells you whether sound is the cause.) Try Cubeb, SDL, OpenAL: each either plays or Azahar falls back without crashing.
- [ ] 5.4 *Sound emulation* Fast / Accurate / Accurate multithreaded: the game starts under each; note performance.
- [ ] 5.5 Toggle *Stretch sound…* and *Keep sound at full speed*: audio behaves differently when the game dips below full speed.
- [ ] 5.6 Settings choice per game: a fast game on the default, the slow one on the best combination — each keeps its own.
- [ ] 5.7 Confirm the defaults shown match what Azahar has (`Default: OpenGL`, `Default: Fast (HLE)`, `Default: Automatic`) and tell me if *audio stretching* really starts On or Off in a fresh Azahar (the source and the installed config disagreed).

---

## 6. Regression: earlier features

**Resume points** (Y / F4 on a platform → *Resume points*; on a game → *Resume point*)
- [ ] 6.1 RetroArch, DuckStation, PCSX2: resume is available (default On). Play, quit mid-game, start again: you are back where you left off.
- [ ] 6.2 Turn resume **Off** for a game: it starts from the beginning, in-game saves still sync.
- [ ] 6.3 Platform Off, game On: the game wins. Game "Same as the platform": follows the platform.
- [ ] 6.4 Azahar, Dolphin, PPSSPP, melonDS, RPCS3, xemu, Cemu, Xenia: the row says *Not available* and choosing it explains why (and that in-game saves always sync).

**Save sync**
- [ ] 6.5 Play, save in-game, quit: the save reaches the server. Delete the local copy (`DATA\saves\…`) and start again: the "Saved progress" box offers **Server / Local / New / Cancel** with sensible dates.
- [ ] 6.6 **Azahar:** a 3DS game with a cartridge save and extra data shows **one** "In-game save" line in that box (not two). Choosing Server restores both. No Azahar save *states* are synced.
- [ ] 6.7 **Dolphin GameCube:** after playing, the card file is `DATA\emulators\dolphin\User\GC\romm-<id>.<REGION>.raw` (region added by Dolphin) and the save appears on the server.
- [ ] 6.8 **Dolphin Wii:** the save folder syncs.
- [ ] 6.9 **Cemu:** Wii U saves sync (a zip on the server), and Cemu's "Getting started" window does not appear.
- [ ] 6.10 PSP, PS2, PS1 memory cards, RPCS3, Xenia, xemu: save and sync as before.

**Controllers and users**
- [ ] 6.11 **melonDS:** controller buttons work from the first start (PS4 pad: Cross = B, Circle = A, D-pad works, Options = Start, Share = Select). Xbox pad if you have one.
- [ ] 6.12 **melonDS:** the DS user name is your player name (up to 10 letters/digits) unless you set another.
- [ ] 6.13 **Dolphin Wii:** Wii Remote + Nunchuk on the pad; *Wii pointer* row per game (right stick / motion / reversed) still works.
- [ ] 6.14 RPCS3 and Azahar: controller works; Xenia: profile created and games save.

**Library, music, misc**
- [ ] 6.15 Soundtracks: select a game with one, it plays; moving away stops it; R2/RT/F6 pauses.
- [ ] 6.16 Fullscreen toggle (F11, or Settings → *Fullscreen*) and Settings → *Autoplay soundtracks* persist after a restart.
- [ ] 6.17 Server settings: change URL/user and reconnect; a wrong password shows "Connection failed" and keeps the old settings.

---

## 7. Edge cases

- [ ] 7.1 Offline: disconnect the network, start the app: library opens from cache, no error loop; a cached game plays; saves sync when the network is back.
- [ ] 7.2 Start with an emulator that isn't installed: "Emulator required" box → Install → progress → game starts.
- [ ] 7.3 Choosing a RetroArch core that isn't installed yet asks before downloading it, then plays.
- [ ] 7.4 A Sega CD game with each core: BIOS requirement is explained clearly if missing (no crash).
- [ ] 7.5 Corrupt `settings.json` (add a stray character): the app still starts, but with default settings, so it asks for your server login again (expected). Restore your backup afterwards.
- [ ] 7.6 Closing the app (About → Quit) while no game is running leaves no emulator processes behind (Task Manager).
- [ ] 7.7 Press play twice quickly: only one game starts (tell me if two emulators appear).

---

## 8. Updates (needs a published release)

You can only test the update flow once there is a release newer than the one installed. Plan:

1. Install **v0.4.0** (the installer from the [releases page](https://github.com/stevejackson80/RomM-Client/releases)). Normal install.
2. Publish **v0.5.0** (tag it from `main`; check the release workflow in GitHub Actions turns green).

**The release itself**
- [ ] 8.1 The workflow's three jobs pass (Windows installer, Linux AppImage, Publish release).
- [ ] 8.2 The release appears in the RomM-Client repository with `RommClient-Setup-0.5.0.exe`, `RomM-Client-0.5.0-x86_64.AppImage`, `SHA256SUMS.txt`, with its notes and pre-release flag.
- [ ] 8.3 `SHA256SUMS.txt` matches the downloaded files (`Get-FileHash`).

**Update check in v0.4.0**
- [ ] 8.4 Start v0.4.0: a moment after the library loads, an **Update available** box appears with *Version 0.5.0 is available (you have 0.4.0)*, the date, size and a readable summary of the notes (no markdown symbols, no table rows), and three buttons.
- [ ] 8.5 **Remind me later** (and closing the box with Esc): nothing is shown again at the next start within 6 hours. Edit `settings.json` → `UpdateRemindAfter` to a time in the past: it is shown again.
- [ ] 8.6 **Ignore this version**: not offered again at start-up. About → *Check for updates* still shows it. (Clear `IgnoredUpdateVersion` afterwards.)
- [ ] 8.7 About → *Check for updates* when up to date (run it in v0.5.0 later): "You're up to date".
- [ ] 8.8 About → *Check for updates* offline: "Couldn't check for updates" with a clear message; start-up offline shows nothing.
- [ ] 8.9 `"CheckForUpdates": false` in `settings.json` stops the start-up check.

**Installing**
- [ ] 8.10 **Download and install** (Normal install): progress shows the download, the app closes, the installer upgrades in place silently, and the **new version starts by itself**. About shows *Version 0.5.0*. Your settings, library and games are intact.
- [ ] 8.11 Repeat from a **Portable** install of v0.4.0: it upgrades in the same folder, stays portable (no `installed.marker`), keeps its `data` folder.
- [ ] 8.12 Tamper test (optional): a download that does not match its checksum, or has none, is covered by automated tests and cannot be forced from the app. Instead block `github.com` mid-download and confirm "Update failed" appears and the app keeps working.
- [ ] 8.13 After a release, `releases.json` on the `release-list` branch and in the RomM-Client-Releases repository both list it, with the other recent releases (the *Update list* job in the release run, or run the *Update list* workflow by hand; the `RELEASES_TOKEN` secret must still be valid). **Check for updates** then works without touching GitHub's API (a request to `https://api.github.com/rate_limit` before and after shows the same remaining count). If GitHub's limit has been used up and the file is missing, the message says GitHub is limiting checks and when to try again, not that the releases page could not be reached.
- [ ] 8.14 A version that still reads the old repository (1.0.2-rc.1 or earlier) is offered the new release and installs it, and the new version then finds the one after it.

---

## 9. Linux (when the machine is ready)

- [ ] 9.1 Download the AppImage, `chmod +x`, run it: starts, data lands in `~/.local/share/RomM-Client`, nothing is written inside the AppImage.
- [ ] 9.2 In-app update from AppImage v0.5.0 to a later one replaces the file and restarts.
- [ ] 9.3 Playing dialog: the emulator opens in front of the app (the window manager does this on Linux; confirm on your desktop environment, X11 and Wayland).
- [ ] 9.4 **Xenia Canary on Linux**: installs from the AppImage and runs (needs Vulkan), keeps `content` and its config in its own install folder (nothing new under `~/.local/share/Xenia`), saves sync. An install from before the AppImage keeps its saves.
- [ ] 9.5 **melonDS on a PlayStation pad** (Linux button numbers are a guess): note which buttons are wrong.
- [ ] 9.6 **Cemu** saves sync and the "Getting started" window is skipped.
- [ ] 9.7 Emulator choice and options: same checks as sections 3 and 4 (settings files live under `~/.local/share/RomM-Client/emulators/<id>/…`).
- [ ] 9.8 Azahar graphics API / sound output on Linux (defaults may differ from Windows).

## 10. Accounts and profile pictures

Back up `DATA` first. You need a second RomM user (on the same server, or another server).

- [ ] 10.1 After installing this version, the app opens as before, signed in as the same user, with the same library, history, saves and settings. The top bar shows your name and picture (RomM's profile picture, or your first letter on a colour if you have none). Menu has an **Accounts** row showing `<name> · <server>`.
- [ ] 10.2 `DATA` now has `accounts.json` and `app.json`. Nothing was moved: your `library.json`, `saves\`, `cache\` and `emulators\` are where they were.
- [ ] 10.3 The picture is the same one you see in RomM's own profile. (If it shows a letter although you have a picture set, tell me: the app asked the server for it in two places.)
- [ ] 10.4 Library → Accounts → **Add account**: the screen says *Add an account*, the server is filled in, the user is empty. Wrong password → *Connection failed* and nothing is added. Right details → the app reopens as the new user, with that user's own (empty until synced) library; it syncs on its own if auto-sync is on, or use Library → Sync library.
- [ ] 10.5 The second account's picture and name show in the top bar. Library → Accounts lists both, with *signed in* beside the current one. Clicking the name/picture in the top bar opens the same list.
- [ ] 10.6 **Switch to** the first account: it reopens with the first user's library, history and settings (their own emulator choices and options, their Continue playing row). Switching back and forth keeps each one's settings separate.
- [ ] 10.7 A game downloaded by one account is already downloaded for another account on the same server (no second download). Played time, saved progress and Continue playing are separate per account.
- [ ] 10.8 Shared emulator saves: play a Dolphin or PCSX2 game as account 1 and make progress; switch to account 2, play the same game: it starts fresh (account 1's save was set aside, and is **not** uploaded to account 2's server). Switch back to account 1: its progress is back.
- [ ] 10.9 RetroArch saves are separate per account (`accounts\<id>\saves\` for a new account).
- [ ] 10.10 Window mode (F11) and update choices are the same in both accounts.
- [ ] 10.11 **Remove** the second account (it asks first, default *Cancel*): it disappears from the list and its `accounts\<id>` folder is gone. Games already downloaded, and the emulators, are kept. Your RomM server is unchanged.
- [ ] 10.12 Removing the account you are signed in as reopens as the other one. Removing the last account shows the first-run *Connect to RomM* screen.
- [ ] 10.13 Library → **Server settings** still edits the current account's server/login.
- [ ] 10.14 Starting the app (with one account saved, as well as with several) shows **Who's playing?** with a large picture and name per account and an **Add account** tile. The account you used last is highlighted. Left/Right (or the stick) move, Select chooses, a mouse click works too, and Back asks about quitting. No top bar or menu on this screen.
- [ ] 10.15 Choosing the highlighted account opens the library as before; choosing another reopens the app as that account (no second question). **Add account** goes to the sign-in screen and Back returns to the picker.
- [ ] 10.16 With only one account the app starts straight into the library, as before.
- [ ] 10.17 Home page counts: after playing a game that uploads progress, going back to Home shows the saves / save states counts already up to date (no need to sync).
- [ ] 10.18 Library → Accounts → the account you are signed in as → Remove (confirm), while music is playing on Home: the app does not close. With other accounts left it returns to **Who's playing?** (when only one is left it opens that account); with none left it shows the **Connect to RomM** screen. Switching account and quitting while music plays also close cleanly.
- [ ] 10.19 Library → Accounts → an account → Remove first asks for **that account's** password (or API token) on the keyboard, with the characters hidden. The right one continues to *Remove this account?*; a wrong one (including another account's password) says *Wrong password* with **Try again / Cancel**, and the third wrong try says *Not removed*; nothing is removed in either case. Closing the keyboard with nothing typed cancels. This applies to the account you are signed in as too, and works with the network unplugged.

## 11. Discord status

Needs the Discord desktop app running and signed in. Use a second Discord account or a friend's view to see it from outside, or look
at your own profile card.

- [ ] 11.1 Settings → **Discord status** shows *Off*. Nothing appears on your Discord profile while you play.
- [ ] 11.2 Turn it on: a short box explains what is shown. The row now says *On*.
- [ ] 11.3 Play a game: Discord shows *Playing RomM Client* with the game's name, the platform and emulator (RetroArch shows the core, e.g. `Sega Mega Drive/Genesis on RetroArch · Genesis Plus GX`) and an elapsed time that starts when the emulator opens.
- [ ] 11.4 Close the game: the status stays through *Closing* and the saving of progress, then disappears about 8 seconds after the Now playing screen goes. Discord does not show *Playing RetroArch* (or another emulator) on its own in between.
- [ ] 11.5 Turning it off while a game is running removes the status at once; turning it on again shows the running game again.
- [ ] 11.6 Per account: turn it on for account 1 only. Playing as account 2 shows nothing; switching back to account 1 shows it again.
- [ ] 11.7 Close Discord, play a game (no error, the game starts normally), then start Discord during the game: the status appears within about 15 seconds.
- [ ] 11.8 Quit Discord and restart it while a game runs: the status comes back within about 15 seconds.
- [ ] 11.9 Quit the app while a game is not running: nothing is left on your profile.

## 12. Home music, platforms by manufacturer, downloading ahead of time

- [ ] 12.1 Home: move the highlight onto a game that has a soundtrack (♪ in its list): after about half a second its music plays and the footer shows it. Scrolling past quickly stays silent. Moving to a game without one stops it. Switching to another page, or opening a game list, stops it. With **Autoplay soundtracks** off nothing plays by itself.
- [ ] 12.2 Platforms: the platforms are under headings by manufacturer (Nintendo, Sega, Sony...), alphabetical, with **Other** last if any platform has none; inside a heading the oldest console comes first (NES, SNES, N64...). Each heading says how many platforms it holds.
- [ ] 12.3 Arrow keys / stick: left and right step through the platforms (over the next heading too); up and down go to the tile above or below, including the first tile of the next heading; up from the first row reaches the top bar. The page scrolls so the heading of a group is visible when its first platform is highlighted. A mouse click opens the platform's games.
- [ ] 12.4 A platform with no emulator installed says in the right-hand panel that it can be downloaded from Options. Options opens the platform's manager page; the emulator → **Install** (with its size) asks first; **Install** shows progress and can be cancelled; when done the panel says *Plays with ...* and a first game starts without installing anything. For RetroArch platforms it installs RetroArch and that platform's core (try a second platform: only its core is downloaded).
- [ ] 12.5 If the download fails (unplug the network), the message says why and nothing is left half-installed (a later retry works). The row disappears once the emulator is installed.
- [ ] 12.7 After an emulator download the box says a game still has to be downloaded first (it no longer says games can start straight away). With RetroArch already installed and only a core missing, the row, the question and the *Emulator required* box say **a few MB**, not ~200 MB, and only the core is downloaded. A long platform note in the right-hand panel wraps instead of being cut off.
- [ ] 12.8 Game list detail panel: a game that is not downloaded shows a **Not downloaded** chip (a downloaded one **✓ Downloaded**). A long description shows up to about seven lines and **Read the full description ›** under it. With a controller or keyboard, **Right** from the list lights the link up (Left, Up, Down or Back put the highlight back on the list); **Accept** while it is lit opens the whole text in a scrollable box (Accept anywhere else still plays). A mouse click on the link or the text does the same. It is not in the Options menu.
- [ ] 12.6 Game list: a game that is not downloaded has **Options → Download game** (with its size). It shows progress, can be cancelled, and on completion the game shows the ✓ and starts at once when played. A failure says why. A downloaded game shows **Remove downloaded game** instead.

## 13. PlayStation 3 game updates

Needs a PS3 game (an ISO or a folder/ZIP) that is downloaded, with RPCS3 installed. Wipeout HD Fury (BCES00664) has four updates; Skate 3 (BLUS30464) has one.

- [ ] 13.1 Options on a downloaded PS3 game shows **Game updates**. Games for other consoles, and PS3 games when RPCS3 is not the chosen emulator, do not show it.
- [ ] 13.2 A PS3 game that is not downloaded says to download it first; if RPCS3 is not installed it says so.
- [ ] 13.3 **Game updates** shows *Looking for updates* and then *Update available*, naming the installed version, Sony's newest, how many updates and their total size. **Cancel** changes nothing. (Delete `dev_hdd0\game\<title id>` in RPCS3's folder first to see the question again after a test.)
- [ ] 13.4 **Install** shows progress (each update downloaded, then installed), then *Updated*. Afterwards **Game updates** says *Up to date* at the newest version, and the game starts and runs the updated version.
- [ ] 13.5 A game Sony has no updates for says *No updates*. With the network unplugged it says it couldn't look for updates, and nothing is changed.
- [ ] 13.6 Cancelling during the download leaves no half-installed update (running **Game updates** again finds the same ones needed).
- [ ] 13.7 A PS3 game whose server folder has an `update` subfolder holding Sony-named `.pkg` files (sync first): **Game updates** says those are *taken from your RomM server*, installs them without contacting Sony for the files, and ends at the newest version.
- [ ] 13.8 With only some updates on the server, the question says how many come from the server and how many from Sony. With the network to Sony cut but the server reachable, the server's updates are still offered and installed.
- [ ] 13.9 When any update comes from Sony the question has **Install and save on server / Install only / Cancel** and explains that RomM moves a single-file game into a folder. **Install only** uploads nothing. **Install and save on server** installs, then says the updates are saved on the server; after a library sync the game has them in its update folder on RomM (a single-file game is now a folder game that still plays), and a second **Game updates** on another copy takes them from the server.
- [ ] 13.10 With an account or API key that may not add files, **Install and save on server** still installs the updates and then says they could not be saved and why.

## 14. Downloadable content (PSP)

Needs a PSP game folder on the RomM server with a `dlc` subfolder holding the packs (for example Wipeout Pure's, as folders or ZIPs). Sync the library first.

- [ ] 14.1 **Options → Download game** on such a game downloads the game and then its extra content (the progress text changes to *Downloading extra content*). Afterwards each pack is in PPSSPP's `memstick\PSP\SAVEDATA` (packs with a PARAM.SFO) or `memstick\PSP\GAME` (packs with a PARAM.PBP).
- [ ] 14.2 Starting a game that was downloaded before the DLC was added to the server fetches and installs the new packs; the game starts normally and the DLC shows up in the game (Wipeout: the extra tracks and ships).
- [ ] 14.3 Starting it again does not copy anything again, and works with the network unplugged (DLC already downloaded). If the server can't be reached and some DLC was never downloaded, the game still starts.
- [ ] 14.4 A PSP game with no `dlc` folder behaves exactly as before. Other consoles are unchanged.

### 14b. Downloadable content (Xbox 360)

Needs an Xbox 360 game on the RomM server with a `dlc` folder holding ZIPs of DLC packages (Project Gotham Racing 3's four packs were used). Rescan the library in RomM after moving files.

- [ ] 14.5 Starting the game downloads the packs and installs them. With a current Xenia each is the package file at `content\0000000000000000\<title ID>\00000002\<package name>` in Xenia's folder, with no header file; with one built before 24 August 2026, a folder of that name with a `.header` file under `Headers\00000002`. In the game the extra cars and tracks are there.
- [ ] 14.6 Starting again installs nothing and shows no message.
- [ ] 14.7 A ZIP with a damaged package (change a byte inside it) is not installed; a message names the file and says it may be damaged, once. The game starts and the next start says nothing.
- [ ] 14.8 DLC for another game in this game's `dlc` folder is left out with a message naming the game it belongs to.
- [ ] 14.9 A title update (a package of type 000B0000) in the game's `update` folder on the server is installed on starting: it is under `content\0000000000000000\<title ID>\000B0000\<package name>` with a `.header` under `Headers\000B0000`. Pinball FX2: with its updates in, the extra tables (Aliens vs. Pinball, Bethesda) launch instead of "Content package ... is not available". With several updates there (some sharing a package name), only the newest is under `000B0000`, an older one installed before is moved to `content\replaced-title-updates`, and `xenia.log` reports the newest version (Pinball FX2: `new version: 0.0.4.1`).
- [ ] 14.10 An Xbox Live Arcade game starts as the full game (not a trial) as a package file, as a ZIP (unpacked once, the ZIP removed), as unpacked files (Castlevania HD: starts from `default.xex`, not the playlist), and when RomM files the game's package under `dlc` (Pinball FX2). `license_mask = 1` is in `xenia-canary.config.toml` for these; a disc game leaves whatever value is there.
- [ ] 14.10a The packs of a game that checks their licence (Pinball FX2's tables) are unlocked: freshly installed; installed by 1.0.2-rc.1.1 or earlier and then started again (Windows, both before and after updating Xenia).
- [ ] 14.10b Windows, current Xenia: with every Xenia option set to something other than its default (including *Display resolution* and *Game language*), a game still starts.

### 14c. New files on the server

Needs a game that is already downloaded. Add a file to its folder on the RomM server (a new pack in `dlc`, an update in `update`, or a different game file), rescan in RomM, and sync the library.

- [ ] 14.11 Starting the game shows **New files on the server** with the new file under its heading (Game files, Updates or Extra content), its size and the total. Download, Ignore and Cancel are the buttons.
- [ ] 14.12 **Download** fetches the file and starts the game (Xbox 360: a new pack or title update is installed as in 14.5 and 14.9; PS3: a newer update on the server is installed in RPCS3). Starting again asks nothing.
- [ ] 14.13 **Ignore** starts the game without fetching it; starting again asks nothing; adding one more file to the server asks again.
- [ ] 14.14 **Cancel** (or Esc) does not start the game; starting again asks again.
- [ ] 14.15 Replacing the game's own file on the server with one of another size, then **Download**: the game is downloaded again and starts; saved progress is still there.
- [ ] 14.16 With the RomM server switched off or the network unplugged the game starts after at most a few seconds with no question, and starting another game within five minutes does not wait at all.
- [ ] 14.17 A game with nothing new starts as before with no question, on every platform (try a RetroArch game and a PSP game).

## 15. Feedback and reports

By default reports go to `https://api-romm-client.ijacks.co.uk`, which needs the service deployed. To try it against a local service (for example `dotnet run --project src/RommClient.AppHost`) set `"ReportsUrl": "http://localhost:5080"` in `app.json`. `"ReportsUrl": "off"` removes these options.

- [ ] 15.1 With `"ReportsUrl": "off"`, the About page has no **Send feedback** or **Report a problem**, and a failure dialog has only **OK**. Without it (or with an address) the About page has both and a failure dialog also has **Send error report**. An `http` address that isn't this computer is treated as off.
- [ ] 15.2 About → **Send feedback**: pick a rating (or *No rating*), type a message, choose whether to add an email address, and the review lists the rating, message, version and system. **Cancel** or closing it sends nothing; **Send** shows *Sent* with a reference. The report is in the `reports` table.
- [ ] 15.3 About → **Report a problem** runs five steps, each titled "Step n of 5": the area (choosing *An emulator* adds a list of emulators), a title of at most 60 characters (a counter shows; empty is refused), the steps to repeat it over several lines (the *New line* key; empty is allowed), an optional email address (a bad one is refused), then the review. Back (B / Esc) goes to the step before; backing out of step 1 or choosing **Cancel** sends nothing. The review lists the area, emulator, steps and the logs and details: your controller (name, UID, USB ids, SDL mapping), the emulator's last output and log files, and what the app has been doing; it says an issue is also opened in the private tracker and that the email is not put in it. After **Send** it says *Sent* with a reference like `K7QM-2XDF`, and the row is in the database with that reference and `Forward = 1` (waiting), or `2` with an issue number once a GitHub token is set; the GitHub issue quotes the same reference and lists the area, emulator and platform.
- [ ] 15.4 Cause a failure (for example `retroarch.exe` renamed so a game fails, or an unreachable server) and choose **Send error report**: the same steps start with the title, area, emulator and platform filled in (4 steps), and the review shows what the app showed with your server address, user name and folders replaced by `[server]`, `[user]` and `~`. Closing sends nothing.
- [ ] 15.5 Stop the reports service and try to send: the app says it can't be reached and offers **Try again** / **Close**; start it again and **Try again** sends. Sending more than 10 reports in 10 minutes says *You have sent a few reports just now*.
- [ ] 15.6 Nothing is sent without choosing Send: watch the service's logs (or the `reports` table) while using the app normally, including after errors. It stays empty until you send something.


## 16. Emulator updates

Needs a few emulators installed. To make one look old without waiting for a release, set the date it was installed back: delete its line in `emulators/installed.txt`, and set its folder's *Created* date to last month.

- [ ] 16.1 At start-up (with `"CheckForUpdates": true`, and not within a week of the last check: see 21.3), a turning sign reading **Checking emulators** shows beside the account while the check runs, and nothing covers the screen. Hover shows "Checking emulators. Click to stop."; clicking it asks, and **Stop** ends the check without changing anything.
- [ ] 16.2 When something is newer, a screen **Emulator updates are available** lists each (name, version, date), all ticked. Accept ticks or unticks a row; Options ticks or unticks all; the button says *Update all*, *Update 2*, and so on, and does nothing with nothing ticked. **Not now** (or Back) changes nothing and the same check next start offers it again.
- [ ] 16.3 **Update** downloads the ticked ones side by side, each line with its own bar; Back stops them and the screen says which were stopped. When done each line says *Updated* or why it could not be, and one failing does not stop the others. The emulator starts afterwards with its settings, saves and BIOS as they were.
- [ ] 16.4 Emulators → **Check for emulator updates** shows a progress box, then either the same screen, "Emulators are up to date", or "Couldn't check for updates" when offline.
- [ ] 16.5 On a platform's manager page (Options), an installed emulator or core has **Check for an update**; a not installed one does not. With a newer one it asks (*Download and install* / *Not now*), then installs with the same progress box as a first install, and says **Emulator updated**. It checks only the one you chose: a RetroArch core by itself, named in the box (*Gambatte is the newest build*), not RetroArch as well.
- [ ] 16.6 RetroArch cores update too: with a newer core, the list names it (*RetroArch core: gambatte*) and updating replaces only that core.
- [ ] 16.7 While a game is running the checks say "A game is running" and change nothing.
- [ ] 16.8 The emulators no longer ask about updates themselves: DuckStation, PCSX2, Dolphin, RPCS3, Azahar, xemu, PPSSPP and Cemu show no "update available" box at start (melonDS, Xenia and RetroArch do not check by themselves).

## 17. The top-bar pages (these replaced the main menu)

- [ ] 17.1 The bar reads Home, Platforms, Collections, Search, Library, Emulators, Settings, About. LB / RB (PgUp / PgDn) walk through all eight and round again. There is **no Menu button** on the bar and **no Menu hint** along the bottom, and Start / F10 does nothing on a page (it is still *Done* on the on-screen keyboard).
- [ ] 17.2 In a window narrower than about 1700 px only the page you are on keeps its name (the others are icons with a tooltip), so the *Syncing* / *Checking emulators* sign and your account are never hidden behind the tabs. Widen it: all names return.
- [ ] 17.3 **Library:** *Sync library* shows "Last: <date time>" (or "Not synced yet") and syncs; *Accounts* names the account and server and opens the list; *Server settings* opens the connection screen.
- [ ] 17.4 **Emulators:** *Check for emulator updates* and *Controller test* work as before. Below, every emulator the system can run shows *Installed* (RetroArch also "N cores") or *Not installed*.
- [ ] 17.4a Installed emulators and cores show their **version** before the date (*Installed · v1.22.2 · 21 Nov 2026*): one installed or updated by this build straight away, one installed earlier after the first update check that finds nothing newer. An update (the updates screen) reads *v1.22.2 → v1.23.0 · <date>* when the old version is known.
- [ ] 17.5 Open **RetroArch**: the frontend and every core, each *Installed · <date>* or *Not installed · a few MB* (or the size of the cores archive). Open an installed core: *Check for an update* names that core only, and *Remove* asks, then takes just that core off (RetroArch and the other cores stay).
- [ ] 17.6 Open any other emulator: *Install* (asks, shows its size) when missing; *Check for an update* and *Remove* when installed. *Remove* says saves and resume points are kept, deletes its folder, and refuses with "A game is running" while one runs.
- [ ] 17.7 **Settings:** *Fullscreen* and *Autoplay soundtracks* toggle; under **For <account>**, *Discord status* (On / Off / Not set up) and *Button style* (see 20). Settings are per account where marked.
- [ ] 17.8 **About:** *Check for updates* shows the version; *Send feedback* and *Report a problem* are missing with `"ReportsUrl": "off"`; *Quit* asks. Up from the first row of any page reaches the tab bar; Back (B / Esc) on a page returns to Home.
- [ ] 17.9 Pointer: on every new page the highlight follows a moving mouse, a click does the row, and the pointer is hidden while a controller is in use.

## 18. The platform manager (Y / F4 / Triangle on a platform)

- [ ] 18.1 It opens a page titled "<Platform> · emulators". At the top: *Resume points*, *Controls*, *Emulator options* and *Extra arguments* (the last two only when the emulator in use has them), each with its value. Below, **Emulators that can play it**: every emulator and RetroArch core, the default marked, the one in use ticked, each showing *In use · Installed · <date>*, *Installed · <date>*, or *Not installed · <size>*.
- [ ] 18.2 Choose one: the menu offers *Use for <platform>* (not for the one in use), *Install* (when missing) or *Check for an update* and *Remove* (when installed). *Use for* warns first when games on the platform have been played, and starts on **Cancel**.
- [ ] 18.3 *Install* asks with the size, shows progress, and the row then reads *Installed*. For a RetroArch core when RetroArch is already there only the core is added (a few MB if the cores archive is kept; about 230 MB the first time).
- [ ] 18.4 *Remove* of a core leaves RetroArch; *Remove* of the emulator deletes its folder. Saves, states and resume points are untouched: install it again and the progress is back.
- [ ] 18.5 Back returns to the Platforms page, whose panel now says *Plays with ...* or *Needs ...* to match.
- [ ] 18.6 A platform nothing can play shows "No emulator for this system on this computer".

## 19. Controls: the emulator's own, or Custom

- [ ] 19.1 On a platform you have never set up, *Controls* reads **Emulator's own**. Choosing it opens a menu: *Emulator's own (default)* and *Custom* (ticked as current), with a line explaining each.
- [ ] 19.2 The first game started on that platform shows a **Controls** note (it names the emulator and platform, says to check the emulator's own input settings, or choose Custom in this platform's options). OK starts the game. The note does not come again for that platform, nor for a platform set to Custom, nor for an emulator the app sets no controls up for.
- [ ] 19.3 With **Emulator's own** the app writes nothing about the pad. RetroArch: `retroarch.cfg` has no `input_player1_` lines and `input_autodetect_enable = "true"`, and the pad still works through RetroArch's own detection. A fresh PCSX2, DuckStation or Cemu has no pad bound until you bind one in its own input settings (the note says so).
- [ ] 19.4 Choose **Custom**: the controller screen opens at once. The game then starts with the pad set up as before (the mapping, remapped controls, toggles). *Controls* reads "Custom · <n> changed" (or "Nothing changed"), and its menu now also offers **Change the controls**.
- [ ] 19.5 Switch back to **Emulator's own**: RetroArch's `input_player1_` lines are taken out. Other emulators keep the bindings a Custom launch wrote until you change them in the emulator.
- [ ] 19.5a Emulators -> RetroArch -> **Controls for every RetroArch platform**: the value reads *Emulator's own*, *Custom* or *Mixed · n of m platforms Custom*; choosing one sets every platform RetroArch plays (not PlayStation while DuckStation plays it) and nothing you remapped is lost (switch back to Custom and the remaps are there).
- [ ] 19.5b The controller screen of Atari 2600, SG-1000, SC-3000, Atari 5200/7800, Lynx, PC Engine, Neo Geo, arcade, 3DO, Virtual Boy, Neo Geo Pocket, WonderSwan, ColecoVision, Saturn, Wii U, Amiga CD32, Intellivision, Vectrex, Magnavox Odyssey, Odyssey 2, Supervision, Pokémon Mini, CD-i and a computer (C64, Amiga) draws that console's own controller (not an Xbox pad), every control has a place, and pressing a button highlights the right one.
- [ ] 19.5c Saturn on Beetle Saturn (not yet tried by hand): the controller screen shows the Saturn 3D Control Pad, with an analog stick and a mode switch as well as the digital controls. Turn on *Use the 3D Control Pad* and start a game that reads the analog stick (NiGHTS into Dreams, Panzer Dragoon Saga): the stick moves it and Select flips the pad between analog and digital. With the switch off, or on any other Saturn core, the game still sees the digital pad.
- [ ] 19.5d Atari Jaguar on Virtual Jaguar (not yet tried by hand): the controller screen lists A, B, C, X, Y, Z, Pause, Option and the D-pad. Start a game and press each: A, B and C act as on a standard pad, X, Y and Z act as the Pro Controller's extra buttons (try a game that uses them), Select is Pause and Start is Option. Open the core's own menu: *Port 1 > Controller Type* reads *Pro Controller (6-button)*; a Team Tap or light gun chosen there stays chosen.
- [ ] 19.6 A platform you had remapped on an earlier release starts as **Custom** (nothing you set up is lost); everything else starts as Emulator's own. The setting is per account and platform and survives a restart.

## 20. Button style

- [ ] 20.1 Settings → *Button style* reads **Automatic** (no pad name). Its menu lists Automatic, Xbox, PlayStation, Nintendo, the current ticked.
- [ ] 20.2 Choose **Nintendo**: the row reads just *Nintendo*, and every hint, tab arrow, dialog and picture shows Nintendo button names at once. Plug in another pad, press a key or move the mouse: the names do **not** change. The pointer still hides while a pad is in use.
- [ ] 20.3 Back to **Automatic**: the names follow the pad (or keyboard) you used last again. The choice survives a restart and belongs to the account (another account is unaffected).

## 21. Stable RetroArch, and the weekly emulator check

- [ ] 21.1 A fresh RetroArch install reports `1.22.x` (`retroarch.exe --version`) and works with a Mega Drive game. The first core downloads the cores archive (about 230 MB) and takes about half a minute to unpack (an early one such as a5200 is ready in a second, a late one such as yabause takes the full time); every core the app offers is then kept as a zip in `emulators\.cores\v1.22.2-windows` and the big archive is deleted. A second core asks for only "a few MB", does not download again and installs in a moment.
- [ ] 21.2 An install made from the nightly build (before this release) is offered **one** move to the stable build, with its cores. After updating, RetroArch and its cores are not offered again the next day.
- [ ] 21.3 The start-up emulator check runs **at most once a week**: after one check, a second start-up inside the week shows no *Checking emulators* sign (set `EmulatorsCheckedAt` in `app.json` back eight days to bring it forward). Starting offline does not use up the week. *Check for emulator updates* on the Emulators page works at any time.
- [ ] 21.4 RetroArch reads the pad with its SDL2 driver: with a Custom platform a pad works from the first start even with another joystick (vJoy, a flight stick) connected.

## 22. Controller test

- [ ] 22.1 In a window (not fullscreen) move every stick and trigger in the **Controller test**: the dialog stays the same size and does not jump while the values change.

## 24. Saves are filed the way RomM's player files them

- [ ] 24.1 Play a game in RetroArch (Atari 2600, say), quit, let it sync. On the RomM server the save state and save are listed under the core's plain name (**STELLA2014**), not `RETROARCH-STELLA2014`. Open the same game in RomM's browser player: it loads that state and, when it saves, files its own under the same name, so there is one group of saves, not two.
- [ ] 24.2 A game whose progress is on the server under an older name (`retroarch-...`, or plain `retroarch`) is still found at the next start (no "saved progress" question when nothing changed). After you play and quit, its state shows under the new name on the server (moved, not duplicated).
- [ ] 24.3 The state is named the way RomM's player names its states: on the server `<game> [yyyy-MM-dd HH-mm-ss-fff].state` (not `<game>.state.auto`). Play, quit and sync twice: still one state from this app for the game (updated in place), its name carrying the new time.
- [ ] 24.4 Save a state in RomM's browser player for the same game, then start the game here: it asks about the saved progress (the web one is newer) and, if you take it, resumes from it. Play and quit: your state goes up as a new one beside it, and the web player's is untouched.

- [ ] 24.5 Leave the app open for over an hour (RomM's access token lasts about half an hour), then start a game that has to be downloaded and sync saves: no "401 Unauthorized" appears; it just works. (With an API key instead of a password the app cannot renew it: a message says to sign in again.)
- [ ] 24.6 A TurboGrafx-16 / PC Engine CD game stored on the server as a `.cue` and several `.bin` files (RomM adds a one-line `.m3u` to the zip it sends) starts in Beetle PCE instead of stopping at once (exit code 1) with the system card (`syscard3.pce`) from the server in place. A game with several discs still starts from its playlist.

## 25. Choosing who is playing

- [ ] 25.1 Start the app with sync on start-up turned on and pick a person: everything but their picture fades, a turning sign covers the picture, and the home page opens only once the library has synced. Do it for the account used last and for a different one.
- [ ] 25.2 Press Back while that sign is turning: the app stops waiting and opens the home page with the library it had.
- [ ] 25.3 With sync on start-up off, picking a person opens the home page at once, with no sign.

## 23. The cores RomM's web player uses

- [ ] 23.1 On a platform's manager page the **first** RetroArch core listed (marked default) is RomM's: NES FCEUmm, Atari 2600 Stella 2014, ColecoVision GearColeco, Saturn Yabause, PC Engine Beetle PCE, arcade MAME 2003-Plus. PlayStation, PSP and DS still default to DuckStation, PPSSPP and melonDS and also list RomM's cores (PCSX ReARMed, Beetle PSX HW, PPSSPP, DeSmuME ...).
- [ ] 23.2 **Nothing already saved moves.** On an install that played NES with Mesen before this build: after starting, NES's emulator is still Mesen (the manager shows it *In use*), and the game's save and resume point are there. Choose FCEUmm: that game starts fresh (own folder `saves\retroarch\fceumm_libretro\<id>`); choose Mesen again and the old progress is back.
- [ ] 23.3 On an install with no Mesen (or Stella, blueMSX, Beetle Saturn, Beetle PCE Fast, FBNeo) installed, those platforms use the new default and download its core on first play (a few MB once the cores archive is kept).
- [ ] 23.4 A RomM platform with another name (Game Boy Pocket, Nintendo DSi, Sega Mega Jet, Super Famicom variants, Master System II, Swan Crystal ...) shows the same emulators as the system it is.
- [ ] 23.5 **New systems** (try the ones you have games for): Amiga, Commodore 64 / 128, Amstrad CPC, ZX Spectrum, DOS, Doom, Atari 5200, PC-FX, CD-i. Each shows RetroArch with RomM's core, installs that core, starts a game (with firmware from the server where the system needs it), and saves and resume points sync. Note anything that needs a different file layout.
- [ ] 23.6 **Magnavox Odyssey** (Tennis, kept in RomM as a folder with TENNIS.MO1 and TENNIS.BO1): the first start downloads DOSBox Pure and Odyemu, then the court comes up with both players. The pad moves player 1 (D-pad or left stick), the shoulder buttons set English, A (bottom) serves; player 2 plays on the keyboard (Y/U, O/K, P/L, N to serve). With the .BO1 taken out of the folder in RomM, the game doesn't start and the message names TENNIS.BO1. Note whether the ball moves at a natural speed (DOSBox Pure's default CPU speed is used). Repeat on Linux, where saves and resume points must be named ODYSSEY. Esc doesn't close the game (the keyboard goes to the game); Start+Select on the pad does.
- [ ] 23.7 **DOS from GOG** (Dungeon Keeper, its GOG files zipped as one "Dungeon Keeper" folder): the first start says it's unpacking the DOS game, into a "Dungeon Keeper.dos" folder in "unpacked" beside the download; then the start menu lists C:\KEEPER.EXE and EJECT GAME.INS, and picking KEEPER.EXE plays the intro, not the CD picture. At the start menu's *Go to Command Line*, type `dir` and `cls`: every letter appears. Start+Select on the pad still closes the game. A second start doesn't unpack again. Saves and resume points are named "Dungeon Keeper", on Windows and on Linux (where the data folder is under `~/.local`). A DOS ZIP with its files at the top starts as before. Esc doesn't close the game; Scroll Lock gives RetroArch its keys back. A GOG game played from its ZIP with an earlier version: note what happens to its saves inside DOS and its resume point (a known issue).
- [ ] 23.8 **RetroArch's config folder** (the keyboard is set in DOSBox Pure's own override, `config/DOSBox-pure/DOSBox-pure.cfg` in RetroArch's folder): after a DOS game, start a C64 game and turn Game Focus on in RetroArch's menu for it, close it and start a DOS game, then the C64 game again: Game Focus is as the player left it.
- [ ] 23.9 **RetroArch's config folder on Linux:** 23.7's `dir` and `cls` typing check, the Magnavox Odyssey's start (23.6), and a CPC Plus cartridge (it runs on the 6128+, in colour) all work, and RetroArch's menu shows its config folder (Settings, Directory, Config) as the app's RetroArch folder's "config".

## 26. Window size and position- [ ] 26.1 In windowed mode, drag the window to a new size, close the app and start it again: it opens at that size, in the middle of the screen.- [ ] 26.2 From fullscreen, switch to a window (F11 or Settings): it comes back at the size last used and is centred horizontally and vertically on the screen it is on.- [ ] 26.3 Changing account or going back to "Who's playing?" keeps the size.
---
## Reporting

For each problem give me: the step number, what you did, what you expected, what happened.
Attach, when relevant:
- `DATA\logs\` (the newest file),
- `DATA\settings.json` (remove nothing; credentials are stored encrypted),
- the emulator's settings file from the table in section 0,
- a screenshot (the Playing dialog and menus are easy to misread without one),
- for command-line questions, the PowerShell output from section 0.

Things worth checking first when "an option did nothing": the settings file shows the value (so the app wrote it), the right emulator was used for that game (the Emulator row), and the option wasn't overridden by the game's own choice.
