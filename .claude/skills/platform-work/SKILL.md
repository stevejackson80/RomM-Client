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

### 3a. Get a reference picture first

A drawing made from memory or from a similar platform's code comes out looking like that other platform. So before any code:

- **Ask the user for a photo before you do anything else in this section, and wait for it.** Say which pad it is for and what you
  need: the real pad photographed **straight on from above, square to the camera, with the whole pad in frame and nothing tilted**
  (a front view with the pad turned, or a view from an angle, shifts every position and makes the handles lean, and the drawing then
  copies the tilt). A manual diagram that is square-on will do. Do not start measuring or drawing until they answer.
- Do not go looking for a photo yourself in place of asking. A photo you found is a fallback only when the user says they do not
  have one: show it to them, say what is wrong with it (tilt, perspective, a different model), and get their OK before you measure
  from it. If they decline or there is none, **stop**: do not draw from memory.
- When the user sends a photo, check it before using it: is it square-on, is it the right model, is the whole pad visible? If not,
  say what is wrong and ask for another. Note where it came from in the code comment (3f); the user's own photo is credited as
  "supplied by the project owner", not by a URL.
- Use the pad's own controls, not a variant. Say which model the picture shows (for example the 6-button Genesis pad, not the
  3-button one). If the platform shipped several pads, pick the one the emulator's default maps to.

### 3b. Measure it, and write the numbers down

Before writing code, fill in this table from the picture and keep it (it goes in the code comment, see 3f). Use the pad's overall
width as 100% for every horizontal figure and its height as 100% for every vertical one, then scale to the 520 x 340 canvas.

| Measure | Example |
|---|---|
| Overall width : height | 2.6 : 1 |
| Silhouette in words | crescent, dips at the centre, long handles that curve down at both ends |
| Where the cable leaves | top centre (not drawn, but it tells you which edge is the top) |
| Each control: centre x%, y%, size as % of height, shape | `a` 62%, 75%, 9%, round |
| Counts and arrangement | 6 face buttons in 2 rows of 3, each row rising to the right; top row smaller |
| Shared sizes | all three top-row buttons the same size, smaller than the bottom row |
| Controls with no slot | Mode button on the side: not drawn, say so |

If you cannot fill a row from the picture, say so in the report instead of guessing it.

### 3b-1. Trace the outline from the picture's pixels (strict, never by eye)

The outer outline is the first thing anyone sees, and an outline placed by eye or from a few sampled points has been wrong every time
(fat handles, missing dips, shoulders rounded off). So the outline is **traced from the picture's pixels** and checked with a number.
Use the tools in `tests/RommFrontend.Desktop.Tests/ControllerPictureTools.cs`, which do nothing unless their variable is set:

1. **Save the picture to a file** if it is only in the chat (the session keeps pictures under its `images` folder; use that path). Work in
   the **file's own pixels**: coordinates read off a scaled-down view of it are wrong, and so is stretching it into a square canvas.
2. **Trace it.** `ROMM_PICTURE_TRACE="picture|output file|scale|canvas cx|picture cx|canvas cy|picture cy|colour threshold|cuts|tolerance|step|smoothing|zones"`, then
   `dotnet test tests/RommFrontend.Desktop.Tests --filter "FullyQualifiedName~ControllerPictureTools"`. A drawing unit is
   `canvas cx + (picture x - picture cx) * scale` (the canvas is 520 x 340). Run once to read the silhouette's extent from the first line of the
   output, then set the scale so it fills about 440 x 300 and the centre to the middle of its extent, and run again. The colour threshold is how
   far from the background colour (the mean of the four corners) a pixel must be to count (40 is a start; 25 for a pale pad on white; look at
   the result, because a shadow raises the edge and a too-high value eats a pale pad). **Cuts** (`x0,y0,x1,y1;...`) take a cable, a stand or a
   reflection out of the silhouette. Tolerance is in picture pixels: about 0.1% of the silhouette's width (1 for a 1000-pixel picture, 2 to 4 for a 2000-pixel one). **Step** (optional, default 255 = off) lets the background spread across soft gradients but not crisp edges, which removes a soft shadow; it fails on blurred pictures (an enlarged photo), so check the result. **Smoothing** (optional, a radius in picture pixels, 0 = none; about 0.4% of the width) rubs out speckle and ragged edges where a shadow or reflection meets the pad. **Zones** (optional, `x0,y0,x1,y1,threshold;...`) use a different colour threshold inside a rectangle: a dark pad with pale triggers needs a high threshold for the body and a low one only where the triggers are, in rectangles a reflection cannot reach; step them in along a curved corner. Read a few rows of the picture's brightness (a throwaway test) when you cannot tell a pale part of the pad from the background: if there is no edge in the numbers, no setting will find one, so cut at the visible end of the part. A shadow or reflection that touches the pad cannot always be separated: cut it with rectangles that are clear of the pad, and say in the report where it remains.
3. **Use the output as the outline**, as it is (`M x,y L x,y ... Z` goes into `MakeOutlined`). Do not thin it by hand, round it, or re-draw
   it from a few of its points. Pieces that are separate parts of the real pad (a trigger behind the body, a bezel) are drawn as further
   outlines; where they cannot be told apart in the silhouette, cut them out and trace them on their own with another run.
4. **Score it** (3e). A traced outline scores above 0.99; below 0.985 means a cut or threshold is wrong, not that it is "close enough".

Controls and plates inside the outline are still measured (3b) and checked in the overlay, but the outline itself is never measured.

### 3c. Choose shapes for what is there, not for what is easy

- Today `Make` draws **rounded rectangles** (body and decor, with a corner radius), **circles** (`rings`) and the spots
  (`C` round, `B` rectangular, `DPad` as four squares, `Stick` as four dots). It cannot rotate a shape or draw a curve, a cross-shaped
  D-pad or a circular well cut into a body. **That list is a starting point, not a limit on the drawing**: see 3c-2.
- Overlapping rounded rectangles can build handles, notches and a stepped silhouette (see `snes`, `n64`, `dreamcast`). Do not reuse
  another platform's body unless the picture really has that body: a similar pad is a place to start reading, not a template.
  Rendering the new one next to that platform's must show a different silhouette.
- **If the real shape needs something `ControllerArt` cannot draw, you change `ControllerArt` (and the code that draws it) so it can.**
  Do not approximate it with the shapes that exist, do not leave it out, and do not write "not matched" in the report and carry on.
  A pad that does not look like the real one is not finished, and "the drawing cannot do it" is never the reason it is allowed to
  look wrong. Follow 3c-2.
- Real controls keep their real relative sizes, rows and spacing. Do not put six buttons in a diamond because a diamond is the usual
  four-button layout; follow the arrangement in the picture. Small controls (Start, Select) are small and sit where the real ones do.
- Slot ids come from the existing vocabulary (`a b x y l r l2 r2 l3 r3 start select up down left right`, `ls_up`, `rs_left`…); reuse a
  similar platform's ids so the default bindings follow. Which physical button gets which id is a fact: check it with step 2.
- Leave `color` off for a plain button. Give a colour only where the real button has one (the screen shows the user's own pad
  glyph inside each spot, so a plain real button is correct).
- No pad of its own (keyboard and mouse, like DOS)? Say so, leave it out of `ControllerArt`, and add it to the list in
  `Every_platform_has_its_own_controller_and_drawing_except_those_with_no_pad_of_their_own`.
- Share a drawing between platforms with the same pad and add aliases, not copies.

### 3c-2. When ControllerArt cannot draw it

(The silhouette itself always comes from 3b-1, never from a hand-written path.) Work out which feature of the real pad is missing (a shape turned at an angle, a curved or tapering handle, a polygon or path for a
silhouette, an ellipse, a cross-shaped D-pad, a round plate set into the body), then add it, in this order:

1. **Extend the model and the renderer.** The data is `Part`, `Art` and `Spot` (`src/RommFrontend.Desktop/Views/`) and `Make` in
   `ControllerArt.cs`; they are drawn in `ControllerDiagram.cs`. Add the smallest general thing that does the job (for example a
   rotation on a `Part`, or a path or polygon part), not something written for one platform. New fields default to "no change" so
   every existing drawing stays exactly as it is. Native AOT rules apply: no reflection, no new trim or AOT warnings.
2. **Prove nothing else moved.** Render every platform that has art before and after (3e's helper, with its list set to all of them,
   then reverted) and compare the pictures of the pads that you did not change. Any difference you did not intend is a bug.
3. **Test it.** A test for the new feature (it draws, it stays on the canvas, the bounds test covers it) that fails without the change.
4. **Commit it on its own**, before the platform's own drawing, so it can be reviewed and reverted separately.
5. Then draw the platform using it, and carry on with 3d and 3e.

If the change is large (a new drawing model rather than a new field or two), stop and show the user the plan first, as `develop`'s
checkpoint says. That is a reason to ask before starting, not a reason to skip the work.

### 3d. Tests

The "every platform" ones pick it up from the catalog. Add the platform by hand to
`A_console_with_its_own_controller_does_not_look_like_an_Xbox_pad` and the own-pad slug loop in `ControllerMapTests`. Do not add it to
`Every_control_of_a_platforms_controller_is_drawn_on_it`. Passing tests say nothing about whether it looks right: that is 3e.

### 3e. Render it, put it next to the picture, and compare

`A_picture_of_the_screen` (`ControllerConfigTests.cs`) saves `controller-<platform>.png` into the folder named by
`ROMM_CONTROLLER_SCREENSHOT` (not `ROMM_SCREENSHOT_DIR`). Point it at the scratchpad, temporarily change its hard-coded platform list
to yours, run it in the background, then **revert the list** (`git diff` shows no change to that file). Its "xemu doesn't use these
choices" line is the helper's fixed argument, not your platform.

**First the numbers, then the eyes.** Before you look at anything, score the outline:
`ROMM_PICTURE_CHECK="platform|picture|scale|canvas cx|picture cx|canvas cy|picture cy|colour threshold|cuts|output folder"` (the same figures
and cuts as the trace) writes `check-<platform>.txt` (the outline score: the share of the combined area that the drawing and the picture
have in common, 1 is exact) and `check-<platform>.png` (white both, red only the drawing, blue only the picture; Read it). The score must be
**0.985 or more** and no red or blue patch may be a visible feature (a handle, a dip, a corner); fix the trace and score again until it is.
Then `ROMM_PICTURE_OVERLAY="platform|picture|scale|canvas cx|picture cx|canvas cy|picture cy|output folder"` draws the whole drawing over the
picture (`overlay-<platform>.png`: outlines red, controls green, plates orange); Read it and check the controls against the picture too.
Put the score and both pictures' paths in the report. Never tell the user a drawing matches without having run the score.

View the render and the reference picture one after the other with Read, then go through the 3b table row by row and write a one-line
verdict for each: silhouette, proportions, every control's position and size, counts and rows, what is missing. Then these checks:

1. **Cover the labels.** Could someone who knows the console name it from the outline alone? If it would be taken for another
   platform's pad (an SNES dumbbell, an Xbox pad), it fails, whatever the tests say.
2. Overall aspect ratio within about 10% of the picture. Each control within about 5% of the pad's width of its real position, and
   in the right row, column and order.
3. The same number of controls, in the same arrangement, with the same relative sizes.
4. Nothing clipped or overlapping; every control has a readable label; it still looks right in the Xbox, PlayStation and Nintendo
   label styles.

5. **Trace the outline.** Walk round the silhouette of the photo and then of the render: the direction and curve of every edge, where
   a handle slants or tapers, which corners are round and which are square. A difference you can see in the outline fails, even when
   the controls are in the right place.

Adjust and render again. **Do at least two render rounds**, and stop only when checks 1 to 5 pass. A difference is never accepted
because `ControllerArt` cannot draw it: change `ControllerArt` (3c-2) and render again. The only differences you may leave are ones
that come from the photo itself (lighting, shadows, or a cable), and you name each one. In the report, say which picture you compared
against and list every row that still differs and why.

**Then show the user, and let them decide.** Give them the path of your final render, say it is to be compared with their photo, and
ask whether it looks like the pad. Your own check (1 to 5) says when to stop adjusting, not whether the job is done: the user's answer
does. If they say it is not right, ask what is wrong (or for a closer or squarer photo if the photo is what limits it), change it, render
and ask again. Do not mark the pad finished, commit it as final, or start the reviews until they say it matches.

### 3f. Leave the numbers in the code

Above the entry, a comment gives the source of the picture ("supplied by the project owner", a URL, or a manual name; never the picture
itself, which is not committed),
which pad model it is, and the 3b figures that decided the layout. Whoever changes it later, and the reviewer, can then check the
drawing against the same numbers.

## 4. Docs

Plain, honest, short. Say what is untried and what the RomM server needs; never promise what the app does not do. Never move a platform
out of "not yet tried by hand" unless it was played by hand. Keep paired lists in step (19.5b and the controller doc). Write non-ASCII
text (for example "Pokémon") with Write or Edit and search the file for `Ã` afterwards.

## 5. Report

The place table, each fact and how it was checked, the reference picture you compared against and the 3b table with a verdict per row,
what you rendered and looked at, every row that still differs, and what was not tried.
