# Controller remapping: what is covered

The controller screen (Platforms page, Y / F4 / Triangle on a platform, then **Controller**) lets a player move each control of a
platform's controller onto any control of their pad. This page records, emulator by emulator, how far that reaches and what has been
checked in a real game. **Keep it up to date: change it in the same pull request as any change to how an emulator is configured from the
screen.** The how-to-use description is in the README ("Controller setup").

Last updated: 2026-11-20 (Button style is a setting of the account, on the Settings page; Azahar played with an 8BitDo and a DualShock 4; Xenia played with an 8BitDo and a DualShock 4; xemu, RetroArch and RPCS3 played with a DualShock 4 as well as an 8BitDo; PCSX2 played with an 8BitDo and a DualShock 4; DuckStation played with an 8BitDo and a DualShock 4; Dolphin played with an 8BitDo and a DualShock 4; Cemu done and played with an 8BitDo and a DualShock 4; the mapping screen now shows only the platform's controller; the controller test was added; it now looks pads up in the controller database; Nintendo button style; pad button styles from padstyles.txt).

## At a glance

"Verified" means the owner has played a game with it and the controls did what the screen said. Everything else has unit tests (the right
file is written) but has not been tried in the emulator.

| Emulator | Platforms | Remappable | Not remappable | Verified in a game |
|---|---|---|---|---|
| **RetroArch** | every core | buttons, D-pad, triggers, both sticks | nothing | yes (8BitDo, DualShock 4, Windows) |
| **RPCS3** | PlayStation 3 | buttons, D-pad, triggers, both sticks | nothing | yes (8BitDo, DualShock 4, Windows) |
| **xemu** | Xbox | buttons, D-pad, stick clicks, stick inversion (switches) | moving a stick or trigger to another axis | yes (8BitDo, DualShock 4, Windows) |
| **PPSSPP** | PSP | buttons, D-pad, analogue stick, triggers | Windows with an Xbox-style or PlayStation pad only | yes (8BitDo, DualShock 4, Windows) |
| **melonDS** | DS | buttons, D-pad | triggers and sticks as DS buttons | yes (8BitDo, Windows) |
| **Dolphin** | GameCube, Wii (Remote + Nunchuk) | buttons, D-pad, triggers, both sticks | the Wii pointer is chosen separately (the Wii pointer option) | yes (8BitDo, DualShock 4, Windows) |
| **DuckStation** | PlayStation | buttons, D-pad, triggers, both sticks | nothing | yes (8BitDo, DualShock 4, Windows) |
| **PCSX2** | PlayStation 2 | buttons, D-pad, triggers, both sticks | nothing | yes (8BitDo, DualShock 4, Windows) |
| **Azahar** | 3DS | buttons, D-pad, triggers (ZL/ZR) | one direction of a stick (a whole stick can be swapped) | yes (8BitDo, DualShock 4, Windows) |
| **Xenia Canary** | Xbox 360 | buttons, D-pad, triggers, both sticks | nothing | March 2026 build only (8BitDo, DualShock 4, Windows); current builds untried |
| **Cemu** | Wii U | buttons, D-pad, triggers, both sticks, rumble | nothing | yes (8BitDo, DualShock 4, Windows) |

## Who sets the controller up

Each platform has a **Controls** setting (platform manager page, Controls): **Emulator's own** (the default) or **Custom**. With the emulator's own, the app writes nothing about the pad into the emulator: it reads the controller itself, and the player sets it up in the emulator's own input settings (RetroArch is still started on its SDL2 driver with autodetect on, and the buttons an earlier Custom launch wrote are taken out of its config). With **Custom** the app does everything below: it maps the pad it detects and the player can remap each control. The first game started on a platform with the emulator's own controls shows a note, once, saying where to go if the controls are wrong. A platform the player had already remapped before this choice existed starts as Custom. The controller database mapping (`SDL_GAMECONTROLLERCONFIG_FILE`) is still passed to every emulator in both modes: it only makes a pad SDL did not know visible.

RetroArch also has **Controls for every RetroArch platform** (Emulators page, RetroArch): one switch that sets each platform RetroArch plays (not one another emulator plays) to the emulator's own controls or to Custom. It changes only the mode, never what was remapped.

The controller screen draws each console's own controller (`Core/Controllers/PlatformControllers.cs` lists its controls, `Desktop/Views/ControllerArt.cs` draws it, and a test checks the two agree). The Atari 2600/5200/7800, Lynx, PC Engine/TurboGrafx-16, PC-FX, Neo Geo, arcade, 3DO, Virtual Boy, Neo Geo Pocket, WonderSwan, ColecoVision, Saturn, Wii U Pro Controller, Amiga CD32, Intellivision, Vectrex, Magnavox Odyssey, Odyssey 2, Supervision, Pokémon Mini, CD-i and the home computers' joystick were added with the RomM-matching cores; their button names and layouts follow each core's documented mapping and have not been checked against every core (the CD-i buttons are named as its core names them, Z, X, A and S; the Magnavox Odyssey has no core of its own, so its controls follow the DOS.YML the app writes for DOSBox Pure and Odyemu's KEYBOARD.DAT). Only the Commodore PET, DOS and Doom show the generic RetroPad: they are played with a keyboard, mouse or no pad of their own, and a test lists exactly these. In DOSBox Pure (DOS and the Magnavox Odyssey) RetroArch hands the core the whole keyboard (Game Focus, `input_auto_game_focus` 2), so letters RetroArch keeps for hotkeys reach the game; RetroArch's keyboard hotkeys don't work there, while the pad's Start+Select still closes the game (read in RetroArch's source, not tried with a pad). The setting goes in DOSBox Pure's own core override (`config/DOSBox-pure/DOSBox-pure.cfg` in RetroArch's folder; tried: RetroArch reads it and turns Game Focus on), so every other core keeps whatever Game Focus the player chose in RetroArch.

The Saturn is drawn as its 3D Control Pad (the analog one, with a stick and a mode switch). The stick is the left stick and the mode switch is Select, and both only do something when *Use the 3D Control Pad* is on and Beetle Saturn plays the game: the app then sets player 1 to the core's "3D Control Pad" device (id 261, from the core's source). The default Saturn core, Yabause, and the other cores are unchanged. This has not been tried with a game yet.

## How each one is done (Custom)

- **RetroArch** (Windows): the app uses RetroArch's SDL2 joypad driver (the stable build has no SDL3 one) and writes player 1's buttons
  straight into `retroarch.cfg` (the pad's layout with the player's choices, in RetroArch's numbering) with autodetect off, so they apply
  whatever the core. On Linux RetroArch keeps its own drivers and profiles, so nothing is written.
- **RPCS3**: a profile called `romm` is written for the pad (named as RPCS3's own SDL names it) and used with `--input-config romm`.
- **xemu**: the pad's entry in the inline `gamepad_mappings` array in `xemu.toml` is rewritten at every launch (only the values that differ
  from xemu's defaults). The original Xbox controller has four switches (invert left/right stick X/Y) instead of axis rows. xemu's auto
  bind is off and only the pad in use is bound to port 1.
- **PPSSPP** (Windows): the pad in use's part of every PSP control is written into `controls.ini` at every launch, keeping other devices'
  parts: device 20 for an Xbox-style pad (XInput), device 10 for a PlayStation pad. A binding that PPSSPP's own Pause, Fast-forward and
  Analog speed share with a mapped control is taken off them. Linux and other pad types are left to PPSSPP. The codes are the ones
  PPSSPP wrote itself for an 8BitDo and a DualShock 4 (the DualShock 4's right stick uses axes 11 and 12).
- **melonDS**: DS buttons are given as raw joystick numbers for the kind of pad (Xbox-style, PlayStation on Windows or Linux), and
  `JoystickID` is the pad's place in SDL's list of every joystick (flight sticks and virtual joysticks count). The DS owner's name,
  language, colour and birthday are separate (emulator options and the login).
- **Dolphin**: `GCPadNew.ini` / `WiimoteNew.ini` get the pad and the controls the player changed, using Dolphin's own control names.
- **DuckStation / PCSX2**: the first two SDL pads are bound to each control; a control the player changed replaces the pad's binding (a
  keyboard binding stays). When every choice is undone the defaults are written back.
- **Azahar**: SDL controller bindings in `qt-config.ini`; a stick is an axis pair, so it can move to the other stick but not one
  direction at a time.
- **Xenia Canary**: it cannot remap itself. With a changed control it is switched to its SDL input and given SDL's mapping line for the
  pad, rewritten to move the control (`SDL_GAMECONTROLLERCONFIG`). With nothing changed it keeps reading Xbox-style pads through XInput.
- **Cemu**: player 1's profile (`controllerProfiles/controller0.xml`) is rewritten at every launch for the pad in use, as a Wii U Pro Controller, rumble on. Cemu's SDL input names a pad by an exact GUID, and Cemu's SDL makes a different one from this app's for an Xbox-style pad (an 8BitDo Ultimate: `0300f53e…7200` in Cemu, `0300fa67…7801` here: Cemu reads it through the raw HID driver, the app through XInput). So the app runs itself with `SDL_XINPUT_ENABLED=0` (`RommFrontend --sdl-guids`) to see the GUID the HID driver gives, and the profile lists every GUID the pad may have (the driver tag `7200` is added where the HID GUID has none), each as its own `<controller>` (the ones not connected are ignored). When that GUID cannot be found, an Xbox-style pad on Windows gets Cemu's XInput input instead (no GUID; its Y axis is the opposite way to SDL's); with it found, only SDL is used, so a pad that fails to connect shows at once. Cemu's own Discord presence is switched off.

## The controller screen and the controller test

The mapping screen shows only the platform's controller: each control on it shows the button of the player's pad it uses, drawn the
way it is printed on that pad (the red B on an Xbox pad, the red A on a Nintendo pad, the red circle on a PlayStation pad; changed controls
are yellow), and the list on the right changes them. Only the controller being used (the one that last gave a command) is set up, and only while
it is connected; each pad keeps its own choices, which come back when it is next the one in use. A pad is drawn in PlayStation or Nintendo style when SDL says it is one, otherwise by the rules in
`src/RommFrontend.Core/Controllers/Data/padstyles.txt` (an exact USB product, then words in its name such as PS4, Switch or Xbox, then what
its maker makes), otherwise Xbox style. Nothing in SDL or the controller database says what is printed on a pad's buttons, so these
rules are our own knowledge: add a line when a pad is wrong, or the player sets **Settings -> Button style** (Automatic, Xbox, PlayStation or Nintendo). That is a setting of the account, not of one pad: a chosen style is used for every hint and picture whatever device is used, and Automatic follows the rules and the device used last (it changes only how buttons are named and drawn, not what is bound). The 8BitDo Ultimate 2 Wireless (Xbox-labelled) has its own product lines;
the other 8BitDo Ultimates are Nintendo-labelled. The app's button hints (Confirm, Back...) use the same three styles. Pads are named from the controller database
when it knows them exactly (so "8BitDo Ultimate", not "XInput Controller #1").

The Emulators page's **Controller test** is separate. It records a whole pad (identity by SDL GUID and name, every gamepad control, raw
button, axis and hat seen) and sends that with a description as a problem report, so an unknown or misbehaving pad can be worked out from
the report. It also looks the pad up in the built-in controller database (SDL_GameControllerDB, zlib licence, a snapshot in
`src/RommFrontend.Core/Controllers/Data`; refresh it with `tools/update-controller-db.ps1`): the name, and which controls the pad has, so
a control the pad lacks is dimmed and not counted as missing. It is not exhaustive and gives positions, not printed labels. See the README ("Controller test") and `ControllerCapture` (Core) / `ControllerTestDialog` (Desktop).

## Platform controllers on the screen

NES, SNES, Game Boy / Color / Advance, Nintendo 64, Mega Drive (also used for the 32X and Mega CD), Master System, Game Gear, SG-1000 (the SG-1000 II pad), SC-3000 (the SJ-200 joystick),
Dreamcast, Atari Jaguar, PlayStation 1, 2 and 3, PSP, GameCube, Wii, DS, 3DS, Xbox and Xbox 360 each have their own drawing and list.
Every other platform shows RetroArch's generic pad. Defaults put each platform control on the pad control at the same position (an Xbox
pad's A at the bottom, a Nintendo pad's A at the right).

## Known gaps

- PPSSPP on Linux, and PPSSPP with a pad that is neither Xbox-style nor PlayStation.
- melonDS cannot bind triggers or sticks, so a DS button chosen from one keeps its standard control.
- Azahar sticks cannot be changed one direction at a time; xemu cannot move a stick or trigger to another axis.
- Azahar does not open its window while a Bluetooth Nintendo pad (an N64 pad was seen) is connected: SDL stalls listing it. Switch that pad off before starting a 3DS game.
- DuckStation and PCSX2 bind the first two pads, so a choice applies to both.

## Keeping this page right

When an emulator changes: update its row in the table, its paragraph, and "Last updated". Move a row to "Verified" only after the owner has
played a game with it. Pad-specific facts (codes, file formats) are worth recording here too, with the pad they were read from.
