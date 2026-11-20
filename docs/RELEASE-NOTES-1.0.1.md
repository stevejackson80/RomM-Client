## What's new in 1.0.1

### Controllers
- A **Controller** screen for every platform (a platform's Options): the console's own controller on one side, your pad's buttons on the other, drawn the way they are printed on your pad (Xbox, PlayStation or Nintendo style). Change any control; your choices are kept for that model of pad. If your pad is labelled the wrong way, a **Button style** row sets it to Xbox, PlayStation or Nintendo.
- A **Controller test** in the menu: press every button and move every stick on any connected device and see that each one registers.
- Pads the system does not know are named and laid out from a built-in controller list, and given to the emulators too.
- Emulators are set up for the pad you are holding. Your choices carry into RetroArch, RPCS3, xemu, PPSSPP, melonDS, Dolphin, DuckStation, PCSX2, Azahar, Xenia and Cemu.

### Emulators
- **Cemu (Wii U)** now gets the keys from your server, a controller profile for the pad in use, sound on the default device, rumble, and a few options.
- **Emulator updates:** the app looks for newer emulators and RetroArch cores at start-up (a "Checking emulators" sign shows in the top bar), from the menu, and from a platform's options. Choose which to update and they download side by side. Your settings and saves are kept. The emulators' own "update available" boxes are switched off.
- melonDS: its joystick number, your name as the DS name, and language, colour and birthday options.
- The Discord status names the emulator without repeating the platform.

### Library and sync
- The library **syncs in the background**: a turning sign beside your name, nothing covering the screen, and a click on it stops it.
- **Collections load again** (the sign-in was missing a permission), and if part of a sync fails the app now says why.
- The playing screen draws the quit buttons as your pad's buttons.

### Feedback and reports
- **Report a problem** is a short step-by-step form, and every report gets a short reference (like ABCD-EFGH). You see exactly what is sent first, and nothing is sent unless you choose to.
- Reports go to the project's own service by default; set ReportsUrl to "off" to turn reporting off.

### Website
- A new site with Features, Platforms, Getting started and Download pages, using real screenshots.

### A note about Linux
The Linux version is built and runs, but it has had far less testing than Windows. The controller setup in particular has only been tried on Windows, with Xbox-style and PlayStation pads. Games have been played with a pad in RetroArch, RPCS3, xemu, PPSSPP, melonDS, Dolphin, DuckStation, PCSX2 and Cemu; Azahar and Xenia are set up but not yet tried in a game. If you try any of it on Linux, please tell us how it goes from Menu → Send feedback.

**Full Changelog**: https://github.com/stevejackson80/RomM-Client/compare/v0.8.3...v1.0.1
