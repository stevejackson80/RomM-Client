# To do

Things worth doing that are not done yet. Move a line to "Done" (with the pull request) when it is finished.

## Before the final 1.0.1 release

- [ ] **Play a game with a real pad in Azahar.** Every other emulator has been played with an 8BitDo and a DualShock 4 and is recorded in
  `docs/CONTROLLERS.md`, which moves an emulator to "Verified" only after a game has been played with it. Record the result there (table, known gaps and
  "Last updated" line) and in the Linux paragraph of `docs/RELEASE-NOTES-1.0.1.md`.
- [ ] **Try the newest release candidate (rc.8):** the xemu *Graphics renderer* option (does choosing Vulkan stick?), and that Dolphin, Azahar, PCSX2, RPCS3 and xemu
  no longer show their own "update available" box (DuckStation is confirmed).
- [ ] **Publish the 1.0.1 release with the hand-written notes** in `docs/RELEASE-NOTES-1.0.1.md` (the generated list is every pull request title, including CI and website chores, and is what the update box would show). Once the items above are done, create the release first with `gh release create v1.0.1 --title "RomM Client v1.0.1" --notes-file docs/RELEASE-NOTES-1.0.1.md --prerelease` (drop `--prerelease` only if told it is stable). Creating the release also creates the tag on `main`, which starts the release run, and that run keeps notes that are already there.

## Good additions (not blocking the release)

- [ ] **A "Button style" row on the mapping screen** (Auto, Xbox, PlayStation, Nintendo), stored per pad, to fix a pad the rules in
  `Controllers/Data/padstyles.txt` get wrong (for example an Xbox-labelled 8BitDo Ultimate 2C). Held back for now.
- [ ] **Show when the last sync finished** (the "Syncing" sign's tooltip, or the menu's "Sync library" row).

## Known gaps (from `docs/CONTROLLERS.md`)

- [ ] PPSSPP on Linux, and PPSSPP with a pad that is neither Xbox-style nor PlayStation.
- [ ] melonDS cannot bind triggers or sticks as DS buttons.
- [ ] Azahar sticks cannot be changed one direction at a time; xemu cannot move a stick or trigger to another axis.

## In progress

- [ ] **Controller database for the emulators.** First version done: a pad SDL does not know as a gamepad, but the bundled SDL_GameControllerDB lists
  exactly, is given that mapping in the app and in every emulator it starts (`SDL_GAMECONTROLLERCONFIG_FILE`). Pads SDL already knows are never
  touched. Still to do: try it in the emulators with a real unmapped pad (so far only checked in the app, with a virtual joystick), and decide whether
  to go further (the database's mapping for pads SDL already knows would change how every emulator reads them, so it is left alone for now).

## Done

- [x] xemu has a *Graphics renderer* option (OpenGL or Vulkan) (#118); xemu, Xenia, PCSX2, DuckStation, RetroArch and RPCS3 played with an 8BitDo and a DualShock 4 (#116, #117).
- [x] Hand-written release notes for 1.0.1, and how to publish them (#115).
- [x] The website says plainly that Linux has had far less testing (the controller setup only on Windows) on the Download, Getting started and Features pages, and the README does too.
- [x] The Features page covers the controller screen and test, emulator updates, background sync and the problem report wizard, with new pictures.

- [x] Emulator updates: a check at start-up (background), in the main menu and in a platform's options, a screen to update several at once, RetroArch cores included; the emulators' own update boxes are off.

- [x] Cemu (Wii U): server keys, the pad profile (SDL by Cemu's own GUID, XInput as fallback), sound, rumble, Discord off and extra options (#112); played with an 8BitDo and a DualShock 4.

- [x] Collections never loaded: the sign-in lacked `collections.read` (#109).
- [x] A visible notice when part of a sync fails: the Collections page and the status line say why, and the reason is kept with the library.
- [x] Unknown pads get their mapping from the controller database, in the app and in the emulators (first version).
- [x] Tests never reach the real internet: a window opened by a test cannot ask GitHub for updates.
