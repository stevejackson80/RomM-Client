using RommFrontend.Core.Emulators;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// Each platform's own controller drawn roughly as the real one looks, with every control where it is on that controller and the
/// colours its buttons have. A control is named by its slot id (see <see cref="RommFrontend.Core.Controllers.PlatformControllers"/>).
/// A platform with no drawing here is shown on a standard gamepad, each control where it sits by default.
/// </summary>
internal static class ControllerArt
{
    private const string Red = "#F85149", Green = "#3FB950", Blue = "#58A6FF", Yellow = "#D29922", Grey = "#8B949E", Pink = "#DB61A2", Orange = "#F0883E", White = "#E6EDF3";

    private static Spot C(string id, double cx, double cy, double r, string? color = null) => new(id, cx - r, cy - r, 2 * r, 2 * r, true, color);
    private static Spot B(string id, double x, double y, double w, double h, string? color = null) => new(id, x, y, w, h, false, color);

    private static IEnumerable<Spot> DPad(double cx, double cy) =>
    [
        B("up", cx - 14, cy - 44, 28, 30), B("down", cx - 14, cy + 14, 28, 30), B("left", cx - 44, cy - 14, 30, 28), B("right", cx + 14, cy - 14, 30, 28),
    ];

    /// <summary>A D-pad with its arms touching, as a real cross is (by default each arm 20 across and 19 long).</summary>
    private static IEnumerable<Spot> CrossDPad(double cx, double cy, double width = 20, double length = 19)
    {
        double h = width / 2;
        return
        [
            B("up", cx - h, cy - h - length, width, length), B("down", cx - h, cy + h, width, length),
            B("left", cx - h - length, cy - h, length, width), B("right", cx + h, cy - h, length, width),
        ];
    }

    private static IEnumerable<Spot> Stick(string prefix, double cx, double cy, double reach, string? color = null) =>
    [
        C(prefix + "_up", cx, cy - reach, 10, color), C(prefix + "_down", cx, cy + reach, 10, color),
        C(prefix + "_left", cx - reach, cy, 10, color), C(prefix + "_right", cx + reach, cy, 10, color),
    ];

    private static Art Make(Part[] body, Part[] decor, (double, double, double)[] rings, params IEnumerable<Spot>[] spots) =>
        new(body, decor, rings, spots.SelectMany(s => s).ToArray());

    /// <summary>A pad whose body is paths, drawn in order (a shape behind the main one comes first).</summary>
    private static Art MakeOutlined(string[] outlines, Part[] decor, (double, double, double)[] rings, params IEnumerable<Spot>[] spots) =>
        new([], decor, rings, spots.SelectMany(s => s).ToArray(), outlines);

    private static readonly Dictionary<string, Art> ByPlatform = new()
    {
        ["nes"] = Make([new(50, 90, 420, 160, 10)], [new(70, 105, 380, 130, 6)], [],
            DPad(140, 170), [B("select", 225, 196, 50, 18, Grey), B("start", 290, 196, 50, 18, Grey), C("b", 385, 185, 22, Red), C("a", 440, 185, 22, Red)]),

        ["snes"] = Make([new(40, 120, 160, 150, 75), new(320, 120, 160, 150, 75), new(100, 140, 320, 110, 25)], [], [],
            DPad(115, 190),
            [B("select", 204, 203, 50, 18, Grey), B("start", 264, 203, 50, 18, Grey), B("l", 50, 92, 110, 22), B("r", 360, 92, 110, 22),
             C("x", 405, 156, 15, Blue), C("y", 373, 190, 15, Green), C("a", 437, 190, 15, Red), C("b", 405, 224, 15, Yellow)]),

        // The grey N64 pad, photographed square-on (supplied by the project owner). Overall 1.05 : 1 (about 338 x 317 here). Three handles: the
        // outer two lean in and taper to a rounded end, the centre one is longer and tapers to a narrow tip; a top tab carries the logo.
        // Controls, centre as % of pad width / height: D-pad 18/36 (plate 36 across), Start 50/33 round, B (green) 69/32, A (blue) 77/42,
        // C buttons a diamond at 83/28 (reach 12% of the width, each 6.5 across), stick well 50/52 round (20 across). L and R are the
        // shoulder buttons seen behind the top corners; Z is under the centre handle, so it is drawn on the handle. The cable is not drawn.
        ["n64"] = MakeOutlined(
        [
            // The L and R shoulder buttons, the darker wedges that show behind the top corners.
            "M 121.8,57 L 123,47.5 C 141,38 164,31 190.5,28 L 192.3,57 Z", "M 398.2,57 L 397,47.5 C 379,38 356,31 329.5,28 L 327.7,57 Z",
            "M 260,10 L 318.6,10 C 326.8,10 328.6,16.4 329,26.5 L 329.9,36.5 C 360.6,45.7 399.1,49.3 417.4,84.1 C 426.5,102.4 428.4,139 429.3,166.5 " +
            "C 430.2,203.1 431.1,230.5 422.9,248.8 C 415.6,267.1 393.6,270.8 379,258 C 366.1,247 360.6,221.4 358.8,197.6 C 357.9,182.9 357,175.6 351.5,174.7 " +
            "C 338.7,173.8 320.4,175.6 313.4,188.4 C 309.4,239.7 300.3,285.4 283.8,314.7 C 276.5,327.5 265.5,327.5 260,327.5 C 254.5,327.5 243.5,327.5 236.2,314.7 " +
            "C 219.7,285.4 210.6,239.7 206.6,188.4 C 199.6,175.6 181.3,173.8 168.5,174.7 C 163,175.6 162.1,182.9 161.2,197.6 C 159.4,221.4 153.9,247 141,258 " +
            "C 126.4,270.8 104.5,267.1 97.1,248.8 C 88.9,230.5 89.8,203.1 90.7,166.5 C 91.6,139 93.5,102.4 102.6,84.1 C 120.9,49.3 159.4,45.7 190.1,36.5 " +
            "L 191,26.5 C 191.4,16.4 193.2,10 201.4,10 L 260,10 Z",
        ],
            [new(119, 75, 73, 73, 36.5), new(350.6, 68.5, 52.4, 52.4, 26.2)], [(261.5, 184.8, 30)],
            CrossDPad(155.7, 111.6), Stick("ls", 261.5, 184.8, 24),
            [B("l", 128, 33, 60, 20), B("r", 332, 33, 60, 20), B("l2", 236, 278, 48, 22), C("start", 260.9, 116.5, 13.7, Red),
             C("rs_up", 374.4, 73.3, 11, Yellow), C("rs_down", 374.4, 114.3, 11, Yellow), C("rs_left", 353.9, 93.8, 11, Yellow), C("rs_right", 394.5, 93.8, 11, Yellow),
             C("y", 325, 114.3, 13.2, Green), C("b", 349.3, 139, 13.2, Blue)]),

        ["genesis"] = MegaDrive(),
        ["sega32"] = MegaDrive(),
        ["segacd"] = MegaDrive(),
        // The Master System control pad, photographed straight on (supplied by the project owner, 1024 x 640). Overall 2.4 : 1 (about 440 x 182
        // here). A long black rectangle with small corners, a raised block along the top right, a square rocker D-pad inside a red-outlined panel at
        // the left, the SEGA name in the middle and two round buttons, each on its own square panel, at the right (the left one is marked "1
        // START", the right one "2"). Centre as % of width / height: rocker 23/50 (a rounded square 13% of the width across), button 1 at 66/54
        // and button 2 at 85/54 (round, 6% across). The console's own Pause button is not on the pad: it is drawn as a small bar on the raised top
        // block so it still has a place. The cable and the SEGA name are not drawn.
        ["sms"] = Make([new(39.9, 79.3, 440.2, 181.9, 6)],
            [new(76.6, 93.5, 145.7, 149.3, 8), new(93.5, 113, 113, 113, 26), new(308.7, 142.2, 66.5, 83.8, 4), new(383.1, 142.2, 66.5, 83.8, 4), new(268, 84, 200, 36, 4)], [],
            [B("up", 131, 115.5, 38, 34), B("down", 131, 189.5, 38, 34), B("left", 96, 150.5, 34, 38), B("right", 170, 150.5, 34, 38)],
            [C("b", 342.8, 193.1, 24), C("a", 417.2, 193.1, 24), B("start", 336, 100, 45, 13, Grey)]),
        // The SG-1000 II pad (SJ-150), photographed straight on (supplied by the project owner). Overall 2.75 : 1 (440 x 160 here). A plain
        // light grey rectangle with rounded corners (radius about 11% of the height), the cable leaving the top right. Centre as % of width /
        // height: a round black D-pad disc with a small stick in its middle at 22/57 (61% of the height across), the black SEGA SJ-150 label
        // from 57% to 88% across and 18% to 46% down, and two upright oval buttons at 62/71 and 75/71 (7% of the width, 29% of the height).
        // Left is taken to be 1 and right 2, as on the Master System pad (the photo does not mark them). The console's HOLD (Pause) is not on
        // the pad: it is drawn as a small bar on the label so it still has a place. The cable and the SEGA name are not drawn.
        ["sg1000"] = Make([new(40, 90, 440, 160, 17)], [new(88, 132, 98, 98, 49), new(291, 119, 136, 45, 3)], [(137, 181, 6)],
            DPad(137, 181), [new Spot("b", 297.5, 181, 31, 46, true), new Spot("a", 354.5, 181, 31, 46, true), B("start", 336, 147, 45, 13, Grey)]),
        // The SJ-200 joystick (the SC-3000's, and the first SG-1000's), photographed from the front (supplied by the project owner; close to
        // square-on). Overall 0.49 : 1, a tall box (132 x 270 here) with the cable leaving the top. Centre as % of width / height: a round
        // plate with the stick at 50/45 (75% of the width across, the knob about 27%), the black SEGA SJ-200 label from 22% to 83% across
        // and 4% to 12% down, and the two fire buttons as orange blocks on the sides of the top corners (the top 29%, each about 11% of the
        // width as seen from the front). Two differences from the photo, so that the controls stay readable: the fire buttons are drawn 26
        // wide, straddling the side edges rather than inside them (at 15 wide their labels don't fit), and the knob is a small ring, not 27%
        // across, so it stays clear of the four direction spots around it. Which button is 1 and which 2 is not marked in the photo: left is
        // taken to be 1. The console's RESET (Pause) is not on the joystick: it is drawn as a small bar near the bottom. The cable and the SEGA
        // name are not drawn.
        ["sc3000"] = Make([new(194, 35, 132, 270, 6)], [new(210.5, 106.5, 99, 99, 49.5), new(223, 46, 81, 21, 2)], [(260, 156, 6)],
            DPad(260, 156), [B("b", 181, 45, 26, 60, Orange), B("a", 313, 45, 26, 60, Orange), B("start", 230, 268, 60, 18, Grey)]),
        // The Game Gear, photographed straight on (supplied by the project owner; a small, soft picture, so the edges are less sure than on the
        // larger photos). Overall 1.78 : 1 (about 456 x 257 here). A wide, low body with a gently curved top edge, rounded corners and a deeper
        // curve at the bottom corners. The screen sits in a black bezel that narrows towards the bottom; the D-pad is a round rocker at the left
        // edge, and on the right are the blue Start button above two round buttons set on a diagonal. Centre as % of width / height: D-pad 12/56
        // (a disc 12% across), button 1 at 82/57 and button 2 at 87/53 (each 6% across), Start 85/37 (a blue teardrop, 5% across); the screen is
        // 36% across. The speaker holes, the Sega name and the power light are not drawn.
        ["gamegear"] = MakeOutlined(
        [
            "M 260,42.3 C 320.5,42.3 400.2,46.7 452.5,54.2 C 469.9,57.2 478.6,64.2 482.4,79.1 C 487.3,109 489.8,153.8 488.6,191.2 " +
            "C 487.8,228.5 477.4,260.9 450,280.8 C 420.1,295.7 345.4,298.7 260,298.7 C 174.6,298.7 99.9,295.7 70,280.8 " +
            "C 42.6,260.9 32.2,228.5 31.4,191.2 C 30.2,153.8 32.7,109 37.6,79.1 C 41.4,64.2 50.1,57.2 67.5,54.2 " +
            "C 119.8,46.7 199.5,42.3 260,42.3 Z",
            // The black bezel round the screen.
            "M 123.8,64.2 L 410.1,64.2 C 417.6,69.2 395.2,153.8 365.3,216.1 C 357.9,226 352.9,229.8 342.9,229.8 L 191,229.8 " +
            "C 181.1,229.8 173.6,226 166.1,216.1 C 141.2,153.8 113.8,69.2 123.8,64.2 Z",
        ],
        [new(187.3, 75.4, 163.1, 122, 4), new(49.1, 112.8, 57.2, 57.2, 28.6)], [],
        CrossDPad(77.7, 141.4, 20, 18.5),
        [C("b", 425.1, 148.8, 13.7), C("a", 456.2, 126.4, 13.7), C("start", 432.6, 85.3, 11.2, Blue)]),
        ["dc"] = Dreamcast(),
        ["jaguar"] = Jaguar(),
        ["xbox360"] = Xbox360(),
        ["xbox"] = XboxOriginal(),

        // The original Game Boy (DMG, grey), photographed straight on (supplied by the project owner; the pad is about 533 x 877 in a 2000 x 1000
        // picture). Overall 0.61 : 1 (about 194 x 320 here). An upright body with small corners, except the bottom right, which is cut away in a
        // large curve; a narrow cap across the top. The screen sits in a dark grey bezel with its own rounded bottom-right corner. Centre as % of
        // width / height: D-pad 20/57 (a cross 25% across, on a round plate), B 69/63 and A 87/55 (round, 12% across, A higher), Select 39/79 and
        // Start 56/78 (slanted pills; drawn level here because the drawing cannot tilt a shape); the bezel is 85% across and 39% tall, the screen 54%
        // across. The power light, speaker slots, name and headphone socket are not drawn.
        ["gb"] = MakeOutlined(
        [
            "M 169.1,10.1 L 352.7,10.1 C 356.4,10.1 357.5,12.7 357.5,16.3 L 357.5,289.4 C 357.5,309.4 343.6,329.5 318,330.2 L 175.7,330.2 " +
            "C 167.7,330.2 164,326.6 164,320.4 L 164,16.3 C 164,12.7 165.1,10.1 169.1,10.1 Z",
        ],
        [new(177.5, 36.8, 165.3, 124.1, 10), new(207.4, 51, 105.1, 96, 3), new(173.5, 198.1, 59.8, 59.8, 29.9)], [],
        CrossDPad(203.4, 228, 17.5, 15.2),
        [C("a", 331.9, 217.8, 12, Red), C("b", 299.8, 232.8, 12, Red), B("select", 221.3, 270.5, 27, 10), B("start", 253.8, 269.8, 27, 10)]),
        // The Game Boy Color (teal), photographed straight on (supplied by the project owner; about 612 x 1000). Overall 0.58 : 1 (about 185 x 321
        // here). An upright rounded rectangle with small top corners and larger bottom corners. The screen sits in a dark bezel across the top
        // half; below it the controls. Centre as % of width / height: D-pad 19/64
        // (a cross 26% across), B 56/67 and A 72/63 (round, 13% across, A higher), Select 47/83 and Start 63/83 (small slanted pills); the bezel
        // is 89% across and 46% tall, the screen 57% across. The power light, speaker holes and name are not drawn. The original Game Boy
        // (grey, with the buttons in a slanted pair) still uses the older drawing below.
        ["gbc"] = MakeOutlined(
        [
            "M 187.9,9.9 L 330.7,9.9 C 344.3,9.9 352.8,18 352.8,34.3 L 352.8,296.1 C 352.8,318.2 340.2,330.8 317.1,330.8 L 204.9,330.8 " +
            "C 182.8,330.8 167.5,319.3 167.5,296.8 L 167.5,34.3 C 167.5,18 175,9.9 187.9,9.9 Z",
        ],
        [new(176, 21.4, 164.9, 147.2, 14), new(205.6, 38.4, 104.7, 95.2, 3)], [],
        CrossDPad(203.2, 220.7, 17, 15.5),
        [C("a", 326.3, 215.6, 11.9), C("b", 292.6, 226.8, 12.2), B("select", 234, 270.7, 22, 10), B("start", 262.6, 270.7, 22, 10)]),

        // The Game Boy Advance (black), photographed flat and square-on (supplied by the project owner, 2000 x 2000). Overall 1.8 : 1 (about 456 x 254
        // here). A wide, low body with a raised plateau across the top centre that steps down in a diagonal to each shoulder, a shallow curve along the
        // bottom that is lowest in the middle, and the grey L and R triggers showing as thin wedges outside the shoulders that run down the sides as
        // strips. The screen sits in a big dark bezel with the name under it. Centre as % of width / height: D-pad 14/40 (a cross 14% across), A 91/39
        // and B 82/45 (round, 6% across, B lower), Start 20/65 and Select 20/75 (small round buttons), L and R on the shoulder wedges at 15/9 and 85/9;
        // the bezel is 53% across and the screen 43%. The power light, the speaker and the cable port are not drawn.
        ["gba"] = MakeOutlined(
        [
            // The grey L and R triggers behind the shoulders, drawn first so only what sticks out shows.
            "M 133.8,55 C 101.2,59.5 58.8,65.8 43.8,74.5 C 38.2,78.2 37.2,89.5 40.8,95 C 36.2,122 34.8,189.5 36.8,242 L 42.5,239.5 " +
            "C 41.8,189.5 43.2,132 43.8,102 C 43.8,92 45.8,85 51.2,82 C 63.8,74.5 91.2,69.5 116.2,63.2 " +
            "C 126.2,59.5 130,57.5 133.8,55 Z",
            "M 386.2,55 C 418.8,59.5 461.2,65.8 476.2,74.5 C 481.8,78.2 482.8,89.5 479.2,95 " +
            "C 483.8,122 485.2,189.5 483.2,242 L 477.5,239.5 C 478.2,189.5 476.8,132 476.2,102 C 476.2,92 474.2,85 468.8,82 " +
            "C 456.2,74.5 428.8,69.5 403.8,63.2 C 393.8,59.5 390,57.5 386.2,55 Z",
            "M 260,44 C 293.8,43.5 343.8,44 366.2,46.5 C 381.2,49.5 388.8,58.2 403.8,63.2 C 428.8,69.5 456.2,74.5 468.8,82 " +
            "C 474.2,85 476.2,92 476.2,102 C 476.8,132 478.2,189.5 477.5,239.5 C 476.2,252 470,259.5 458.8,264.5 " +
            "C 428.8,279.5 356.2,296.5 260,297 C 163.8,296.5 91.2,279.5 61.2,264.5 C 50,259.5 43.8,252 42.5,239.5 " +
            "C 41.8,189.5 43.2,132 43.8,102 C 43.8,92 45.8,85 51.2,82 C 63.8,74.5 91.2,69.5 116.2,63.2 " +
            "C 131.2,58.2 138.8,49.5 153.8,46.5 C 176.2,44 226.2,43.5 260,44 Z",
        ],
        [new(142.5, 73.2, 240, 200, 30), new(165, 93.2, 195, 128.8, 4)], [],
        CrossDPad(95, 144.5, 24, 20),
        [C("a", 448.2, 142.5, 14.5), C("b", 408.2, 156.5, 13.8), B("l", 71.2, 56.5, 60, 16), B("r", 388.8, 56.5, 60, 16),
         C("select", 125.8, 234, 8), C("start", 125.8, 209, 8)]),

        // Atari's joysticks from above: a square base, the stick in the middle and the fire button(s).
        ["atari2600"] = Joystick(console: true, twoFire: false),
        ["atari7800"] = Joystick(console: true, twoFire: true),
        ["c64"] = Joystick(console: false, twoFire: true), ["c128"] = Joystick(console: false, twoFire: true), ["c-plus-4"] = Joystick(console: false, twoFire: true),
        ["vic-20"] = Joystick(console: false, twoFire: true), ["zxs"] = Joystick(console: false, twoFire: true), ["acpc"] = Joystick(console: false, twoFire: true),
        ["amiga"] = Joystick(console: false, twoFire: true),

        // The CD32 pad: a wide grey pad with the D-pad on the left, four coloured buttons on the right, Rewind and Forward on the top corners and Play below.
        ["amiga-cd32"] = Make([new(50, 100, 420, 170, 70)], [], [],
            DPad(125, 185),
            [C("x", 395, 150, 17, Yellow), C("y", 360, 185, 17, Green), C("a", 430, 185, 17, Blue), C("b", 395, 220, 17, Red),
             B("l", 70, 76, 110, 22, Grey), B("r", 340, 76, 110, 22, Grey), B("start", 235, 232, 50, 18, Grey)]),

        // The Intellivision controller: the disc on top (the D-pad and the left stick), the keypad below (the right stick picks 1 to 9 on it,
        // and its presses are 5 and 0), the action buttons on the sides, a button for the top action across the top and a few small ones.
        ["intellivision"] = Make([new(110, 12, 300, 316, 22)], [new(212, 52, 96, 96, 48), new(212, 196, 28, 28, 4), new(280, 196, 28, 28, 4), new(212, 264, 28, 28, 4), new(280, 264, 28, 28, 4)], [(260, 100, 52)],
            DPad(260, 100), Stick("ls", 260, 100, 66),
            [B("y", 200, 2, 120, 18, Grey), B("b", 116, 120, 34, 64, Red), B("a", 370, 120, 34, 64, Red), B("l", 116, 196, 34, 30, Grey), B("r", 370, 196, 34, 30, Grey),
             C("x", 133, 262, 15, Grey), B("select", 114, 296, 50, 18, Grey), B("start", 356, 296, 50, 18, Grey),
             B("rs_up", 246, 196, 28, 28), B("rs_left", 212, 230, 28, 28), B("r3", 246, 230, 28, 28), B("rs_right", 280, 230, 28, 28), B("rs_down", 246, 264, 28, 28),
             B("l2", 212, 298, 28, 28, Grey), B("l3", 246, 298, 28, 28, Grey), B("r2", 280, 298, 28, 28, Grey)]),

        // The Vectrex controller: an analogue stick on the left and four buttons in a row.
        ["vectrex"] = Make([new(60, 80, 400, 190, 28)], [], [(150, 175, 54)],
            DPad(150, 175),
            [C("a", 270, 200, 20, Grey), C("b", 320, 200, 20, Grey), C("x", 370, 200, 20, Grey), C("y", 420, 200, 20, Grey)]),

        // The controller of the original Magnavox Odyssey (model 1TL200, 1972), from a VGDB (vgdb.com.br) photo of a pair, taken a little from the
        // front, that the project owner supplied (no page address was given); measured on the left one. A box about 2.1 : 1 seen from above,
        // cream with a wood panel over nearly all of its top. Knobs stick out of both ends at
        // about 57% of its depth: English and Horizontal on one shaft at the left, Vertical at the right (each about a third of the depth). Reset
        // is a white button at 51% across and 28% down, 17% of the width. The left end has its two knobs on one shaft, side by side from above:
        // the inner one as tall as the right end's knob, the outer one about two thirds of that, with the shaft between them. A knob's two
        // directions are drawn just above and below that knob, outside the box, so they read as the knob turned one way or the other and not as
        // buttons on the panel. The outer, smaller knob is English and the inner one Horizontal (as the
        // project owner confirmed). Not drawn: the printed labels and the cable.
        ["odyssey"] = Make([new(84, 80, 380, 180, 4), new(42, 176, 20, 12, 2), new(60, 152, 24, 60, 10), new(24, 162, 20, 40, 8), new(464, 152, 40, 60, 14)],
            [new(100, 90, 348, 160, 2)], [],
            [B("l", 20, 132, 28, 26), B("r", 20, 206, 28, 26), B("left", 56, 122, 28, 26), B("right", 56, 216, 28, 26),
             B("up", 470, 122, 28, 26), B("down", 470, 216, 28, 26), B("b", 246, 114, 64, 32, White)]),

        // The Odyssey 2 joystick: a small pad with the stick on the left and the one red Action button on the right; the keyboard keys sit along the top.
        ["odyssey-2"] = Make([new(110, 60, 300, 220, 40)], [], [(200, 175, 54)],
            DPad(200, 175),
            [C("b", 335, 175, 26, Red), B("y", 160, 78, 60, 20, Grey), B("select", 230, 78, 60, 20, Grey), B("start", 300, 78, 60, 20, Grey)]),

        // The Watara Supervision: a wide handheld with the screen in the middle, the D-pad on the left, A and B on a slant on the right, Select and Start below the screen.
        ["supervision"] = Make([new(40, 50, 440, 240, 36)], [new(165, 80, 190, 120, 6)], [],
            DPad(100, 180),
            [C("a", 440, 160, 20, Grey), C("b", 395, 195, 20, Grey), B("select", 195, 225, 50, 16, Grey), B("start", 275, 225, 50, 16, Grey)]),

        // The Pokémon Mini: a small upright handheld with the screen on top, the D-pad on the left, A and B on the right, C below, Power and Shake above.
        ["pokemini"] = Make([new(185, 15, 150, 310, 48)], [new(205, 40, 110, 90, 6)], [],
            DPad(235, 220),
            [C("a", 312, 198, 15, Red), C("b", 297, 238, 15, Red), C("r", 262, 292, 14, Grey), B("select", 276, 140, 44, 14, Grey), B("l", 200, 140, 50, 14, Grey)]),

        // The CD-i controller: a wide pad with the D-pad on the left and four buttons in two rows (A and S above, Z and X below).
        ["philips-cd-i"] = Make([new(70, 110, 380, 150, 55)], [], [],
            DPad(145, 185),
            [C("y", 345, 163, 18, Blue), C("x", 395, 163, 18, Blue), C("b", 345, 210, 18, Blue), C("a", 395, 210, 18, Blue)]),

        // The 5200's wide controller: the stick on the left, the keypad on the right, a fire button on each side and Start and Pause above.
        ["atari5200"] = Make([new(50, 60, 420, 230, 28)], [new(120, 155, 60, 60, 30), .. Keypad(300, 105)], [],
            DPad(150, 185),
            [B("b", 58, 105, 28, 90, Red), B("a", 434, 105, 28, 90, Red), B("start", 195, 78, 60, 20, Blue), B("select", 265, 78, 60, 20, Yellow)]),

        // The Lynx: a wide handheld with the D-pad on the left, A and B on the right, the two option buttons on the top corners and Pause below.
        ["lynx"] = Make([new(40, 80, 440, 180, 70)], [new(150, 100, 220, 130, 8)], [],
            DPad(100, 170),
            [C("b", 395, 205, 19), C("a", 440, 165, 19), B("l", 50, 62, 90, 18, Grey), B("r", 380, 62, 90, 18, Grey), B("start", 235, 250, 50, 18, Grey)]),

        // The PC Engine's small pad: a D-pad on the left, Select and Run in the middle, II and I on the right.
        ["tg16"] = Make([new(80, 100, 360, 140, 22)], [], [],
            DPad(155, 170),
            [B("select", 233, 160, 46, 18, Grey), B("start", 285, 160, 46, 18, Grey), C("b", 365, 175, 22, Red), C("a", 415, 175, 22, Red)]),

        // The PC-FX pad: a D-pad and six buttons in two rows.
        ["pc-fx"] = Make([new(70, 90, 380, 170, 40)], [], [],
            DPad(130, 175),
            [B("select", 225, 195, 44, 18, Grey), B("start", 275, 195, 44, 18, Grey),
             C("x", 350, 145, 16), C("l", 390, 145, 16), C("r", 430, 145, 16), C("b", 350, 190, 16), C("a", 390, 190, 16), C("y", 430, 190, 16)]),

        // The Neo Geo pad with a stick (the CD pad), from a square-on illustration (supplied by the project owner, 474 x 257; black on white). The
        // outline is read from the picture's pixels (the top and bottom edge of the black shape in every 8th column, then smoothed), not
        // estimated: 466 x 231 in the picture, so 1.9 : 1 (about 442 x 219 here). The body is the same on both sides: a fuller lobe at each end
        // and a dip of about 7% of the height from the top and from the bottom in the middle, with the cable leaving at the top centre. A big
        // ball-top stick sits in a round dish with eight arrows round it on the left; in the middle are Select above Start (slanted pills); on
        // the right are four round buttons in a diamond: A at the bottom, B to its right and above it, C at the left and D at the top. Centre as
        // % of width / height: stick 23/49 (the ball 8% across, the dish 40%), Select 52/52 and Start 52/72, A 75/66, B 85/57, C 68/47, D 80/37
        // (each about 9% across). The cable and the printed names are not drawn.
        ["neogeo"] = MakeOutlined(
        [
            "M 38.7,191.4 C 41.2,174 50.7,133.9 57.6,116.3 C 64.6,98.8 72.9,93.7 80.5,85.9 C 88.1,78.2 95.6,73.7 103.2,69.8 " +
            "C 110.8,65.8 118.5,63.6 126,62.2 C 133.6,60.8 141.2,60.8 148.9,61.2 C 156.4,61.7 164,63.6 171.6,65 " +
            "C 179.2,66.4 186.9,68.4 194.4,69.8 C 202,71.2 209.6,72.5 217.2,73.6 C 224.8,74.7 232.4,76.1 240,76.4 " +
            "C 247.6,76.7 255.2,75.6 262.8,75.5 C 270.4,75.3 278,75.8 285.6,75.5 C 293.2,75.2 300.8,74.5 308.4,73.6 " +
            "C 316,72.6 323.6,71.5 331.2,69.8 C 338.8,68 346.4,64.7 354,63.1 C 361.6,61.5 369.2,60.3 376.8,60.3 " +
            "C 384.4,60.3 392,61.1 399.6,63.1 C 407.2,65.2 414.8,67.9 422.4,72.6 C 430,77.4 437.6,81.6 445.2,91.6 " +
            "C 452.8,101.6 463,110.6 468,132.5 C 473.1,154.3 478.2,202 475.6,222.7 C 473.1,243.5 460.4,248.8 452.8,256.9 " +
            "C 445.2,265 437.6,267.5 430,271.2 C 422.4,274.8 414.8,277.4 407.2,278.8 C 399.6,280.2 392,280.2 384.4,279.7 " +
            "C 376.8,279.2 369.2,277.4 361.6,275.9 C 354,274.5 346.4,272.4 338.8,271.2 C 331.2,269.9 323.6,269.3 316,268.3 " +
            "C 308.4,267.4 300.8,266.1 293.2,265.5 C 285.6,264.8 278,264.7 270.4,264.5 C 262.8,264.4 255.2,264.4 247.6,264.5 " +
            "C 240,264.7 232.4,265 224.8,265.5 C 217.2,266 209.6,266.6 202,267.4 C 194.4,268.2 186.9,269.1 179.2,270.2 " +
            "C 171.6,271.3 164,272.6 156.4,274 C 148.9,275.4 141.2,278.1 133.6,278.8 C 126,279.4 118.5,279.1 110.8,277.8 " +
            "C 103.2,276.6 95.6,275 88.1,271.2 C 80.5,267.4 72.9,263.4 65.2,255 C 57.6,246.6 46.9,231.4 42.5,220.8 " +
            "C 38,210.2 36.1,208.8 38.7,191.4 Z",
        ],
        [new(49.1, 66.9, 186.2, 186.2, 93.1)], [(142.2, 160, 30)],
        [C("up", 142.2, 101.1, 11.4), C("down", 142.2, 220.8, 11.4), C("left", 80.5, 161, 11.4), C("right", 207.8, 161, 11.4)],
        [C("b", 370.2, 190.4, 20.9, Red), C("a", 414.8, 160, 20.9, Yellow), C("y", 340.8, 137.2, 20.9, Green), C("x", 395.8, 111.6, 20.9, Blue),
         B("select", 246.1, 143.9, 43, 17, Grey), B("start", 246.1, 202.8, 43, 17, Grey)]),

        // An arcade panel: the stick, six buttons in two rows, coin and start.
        ["arcade"] = Make([new(40, 70, 440, 200, 16)], [], [(120, 175, 46)],
            DPad(120, 175),
            [C("b", 265, 150, 20), C("a", 320, 150, 20), C("y", 375, 150, 20), C("x", 265, 205, 20), C("l", 320, 205, 20), C("r", 375, 205, 20),
             B("select", 415, 120, 50, 20, Grey), B("start", 415, 150, 50, 20, Grey)]),

        // The 3DO pad: a D-pad, X and P in the middle, A B C on the right and the two shoulder buttons.
        ["3do"] = Make([new(50, 100, 420, 150, 60)], [], [],
            DPad(115, 180),
            [C("select", 215, 175, 13, Grey), C("start", 255, 175, 13, Grey), C("b", 340, 210, 18), C("a", 385, 192, 18), C("y", 430, 174, 18),
             B("l", 60, 76, 100, 22), B("r", 360, 76, 100, 22)]),

        // The Virtual Boy's pad: a D-pad on each side, A and B, and a trigger under each hand.
        ["virtualboy"] = Make([new(70, 95, 380, 170, 50)], [], [],
            DPad(135, 185), Stick("rs", 385, 165, 32, Red),
            [C("a", 340, 215, 16, Red), C("b", 300, 232, 16, Red), B("l", 70, 72, 100, 20), B("r", 350, 72, 100, 20),
             B("select", 214, 118, 44, 18, Grey), B("start", 266, 118, 44, 18, Grey)]),

        // The Neo Geo Pocket: a stick on the left, A and B on the right, Option below.
        ["ngp"] = Make([new(110, 100, 300, 150, 40)], [new(210, 118, 100, 80, 4)], [],
            DPad(165, 175),
            [C("b", 335, 195, 18), C("a", 378, 172, 18), B("start", 235, 235, 50, 18, Grey)]),

        // The WonderSwan held on its side: the X buttons on the left, the Y buttons and A and B on the right.
        ["wonderswan"] = Make([new(50, 100, 420, 150, 40)], [new(180, 115, 160, 120, 4)], [],
            DPad(115, 175), Stick("rs", 400, 150, 30),
            [C("a", 440, 220, 16), C("b", 395, 228, 16), B("start", 235, 232, 50, 18, Grey)]),

        // The ColecoVision's controller: a stick on top, a keypad below and a side button on each side.
        ["colecovision"] = Make([new(140, 40, 240, 270, 22), new(100, 80, 50, 150, 12), new(370, 80, 50, 150, 12)], [new(180, 200, 160, 90, 4)], [(260, 120, 34)],
            DPad(260, 120),
            [B("b", 108, 105, 36, 100, Red), B("a", 376, 105, 36, 100, Red)]),

        // The black Saturn 3D Control Pad, photographed square-on from above (supplied by the project owner; roughly square-on, a little
        // wider on the right). Overall 0.97 : 1 (about 313 x 320 here). The main frame is a circle (the outline's upper half is that circle, and the
        // whole circle is drawn), with a base and two short feet running out below it and a shallow flat gap between the feet. Centre as % of width / height: analog stick 31/36 (a
        // round well, 15% of the width across), D-pad 35/58 (a cross on a round disc, 12% across), Start 50/70 (a round button), the mode
        // switch 50/87 (a small slider under Start), the face buttons in two rows rising to the right: X 55/42, Y 66/38, Z 77/33 over
        // A 58/60, B 73/53, C 88/49 (each 9% across). L and R are on the back of the pad and cannot be seen from above: they are drawn as bars
        // on the shoulders. The cable is not drawn.
        ["saturn"] = MakeOutlined(
        [
            "M 262.6,13.8 C 342.9,13.8 408,78.9 408,159.2 C 408,203.8 401.7,263.1 390.6,302.1 C 386.1,318.8 384.3,328 371.3,328.8 " +
            "C 356.5,329.2 343.5,329.2 337.2,325.4 C 330.5,320.6 327.5,305.8 321.2,292.8 C 304.5,302.1 286,304.7 262.6,304.7 " +
            "C 239.2,304.7 220.7,302.1 204,292.8 C 197.7,305.8 194.7,320.6 188,325.4 C 181.7,329.2 168.7,329.2 153.9,328.8 " +
            "C 140.9,328 139.1,318.8 134.6,302.1 C 123.5,263.1 117.2,203.8 117.2,159.2 C 107.9,140.7 108.6,99.9 122.7,83.2 " +
            "C 139.4,64.6 158,49.8 182.1,36.4 C 211.8,22.7 237.7,14.6 262.6,13.8 Z",
            // The main frame is a circle (about 93% of the width across, centred 262.6, 159.2): drawn whole, so its lower rim shows
            // where the base and feet run out below it.
            "M 117.2,159.2 A 145.4,145.4 0 1 1 408,159.2 A 145.4,145.4 0 1 1 117.2,159.2 Z",
        ],
            [new(148.7, 177.7, 78, 78, 39)], [(156.1, 125.9, 40)],
            CrossDPad(187.7, 216.7, 25, 22), Stick("ls", 156.1, 125.9, 26),
            [C("y", 297.1, 153.7, 14.8), C("x", 329.7, 138.8, 14.8), C("l", 362, 127.7, 14.8), C("b", 305.3, 194.5, 14.8), C("a", 340.5, 175.9, 14.8), C("r", 376.9, 161.8, 14.8),
             B("l2", 146, 52, 52, 18), B("r2", 322, 52, 52, 18), C("start", 260, 250.1, 16.7, Grey), B("select", 239.6, 280.7, 44.5, 13, Grey)]),

        // The Wii U Pro Controller: an Xbox-like body with a Nintendo pad's button layout (A at the right) and + and - above the logo.
        ["wiiu"] = Make([new(60, 50, 400, 215, 95), new(40, 170, 140, 150, 70), new(340, 170, 140, 150, 70)], [], [(150, 120, 30), (330, 225, 30)],
            DPad(190, 225), Stick("ls", 150, 120, 40), Stick("rs", 330, 225, 40),
            [B("zl", 90, 6, 100, 26), B("zr", 330, 6, 100, 26), B("l", 85, 38, 110, 24), B("r", 325, 38, 110, 24),
             C("lsc", 150, 120, 15), C("rsc", 330, 225, 15), C("minus", 232, 100, 11, Grey), C("plus", 288, 100, 11, Grey), C("home", 260, 140, 13, Grey),
             C("x", 385, 88, 16), C("y", 353, 120, 16), C("a", 417, 120, 16), C("b", 385, 152, 16)]),

        ["psp"] = Psp(),
        ["psx"] = DualShock(),
        ["ps2"] = DualShock(),
        ["ps3"] = DualShock(),

        // The purple GameCube pad, photographed square-on from above (supplied by the project owner, 2000 x 2000). Overall 1.43 : 1 (about 458 x 318
        // here). The silhouette is one outline made of a top bar that arches across the pad, a large round lobe at each end of it (the left holds
        // the stick, the right the face buttons), and under each lobe a smaller lobe on its own strut (the D-pad on the left, the C stick on the
        // right) with open space between the two, then a long handle at each far side that tapers to a rounded tip with a narrow crevice
        // between it and the lower lobe. Centre as % of width / height: control stick 28/39 (grey octagon in a round well, 11 across the well),
        // D-pad 40/68 (cross, 13 across), Start 64/39 (a small round button under the bar), A 68/39 (big, 6 across), B 61/52 (round, 3.5 across),
        // Y 59/26 (a grey oval lying down) and X 77/42 (a grey oval standing), C stick 66/68 (yellow, 7.5 across). L and R are the grey triggers
        // behind the top corners; Z is the blue button on the right shoulder, beside R. The cable is not drawn.
        ["ngc"] = MakeOutlined(
        [
            // The L and R triggers, showing behind the top corners.
            "M 76.1,48.2 C 74.9,26.7 98.8,10.5 122.7,11.4 C 137,12.4 146.6,19.6 141.8,31.5 L 134.6,48.2 Z",
            "M 443.9,48.2 C 445.1,26.7 421.2,10.5 397.3,11.4 C 383,12.4 373.4,19.6 378.2,31.5 L 385.4,48.2 Z",
            "M 260,10.5 C 328.1,10.5 387.8,21.9 421.2,39.8 C 449.8,41 471.3,57.8 479.7,86.4 C 486.9,110.3 489.2,148.5 489.2,184.3 " +
            "C 490,232.1 489.2,279.8 482.1,308.5 C 476.1,327.6 449.8,327.6 437.9,313.3 C 426,291.8 421.2,251.2 409.2,220.1 " +
            "C 402.1,251.2 368.7,270.3 335.2,270.3 C 299.4,270.3 277.9,241.6 279.1,208.2 C 277.9,191.5 292.2,167.6 313.7,154.5 " +
            "C 304.2,144.9 280.3,144.2 260,143.7 C 239.7,144.2 215.8,144.9 206.3,154.5 C 227.8,167.6 242.1,191.5 240.9,208.2 " +
            "C 242.1,241.6 220.6,270.3 184.8,270.3 C 151.3,270.3 117.9,251.2 110.8,220.1 C 98.8,251.2 94,291.8 82.1,313.3 " +
            "C 70.2,327.6 43.9,327.6 37.9,308.5 C 30.8,279.8 30,232.1 30.8,184.3 C 30.8,148.5 33.1,110.3 40.3,86.4 " +
            "C 48.7,57.8 70.2,41 98.8,39.8 C 132.2,21.9 191.9,10.5 260,10.5 Z",
        ],
            [], [(127.5, 117.5, 45), (332.4, 215.4, 29)],
            CrossDPad(188.4, 213, 20, 20), Stick("ls", 127.5, 117.5, 30), Stick("rs", 332.4, 215.4, 24, Yellow),
            [C("a", 394.2, 118.7, 26.7, Green), C("b", 344.8, 142.5, 16.2, Red), B("x", 430.9, 83.7, 26, 46, Grey), B("y", 357.6, 56.7, 46, 26, Grey),
             B("z", 368, 30, 32, 16, Blue), B("l", 80, 14, 40, 18, Grey), B("r", 404, 14, 40, 18, Grey), C("start", 260, 117.5, 10, Grey)]),

        // The Wii Remote on the left, the pointer between, the Nunchuk on the right.
        ["wii"] = Make([new(45, 15, 115, 310, 28), new(300, 35, 170, 260, 70)], [], [(385, 130, 28)],
            DPad(102, 70), Stick("ls", 385, 130, 38), Stick("rs", 230, 120, 26),
            [C("a", 102, 140, 22, Blue), C("minus", 70, 198, 11), C("home", 102, 198, 13), C("plus", 134, 198, 11),
             C("one", 102, 255, 13), C("two", 102, 290, 13), B("b", 166, 110, 14, 80, Grey), C("shake", 230, 230, 12),
             C("recenter", 230, 120, 10, Yellow), C("c", 385, 205, 18, Grey), B("z", 357, 240, 56, 22, Grey), C("nshake", 385, 278, 10)]),

        ["nds"] = Make([new(110, 10, 300, 150, 22), new(90, 172, 340, 158, 22)], [new(160, 25, 200, 110, 4), new(180, 185, 160, 125, 4)], [],
            DPad(135, 250),
            [C("x", 395, 218, 14), C("y", 365, 250, 14), C("a", 425, 250, 14), C("b", 395, 282, 14),
             B("select", 330, 304, 50, 18, Grey), B("start", 388, 304, 50, 18, Grey), B("l", 95, 150, 70, 16), B("r", 355, 150, 70, 16)]),

        ["3ds"] = Make([new(90, 10, 340, 125, 20), new(60, 150, 400, 180, 26)], [new(130, 22, 260, 95, 4), new(160, 168, 200, 120, 4)], [(110, 200, 24)],
            DPad(110, 290), Stick("ls", 110, 200, 34), Stick("rs", 410, 295, 24),
            [C("x", 410, 185, 14), C("y", 380, 215, 14), C("a", 440, 215, 14), C("b", 410, 245, 14),
             B("select", 175, 298, 44, 18, Grey), C("home", 260, 305, 13, Grey), B("start", 300, 298, 44, 18, Grey),
             B("l", 65, 130, 75, 16), B("r", 380, 130, 75, 16), B("zl", 30, 100, 60, 16), B("zr", 430, 100, 60, 16)]),
    };

    /// <summary>A joystick seen from above: a square base, the stick in the middle and the fire button(s), with the console's switches when it has them.</summary>
    private static Art Joystick(bool console, bool twoFire)
    {
        List<Spot> spots = new() { C("b", 175, 95, 22, Red) };
        if (twoFire) spots.Add(C("a", 345, 95, 22, Red));
        if (console) { spots.Add(B("select", 190, 262, 64, 20, Grey)); spots.Add(B("start", 266, 262, 64, 20, Grey)); }
        return Make([new(140, 55, 240, 240, 24)], [new(222, 135, 76, 80, 38)], [], DPad(260, 175), spots);
    }

    /// <summary>A keypad of twelve keys, drawn as outlines.</summary>
    private static Part[] Keypad(double x, double y) =>
        [.. from row in Enumerable.Range(0, 4) from col in Enumerable.Range(0, 3) select new Part(x + col * 36, y + row * 38, 30, 30, 4)];

    // The Mega Drive's pad: a long rounded body, a round D-pad on the left, Mode and Start between, A B C rising to the right, X Y Z above them.
    // The 6-button Mega Drive / Genesis pad, photographed square-on (a Retro-Bit copy of the Sega pad, same shape and layout; supplied by the
    // project owner). Overall 1.92 : 1 (about 420 x 219 here). A crescent: a shallow arch across the top, rounded ends that curve down into
    // two handle tips, and a wide concave dip along the bottom. Centre as % of width / height: D-pad 32/59 (a round disc 11% of the width with
    // a cross on it, in a round well 34% of the width), Start 48/57 (a small pill, 8% wide), the face buttons in a cluster in an oval well:
    // bottom row A 76/74, B 86/68, C 96/65 (each about 9% of the width, rising to the right), top row X 73/59, Y 82/52, Z 90/47 (smaller,
    // also rising). Mode is on the side of the real pad and cannot be seen from above: it is drawn as a small bar at the bottom edge. The
    // cable and the SEGA logo are not drawn.
    private static Art MegaDrive() => MakeOutlined(
        [
            "M 260,60.8 C 314.5,60.8 362.3,69.1 398.1,90.7 C 431.6,109.8 465.1,138.5 469.6,171.9 C 470.3,203 465.1,241.2 445.9,265.1 " +
            "C 436.4,275.9 424.4,279.9 412.5,279.9 C 395.8,279.9 379,272.3 362.3,260.3 C 336,242.4 302.5,234.1 260,234.1 " +
            "C 217.5,234.1 184,242.4 157.7,260.3 C 141,272.3 124.2,279.9 107.5,279.9 C 95.6,279.9 83.6,275.9 74.1,265.1 " +
            "C 54.9,241.2 49.7,203 50.4,171.9 C 54.9,138.5 88.4,109.8 121.9,90.7 C 157.7,69.1 205.5,60.8 260,60.8 Z",
        ],
        [new(83.9, 95.4, 141, 141, 70.5), new(118.5, 130, 70.5, 70.5, 35), new(284.6, 99, 151.8, 137.4, 68)], [],
        CrossDPad(153.2, 164.7, 24, 23),
        [B("select", 237, 213, 46, 14, Grey), B("start", 236.7, 147.6, 33.5, 19.1, Grey),
         C("y", 330, 200.6, 18.6), C("b", 367.1, 180.3, 17.9), C("a", 410.1, 168.3, 18.6),
         C("l", 315.7, 157.6, 15.5), C("x", 351.5, 138.5, 14.3), C("r", 387.4, 127.7, 13.1)]);

    // The Dreamcast pad: triggers on top, the D-pad above the analogue stick on the left, A B X Y on the right and a memory card slot in the middle.
    private static Art Dreamcast() => Make([new(80, 95, 360, 165, 60), new(40, 170, 110, 130, 50), new(370, 170, 110, 130, 50)], [new(225, 175, 70, 70, 8)], [(165, 240, 28)],
        DPad(115, 145), Stick("ls", 165, 240, 40),
        [B("l2", 70, 60, 100, 26), B("r2", 350, 60, 100, 26), B("start", 238, 110, 44, 20, Grey),
         C("x", 380, 150, 16), C("y", 348, 182, 16), C("a", 412, 182, 16), C("b", 380, 214, 16)]);

    // The Jaguar pad: a wide slab with a D-pad, Pause and Option, three fire buttons and a keypad.
    private static Art Jaguar() => Make([new(40, 70, 440, 200, 28)], Keypad(), [],
        DPad(115, 170),
        [B("start", 195, 95, 64, 22, Grey), B("select", 267, 95, 64, 22, Grey), C("a", 195, 220, 20), C("b", 247, 220, 20), C("y", 299, 220, 20)]);

    private static Part[] Keypad() =>
        [.. from row in Enumerable.Range(0, 4) from col in Enumerable.Range(0, 3) select new Part(345 + col * 36, 100 + row * 38, 30, 30, 4)];

    // The Xbox 360 pad: sticks top-left and bottom-right, a disc D-pad, coloured A B X Y and the lit Xbox button.
    private static Art Xbox360() => Make([new(60, 50, 400, 215, 95), new(40, 170, 140, 150, 70), new(340, 170, 140, 150, 70)],
        [new(238, 56, 44, 44, 22), new(160, 195, 60, 60, 30)], [(150, 120, 30), (330, 225, 30)],
        DPad(190, 225), Stick("ls", 150, 120, 40), Stick("rs", 330, 225, 40),   // reach 40 keeps the left stick's up spot clear of the bumper above it
        [B("lt", 90, 6, 100, 26), B("rt", 330, 6, 100, 26), B("lb", 85, 38, 110, 24), B("rb", 325, 38, 110, 24),
         C("lsc", 150, 120, 15), C("rsc", 330, 225, 15), B("back", 212, 109, 54, 24, Grey), B("start", 276, 109, 54, 24, Grey), C("guide", 260, 78, 14, Green),
         C("xy", 385, 88, 16, Yellow), C("xx", 353, 120, 16, Blue), C("xb", 417, 120, 16, Red), C("xa", 385, 152, 16, Green)]);

    // The original Xbox pad (the "Duke"), photographed from above (supplied by the project owner; roughly square-on, it looks slightly down on the
    // grips). Overall 1.24 : 1 (about 398 x 320 here). A wide body with a flat top edge between two pointed shoulders, a big round jewel with the
    // Xbox logo in the middle, a rounded dip along the bottom of the body, and two grips that run down and inward to rounded tips. Centre as % of
    // width / height: left stick 16/27 (a cap 14% across in a well 21% across), D-pad 23/57 (a big round rocker 18% across, in a round well),
    // right stick 76/57 (cap and well like the left), the jewel 50/31 (a ring 37% across), Back 42/70 and Start 56/70 (small pills), the face
    // buttons in two columns, each about 7% across: Y 76/22 and X 76/34 on the left, B 84/28 and A 84/41 on the right, then White 79/12
    // above Black 87/18 (small round buttons). The Microsoft name and the cable are not drawn.
    private static Art XboxOriginal() => MakeOutlined(
        [
            "M 260,21.3 C 301.2,21.3 346.7,17.3 383.1,12.2 C 409.3,25.8 437.8,59.9 450.5,99.8 C 460.5,133.9 463.3,196.4 461.1,247.6 " +
            "C 459.9,276.1 454.8,301.7 443.4,318.7 C 437.8,328.7 429.2,333 417.8,331.5 C 409.3,330.7 403.6,328.7 399.4,324.4 " +
            "C 386.6,304.5 363.8,273.2 355.3,254.8 C 338.2,276.1 298.4,289.7 260,289.7 C 221.6,289.7 181.8,276.1 164.7,254.8 " +
            "C 156.2,273.2 133.4,304.5 120.6,324.4 C 116.4,328.7 110.7,330.7 102.2,331.5 C 90.8,333 82.2,328.7 76.6,318.7 " +
            "C 65.2,301.7 60.1,276.1 58.9,247.6 C 56.7,196.4 59.5,133.9 69.5,99.8 C 82.2,59.9 110.7,25.8 136.9,12.2 " +
            "C 173.3,17.3 218.8,21.3 260,21.3 Z",
        ],
        [new(185.5, 35.2, 149, 149, 74.5), new(199, 48.7, 122, 122, 61), new(90.9, 58.6, 84, 84, 42), new(322.1, 151.6, 84, 84, 42), new(106.3, 146.6, 94, 94, 47)], [],
        CrossDPad(153.3, 193.3, 24, 23),
        [C("lsc", 132.9, 100.6, 22), C("rsc", 364.1, 193.6, 22),
         C("lb", 411.6, 67.9, 9.4, Grey), C("rb", 378, 50, 10.8, Grey),
         B("back", 213.7, 224.4, 28.4, 17, Grey), B("start", 270.5, 224.4, 28.4, 17, Grey),
         C("xy", 364.4, 81.3, 14.8, Yellow), C("xb", 399.4, 101.2, 14.8, Red), C("xx", 365.2, 119.7, 14.8, Blue), C("xa", 398.5, 141, 14.8, Green)]);

    // The PSP: a wide body around the screen, the D-pad and the analogue nub on the left, the four symbol buttons on the right.
    private static Art Psp() => Make([new(40, 90, 440, 190, 50)], [new(150, 108, 220, 130, 6)], [(95, 248, 22)],
        DPad(95, 158), Stick("ls", 95, 248, 32),
        [C("triangle", 425, 140, 16, Green), C("square", 393, 172, 16, Pink), C("circle", 457, 172, 16, Red), C("cross", 425, 204, 16, Blue),
         B("select", 320, 252, 56, 20, Grey), B("start", 384, 252, 56, 20, Grey), B("l1", 50, 62, 110, 22), B("r1", 360, 62, 110, 22)]);

    private static Art DualShock() => Make([new(80, 70, 360, 180, 80), new(50, 170, 120, 150, 60), new(350, 170, 120, 150, 60)], [], [(205, 215, 32), (315, 215, 32)],
        DPad(150, 125), Stick("ls", 205, 215, 44), Stick("rs", 315, 215, 44),
        [B("l2", 95, 8, 90, 26), B("r2", 335, 8, 90, 26), B("l1", 85, 38, 110, 24), B("r1", 325, 38, 110, 24),
         C("triangle", 375, 93, 16, Green), C("square", 343, 125, 16, Pink), C("circle", 407, 125, 16, Red), C("cross", 375, 157, 16, Blue),
         B("select", 200, 106, 54, 20, Grey), B("start", 266, 106, 54, 20, Grey), C("analog", 260, 160, 13, Grey),
         C("l3", 205, 215, 14), C("r3", 315, 215, 14)]);

    /// <summary>The drawing of this platform's controller, or null when it has none (it is then shown on a standard gamepad).</summary>
    public static Art? For(string platformSlug) => ByPlatform.GetValueOrDefault(PlatformCatalog.Canonical(platformSlug));
}
