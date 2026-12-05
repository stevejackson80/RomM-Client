# RomM Frontend

[![CI](https://github.com/stevejackson80/RomM-Client/actions/workflows/ci.yml/badge.svg)](https://github.com/stevejackson80/RomM-Client/actions/workflows/ci.yml)

A fullscreen, controller-driven client for a [RomM](https://romm.app) server, for Windows and Linux. It syncs your platforms
and games, then downloads, caches and plays ROMs locally, installing and configuring the emulators for you.

- .NET 10 with Avalonia (`src/RommFrontend.Desktop`), logic in `src/RommFrontend.Core`; builds natively (ahead of time) for Windows and Linux
- Run: `dotnet run --project src/RommFrontend.Desktop`
- Test: `dotnet test` (set `ROMM_NETWORK_TESTS=1` to also hit the real emulator download sources)

## Installing

Download the installer for your system from the [Releases](https://github.com/stevejackson80/RomM-Client/releases) page.

**Windows (x64)**: run `RommClient-Setup-<version>.exe` and choose a type:

- **Normal**: installs for your user with a Start menu entry and uninstaller; your data (settings, library, games, saves,
  emulators) lives in `%LOCALAPPDATA%\RomM-Client`.
- **Portable**: installs into a folder you pick (default `<system drive>\Games\RomM-Client`) and keeps the data in a `data`
  folder beside the program. Nothing else is touched unless you tick the optional Start menu / desktop shortcut boxes
  (those are not removed if you delete the folder). Delete the folder to remove it.

For a silent install add `/VERYSILENT`; add `/PORTABLE=1` for a portable one, `/DIR="path"` to choose the folder and `/TASKS="portablestartmenu,portabledesktop"` for
its optional shortcuts.

**Linux (x64, including Steam Deck / SteamOS)**: download `RomM-Client-<version>-x86_64.AppImage`, make it executable
(`chmod +x`, or tick "Allow executing as program" in the file's properties) and run it. It is a single file that needs no
install and no root, so it also works on SteamOS, where the system folders are read-only. Your data (settings, library, games,
saves, emulators) is kept in `~/.local/share/RomM-Client`; to keep it somewhere else, set `ROMM_DATA_DIR` before starting it.
Use a tool such as AppImageLauncher, or the file manager, to add it to your menu.

**A note about Linux:** it is built and runs, but it has had far less testing than Windows. The controller setup (the controller screen, the controller test and what each emulator is given for your pad) has only been tried on Windows, with Xbox-style and PlayStation pads. Please report what you find (About → Send feedback).

On a Steam Deck, in desktop mode, right-click the AppImage (or its menu entry) and choose **Add to Steam** to start it from
Game Mode.

Where the data lives, in order: the `ROMM_DATA_DIR` environment variable; the per-user folder above when the installer (or the
AppImage) left `installed.marker` beside the program; otherwise a `data` folder beside the program.

### Updates

The app looks for a newer version among this repository's [releases](https://github.com/stevejackson80/RomM-Client/releases) when it
starts (in the background) and whenever you choose **About → Check for updates**. When one is available you see what it brings
and can choose:

- **Download and install**: the file is downloaded, checked against the release's `SHA256SUMS.txt`, and installed. On Windows
  the installer upgrades your copy in place (a portable copy stays portable) and the app starts again; on Linux the AppImage
  file is replaced and started again. Your data is not touched.
- **Remind me later**: nothing is shown again until a start-up at least 6 hours later.
- **Ignore this version**: that version is not offered again by the start-up check (the menu still shows it, and a newer
  version is offered as usual).

The check only asks GitHub for the list of releases; nothing about you or your library is sent. It reads `releases.json`, a
plain file the *Update list* workflow keeps on the `release-list` branch, so it costs nothing against GitHub's API limit (60 requests an
hour per address for a program that isn't signed in, shared by everything on the same connection; a "not modified" answer still
counts, so caching would not help). Only if that file is missing does it ask GitHub's API, and if GitHub is limiting requests
then, the menu says so and when to try again, rather than blaming your connection. To switch the start-up check off, set
`"CheckForUpdates": false` in `settings.json`.

## Using it

1. First launch asks for the server URL and either username/password or a RomM client API token.
   Credentials are stored encrypted: Windows DPAPI (current user only) on Windows, a key file with owner-only permissions in
   `~/.config/romm-frontend` on Linux.
2. The library syncs on start and is saved to disk, so browsing works offline.
3. Pick a platform, then a game, and press **A**. If the platform's emulator is missing you are asked
   before anything is downloaded; it is then installed and configured automatically. The app looks for newer emulators (and RetroArch
   cores) itself at start-up, at most once a week (a "Checking emulators" sign shows), from the Emulators page and from a platform's options, and updates them in place
   with their settings and saves kept; the emulators' own update boxes are switched off.
4. BIOS/firmware the server holds for the platform is downloaded as needed, and the ROM is cached.
   Cached games launch with no network.
5. While a game runs this window stays where it is, under a full-window **Now playing** screen: the game's cover (a letter tile until
   it loads), its name and what plays it (RetroArch · Genesis Plus GX), chips for the platform, the emulator and whether it is resuming,
   this session's clock, the game's total and last play time, and a line of stages (emulator started, playing, saving progress) that
   follows what is really happening, through to sending your saves to the server. Close the game in the emulator as usual, press
   **Stop game** with the mouse, or hold **Back + Start** (**Share + Options** on a PlayStation pad) on a controller. The screen goes
   away by itself once the game has closed and its saves have been put away.

| Input | Action |
|---|---|
| D-pad / left stick, arrows | Navigate |
| A / Enter | Select / Play |
| B / Esc | Back |
| X / F3 | Search: on-screen keyboard with live matches on a controller, type-ahead dropdown on a keyboard |
| Y / F4 | Options for the selected game: your progress (status, completion, rating...), synced to the server, and for Wii games the pointer |
| LB / RB, PgUp / PgDn | Jump to previous / next letter |
| R2 / RT / F6 | Play / pause the selected game's soundtrack (pause or resume from any screen) |
| Start / F10 | Menu panel: sync library, server settings, fullscreen, quit |

Syncing the library (at start-up, after connecting, or from the menu) runs in the background: a turning icon and the word *Syncing* appear
at the top, left of your account, and nothing covers the screen, so you can carry on. Click the icon to stop it. A sync you asked for that
fails says so in a message; one at start-up fails quietly and keeps the library you had.
| B / Esc on the library screen | Quit (asks only "Quit or Stay", defaulting to Stay) |
| F11 | Toggle fullscreen |

Quit a RetroArch game with Start+Select on the pad. Other emulators use their own exit keys (Esc).

## The library screen

The Library screen is built around each platform having its own colour (Nintendo red, Sega blue, N64 green and so on):
the backdrop and the detail panel re-tint as you move between platforms. The panel on the right shows the platform's
logo, how many games you have, how many are downloaded, its BIOS files, which emulator plays it, and a fan of cover
art. A **Continue playing** row above the platforms lists the games you launched most recently; press Up from the top
row of platforms to reach it, then Accept to play.

The Platforms page is grouped by manufacturer (the family the server gives each platform, such as Nintendo, Sega or Sony; a
platform with none is placed by what it is, else under **Other**). Manufacturers are alphabetical, and inside each the oldest
generation comes first. The arrow keys move to the tile that is next to or above/below the highlighted one, crossing headings.

**Downloading ahead of time.** Press **Options** on a platform and choose **Download <emulator>** to install its emulator now
(for RetroArch, the platform's core too), so the first game does not wait for it. In a game list, a game's **Options** has
**Download game** to fetch the game now; a ✓ then marks it as downloaded and it starts at once when played. The platform's BIOS
files are still fetched when a game of that platform is first played.

On the **Home** page, a game with a soundtrack plays it when you stay on the game for a moment (the same *Autoplay soundtracks*
setting as the game list); moving on, or leaving the page, stops it.

## Data layout (`data` folder next to the executable)

`settings.json`, `library.json`, `history.json` (recently played), `covers\`, `cache\roms\<platform>\<id>\`, `cache\bios\<platform>\`,
`emulators\<id>\` (portable installs, config lives inside), `saves\`, `states\`.

## Accounts

Library → **Accounts** lists the users on RomM servers saved on this computer: switch to one, **Add account** (another user, or
another server) or remove one. Removing an account asks for that account's own password (or API token, for an account that signs in
with one), so only its owner can remove it: three wrong tries and it stays. (This is a check in the app, for people who share a
computer; anyone who can open the app's data folder can still delete files by hand.) Starting the app always shows **Who's playing?** first, with one big picture per account (the one used
last is highlighted; left/right and select, or click) and an **Add account** tile, even when only one account is saved. The library opens once someone is chosen.
The signed-in account's picture (the one set in RomM, or its first letter) and name are shown at the
right of the top bar; click it to open the list.

Each account has its own settings, library, play history, play stats, saved progress and local saves, kept in `accounts\<id>\`
(the account that was signed in before accounts existed keeps its files exactly where they were). Shared: the emulators, and the
downloaded games, firmware, soundtracks and covers of a server, so two users of the same server download a game once. Some
emulators keep a game's save inside their own folder; when another account plays the game, the first account's save is set aside in
its own folder (`accounts\<id>\parked\`) and comes back when that account plays, so one account's progress is never uploaded to
another's server. Window mode and update choices are the same for every account.

## Discord status

Settings → **Discord status** (off by default, and set per account) shows what you are playing on your Discord profile: "Playing RomM
Client", the game, the platform and emulator (for example *Sega Mega Drive/Genesis on RetroArch · Genesis Plus GX*) and how long you
have been playing. It stays until the game has closed and its progress is saved, plus a few seconds (Discord notices the emulator by itself and is slow to see it has gone), then disappears. The Discord desktop app has to be running on the same computer; if it is
not, or it is closed, the game is not affected and the status simply is not shown (it is looked for again every 15 seconds while a game runs).
The name after "Playing" is the name of the Discord application the app is registered under; to use your own, put its application id
in `settings.json` as `"DiscordApplicationId"`.

## Emulators

On Linux, RetroArch (with its cores) is used for the retro consoles, and these standalone emulators are installed as their
official AppImages (unpacked once, no FUSE needed): DuckStation, PCSX2, PPSSPP, melonDS, Azahar, Cemu, xemu, Dolphin, RPCS3 and Xenia
Canary (Xbox 360). Each keeps all its settings and data inside its own install folder, so nothing is written to your home folder.

| Platforms | Emulator |
|---|---|
| PS1 | DuckStation |
| PS2 | PCSX2 |
| PS3 | RPCS3 (installs `PS3UPDAT.PUP` from the RomM firmware on first run) |
| GameCube, Wii | Dolphin |
| Wii U | Cemu |
| 3DS | Azahar |
| DS | melonDS |
| PSP | PPSSPP |
| Magnavox Odyssey | Odyemu (a DOS program, downloaded once from pong-story.com) in RetroArch + DOSBox Pure. If a game has a `.BO1` overlay (Tennis does), keep it in the same RomM folder as its `.MO1`. Only Tennis has been tried (it starts on Windows); Odyemu's notes also list Table Tennis and Volleyball as playable. Untried with a pad and on Linux |
| NES, SNES, N64, GB/GBC/GBA, Genesis/SMS/Game Gear/SG-1000/SC-3000/Sega CD, 32X, Saturn, Dreamcast, Atari (2600, 5200, 7800, Lynx, Jaguar), PC Engine, PC-FX, Neo Geo, arcade, 3DO, CD-i, WonderSwan, ColecoVision, Intellivision, Vectrex, Odyssey 2, Supervision, Pokémon Mini, Commodore (64, 128, Plus/4, PET, VIC-20), Amstrad CPC, Amiga, ZX Spectrum, DOS, Doom, and more | RetroArch + libretro core |

**Which builds are installed.** Always each project's own release channel, never a nightly or preview build: RetroArch and its cores come from
libretro's **stable** release (its cores come in one archive of about 230 MB that has to be decoded from the front for any core, so the first core you install downloads it, takes about half a minute to unpack, and saves every core the app can offer as a small zip of its own, about 140 MB in all; the big archive is then deleted and each further core installs in a moment);
PCSX2, PPSSPP, melonDS, Azahar, Cemu and xemu from the project's latest GitHub release that is not marked a pre-release; Dolphin from its beta
channel; DuckStation from its `latest` release (its `preview` builds are not used). RPCS3 and Xenia Canary publish only continuous builds and have no
stable release, so their newest published build is used. RetroArch installed before the stable builds were used is offered an update once, to move over.

The Emulators page and a platform's manager page show the **version** of what is installed (`v1.22.2`, `2609b`...) next to its date, and an update says which version it replaces (`v1.22.2 -> v1.23.0`). A version is noted when something is installed or updated, and for what was installed earlier it is worked out the first time an update check finds nothing newer.

**The same cores as RomM's web player.** Where RomM plays a system in the browser (EmulatorJS), the first RetroArch core listed for it here is the
one it uses, so progress made in the browser and here uses the same core. The other cores RomM offers are choices too (the platform manager lists
them), and PlayStation, PSP and DS are played by their own emulators unless you choose RomM's core. Every other name RomM files a system under (for
example Game Boy Pocket, Nintendo DSi, Sega Mega Jet or the Super Famicom variants) is recognised as that system. The computers, DOS, Doom, Atari
5200, PC-FX and CD-i were added this way; they use the cores RomM uses and have not been tried by hand yet. Flash games (RomM plays them with
Ruffle) are not covered. The SG-1000 and SC-3000, which RomM's web player doesn't play, use PicoDrive: it reads both `.sg` and `.sc`
files, while Genesis Plus GX, the SG-1000's other choice, reads only `.sg`. The SC-3000's keyboard isn't supported, so BASIC and other
keyboard programs can't be used (not tried by hand yet). Where a default changed to match RomM's (NES, Atari 2600, ColecoVision, Saturn, PC Engine, arcade) the core that was the
default before keeps the save folders and server name it always had, so nothing already saved moves; the new default's saves are kept apart, and a
platform whose old core is already installed keeps using it until you choose otherwise.

Add or change emulators in `Core/Emulators/EmulatorCatalog.cs` and platform aliases in `PlatformCatalog.cs`.
PS3 games are usually kept on the server as one ZIP holding the game's folders; the app unpacks it once (removing the ZIP) and
starts RPCS3 on the game folder (ISO and PlayStation Store folders work too). Player 1 is mapped to the connected controller
through RPCS3's SDL handler with its own input profile (`romm`), so your own RPCS3 profiles are untouched. Saves
(`dev_hdd0/home/00000001/savedata`) sync per game, matched by the game's title ID from its `PARAM.SFO`; a game that keeps its
save folders under a different name isn't covered. Resume points aren't available for PS3 games (see Resume points).
Cemu (Wii U): saves sync too. Cemu keeps every game's saves in its emulated Wii U storage (`mlc01/usr/save/00050000/<title>`), so
whichever game-save folders a game wrote during a session are taken to be that game's: they are kept per game after it closes,
synced as one zip, and put back before the next start. Cemu's own system folders are never touched. The app also writes a minimal
`settings.xml` before Cemu's first start, which spares you its mouse-driven "Getting started" window.
Dolphin: GameCube pad 1 is mapped to the controller connected when the game starts (Dolphin's own gamepad bindings). Wii games get
an emulated Wii Remote with a Nunchuk on the same controller:

| Wii | Controller |
|---|---|
| A / B | A (south) / right trigger or B (east) |
| 1 / 2 | X / Y |
| - / + / Home | Back / Start / Guide |
| D-pad | D-pad |
| Pointer | right stick by default (moves the cursor like a mouse; click the stick to recentre); see below |
| Shake the Remote | right shoulder |
| Nunchuk stick / C / Z | left stick / left shoulder / left trigger |
| Shake the Nunchuk | click the left stick |

The pointer can be set for each Wii game: open the game's options (Y / F4) and choose **Wii pointer**: *Right stick* (works on any
controller), *Motion* (move the controller to point, like a real Wii Remote; needs a pad with motion sensors such as a PlayStation
pad) or *Motion, left/right reversed* (for a pad whose sensors report the other way round). The choice stays on this computer and can
be changed at any time.

Games that need to be tilted or swung (steering by tilting the Remote, for example) have no mapping yet. Saves sync with the server: each GameCube game gets a memory card
file of its own, and a Wii game's save folder is found from the game ID on its disc (ISO, WBFS, RVZ, WIA and CISO images; a GCZ
image can't be read cheaply, so its saves aren't synced). Resume points aren't available for Dolphin yet (see Resume points).
Nintendo Switch is intentionally not included.

### Extra content (downloadable content)

Put a PSP game's downloadable content on your RomM server in the game's own folder, in a subfolder called `dlc` (RomM files it
under the *dlc* category). It can be one folder per pack, or a ZIP per pack. When the game is downloaded or started, the app
fetches the files and copies each pack into PPSSPP: a pack with a `PARAM.PBP` goes to `PSP/GAME`, one with a `PARAM.SFO` (such as
WipEout's) to `PSP/SAVEDATA`. A pack that is already there is left alone. A game's folder on the server must hold the game and its
`dlc` folder together, so RomM treats it as a multi-file game.

**Xbox 360** works the same way, with Xenia Canary. Keep each pack in the game's `dlc` folder as a ZIP holding the package (the file named
by its content ID, with or without the folders it came in). Xenia can only install content from its own menu, so the app does what that
menu does. Before that, every package is checked (its header, its size and every block against the hashes in the package), and it must be
downloadable content for the game being started (the game's title ID is read from its `default.xex`). A package that fails is not installed;
the app says which one and why, once, and the game still starts. How a pack is installed depends on the Xenia you have. Current builds read
the package file itself, so it is copied into Xenia's `content` folder; a pack unpacked by an earlier version is replaced the next time the
game is started, if it is still in its `dlc` folder here. Builds before 24 August 2026 need it unpacked, with a header file beside it carrying
its licence, without which a game treats it as not owned. Moving saves between a current Xenia and an older one is untried.
Microsoft's signature can't be checked, so a package that was altered and re-hashed would pass.

Xbox 360 **title updates** go in the game's `update` folder, as the package files (or ZIPs of them). They are checked and installed the same way,
into Xenia's `000B0000` folder. Some games need one before their extra content will open: Pinball FX2's extra tables are refused ("Content
package ... is not available") until its updates are installed. Xenia applies one update, so of several only the newest is installed
(the version is read from the patch inside, not the file name). Older ones in Xenia, put there by the app or by hand, are moved to
`replaced-title-updates` in Xenia's `content` folder. A newer one already in Xenia is kept, even if the server now has only an older one. Keep only
the updates for your own release (region and disc revision) of a game in its `update` folder: a patch for another release does not apply.
If the wrong one got installed, delete its folder under `content\0000000000000000\<title ID>\000B0000` and its file in the game's
downloaded `dlc\update` folder (taking it off the server does not remove either), then start the game again.

**Xbox Live Arcade games** can be kept as one package file, a ZIP, or unpacked files (a folder with `default.xex` and `ArcadeInfo.xml`). A ZIP is
unpacked once next to where it was downloaded, and the app sets Xenia's `license_mask` to 1 so the game does not start as a trial. A game
that RomM files wholly under `dlc` (the game's own package among the extra packs) is found by its package type. Xenia can only start a
disc image, a `default.xex` or an arcade package, so a playlist beside a `default.xex` is replaced by the `default.xex`.
Other emulators do not use extra content from the server yet.

### Game updates (PlayStation 3)

A PS3 game's **Options → Game updates** looks up the updates Sony has for it (by the game's title ID, read from its folder or ISO),
and, when you say so, downloads them from Sony's update servers, checks each against Sony's checksum, and has RPCS3 install them
with no windows. Sony's updates build on each other, so every update newer than the installed version is installed, oldest first.
Nothing is looked up or downloaded until you pick it. The game needs to be downloaded first, and RPCS3 installed.

Updates can also live on your RomM server: put them in an `update` subfolder of the game's folder (keep Sony's file names, which
carry the version, for example `...-A0251-V0100-PE.pkg`). Where the server holds an update the app installs that copy instead of
downloading it from Sony (Sony's checksum still has to match), and if Sony can't be reached the server's copies are still offered.
When some updates come from Sony, the question offers **Install and save on server**, which also uploads them to the game's `update`
folder so they are there next time. That adds files to your library: RomM moves a game that is a single file into a folder of its own
to hold them, and the upload needs a RomM account (or API key) allowed to add files. A separate sign-in is used for the upload only;
the app's normal sign-in does not ask for that permission. Nothing is uploaded unless you choose it.

### New files on the server

When you start a game you downloaded earlier, the app asks the RomM server what it holds for that game now (it waits three seconds at most,
and with no answer the game just starts, and it does not try again for five minutes so that playing offline stays quick). If something is new or a different size from what this computer has, you are asked
**Download**, **Ignore** or **Cancel**, with the files listed: the game's own files, updates and extra content. Only what the game's emulator
can use counts: the game's files for every platform, downloadable content for PSP and Xbox 360, `update` files for Xbox 360, and for the
PS3 the updates on your server that RPCS3 does not have yet (Sony is not asked at start-up; **Game updates** in Options still does that).

- **Download** fetches them. If the game's own files are different the downloaded copy is replaced (saved progress is kept, and so is any
  extra content already downloaded; if the new download fails the old copy is put back); PS3 updates are installed in RPCS3 one after the
  other.
- **Ignore** starts the game as it is and does not ask again until the server changes further.
- **Cancel** does not start the game.

A game downloaded before this check existed has no record of its game files, so what the server lists the first time becomes the starting
point; its extra content is compared with what is on this computer straight away.

## Known issues

### Laggy or stuck analogue sticks and triggers while Steam is running (PlayStation controllers on Windows)

**What you see.** In a game, the analogue sticks and triggers respond late, or a stick sticks at full left or right. Steering in a racing game is the obvious case, but any game that uses the sticks or triggers can be affected, in any emulator that reads the controller directly (seen with Xenia and Project Gotham Racing 3). The buttons and the RomM Client's own menus usually feel fine.

**Why.** Steam Input takes over a PlayStation controller as soon as it connects while Steam is running (the Steam client, even in the background, with its default settings) and passes it on as a virtual Xbox controller. The emulator is then reading the real controller and Steam's copy of it, or only Steam's slower copy, and the input lags or doubles. Changing the emulator's own **Controller input** option (SDL, XInput, Automatic) does not get around it, because the problem is that Steam has the controller. Steam does not wrap Xbox controllers unless that is turned on in the same settings page.

**How to confirm it.** Quit Steam completely (right-click its icon in the system tray, then **Exit**; closing the window only hides it), unplug the controller and plug it in again, then play. If the sticks are fine now, it was Steam. Starting Steam again with the controller already plugged in often does not take the controller back, which can make the problem seem to come and go: it returns whenever the controller reconnects while Steam is running.

**How to fix it (do the first, or the second).**

1. **Turn off Steam Input for PlayStation controllers** (permanent):
   1. Open Steam and go to **Steam → Settings → Controller**.
   2. Turn **off** *Enable Steam Input for PlayStation Controllers* (in older versions of Steam, open *General Controller Settings* and untick *PlayStation Configuration Support*).
   3. Unplug the controller and plug it back in (or turn it off and on if it is wireless), so it is released.
   4. Play a game: the sticks should now respond normally, with Steam still running.

   This only changes how Steam treats the controller. Steam games that support PlayStation controllers natively keep working; a few that rely on Steam Input to remap the controller may need it turned back on for that game in its own *Controller* properties.
2. **Quit Steam before you play** (nothing to change permanently): exit Steam from the system tray, then unplug and replug the controller. Steam Input does not touch the controller while Steam is not running.

**Other tools do the same.** DS4Windows, reWASD, Xbox Accessories, Parsec and Sunshine/Moonlight also capture controllers or add virtual ones. If the problem persists with Steam closed, quit those too, or turn off their controller features, then replug the controller.

## Known limits

- On Linux the emulators need a working graphics driver (OpenGL or Vulkan); Xenia Canary needs Vulkan. Its Linux build has had less testing here than the Windows one.
- Emulator config is written only for the keys needed to launch fullscreen with BIOS found; it does not map controllers.
- Emulator versions are resolved at install time ("latest"); upstream packaging changes can break the catalog entry.

Delete the `data` folder to reset everything. The app must be installed somewhere it can write to
(not `C:\Program Files`).

## Application icon

`src/RommFrontend.Desktop/Assets/app.ico` holds 12 sizes (16, 20, 24, 32, 40, 48, 64, 72, 80, 96, 128, 256 px), each drawn
natively from vector geometry rather than scaled down, with simplified artwork at the smallest sizes.
Regenerate it (plus a 1024 px master PNG and a contact sheet) with:

```
dotnet run --project tools/IconGen -- src/RommFrontend.Desktop/Assets
```

## Button hints

The footer legend follows whatever you used last: Xbox pads show coloured A/B/X/Y and LB/RB, PlayStation pads show
Cross/Circle/Square/Triangle and L1/R1, and keyboard or mouse shows keycaps. Before any input it picks the connected pad.

## Search and text entry

On a controller, X opens an on-screen keyboard (D-pad to move, A types, X backspace, Y space, LB shift, Start done).
A list of matching games sits beside it; move right off the keyboard to pick one and jump straight to it. The game list
behind filters live as you type. The connect screen uses the same keyboard for the server URL and credentials.
With a keyboard or mouse you type directly into the search box and get a dropdown of matches (Up/Down, then Enter).
Every typed word must appear in the title, so "mario 3" finds "Super Mario Bros. 3".

## Sending feedback and reports

About → **Send feedback** and **Report a problem**, and a **Send error report** button on the failure dialogs (a download that failed, an
emulator that closed unexpectedly, a sync or update that failed), send a report to the project's reports service. Nothing is ever sent by
itself, and your server address, user names, passwords, computer name and folder names are taken out of the text first. A report never
includes your library or saves, and always carries the app version, your operating system and processor type.

**Report a problem** is a short wizard with the step shown at the top ("Step 2 of 5"); Back goes to the step before, and backing out of the
first step sends nothing:

1. **What is it about?** A list of areas of the app (an emulator, controller or input, connecting to your server, games and downloads, saves,
   installing or updating, sound, screens, something else). For an emulator you then choose which one.
2. **A short title** of up to 60 characters.
3. **How to make it happen again**, over several lines (optional: press Done with nothing typed to skip).
4. **An email address**, only if you want a reply (optional; kept private and never put in the issue tracker).
5. **Review and send.** The app gathers what helps (your controller's details, the chosen emulator's last output and log files, and a short
   list of what the app has been doing lately, kept in memory only) and shows **everything that will be sent**. It only goes when you choose
   Send; Back or Cancel sends nothing.

A **Send error report** from a failure dialog runs the same steps with the area, platform, emulator, title and what the app showed filled in.
When it is sent you get a short **reference** in two groups of four, such as `K7QM-2XDF`: quote it if you write in about the report.

Reports go to the project's reports service (`https://api-romm-client.ijacks.co.uk`). To send them somewhere else, or not at all, set
`ReportsUrl` in `app.json` in the data folder: another address (`https`; `http` is accepted only for this computer, such as
`http://localhost:5080` for development), or `"off"` to remove the report options from the app.

## Website and reports service

The project website (Blazor) and the reports API (error reports, feedback and problem reports, sent only when a player asks) live
beside the app in `src/RommClient.*`. Local development runs the site and the API in Docker through Aspire
(`dotnet run --project src/RommClient.AppHost`), against a PostgreSQL server you point it at. Deployment is `deploy/docker-compose.yml`. See [docs/WEBSITE.md](docs/WEBSITE.md).

## Continuous integration

GitHub Actions (`.github/workflows`), run on GitHub's own runners: `windows-latest`, and `ubuntu-24.04` for Linux (kept there so that
the AppImage still runs on older systems):

- **CI** (`ci.yml`): on pushes to `main` and every pull request it first lists the files the change touched
  (`.github/scripts/changed-areas.sh`, which has its own test) and checks only what they affect. Documents and the installer scripts run
  nothing; the desktop app (`src/RommFrontend.*`, its tests, `tools/`) is built with warnings treated as errors and tested on Windows
  (summary on the run page, `.trx` attached), tested on Linux, and compiled natively for `win-x64` and `linux-x64` with a check that controller
  and sound support load; the website and the reports service (`src/RommClient.*`) have their own build and test job. A change to the shared
  contracts, the solution, `global.json` or the workflow itself runs both, as does any file the rules do not know. Only when started by hand
  ("Run workflow") are the native builds kept for a day as `RommFrontend-native-<rid>` artifacts.
- **Release** (`release.yml`): pushing a tag such as `v1.0.0` builds the Windows installer (Inno Setup) and the Linux
  AppImage, checks that each one works (a silent portable install, and the AppImage's controller check), and attaches them with checksums to a GitHub Release (each build job adds its own
  file to the release, so nothing depends on Actions artifact storage, whose monthly allowance blocks uploads once used up).
  "Run workflow" builds them without publishing.
- **Emulator sources** (`emulator-sources.yml`): weekly and on demand, checks that every emulator download and
  libretro core still resolves, so an upstream rename is noticed before it breaks an install.
- **Dependabot** keeps NuGet packages and the actions themselves up to date.

`global.json` pins the SDK (10.0.100, rolling forward within the feature band) so CI and local builds match.

### The build machines

Not in use: the workflows were moved back to GitHub's runners. This is how to set up our own again (the Runner check workflow only
works with them). CI and releases then run on two virtual machines on an Unraid server, one for each system, each with up to four runners (more than one lets
builds overlap; a native AOT build uses a few GB of memory, so size the machine for the number of runners you start).

| | Linux | Windows |
|---|---|---|
| System | Debian **13** (not 12: the SDL3 library the app bundles needs glibc 2.38 or newer, and Debian 12 has 2.36) | Windows 11 **Pro** (Home cannot accept Remote Desktop, and has no Group Policy editor to stop it restarting for updates mid-build) |
| CPU | 8 vCPUs | 8 vCPUs |
| Memory | 16 GB, growing to 32 GB (dynamic) | 16 GB, growing to 32 GB (dynamic) |
| Runner labels | `self-hosted`, `Linux`, `X64` | `self-hosted`, `Windows`, `X64` |

**Installing the tools:** two scripts in `deploy/build-machines/` do it, and can be run again (what is installed is left alone; `-CheckOnly` / `--check` report what is installed and change nothing).
On Windows, from an elevated Windows PowerShell: `powershell -ExecutionPolicy Bypass -File deploy\build-machines\install-windows.ps1`. On Debian, as root:
`sudo bash deploy/build-machines/install-linux.sh --runner-user runner` (`--runner-user` also creates the user that will own the runners; the runner refuses to run as root).
The scripts do not install the .NET SDK (`actions/setup-dotnet` installs the latest 10.0 SDK on each runner the first time) or the runners themselves.

**What they install** (and so what the jobs use):

- *Both:* Git, and the GitHub CLI (`gh`) for the release jobs.
- *Linux:* clang and the zlib headers (`clang`, `zlib1g-dev`) for native builds; `curl` (the AppImage script downloads and checks `appimagetool`); the libraries the
  runner itself needs (ICU, OpenSSL). Headless UI tests and the sound and controller checks also want fontconfig and the ALSA and udev libraries. The script's package list was
  checked in clean Debian 13 and Debian 12 containers: on Debian 13 the core and UI tests, the native build with warnings as errors, and the controller and sound checks all pass; on
  Debian 12 the tests pass but the controller check cannot load SDL3 (glibc too old), and the script says so. Check `df /tmp` as well: the AppImage job builds in `/tmp`, and a `/tmp` held in memory has run out of room before (give it 8 GB or more).
- *Windows:* Visual Studio Build Tools with the **Desktop development with C++** workload (the MSVC compiler and the Windows SDK, for native builds), Windows PowerShell 5.1
  (included with Windows), and Inno Setup 6 for the installer (the newest 6.x: Inno Setup 7 is out, and the workflow asks for 6). The CI workflow adds the Visual Studio Installer folder (`vswhere`) to the path itself.
  Install Windows updates by hand at a quiet time and stop Windows restarting by itself (Group Policy, Windows Update, *Configure Automatic Updates*), because a restart
  kills a job half-way.

**Making the virtual machines in Unraid** (menu names vary a little between Unraid versions):

1. In **Settings, VM Manager**, set **Default VirtIO Windows Drivers ISO** (download the latest `virtio-win` ISO there, or put it in the `isos` share).
2. Add a VM from the Windows 11 template: Machine **Q35**, BIOS **OVMF with TPM** (Windows 11 needs UEFI and a TPM), primary vDisk bus **VirtIO**, 150 GB or more
   (Build Tools and four runners fill a disk), the Windows 11 ISO as the install ISO, the **VirtIO Drivers ISO** attached, and a VirtIO network.
   For a Debian VM, use its template with a VirtIO disk and network; Debian has the drivers already.
3. Windows Setup cannot see a VirtIO disk until you load its driver. On *Where do you want to install Windows?*, choose **Load driver**, **Browse**, then the VirtIO CD,
   `viostor`, `w11`, `amd64`, and pick **Red Hat VirtIO SCSI controller**. (With the SCSI bus, load `vioscsi` instead. Setting the bus to **SATA** needs no driver,
   but it is slower; builds are disk-heavy, so use VirtIO.) If setup wants a network and has none, load `NetKVM` the same way, or press Shift+F10 and run
   `OOBE\BYPASSNRO`.
4. Once Windows is installed, run `virtio-win-guest-tools` from the drivers disc (the balloon driver is what makes dynamic memory work).

**Runners** (up to four on each machine, each in its own folder and each with its own token): on GitHub, *Settings, Actions, Runners, New self-hosted runner* shows
the download and a registration token (valid for an hour; it is only used while configuring, the runner keeps its own credentials afterwards). For each runner, in its own
folder (for example `actions-runner-1` to `actions-runner-4`):

```
# Linux
./config.sh --url https://github.com/stevejackson80/RomM-Client --token <TOKEN> --name romm-linux-1 --labels self-hosted,Linux,X64 --unattended
sudo ./svc.sh install && sudo ./svc.sh start
```

```
# Windows (an elevated PowerShell)
.\config.cmd --url https://github.com/stevejackson80/RomM-Client --token <TOKEN> --name romm-windows-1 --labels self-hosted,Windows,X64 --runasservice --unattended
```

Never put a token in the repository. The runners can read the repository's secrets, so use the machines for this repository only, and if the source is ever made
public, do not let them build pull requests from forks.

## Games list and soundtracks

Inside a platform, each game is a row with its cover, regions and size; a ✓ marks games that are downloaded and a ♪
marks games with a soundtrack. The panel on the right shows the large cover, a summary and the Play button, tinted
with the platform's colour. The options menu (Y / F4, labelled **Options** in the footer) is a vertical menu of per-game settings.

**Soundtracks.** If a game has audio files on the RomM server (RomM's `soundtrack` category, e.g. the three Road Rash
games), the detail panel shows a soundtrack card. Press R2 / RT / F6 (or the card's button) to play it:

- MP3 tracks start playing while they download, so you can start almost instantly; the file is kept in the cache as it
  arrives. Other formats (OGG, WAV) are downloaded first, then played.
- Cached tracks play from disk with no server. "Save soundtrack for offline" in the options menu
  caches it on purpose.
- Playback continues while you browse (the footer shows what is playing; click it to pause) and stops when a game
  launches, since the emulator then owns the audio. R2 / RT / F6 pauses or resumes from any screen.

**Folder games.** Games stored in a folder (a ROM plus a soundtrack or manual) now download only their game file,
not the whole folder, and launch from it directly.

**Autoplay.** A game's soundtrack starts by itself shortly after you select it (it waits about half a second, so
scrolling past games stays quiet), switches when you move to another game with a soundtrack, and stops when you move
to one without, or leave the games list. If you stop it yourself from the options menu it stays off for that game
until you move on. Turn autoplay off with **Settings → Autoplay soundtracks**.

## Choosing the emulator

Each platform has a default emulator, but you can choose another for a whole platform or for a single game. Press
Y / F4 / Triangle on a platform or a game and choose **Emulator**. Only emulators that can really play that system on your
computer are listed: for example a Mega Drive game can use RetroArch with Genesis Plus GX (the default), PicoDrive or BlastEm,
while a Wii game can only use Dolphin. A game follows its platform unless it has a choice of its own, and the row says which
it is showing (`RetroArch · PicoDrive · this game`, `RetroArch · PicoDrive · from the platform`).

**Saves and resume points belong to the emulator that made them** (and for RetroArch, to the core: two cores keep them in
different formats). A game's progress under one emulator is therefore not seen by another. When you change the emulator of a
game that has progress (on this computer or on your RomM server), you are warned first; for a platform you are warned when
games on it have been played. Nothing is deleted: switch back and your progress is there again. RetroArch's usual core for a
platform keeps the save folders and server name it always had, so nothing already saved moves; any other core has folders of
its own. On the server RetroArch's saves and states are filed under the core's plain name (`stella2014`, `genesis_plus_gx`, `picodrive`), exactly as RomM's web player files what it saves, so the browser and this app share them. Earlier versions filed them as `retroarch-<core>` (or plain `retroarch`); those are still recognised, and a copy filed the old way is re-filed under the new name the next time it is uploaded. A state is named the way the web player names its states, `<game> [2026-11-21 14-52-58-014].state` (the game's name on RomM and the local time it was written), though RetroArch keeps writing `<game>.state.auto` on this computer. The resume point is the newest state of that game that the core made, whoever saved it, so a state saved in the browser resumes here and the other way round. This app keeps one state per game: its own is updated in place and renamed to the new time each time, and one saved by the web player is never written over (a new one goes up beside it).

## The pages of the top bar

Beside Home, Platforms, Collections and Search the bar has **Library** (sync, accounts, server settings), **Emulators** (check for updates,
the controller test, and every emulator with its install state: install, update or remove it, and for RetroArch each core),
**Settings** (fullscreen, autoplay, and the settings of your own account: Discord status and Button style) and **About** (app
updates, feedback, problem reports and Quit).

## The platform manager

Press Y / F4 / Triangle on a platform to open its manager page: that platform's Resume points, Controller, emulator options and
extra arguments at the top, and below them every emulator (and RetroArch core) that can play it, with whether it is in use and
whether it is installed. Choose one to use it for the platform, install it, check it for an update or remove it. Removing keeps your
saves and resume points; installing it again brings them back.

**Controls** on that page says who sets the controller up for the platform. **Emulator's own** (the default) leaves it to the emulator: you set the controller up in the emulator's own input settings, and the first game on a platform shows a note saying so. **Custom** has RomM Client map your controller automatically and lets you remap each control on the controller screen. RetroArch has one more switch: on its page of the Emulators list, **Controls for every RetroArch platform** sets every platform RetroArch plays to the emulator's own controls or to Custom in one go (it changes nothing you remapped), for a pad RetroArch never maps correctly itself. The controller screen draws each console's own controller: the Atari joysticks, Lynx, PC Engine, PC-FX, Neo Geo, arcade panel, 3DO, Virtual Boy, Neo Geo Pocket, WonderSwan, ColecoVision, Saturn and Wii U Pro Controller as well as Nintendo, Sega, Sony and Xbox ones; the home computers use a joystick.

## Emulator settings and arguments

Each platform and each game can have its own emulator settings, without knowing the emulator's command line. On the Platforms
page press Y / F4 / Triangle on a platform (its manager page); in a game list press it on a game. You find:

- **Emulator options**: switches and lists for common settings. Choosing **Default** (for a game: **Same as the platform**)
  leaves the setting to the emulator (or to the level above).
- **Extra arguments**: free text added to the emulator's command line, for anything the lists don't cover.

**Platform and game.** A game follows its platform unless it has a choice of its own. Every row says which it is showing:
`2x · from the platform` (inherited), `4x · this game (platform: 2x)` (the game differs) or `Default`. Choosing *Same as the
platform* in a game removes its own choice again.

**What the emulator does by default is shown.** A row you haven't touched says `Default: 1x (native)` instead of just
"Default", the choice list marks the default (`1x (native) · default`) and the note under it repeats it. Where the default
depends on your computer (for example Dolphin's graphics backend) or couldn't be confirmed, it just says `Default`.

**The options offered** are only ones the emulator really supports, checked against its own source or a settings file it
wrote. Some are command-line switches; others are values the app writes into the emulator's settings file just before it starts
(marked "file" below), for settings that have no switch:

| Emulator | Options |
|---|---|
| Dolphin | Internal resolution, aspect ratio, widescreen hack, anisotropic filtering, shader compilation, vertical sync, dual core, emulated CPU speed, graphics backend, show frame rate |
| Xenia Canary | Render resolution, display resolution, anti-aliasing, scaling and sharpening (FSR / CAS), vertical sync, frame rate limit, controller input (SDL / XInput / automatic), stick dead zone, vibration, a fix for missing Team Ninja characters, game language (builds before 19 May 2026 only) |
| PCSX2 | Fast boot; file: internal resolution, aspect ratio, widescreen patches, progressive-scan patches |
| DuckStation | Fast boot; file: internal resolution, PGXP geometry correction, widescreen hack, vertical sync |
| Azahar (3DS) | File: graphics API (OpenGL / Vulkan), sound emulation, sound output, sound stretching, keep sound at full speed, separate-thread drawing, accurate shader maths, internal resolution, vertical sync, whole-number scaling, background shader building, speed limit, swap the screens |
| RPCS3 (PS3) | File: resolution scale, anisotropic filtering, multithreaded graphics |
| RetroArch | Detailed log; file: vertical sync, smoothing, whole-number scaling, rewind, run-ahead |
| PPSSPP (PSP) | File: rendering resolution, texture filtering, anisotropic filtering, vertical sync, frame skipping, sound |
| melonDS (DS) | File: 3D renderer (software / OpenGL / OpenGL compute), OpenGL resolution, threaded software renderer, JIT, screen layout, screen sizes, rotation, whole-number scaling, swap the screens, and the DS owner's language, favourite colour and birthday (month and day; written with the setting that makes melonDS use them, which also applies your name) |
| Cemu (Wii U) | File (XML): graphics API, vertical sync, background shader building, upscaling filter, full-screen picture |
| xemu (Xbox) | File: render resolution, aspect ratio, fit to the window, vertical sync |

Every emulator has options; the text arguments are for anything the lists don't cover.

**Settings-file options and the shared file.** An emulator has one settings file for all its games, so the app puts back what
it changed: when a game (or its platform) chooses a value, the app remembers that it wrote it; when the next game chooses
nothing for that setting, the emulator's default is written back instead of leaving the earlier game's value behind. A setting
the app has never written is never touched, so changes you make inside the emulator itself are left alone.

**Text arguments** use the on-screen keyboard, which has `=`, `-`, `"` and `\` keys (Shift turns the quote and backslash keys into `(` and `)`). Put an argument that contains spaces, such as a path, in double quotes: `--config="C:\My Games\x.ini"`; text inside quotes is kept exactly as typed, everything else is tidied to single spaces. The final command line
is: the chosen options, then the text for the whole emulator (`ExtraArgs` in `settings.json`, keyed by emulator id), the
platform and the game, then the emulator's own arguments with the game last (several emulators only accept the game as the
last argument). Later text wins over earlier text when two set the same thing.

All of it is stored in `settings.json` (`OptionsByPlatform`, `OptionsByGame`, `ExtraArgsByPlatform`, `ExtraArgsByGame`; `AppliedConfigOptions` is the app's record of what it last wrote into the emulators' files).

## Controller setup

Which emulators use the screen, how, and what has been checked in a game is kept up to date in [docs/CONTROLLERS.md](docs/CONTROLLERS.md).

Every pad is different, and the app can't know where you want each button. On the Platforms page, press Y / F4 / Triangle on a platform and
choose **Controller** to see the platform's own controller (the NES pad, the PlayStation controller...) with the button of your pad that
drives each control (drawn as printed on your pad: Xbox, PlayStation or Nintendo style), and a list of the platform's controls.

- With nothing changed every control is the platform's **default**, a best guess at where it belongs.
- Choose a control and press Select, then press the button, trigger or stick on your pad you want for it (it waits eight seconds), or use
  Left / Right to step through the choices. Y / F4 / Triangle puts one control back; the last row resets the platform for that pad.
- Each pad has its own choices for each platform, saved at once. Pads are told apart by their USB ids (their name when they have none), so
  unplugging a pad doesn't lose them. Only the pad you are using (the one that last gave a command) is set up, so open the screen with
  the pad you want to set up. They belong to the computer, not to an account.
- Defaults put each platform control on the pad control that sits where it does on the platform's controller (an Xbox pad's A at the bottom, a Nintendo pad's A at the right), whatever is printed on your pad's buttons.

Choices are used by **RetroArch** (every core), **DuckStation** (PlayStation), **PCSX2** (PlayStation 2), **RPCS3** (PlayStation 3),
**Dolphin** (GameCube, and the Wii Remote with Nunchuk), **Azahar** (3DS), **melonDS** (DS), **xemu** (Xbox), **PPSSPP** (PSP) and
**Xenia Canary** (Xbox 360). The screen says under its title whether the emulator that plays the platform uses them; **Cemu** doesn't yet, so
changes for Wii U are kept until it does.

- **xemu**, **PPSSPP** and **Xenia** are only touched when you change a control (and put back when you undo them all), so they behave as before otherwise.
  xemu gets a per-pad mapping in `xemu.toml` (by the pad's SDL GUID) with your buttons; its sticks and triggers can't be moved, so the Xbox controller
  has no rows for them but four switches that **invert** the left and right stick X / Y. xemu's "auto bind" is switched off and only the pad in use is
  bound to port 1, and the pad's mapping in `xemu.toml` is rewritten from the controller screen on every launch (so a layout set by hand in xemu is replaced). PPSSPP keeps every pad in one `controls.ini`, one part per device on each line (`Cross = 20-96,10-189`: an Xbox-style pad is device 20, a PlayStation pad device 10). Every launch the app writes the pad in use's part of every control (buttons, the analogue stick, triggers) from the controller screen and keeps the other devices' parts; no other file is used. A binding that PPSSPP's own controls (Pause, Fast-forward, Analog speed) share with a control you mapped (for example the triggers) is taken off them, because PPSSPP ignores both when they conflict.
  Xenia has no remapping of its own, so with a changed control it is
  switched to its SDL input and given SDL's mapping for the pad rewritten to move the control (`SDL_GAMECONTROLLERCONFIG`).

- Platforms with a controller of their own on the screen: NES, SNES, Game Boy / Color / Advance, Nintendo 64, Mega Drive (also used for the 32X and Mega CD),
  Master System, Game Gear, SG-1000 (the SG-1000 II pad), SC-3000 (the SJ-200 joystick), Dreamcast, Atari Jaguar, PlayStation 1, 2 and 3, Xbox, Xbox 360,
  GameCube, Wii, DS and 3DS. Any other platform shows RetroArch's generic pad.
- Azahar's two sticks can be swapped but not changed one direction at a time; melonDS binds buttons only, so a trigger or stick chosen for a DS
  button is ignored. DuckStation and PCSX2 bind the first two pads, so a choice applies to both.
- Controls the player did not change keep the emulator's usual default; putting everything back restores them in the emulator's files too.
- Stored in `settings.json` as `ControllerChoices` and `KnownControllers` (the global file).

## Controller test (reporting a controller problem)

The Emulators page has a **Controller test**. It lists every joystick the computer has (including ones SDL does not recognise as a gamepad) and
opens the one you choose, with the one you are using first. The page shows its identity (name, SDL **UID** (GUID), USB vendor:product and
version, what SDL thinks it is, and how many raw buttons, axes and hats it has) and lights up every control as it is pressed or moved: the
gamepad controls (buttons, D-pad, sticks and triggers as the app sees them), and the raw buttons, axes (with how far each has gone) and hats.
While it is open the pad's presses are not commands, so every button, Back included, can be tested. To finish, hold any button for four
seconds (the count shows), or press Enter / Esc, or click Done.

The pad's UID is also looked up in the built-in controller database ([SDL_GameControllerDB](https://github.com/mdqinc/SDL_GameControllerDB),
zlib licence: a snapshot in `src/RommFrontend.Core/Controllers/Data`, refreshed with `tools/update-controller-db.ps1`). When it is known the
page shows its database name and dims the controls it does not have (they are not counted as missing); the report says what the database
lists and flags any difference. A pad that is not in the database is shown as such and expects every control.

Then **Describe the problem** (type what is wrong), and **Send a report** to send it as a problem report. As with every report you see
exactly what will be sent first (the device, a list of the controls and raw inputs that were or were not seen, what happened in order, and
your description) and nothing is sent unless you choose Send. It shows up as an issue titled "Controller: name (vendor:product)".
**Test again** and **Choose another controller** are there too. Without a reporting address the test still runs but cannot be sent.

## Resume points

A resume point lets you stop in the middle of a game and carry on from the same spot next time (it is the emulator's save state,
saved when you quit and loaded when the game starts, and synced with your server like any other save). It is separate from a
game's own saves (memory cards, battery saves, save folders), which are **always** kept and synced whatever you choose here.

It is on by default wherever the app can really drive the emulator, and you can change it per platform and per game:

- **Per platform:** on the Platforms page, press Y / F4 / Triangle on a platform and choose *Resume points* (default, on or off).
- **Per game:** open the game's options (Y / F4 / Triangle) and choose *Resume point* (same as the platform, on or off). A game's own
  choice beats its platform's.

| Emulator | Resume point |
|---|---|
| RetroArch (retro consoles), DuckStation (PS1), PCSX2 (PS2) | Available, on by default |
| Dolphin, PPSSPP, melonDS, RPCS3 | Not available yet: the emulator has save states, but the app can't make it save one when you quit and load one when it starts |
| xemu | Not available: its snapshots cover the whole Xbox disk, not one game |
| Azahar (3DS) | Not available: Azahar's developers say [save states are only for short-term use](https://azahar-emu.org/blog/understanding-save-states/) (an update can make older ones unusable), so only the game's own saves are synced |
| Cemu, Xenia | Not available: they have no save states |

Where it isn't available the choice is never offered; choosing the row explains why.

## Save files and versions

RomM can list emulator save files (`.srm`, `.sav`, save states such as `.gs0`) that were dropped into a ROM folder as
games. The app hides them, and shows ROMs that share a metadata id as one game, so your library matches what RomM's own
page shows. Other versions of a game (a hack, another region) are listed as "2 versions" and reachable from the game's
options menu ("Play version: ...").
