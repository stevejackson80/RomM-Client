# To do

Things worth doing that are not done yet. Move a line to "Done" (with the pull request) when it is finished. Bigger plans (a signed installer, for one) are in [`ROADMAP.md`](ROADMAP.md).

## Before the final 1.0.1 release

- [ ] **Publish the 1.0.1 release with the hand-written notes** in `docs/RELEASE-NOTES-1.0.1.md` (the generated list is every pull request title, including CI and website chores, and is what the update box would show). Everything else is tested; create the release first with `gh release create v1.0.1 --title "RomM Client v1.0.1" --notes-file docs/RELEASE-NOTES-1.0.1.md --prerelease` (drop `--prerelease` only if told it is stable). Creating the release also creates the tag on `main`, which starts the release run, and that run keeps notes that are already there.

- [ ] **Redeploy the website** (the container) so the new pages and pictures from #130 go live.
- [ ] Optionally walk the new test plan sections (17 to 22 in `docs/TEST-PLAN.md`) once on Windows before publishing: the top-bar pages, the platform manager, Controls, Button style, stable RetroArch and the weekly check. They are covered by automated tests but have only been tried by hand in part.

## Next release

- [ ] Pinball FX2 (Xbox 360, Xenia Canary 02d2cb5cc) hangs after leaving a table, while saving. `xenia.log` repeats the list of the game's two saves (Statistics, Local Highscores) without end. It also hangs with the packs unlocked by Xenia's own `--license_mask=-1`, so it doesn't depend on the headers the app writes. Build 60622f4 (December 2026) hangs the same way. The cause is in Xenia: `XamContentGetCreator` doesn't find a save stored as common content, so the game looks for it forever. The fix is proposed in [xenia-canary#1376](https://github.com/xenia-canary/xenia-canary/pull/1376) (open, tried on Windows only). Once it's merged and released: update Xenia from the Emulators page, check a table saves, then tick this.
- [ ] Xenia on Linux now takes the current AppImage. Tried under WSL only as far as where it keeps its files: play a game, save, and update an existing install on a real Linux machine. Check that no desktop entry appears in the home folder. An existing install keeps playing and is offered the AppImage as an update.
- [ ] *Game language* is hidden for current Xenia builds (Windows and Linux): they dropped `--user_language` and keep the language in `xconfig.settings`. Writing it there would bring the option back.
- [ ] Xbox 360 saves synced between a current Xenia and a March 2026 one: the current build writes a larger save header that the older one may not read. Try it both ways.
- [ ] Say in the next release notes: Xenia now comes from a different source and needs updating from the Emulators page, *Game language* no longer applies, and add-on packs are reinstalled as files.
- [ ] **SG-1000 / SC-3000** were added (PicoDrive; Genesis Plus GX is the SG-1000's other choice). Not tried by hand: play *Space Invaders* (a `.sc` file) with PicoDrive, check buttons 1 and 2 and Pause, and that a `.sg` game also starts in Genesis Plus GX. The SC-3000 keyboard isn't passed through by PicoDrive's libretro build (read from its source, not tried), so keyboard programs can't be used. Say in the next release notes.
- [ ] PicoDrive picks SG-1000 or SC-3000 from the extension only while its *Master System Type* option is Auto (`pico/media.c`), and the app doesn't set that option, so a player who set it to *Master System* for the SMS gets SG-1000 and SC-3000 games started as the wrong machine. Check it, and consider setting `picodrive_smstype` per launch the way `CpcCartridge.ApplyCoreOptions` writes `cap32.opt`.
- [ ] The SJ-150 and SJ-200 photos don't mark which button is 1 and which is 2: the drawings take the left one as 1. Check on a real pad.
- [ ] Xenia publishes several builds a day and the app takes the newest: consider pinning a tried one.
- [ ] **RetroArch under a data folder with an accented letter** (a Windows profile such as "José"): saves are now filed under the core's real name, and the core's firmware folder, the Caprice32 cartridge options and the Saturn 3D pad setting follow that name again. Saves and states an earlier version kept under the core's short 8.3 name ("SNES9X~1") are moved over on this computer. Say both in the next release notes. Still open:
  - The game is also given RetroArch by its short path, so its save is named after that ("SUPERM~1.srm" for "Super Mario World.sfc"), is filed on the server so, and can change name if the game is downloaded again beside similar names. Giving RetroArch a plain-letter link in a plain-letter folder would fix it; then carry the old save over as the core's folder is.
  - Copies on the server filed under the short core name ("SNES9X~1") aren't recognised, so a computer without its own local copy (a fresh install) doesn't see them. Nothing is overwritten: the sync asks. Say so in the next release notes.
  - Saves and states are only carried over when no other core of the game's platform starts with the same six letters, since such cores can swap short names after a reinstall. That leaves out some usual cores: snes9x on the SNES (snes9x2010 is a SNES core too), stella on the Atari 2600, mame2003 and others. Nor are cores whose short name Windows hashed (after four names alike, "MEDNAF~1" gives way to names like "ME1A2B~1"), such as the mednafen and vice cores. Their old progress stays in the short-name folder ("saves/retroarch/SNES9X~1/<game id>" and the same under "states"), where a player can move it by hand; name that in the release notes, and consider offering it in the save menu. Where a save was in both places, the newer is kept and the other set beside it as "<name>.old", which no screen shows yet and "Delete local save" leaves behind.
  - Not tried with a real RetroArch launch under such a folder.
- [ ] **The update notes do not draw Markdown tables.** In the app's update dialog (`UpdateNotes.Blocks`) the *Supported emulators* table of the 1.0.1 notes shows as plain lines (the header row and every row joined with dashes, no columns). Draw a table as a grid, or write the table in the release notes as a list instead, and look at the dialog with the real notes (`docs/RELEASE-NOTES-<version>.md`) before the next release.

## Known gaps (from `docs/CONTROLLERS.md`)


- [ ] PPSSPP on Linux, and PPSSPP with a pad that is neither Xbox-style nor PlayStation. (PPSSPP on Windows reads pads through XInput/DirectInput, not SDL, so it never sees the controller database mapping either.)
- [ ] melonDS cannot bind triggers or sticks as DS buttons.
- [ ] Azahar sticks cannot be changed one direction at a time; xemu cannot move a stick or trigger to another axis.
- [ ] Azahar does not open a window while a Bluetooth Nintendo (N64) pad is connected: SDL stalls listing it. Switching the pad off fixes it; a way to start Azahar without waiting on it is not found (turning off SDL's HID driver works but loses PlayStation pads).

- [ ] Try the remaining systems by hand (starting a game, firmware from the server, saves): Arcade (MAME 2003-Plus: the romsets must match that MAME version, and a game that needs a BIOS zip wants it beside the game, so it needs thought). Tried and working: 3DO, Amiga, Amiga CD32, Amstrad CPC (cartridges need the 6128+ model, see `CpcCartridge`), ZX Spectrum, Atari 5200, CD-i, Neo Geo; the other Commodore machines share VICE with the C64 and are assumed to work. Flash (RomM plays it with Ruffle) is not supported.
- [ ] **Later**, when there are games for them: try DOS, Doom (needs a WAD), Neo Geo Pocket / Color, Pokémon Mini, PC-FX (needs `pcfx.rom`), ColecoVision (`colecovision.rom`), Intellivision (`exec.bin`, `grom.bin`), Vectrex, Odyssey 2 (needs `o2rom.bin`), Watara Supervision and WonderSwan / Color.
- [ ] The controller database mapping has never been tried in an emulator with a real unmapped pad (only checked in the app with a virtual joystick). Every emulator installed here except PPSSPP supports `SDL_GAMECONTROLLERCONFIG_FILE`; the Linux AppImages were not checked.
- [ ] `SoundtrackTests.Leaving_the_home_page_stops_the_music_it_started` failed once on CI (passes locally every time); if it fails again, make it deterministic.

## Done

- [x] A request that gets 401 after the access token ran out signs in again with the saved password and is sent once more (issue 137: a download failed with 401 after the app had been open for hours); several failing together renew it once.
- [x] A playlist (.m3u) that names one disc launches that disc: RomM adds a one-line playlist to the zip of a multi-file game (a .cue and .bin files on the server), and Beetle PCE could not open it ("Error opening CD" on Lords of Thunder), so the disc itself is launched; a playlist of several discs is still launched as a playlist.
- [x] RetroArch's saves and states are filed on the server under the core's plain name, as RomM's web player does (`stella2014`, not `retroarch-stella2014`), and old names are still recognised and re-filed when next uploaded. RetroArch states are named the way the web player names them (`<game> [date time].state`): one state per game from this app, updated in place and renamed, and a web-saved state is never overwritten.
- [x] One switch for every RetroArch platform's controls (Emulator's own / Custom), and each console's own controller drawn on the controller screen (Atari, Lynx, PC Engine, PC-FX, Neo Geo, arcade, 3DO, Virtual Boy, Neo Geo Pocket, WonderSwan, ColecoVision, Saturn, Wii U Pro Controller, computers' joystick). The layouts follow each core's defaults and are not checked against every core; Intellivision, Vectrex, Odyssey 2, Supervision, Pokemon Mini, CD-i and the Amiga CD32 have since been given their own (see CONTROLLERS.md); only the PET, DOS and Doom show the generic pad.
- [ ] **Try the Saturn 3D Control Pad with a game** (Beetle Saturn, *Use the 3D Control Pad* on): device id 261 is read from the core's source and its docs and has not been tried; also whether the analog L and R triggers need a deadzone choice. See TEST-PLAN 19.5c.
- [ ] **Try the Jaguar Pro Controller buttons with a game** (Virtual Jaguar): the app sets *Port 1 > Controller Type* to the six-button Pro Controller (`virtualjaguar_p1_device = "pad_pro"`) so X, Y and Z (RetroPad X, L2 and R2) reach the game. The key, value and buttons are read from the core's source and docs; the options folder name ("Virtual Jaguar") is the core's library name and has not been checked against a running core. Also confirm that Pause is the pad's Select and Option its Start in a game. See TEST-PLAN 19.5d.

- [x] The Emulators page and the platform manager show the installed version (and an update names the one it replaces), RetroArch cores included; installing a RetroArch core no longer takes half a minute each time: the stable archive is decoded once and every core kept as a small zip.

- [x] **Same cores as RomM's web player**: the RetroArch default core matches RomM's for every system it plays in the browser (NES, Atari 2600, ColecoVision, Saturn, PC Engine and arcade changed, save-safe: the former default keeps the original folders and server name, and an installed former default is kept), RomM's other cores are choices, its other platform names are recognised, and the missing systems (computers, DOS, Doom, Atari 5200, PC-FX, CD-i) were added.

- [x] **The main menu is gone**: Library, Emulators, Settings and About pages on the top bar (#126), the tab names go icon-only on a narrow window, and Menu / Start no longer opens anything (#126 and its follow-ups).
- [x] **Platform manager** (Options on a platform): the emulators and RetroArch cores that can play it, to use, install, update or remove; the Emulators page lists every emulator the same way (#126).
- [x] **Controls: Emulator's own (default) or Custom** per platform, with a note on the first game; platforms already remapped stay Custom (#128).
- [x] **Button style** is one setting per account on the Settings page (Automatic, Xbox, PlayStation, Nintendo); a chosen style holds whatever device is used. It replaced the per-pad row on the controller screen (#126 follow-ups).
- [x] RetroArch and its cores come from libretro's **stable** release (a one-time move for nightly installs); RetroArch uses its SDL2 joypad driver and player 1's buttons are written into `retroarch.cfg` for Custom (#122, #123).
- [x] The start-up emulator check runs at most **once a week** (#126 follow-ups); the controller test dialog no longer resizes while a pad moves (#127).
- [x] The solution file is `RommFrontend.slnx` (#129); the website and screenshots show all of the above (#130).
- [x] A "Button style" choice (Auto, Xbox, PlayStation, Nintendo) for a pad the rules in `padstyles.txt` get wrong (#120; now an account setting on the Settings page, see above).
- [x] The time of the last sync shows beside "Sync library" (now on the Library page).
- [x] **Controller database for the emulators** (first version, done): a pad SDL does not know as a gamepad, but the bundled SDL_GameControllerDB lists
  exactly, is given that mapping in the app and in every emulator it starts (`SDL_GAMECONTROLLERCONFIG_FILE`). Pads SDL already knows are never
  touched. Not yet tried in an emulator with a real unmapped pad (only checked in the app, with a virtual joystick; no such pad to hand). Open: whether
  to go further (the database's mapping for pads SDL already knows would change how every emulator reads them, so it is left alone for now).
- [x] xemu has a *Graphics renderer* option (OpenGL or Vulkan) (#118); xemu, Xenia, Azahar, PCSX2, DuckStation, RetroArch and RPCS3 played with an 8BitDo and a DualShock 4 (#116, #117).
- [x] rc.8 checked: the xemu renderer option (Vulkan) sticks, and no emulator shows its own "update available" box after updating and restarting the client.
- [x] Hand-written release notes for 1.0.1, and how to publish them (#115).
- [x] The website says plainly that Linux has had far less testing (the controller setup only on Windows) on the Download, Getting started and Features pages, and the README does too.
- [x] The Features page covers the controller screen and test, emulator updates, background sync and the problem report wizard, with new pictures.

- [x] Xenia: `license_mask` is set to 1 for Xbox Live Arcade games and otherwise left as it is, so a disc game started after an arcade game still has 1 (harmless for a disc game, and it never undoes a value the player chose).
- [ ] Xbox 360 title updates: pick by release as well as version. Xenia skips a patch made for another region or disc revision (it compares the patch's digest with the game's), and the app only compares version numbers. Two library entries that are different releases with one title ID share Xenia's update folder, so the higher one's update displaces the other's.
- [x] New files on the server: starting a game that was downloaded earlier asks the server what it holds now and offers Download, Ignore or Cancel for new or different game files, downloadable content, Xbox 360 title updates and the PS3 updates on the server. Not covered: the "Download game" menu, files removed from the server, and Sony's PS3 updates at start-up.
- [x] Emulator updates: a check at start-up (background, weekly), on the Emulators page and in a platform's manager page, a screen to update several at once, RetroArch cores included; the emulators' own update boxes are off.

- [x] Cemu (Wii U): server keys, the pad profile (SDL by Cemu's own GUID, XInput as fallback), sound, rumble, Discord off and extra options (#112); played with an 8BitDo and a DualShock 4.

- [x] Collections never loaded: the sign-in lacked `collections.read` (#109).
- [x] A visible notice when part of a sync fails: the Collections page and the status line say why, and the reason is kept with the library.
- [x] Unknown pads get their mapping from the controller database, in the app and in the emulators (first version).
- [x] Tests never reach the real internet: a window opened by a test cannot ask GitHub for updates.
