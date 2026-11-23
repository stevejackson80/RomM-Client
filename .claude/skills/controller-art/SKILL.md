---
name: controller-art
description: Draw, check or fix the controller outline for a platform (ControllerArt.cs and its PlatformControllers entry) by building it, rendering it and looking at it. Use whenever a platform or emulator is added or its controls change, or when an outline looks wrong.
---

# controller-art: a controller that looks like the real one

Two files describe one controller, and they must agree:

- `src/RommFrontend.Core/Controllers/PlatformControllers.cs`: the **slots** (id, label, the RetroPad button or emulator binding it maps to).
- `src/RommFrontend.Desktop/Views/ControllerArt.cs`: the **drawing**, with a spot for every slot id.

## 1. Get the facts

- List the real controller's controls from a source (the console's manual, the core's docs, a photo), not memory. For the mapping
  from a control to a RetroPad button, use `emulator-fact-check` and put the source in a comment, as the Vectrex entry does.
- Decide each control's slot id from the existing vocabulary: `a b x y l r l2 r2 l3 r3 start select up down left right`, stick
  directions as `ls_up`, `rs_left`, and so on. Reuse a similar finished platform's ids so the screen and the default bindings follow.
- If the platform has no pad of its own (keyboard and mouse only, like DOS, Doom and the PET), say so and why. Then it is
  deliberately left out of `ControllerArt`, and the list in
  `Every_platform_has_its_own_controller_and_drawing_except_those_with_no_pad_of_their_own` is updated to include it.

## 2. Draw it

Add an entry to `ByPlatform` in `ControllerArt.cs`, near a similar one, with a comment saying what the controller looks like.
The canvas is about 520 x 340. `Make(body, decor, rings, spots…)`:

| Part | Meaning |
|---|---|
| `body` | `new(x, y, width, height, cornerRadius)`: the shell shapes. Several overlapping shapes make handles and grips (SNES, N64). |
| `decor` | Extra shapes on top of the body: a screen, a keypad, a speaker grille. |
| `rings` | `(cx, cy, radius)`: circles for a stick well or a disc. |
| spots | The controls: `C(id, cx, cy, r, color)` round, `B(id, x, y, w, h, color)` rectangular, `DPad(cx, cy)`, `Stick(prefix, cx, cy, reach)`. |

Colours: `Red Green Blue Yellow Grey Pink`, the colours of the real buttons; leave it off for a plain button. Share a drawing
between platforms that use the same pad (as `MegaDrive()` serves genesis, 32X and Sega CD) and add the aliases, not copies.

What the tests enforce, and which lists you must edit:

- **Automatic, no edit:** `A_drawing_has_a_spot_for_every_control…` (`ControllerArtTests`) loops over every RetroArch platform, so a
  new drawing is checked as soon as the platform is in the catalog: every slot has exactly one spot and no spot has an unknown id.
  `Every_platform_has_its_own_controller_and_drawing_except_those_with_no_pad_of_their_own` also covers every platform.
- **Add the platform by hand** to the explicit lists: `A_console_with_its_own_controller_does_not_look_like_an_Xbox_pad` in
  `ControllerArtTests`, and the list of own-pad slugs in `ControllerMapTests` (the `foreach (string? slug in new[] { … })` loop
  beside the Vectrex and Pokémon Mini cases); add a label test there too when the labels are not the plain RetroPad ones.
- **Do not add it** to `Every_control_of_a_platforms_controller_is_drawn_on_it` (`ControllerConfigTests`). That theory lists only the
  older major consoles on purpose, and none of the recent own-pad platforms is in it.

## 3. Render it and look

A passing test does not mean it looks right. Render the controller screen for the platform and view the image with the Read tool:

- The helper is the `A_picture_of_the_screen` test in `tests/RommFrontend.Desktop.Tests/ControllerConfigTests.cs`. It draws the
  controller screen and saves `controller-<platform>.png` into the folder named by **`ROMM_CONTROLLER_SCREENSHOT`** (not
  `ROMM_SCREENSHOT_DIR`, which belongs to the page tests and does not draw this screen). Its platform list is hard-coded
  (`"snes", "ps3", "n64"`): temporarily change it to the platform you are checking, run
  `dotnet test tests/RommFrontend.Desktop.Tests --filter A_picture_of_the_screen`, view the picture, and **revert the list**
  (`git diff` must show no change to that file). The title on the screen is the platform's title; the helper passes the slug as
  the title, so a title that reads like a slug is the helper's input, not an app bug. The same helper hard-codes the emulator
  name "xemu" (and "Dolphin" for `wii`) and sets "uses these choices" only for `wii`, so the screen shows a line such as "xemu
  doesn't use these choices yet". That is the helper's fixed argument, not a statement about your platform: ignore it, or change
  those two arguments in your temporary edit along with the list.
- Point `ROMM_CONTROLLER_SCREENSHOT` at a folder outside the repo (the scratchpad or a temp folder) so the pictures are never
  committed.
- If you need a different setup (no pad, a certain emulator name), write a small temporary test modelled on that one and
  **delete it afterwards** (no probe tests left in the tree).
- Or run the app in the preview server and open the platform's controller page.

Check each of these:
- It reads as that console's pad, not an Xbox pad, and nothing is clipped or overlapping.
- Every control has a place and a readable label, and the proportions are sensible against a photo of the real controller.
- Button colours match the real buttons, and a pressed button highlights the right spot.
- It still looks right in the other button styles (Xbox, PlayStation, Nintendo) where labels change.

Adjust the coordinates, render again, and repeat until it looks right. Say which pictures you looked at.

## 4. Finish

Keep `docs/CONTROLLERS.md` and test plan item 19.5b in step (the `docs-sync` skill finds what is missing). Report: the controls and
where each came from, what was rendered and looked at, and what was not tried (a real pad, the real emulator's response).
