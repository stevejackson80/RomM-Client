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
        // The NES pad (grey with a dark panel), photographed square-on from above (supplied by the project owner, 2000 x 1569). The cable and the shadow under the pad
        // are left out. The outline is traced from the picture's pixels (the silhouette simplified to within 1.5 pixels): 1708 x 743 in the picture, so 2.3 : 1 (about
        // 437 x 190 here). A long grey rectangle with small rounded corners and a dark panel inside it: a cross D-pad at the left, the grey ridged Select and Start tray
        // in the middle with two dark pills, and two round red buttons, each on its own square, at the right (B left, A right). Centre as % of width / height: D-pad
        // 17/60, Select 40/63, Start 54/63, B 70/62, A 82/62. The Nintendo name and the grey stripes are not drawn.
        ["nes"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 159.3,75.2 L 202.5,76.2 L 463.6,76.7 L 469.3,76.9 L 472.1,78 L 474.4,80.5 L 475.4,83.6 L 475.9,256.7 L 474.9,261 " +
            "L 472.6,264.1 L 467.2,265.1 L 45.1,265.1 L 42,263.6 L 40.2,261.8 L 38.9,259 L 40,91.8 L 40.5,81.6 L 41.8,78.5 L 43.6,76.7 " +
            "L 45.9,75.7 L 157.2,76.2 Z",
        ],
        [new(52.6, 106, 410.9, 145.9, 10), new(181.9, 190, 120.3, 40.2, 18), new(322.7, 185.4, 47.4, 46.1, 6), new(379.6, 185.4, 47.6, 46.1, 6)], [],
        CrossDPad(117.2, 182.3, 28.7, 27.9),
        [B("select", 196, 201.7, 35.8, 14.8, Grey),
         B("start", 253.1, 201.7, 35.8, 14.8, Grey),
         C("b", 347, 207.1, 19.2, Red),
         C("a", 403.4, 207.1, 19.2, Red)]),

        // The SNES pad (grey), photographed square-on from above (supplied by the project owner, 1920 x 1080). The cable is left out. The outline is traced from the
        // picture's pixels (the silhouette simplified to within 1.5 pixels): 1826 x 806 in the picture, so 2.3 : 1 (about 440 x 194 here). A long body with a round end
        // at each side and a dipped middle, a cross D-pad on a round plate at the left, Select and Start as two slanted pills in the middle, and four coloured buttons
        // in a diamond on a big dark disc at the right (X blue top, Y green left, A red right, B yellow bottom). Centre as % of width / height: D-pad 21/53, Select 40/58,
        // Start 51/58, X 78/40, Y 68/53, A 87/53, B 78/65. L and R sit on the shoulders behind the top corners and are drawn as bars there.
        ["snes"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 164.2,73.2 L 168.5,73.5 L 171,74.2 L 177,80 L 181.8,80.2 L 250.7,80.7 L 253.4,79.7 L 260.1,79.7 L 262,80.7 L 286.1,81 " +
            "L 334.8,80 L 339.7,75.4 L 344,74.2 L 396,74.2 L 405.9,75.4 L 414.6,78.3 L 423,82.6 L 429.1,86.7 L 435.6,94.4 " +
            "L 443.5,100.5 L 452.4,109.4 L 457.7,115.7 L 463.5,123.8 L 470.3,135.7 L 474.4,145.3 L 477.5,155.4 L 479.4,165.5 " +
            "L 479.9,172.3 L 479.9,178.6 L 478.9,187.5 L 476.5,197.4 L 472.4,208 L 467.1,218.1 L 461.1,227.2 L 453.6,236.6 " +
            "L 445.7,244.8 L 435.1,253.5 L 429.1,257.6 L 422.8,261 L 412.7,264.8 L 405.4,266 L 375.3,267.2 L 365.2,265.8 L 356.8,262.7 " +
            "L 349.5,259 L 325.4,245.8 L 188.8,247.2 L 183.2,250.1 L 170.5,258.3 L 162,262.2 L 155.3,263.9 L 137.5,265.8 L 126.4,266 " +
            "L 117,265.3 L 108.3,263.6 L 98.2,260.3 L 87.3,254.7 L 80.8,250.4 L 69.2,241.2 L 57.7,228.9 L 51.4,219.8 L 48.3,213.7 " +
            "L 45.9,208 L 43,198.3 L 41.3,189.4 L 40.3,180.2 L 40.1,170.4 L 40.6,162.4 L 42.5,150.8 L 44.9,142.6 L 50.9,129.6 " +
            "L 59.1,117.8 L 63.5,112.8 L 77.7,99.3 L 78.2,96.6 L 80.1,93.2 L 84.7,88.9 L 92.1,83.8 L 102,79 L 110.7,76.9 L 123,75.6 Z",
        ],
        [new(78.8, 125.4, 98.8, 98.8, 49.4), new(302.2, 85.6, 177.4, 177.4, 88.7)], [],
        CrossDPad(128.2, 174.8, 26.5, 25.9),
        [B("select", 199.9, 183.4, 30.1, 10.8, Grey),
         B("start", 249.3, 182.9, 30.1, 10.8, Grey),
         B("l", 95.6, 74.8, 79.5, 6.3),
         B("r", 335.4, 75.8, 96.4, 6.3),
         C("x", 388.2, 140.4, 14.9, Blue),
         C("y", 344.1, 174.6, 14.9, Green),
         C("a", 431.1, 174.3, 14.9, Red),
         C("b", 387.7, 207.8, 14.9, Yellow)]),

        // The grey N64 pad, photographed square-on (supplied by the project owner). Overall 1.05 : 1 (about 338 x 317 here). Three handles: the
        // outer two lean in and taper to a rounded end, the centre one is longer and tapers to a narrow tip; a top tab carries the logo.
        // Controls, centre as % of pad width / height: D-pad 18/36 (plate 36 across), Start 50/33 round, B (green) 69/32, A (blue) 77/42,
        // C buttons a diamond at 83/28 (reach 12% of the width, each 6.5 across), stick well 50/52 round (20 across). L and R are the
        // shoulder buttons seen behind the top corners; Z is under the centre handle, so it is drawn on the handle. The cable is not drawn.
        ["n64"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 261.5,7.4 L 273,7.8 L 288.6,9.7 L 302.6,12.7 L 315.3,16.4 L 321.5,18.9 L 323.6,20.7 L 328.4,32 L 364,37 L 373.7,38.9 " +
            "L 384,42.6 L 391.4,46.5 L 396.2,49.9 L 396.7,54.8 L 404.5,62.1 L 408.8,67.4 L 414.8,77.7 L 418.3,87 L 420.4,98.7 " +
            "L 421.3,116.4 L 427.3,149.9 L 428.6,163.7 L 428.9,180.9 L 428,197.7 L 425.9,215.2 L 422,234.8 L 418.1,248.8 L 414.1,257 " +
            "L 408.4,262.8 L 402.7,265.3 L 397.4,265.8 L 391.1,264.4 L 388,262.6 L 384.9,259.3 L 383.1,255.9 L 370.9,220.3 " +
            "L 363.8,193.2 L 360.8,177.8 L 359.5,175.4 L 357.8,173.6 L 354.6,172 L 347.7,171.7 L 328.6,173.8 L 322.2,175.9 " +
            "L 317.4,179.1 L 311,186 L 310,188.5 L 302.6,232 L 294.4,274 L 290.9,288.8 L 285.2,307.2 L 278.8,321.4 L 273,330.2 " +
            "L 267,334.5 L 263.3,335.7 L 259.5,336.1 L 252.5,334.5 L 248.9,332.5 L 245.9,329.9 L 242.5,324.9 L 235.5,309 L 229.8,290.1 " +
            "L 225.2,269.7 L 211.4,192.5 L 208.4,185.3 L 203.4,179.6 L 197.8,175.9 L 193.2,174.3 L 174.4,172.2 L 167.5,171.8 " +
            "L 164.8,172.4 L 161.5,174 L 159,176.4 L 157.6,178.9 L 153.7,196.6 L 146.8,221.6 L 134.8,256.1 L 132.1,260.7 L 128.6,264.2 " +
            "L 123.8,266.3 L 117.2,267.1 L 112.3,265.8 L 106.1,261.9 L 101.5,255.7 L 99,249 L 94.4,228.1 L 91.6,208.1 L 90.2,187.9 " +
            "L 90.2,171.1 L 92.3,146.3 L 97.9,116.4 L 99,97.5 L 100.9,86.9 L 104.3,77.7 L 108.6,69.9 L 114.6,61.9 L 121.3,55.4 " +
            "L 121.5,50.2 L 122.9,48.5 L 132.5,43 L 144,38.6 L 153.2,36.6 L 191.6,31.1 L 195.3,22.4 L 197.2,19.6 L 200.2,17.8 " +
            "L 208.4,15 L 222.4,11.3 L 233.7,9.2 L 246.3,7.8 Z",
            // The L and R shoulder buttons, the darker wedges that show behind the top corners.
            "M 121.8,57 L 123,47.5 C 141,38 164,31 190.5,28 L 192.3,57 Z", "M 398.2,57 L 397,47.5 C 379,38 356,31 329.5,28 L 327.7,57 Z",
        ],
            [new(119, 75, 73, 73, 36.5), new(350.6, 68.5, 52.4, 52.4, 26.2)], [(261.5, 184.8, 30)],
            CrossDPad(155.7, 111.6), Stick("ls", 261.5, 184.8, 24),
            [B("l", 128, 33, 60, 20), B("r", 332, 33, 60, 20), B("l2", 236, 278, 48, 22), C("start", 260.9, 116.5, 13.7, Red),
             C("rs_up", 374.4, 73.3, 11, Yellow), C("rs_down", 374.4, 114.3, 11, Yellow), C("rs_left", 353.9, 93.8, 11, Yellow), C("rs_right", 394.5, 93.8, 11, Yellow),
             C("y", 325, 114.3, 13.2, Green), C("b", 349.3, 139, 13.2, Blue)]),

        ["genesis"] = MegaDrive(),
        ["sega32"] = MegaDrive(),
        ["segacd"] = MegaDrive(),
        // The Master System control pad, photographed straight on (supplied by the project owner, 1024 x 638). The cable is left out. The outline is traced from the
        // picture's pixels (the silhouette simplified to within 1.5 pixels): 844 x 352 in the picture, so 2.4 : 1 (about 443 x 185 here). A long black rectangle with small
        // corners, a raised block along the top right, a square rocker D-pad inside a red-outlined panel at the left, the SEGA name in the middle and two round buttons,
        // each on its own square panel, at the right (the left one is marked "1 START", the right one "2"). Centre as % of width / height: rocker 25/48 (four arms),
        // button 1 at 66/62 and button 2 at 80/62. The console's own Pause button is not on the pad: it is drawn as a bar on the raised top block so it still has a place.
        ["sms"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 84.4,78.1 L 473.4,78.1 L 477.1,79.2 L 479.2,80.8 L 481.3,85.5 L 481.3,255.6 L 478.7,259.3 L 472.9,262.4 L 386.3,261.9 " +
            "L 369.5,260.8 L 57.1,261.4 L 43.4,259.8 L 40.8,257.2 L 39.2,251.4 L 39.8,85 L 43.4,80.2 L 46.1,79.2 Z",
        ],
        [new(71.5, 84.2, 154.9, 161.2, 8), new(93, 112.5, 115, 113.4, 50), new(308.3, 143, 68.2, 83, 4), new(383.9, 143, 68.2, 83, 4), new(236.9, 80, 243.1, 52.5, 8)], [],
        [B("up", 131.9, 115.1, 36.8, 32.6), B("down", 131.9, 188.6, 36.8, 32.6), B("left", 95.2, 151.9, 36.8, 32.6), B("right", 168.6, 151.9, 36.8, 32.6)],
        [C("b", 344, 192.8, 27.8),
         C("a", 418, 192.8, 27.8),
         B("start", 317.2, 95.2, 73.5, 20, Grey)]),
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
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 226,41.9 L 316.5,41.9 L 316.7,43.4 L 346.5,43.4 L 351.1,43.6 L 351.3,44.8 L 373.5,45.1 L 373.7,46.5 L 392.2,46.5 " +
            "L 395.4,46.7 L 395.6,47.9 L 414.1,48.2 L 414.6,49.6 L 428.5,49.6 L 430,49.9 L 430.7,51.3 L 447.3,51.3 L 447.5,52.8 " +
            "L 456.9,53 L 456.9,54.4 L 463.2,54.4 L 463.4,55.9 L 467.7,56.1 L 468,57.6 L 471.1,57.8 L 471.1,59 L 472.6,59.2 " +
            "L 472.6,60.5 L 474,60.7 L 474.5,62.4 L 475.7,62.4 L 475.9,65.3 L 477.4,65.5 L 477.4,69.8 L 478.8,70.1 L 479,76.3 " +
            "L 480.5,76.3 L 480.5,82.6 L 481.9,82.8 L 482.2,90.5 L 483.6,90.8 L 483.6,96.3 L 485.3,97.5 L 485.3,104.7 L 486.7,104.9 " +
            "L 487,112.6 L 488.4,112.9 L 488.4,122 L 489.9,122.3 L 490.1,131.4 L 491.6,131.6 L 491.6,142.7 L 491.8,144.1 L 493,144.4 " +
            "L 493.2,146.1 L 493.2,156.9 L 494.7,157.1 L 494.9,188.2 L 495.9,187 L 496.1,187.7 L 496.1,230.5 L 494.9,231 L 494.7,246.6 " +
            "L 493.2,246.8 L 493,252.9 L 491.6,253.1 L 491.6,257.7 L 490.1,257.9 L 489.9,262.2 L 488.4,262.5 L 488.4,265.4 L 487,265.6 " +
            "L 486.7,267 L 485.3,267.3 L 485.3,270.2 L 483.9,270.2 L 483.6,271.9 L 482.4,271.9 L 482.2,273.3 L 480.7,273.3 L 480.5,275 " +
            "L 479,275 L 478.8,276.4 L 476.2,276.7 L 475.9,278.1 L 474.5,278.1 L 474.2,279.5 L 471.4,279.8 L 471.1,281.2 L 468.2,281.2 " +
            "L 467.7,282.9 L 463.4,282.9 L 463.2,284.4 L 458.8,284.6 L 458.6,286 L 453.8,286 L 453.6,287.5 L 446.1,287.7 L 445.9,289.2 " +
            "L 428.5,289.2 L 427.1,289.4 L 426.9,290.6 L 408.1,290.9 L 407.9,291.6 L 407.1,290.9 L 406.4,291.8 L 407.9,292.1 " +
            "L 406.4,292.3 L 387.9,292.3 L 385.3,292.5 L 385.7,293.7 L 360.7,294 L 360.5,295.4 L 323.2,295.7 L 322.7,297.1 " +
            "L 182.8,297.1 L 181.1,296.9 L 180.8,295.7 L 135.4,295.4 L 135.1,294 L 88,293.7 L 87.8,292.5 L 73.8,292.3 L 73.3,290.9 " +
            "L 66.1,290.6 L 65.9,289.2 L 62.7,289.2 L 62,288.7 L 62.7,288.7 L 62.3,287.7 L 58.2,287.5 L 57.9,286 L 55,286 L 54.8,284.6 " +
            "L 51.9,284.4 L 51.9,283.2 L 50.2,282.9 L 50.2,281.5 L 48.6,281.2 L 48.3,279.8 L 45.7,279.5 L 45.4,278.1 L 44,278.1 " +
            "L 44,275.2 L 42.3,275 L 42.3,273.8 L 40.9,273.3 L 40.6,271.9 L 39.2,271.9 L 39.2,269 L 37.7,268.7 L 37.5,267 L 36,267 " +
            "L 36,262.5 L 34.6,262.5 L 34.4,257.9 L 32.9,257.7 L 32.9,253.1 L 31.5,252.9 L 31.2,248.3 L 29.8,248 L 29.8,164.8 " +
            "L 31.2,164.6 L 31.2,150.6 L 31.7,147.5 L 32.9,147 L 32.9,131.9 L 33.4,132.4 L 34.4,131.6 L 34.4,122.3 L 34.6,120.6 " +
            "L 36,120.3 L 36,109.8 L 37.5,109.3 L 37.7,100.1 L 39.2,99.9 L 39.2,90.8 L 40.6,90.5 L 40.9,81.6 L 42.3,81.4 L 42.5,73.4 " +
            "L 44,73.2 L 44,70.1 L 45.4,69.8 L 45.4,67.2 L 47.1,66.7 L 47.1,64.1 L 48.6,63.6 L 48.6,62.4 L 50,62.4 L 50.2,60.7 " +
            "L 51.7,60.7 L 51.9,59.2 L 54.8,59 L 55,57.6 L 57.9,57.6 L 58.2,56.1 L 64.2,55.9 L 64.4,54.4 L 75.2,54.4 L 75.5,53 " +
            "L 89.4,52.8 L 90.9,51.8 L 89.7,51.6 L 90.4,51.3 L 107,51.3 L 107.7,50.4 L 108.4,50.8 L 107.7,49.9 L 110.1,49.6 " +
            "L 125.5,49.6 L 125.8,48.2 L 146.2,47.9 L 145,46.7 L 147.9,46.5 L 166.6,46.5 L 166.9,45.1 L 191.9,44.8 L 192.9,43.4 " +
            "L 226.5,43.4 L 226.8,42.7 L 226,42.4 L 226.8,42.2 Z",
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

        // The original Game Boy (DMG, grey), photographed straight on against a plain background (supplied by the project owner, 1280 x 1280). The
        // outline is traced from the picture's pixels (the silhouette followed round and simplified to within 1.5 pixels): 642 x 1052 in the picture,
        // so 0.61 : 1 (about 195 x 320 here). An upright body with small corners, except the bottom right, which is cut away in a large curve; a narrow
        // cap across the top. The screen sits in a grey bezel. Centre as % of width / height: D-pad 32/66 (a cross 26% across, on a round plate), B 57/68
        // and A 74/61 (round, 12% across, A higher), Select 34/79 and Start 52/78 (slanted pills; drawn level here because the drawing cannot tilt a
        // shape); the bezel is 85% across and 39% tall, the screen 54% across. The power light, speaker slots, name and headphone socket are not drawn.
        ["gb"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 167.3,10.2 L 173.4,10.2 L 174.6,10.9 L 181,10.9 L 182.5,10.2 L 187.6,10.2 L 188.9,10.9 L 193.1,10.2 L 194.6,10.9 " +
            "L 198.3,10.2 L 199.8,10.9 L 217.7,11.2 L 340.6,11.2 L 342.1,10.6 L 348.8,10.9 L 353,10.2 L 355.2,10.9 L 356.4,12.1 " +
            "L 357.6,16 L 357,25.1 L 357.6,27.6 L 357.3,284.5 L 355.8,296.9 L 351.5,308.2 L 344.5,317 L 337.2,321.8 L 325.4,326.1 " +
            "L 312,327.3 L 309.2,328.2 L 274.3,329.8 L 167.6,329.8 L 164.2,327.9 L 163,324.6 L 162.7,141.3 L 163,27.6 L 163.6,25.8 " +
            "L 163,24.2 L 163,14.8 L 163.9,12.4 L 165.5,10.9 Z",
        ],
        [new(177.2, 35.3, 164.8, 124.6, 8), new(205.4, 50.5, 106.7, 96.1, 3), new(171.4, 198, 59.6, 59.6, 29.8)], [],
        CrossDPad(201.2, 227.8, 17.6, 16.2),
        [C("a", 332.2, 215.6, 11.6, Red), C("b", 300.3, 232.3, 11.6, Red), B("select", 218.9, 270.4, 26, 9.5), B("start", 253, 269.5, 26, 9.5)]),
        // The Game Boy Color (teal), photographed straight on (supplied by the project owner; about 612 x 1000). Overall 0.58 : 1 (about 185 x 321
        // here). An upright rounded rectangle with small top corners and larger bottom corners. The screen sits in a dark bezel across the top
        // half; below it the controls. Centre as % of width / height: D-pad 19/64
        // (a cross 26% across), B 56/67 and A 72/63 (round, 13% across, A higher), Select 47/83 and Start 63/83 (small slanted pills); the bezel
        // is 89% across and 46% tall, the screen 57% across. The power light, speaker holes and name are not drawn. The original Game Boy
        // (grey, with the buttons in a slanted pair) still uses the older drawing below.
        ["gbc"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 333.6,9 L 346.2,9.3 L 348.6,10.4 L 350.3,12.4 L 351,14.1 L 351.3,35.5 L 351.6,35.9 L 351.6,36.9 L 352.3,37.9 " +
            "L 352.3,40.3 L 351.6,41.3 L 351.6,46.4 L 352.3,47.1 L 352.3,50.2 L 351.6,51.2 L 351.6,56.3 L 352.3,57 L 352.3,58 " +
            "L 352.7,58.3 L 352.7,59.3 L 352.3,60 L 351.6,60.4 L 351.6,65.5 L 352.3,66.1 L 352.7,67.2 L 352.7,68.9 L 352.3,69.5 " +
            "L 351.6,69.9 L 351.6,82.5 L 352,82.8 L 351.6,84.5 L 352,84.8 L 352,110.3 L 352.3,110.7 L 352,114.4 L 352.3,114.8 " +
            "L 352.3,152.8 L 352.7,153.2 L 352.7,157.9 L 352.3,158.3 L 352.7,162.7 L 352.3,163.4 L 352.7,163.7 L 352.7,201.5 " +
            "L 353,201.8 L 353,246.7 L 353.3,247 L 353.3,248.4 L 353,249.1 L 353.3,249.4 L 353.3,277.6 L 353.7,278 L 353.7,308.9 " +
            "L 353.3,309.2 L 353.3,310.3 L 353,310.6 L 353,311.6 L 352.3,313.7 L 351.3,315.7 L 350.6,316 L 350.6,316.7 L 349.9,317.1 " +
            "L 349.6,318.1 L 346.2,321.1 L 340.8,323.5 L 338,323.9 L 337.7,324.2 L 336.7,324.2 L 335,324.9 L 333.6,324.9 L 333.3,325.2 " +
            "L 331.6,325.2 L 329.5,325.9 L 326.1,326.2 L 325.8,326.6 L 323.4,326.6 L 323.1,326.9 L 320,327.3 L 318,327.9 L 315.3,327.9 " +
            "L 314.9,328.3 L 312.9,328.3 L 312.5,328.6 L 308.5,329 L 308.1,329.3 L 306.4,329.3 L 306.1,329.6 L 302.7,329.6 " +
            "L 300.6,330.3 L 297.6,330.3 L 297.2,330.7 L 294.9,330.7 L 294.5,331 L 289.8,331 L 288.7,331.7 L 286.7,331.7 L 286.4,332 " +
            "L 284.7,332 L 284.3,331.7 L 280.9,331.7 L 279.9,332 L 279.6,331.7 L 279.2,332 L 271.7,332 L 271.4,332.4 L 254.7,332.4 " +
            "L 254.4,332 L 234,331.7 L 233.7,331.3 L 226.2,331 L 225.8,330.7 L 224.8,331 L 224.5,330.7 L 219.4,330.3 L 219,330 " +
            "L 217.3,330 L 217,329.6 L 213.9,329.6 L 211.9,329 L 209.5,329 L 209.2,328.6 L 207.5,328.6 L 207.1,328.3 L 205.4,328.3 " +
            "L 205.1,327.9 L 203.4,327.9 L 203.1,327.6 L 200.3,327.6 L 200,327.3 L 196.9,326.9 L 195.2,326.2 L 192.9,326.2 " +
            "L 191.8,325.6 L 190.1,325.6 L 189.8,325.2 L 188.4,325.2 L 186.4,324.5 L 184.7,324.5 L 183,323.9 L 181.3,323.9 " +
            "L 177.6,322.5 L 175.9,322.5 L 175.2,321.8 L 172.1,320.8 L 169.7,319.1 L 167.7,317.1 L 165,312.3 L 165,311.3 L 164.6,310.9 " +
            "L 164.6,307.9 L 164.3,307.5 L 164.3,299.7 L 164,299.4 L 164.3,215.4 L 164.6,215.1 L 164.6,158.3 L 165,157.9 L 165,112.7 " +
            "L 165.3,112.4 L 165,111.7 L 165,99.5 L 165.3,99.1 L 165,98.8 L 165,97.1 L 165.3,96.7 L 165,96.1 L 165,93.7 L 165.3,93.3 " +
            "L 165,92.7 L 165,91.6 L 165.3,91.3 L 165,90.6 L 165.3,89.9 L 165,89.3 L 165,84.8 L 165.3,84.5 L 165.3,83.1 L 165,82.8 " +
            "L 165,81.4 L 165.3,81.1 L 165,80.8 L 165.3,79.7 L 165,79.1 L 165.3,78 L 165,77.7 L 165,76.7 L 165.3,76.3 L 165,76 " +
            "L 165,75 L 165.3,74 L 165,73.3 L 165.3,72.3 L 164.6,70.9 L 164.6,69.2 L 164.3,68.9 L 164.3,68.2 L 165.3,66.1 L 165.3,62.4 " +
            "L 164.6,61.4 L 164.3,58.3 L 165.3,57.3 L 165,57 L 165.3,56.3 L 165.3,52.9 L 164.6,51.9 L 165,51.2 L 164.6,48.5 " +
            "L 165.3,47.4 L 165.3,43.4 L 164.6,42.7 L 165,41.7 L 164.6,38.9 L 165.7,38.3 L 165.7,15.8 L 166.3,14.8 L 166.3,14.1 " +
            "L 168.7,11.4 L 171.8,10.4 L 183,10.4 L 183.3,10 L 184,10.4 L 186.4,10.4 L 186.7,10 L 224.5,10 L 224.8,9.7 L 294.9,9.7 " +
            "L 295.2,9.3 L 333.3,9.3 Z",
        ],
        [new(176, 21.4, 164.9, 147.2, 14), new(205.6, 38.4, 104.7, 95.2, 3)], [],
        CrossDPad(203.2, 220.7, 17, 15.5),
        [C("a", 326.3, 215.6, 11.9), C("b", 292.6, 226.8, 12.2), B("select", 234, 270.7, 22, 10), B("start", 262.6, 270.7, 22, 10)]),

        // The Game Boy Advance (indigo), photographed flat and square-on on white (supplied by the project owner, 1650 x 825). The outline is traced from
        // the picture's pixels (the pad's silhouette, grey triggers and side strips included, followed round and simplified to within 1.5 pixels): 1250 x
        // 705 in the picture, so 1.77 : 1 (about 456 x 257 here); outline score 0.998. A wide, low body with a raised top centre that steps down to each
        // shoulder, the grey L and R triggers showing outside the shoulders and down the sides, and a curve along the bottom that is lowest in the middle.
        // The screen sits in a big dark bezel. Centre as % of width / height: D-pad 13/55 (a cross 13% across), A 91/39 and B 82/50 (round, 6% across, B
        // lower), Start 22/66 and Select 22/76 (small round buttons), L and R on the shoulders at 15/9 and 85/9; the bezel is 52% across and the screen
        // 44%. The power light, the speaker and the Nintendo name are not drawn.
        ["gba"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 163.3,41.5 L 368.4,42.6 L 379,45.2 L 389.9,49.6 L 402,50.3 L 410.7,52.5 L 448,56.9 L 454.9,58.7 L 461.1,61.6 " +
            "L 469.9,69.6 L 475.4,79.8 L 475,82 L 472.4,84.6 L 472.1,88.2 L 473.2,92.6 L 474.3,93.7 L 476.8,94.1 L 478.6,96.6 " +
            "L 483.4,132.4 L 487.8,193 L 488.1,228.4 L 486.3,238.3 L 481.6,248.5 L 472.1,259.1 L 466.6,262.7 L 458.2,263.4 L 454.9,262 " +
            "L 434.1,268.6 L 409.7,274.8 L 380.1,286.1 L 368.8,289.4 L 356,291.9 L 324.6,295.6 L 280.1,298.5 L 246.1,298.5 " +
            "L 219.5,297.4 L 181.5,293.7 L 161.1,290.8 L 142.1,286.1 L 112.9,274.8 L 85.2,267.5 L 65.5,261.3 L 64,261.3 L 62.2,262.7 " +
            "L 57.8,262.7 L 50.1,259.8 L 44.7,255.4 L 38.8,248.1 L 34.4,239.7 L 32.2,229.9 L 32.2,207.2 L 34.8,159.1 L 42.1,97.4 " +
            "L 43.2,94.4 L 46.8,93.4 L 48.7,91.2 L 49,84.2 L 45.4,79.8 L 47.2,74.4 L 51.2,68.5 L 56.3,63.4 L 62.5,59.4 L 71.3,56.1 " +
            "L 134.4,48.1 L 147.2,43.3 Z",
        ],
        [new(141.9, 70.5, 238.3, 199, 28), new(162.4, 90.6, 198.6, 131.4, 4)], [],
        CrossDPad(93, 147.2, 20, 19.5),
        [C("a", 448.2, 141.7, 13.9), C("b", 407.7, 155.6, 14.6), B("l", 58.3, 59, 60, 16), B("r", 406.8, 59, 60, 16),
         C("select", 123.7, 235.5, 8), C("start", 123.7, 210, 8)]),

        // Atari's joysticks from above: a square base, the stick in the middle and the fire button(s).
        ["atari2600"] = Joystick(console: true, twoFire: false),
        ["atari7800"] = Joystick(console: true, twoFire: true),
        ["c64"] = Joystick(console: false, twoFire: true), ["c128"] = Joystick(console: false, twoFire: true), ["c-plus-4"] = Joystick(console: false, twoFire: true),
        ["vic-20"] = Joystick(console: false, twoFire: true), ["zxs"] = Joystick(console: false, twoFire: true), ["acpc"] = Joystick(console: false, twoFire: true),
        ["amiga"] = Joystick(console: false, twoFire: true),

        // The Amiga CD32 pad (dark grey), photographed from the front on white (supplied by the project owner, 500 x 226). The cable is left out. The outline is traced from the picture's
        // pixels (the silhouette simplified to within 1.5 pixels): 485 x 212 in the picture, so 2.3 : 1 (about 437 x 191 here). A wide, shallow pad with a deep dip in the top edge between two
        // raised ends, the Rewind and Forward bars on the tops of the ends. A round D-pad (four dots) at the left, four coloured buttons at the right (green top left, yellow top right, red
        // bottom left, blue bottom right) and the long Play bar in the middle below the dip. Centre as % of width / height: D-pad 14/43, green 78/34, yellow 87/28, red 81/54, blue 90/50.
        ["amiga-cd32"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 418.9,76 L 426.1,76.9 L 430.6,83.2 L 440.5,86.8 L 450.4,95.8 L 459.4,115.6 L 470.2,151.6 L 477.4,191.2 L 478.3,211 " +
            "L 471.1,227.2 L 455.8,238 L 410.8,249.7 L 341.5,261.4 L 283.9,265.9 L 218.2,265 L 152.5,257.8 L 81.4,242.5 L 59.8,235.3 " +
            "L 49.9,227.2 L 44.5,218.2 L 42.7,211.9 L 44.5,182.2 L 50.8,149.8 L 60.7,116.5 L 71.5,94 L 81.4,85.9 L 89.5,83.2 " +
            "L 95.8,76.9 L 159.7,76.9 L 170.5,85.9 L 179.5,96.7 L 179.5,104.8 L 166.9,139 L 166.9,141.7 L 171.4,145.3 L 217.3,150.7 " +
            "L 247.9,150.7 L 253.3,153.4 L 276.7,153.4 L 284.8,150.7 L 309.1,149.8 L 351.4,144.4 L 354.1,140.8 L 353.2,134.5 " +
            "L 341.5,103.9 L 341.5,96.7 L 344.2,90.4 L 360.4,76.9 Z",
        ],
        [new(67.4, 125.9, 61.2, 61.2, 30.6)], [],
        [C("up", 98, 134.9, 8.1), C("down", 98, 178.1, 8.1), C("left", 76.4, 156.5, 8.1), C("right", 119.6, 156.5, 8.1)],
        [C("x", 428.3, 125.9, 15.3, Yellow),
         C("y", 386, 137.6, 15.3, Green),
         C("b", 398.6, 179, 15.3, Red),
         C("a", 438.2, 169.1, 15.3, Blue),
         B("l", 89, 74.6, 57.6, 10.8, Grey),
         B("r", 357.2, 74.6, 57.6, 10.8, Grey),
         B("start", 282.5, 204.2, 90, 14.4, Grey)]),

        // The Intellivision controller (dark grey), photographed upright from the front on white (supplied by the project owner, 1024 x 2000). The coiled cable and the shadow are left out.
        // The outline is traced from the picture's pixels (the silhouette simplified to within 1.5 pixels): 744 x 1882 in the picture, so 1 : 2.5 (about 139 x 316 here). A tall slab with
        // the 12-key keypad on top and the round disc at the bottom (the D-pad and the left stick). The right stick picks keypad keys 1 to 9 (up, left, right and down are 2, 4, 6 and 8,
        // its press 5, with Clear, 0 and Enter on the bottom row); keys 1, 3, 7 and 9 are drawn but not mapped. The action buttons are the side tabs (two on each side; the left side is not
        // seen from the front); the top action button is a bar across the top. Centre as % of width / height: keypad 50/45, disc 50/79.
        ["intellivision"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 253.4,13.3 L 262.9,13.3 L 264.8,15.1 L 329.6,15.1 L 330.6,16 L 330.6,18.5 L 328.9,21.7 L 328.9,43.6 L 330.6,45.8 " +
            "L 330.6,327.6 L 329.6,328.6 L 196.8,328.6 L 196.1,328 L 195.7,326.8 L 191.7,323 L 190,319.8 L 189.6,312.8 L 189.8,125.6 " +
            "L 189.4,124.3 L 190.2,75.3 L 190,20 L 190.4,19 L 192.5,17.5 L 199.7,17.3 L 200.6,16.4 L 200.8,14.9 L 201.6,14.3 Z",
        ],
        [new(210.6, 67.4, 97.8, 130.2, 18), new(217.3, 226, 81.7, 81.7, 40.8), new(215.9, 72.7, 23.6, 23.6, 6), new(278.6, 72.7, 23.6, 23.6, 6), new(215.9, 134.5, 23.6, 23.6, 6), new(278.6, 134.5, 23.6, 23.6, 6)], [(258.1, 266.9, 34.8)],
        [B("up", 250.5, 246, 15.2, 15.2), B("down", 250.5, 272.6, 15.2, 15.2), B("left", 237.2, 259.3, 15.2, 15.2), B("right", 263.8, 259.3, 15.2, 15.2)],
        Stick("ls", 258.1, 266.9, 34.2),
        [B("rs_up", 246.3, 72.7, 23.6, 23.6),
         B("rs_left", 215.9, 103.5, 23.6, 23.6),
         B("r3", 246.3, 103.5, 23.6, 23.6),
         B("rs_right", 278.6, 103.5, 23.6, 23.6),
         B("rs_down", 246.3, 134.5, 23.6, 23.6),
         B("l2", 215.9, 165.8, 23.6, 23.6, Grey),
         B("l3", 246.3, 165.8, 23.6, 23.6, Grey),
         B("r2", 278.6, 165.8, 23.6, 23.6, Grey),
         B("a", 326.7, 99.7, 4.2, 22.8, Red),
         B("r", 326.7, 133, 4.2, 22.8, Grey),
         B("b", 189.1, 99.7, 4.2, 22.8, Red),
         B("l", 189.1, 133, 4.2, 22.8, Grey),
         B("y", 225.8, 15.5, 68.4, 4.9, Grey),
         C("x", 209.6, 244.1, 8, Grey),
         B("select", 196.4, 308.7, 19, 9.5, Grey),
         B("start", 304.6, 308.7, 19, 9.5, Grey)]),

        // The Vectrex controller (black), photographed from above on a wooden table (supplied by the project owner, 2000 x 1494). The coiled cable and the plug are left out. The outline is
        // traced from the picture's pixels (the silhouette simplified to within 1.5 pixels), so it is only as sure as the dark body against the wood: 1877 x 722 in the picture, so about 2.6 : 1
        // (about 469 x 181 here). A long black slab with a notch in the top edge where the cable enters. The analog stick in a round bezel at the left (drawn as four arms) and four round
        // buttons in a row at the right, 1 to 4 from the left. Centre as % of width / height: stick 26/54, buttons 1 to 4 at 48, 60, 72 and 84 / 66.
        ["vectrex"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 55,82 L 255,82 L 262.5,86 L 292,86 L 299.5,82 L 470,82.5 L 474.5,85.5 L 476.2,95 L 478.8,120 L 482.5,145 L 485,170 " +
            "L 486.5,195 L 487,220 L 485.5,236.2 L 478.8,244.5 L 470,247.5 L 450,249 L 275,250 L 75,250 L 47.5,249 L 38.8,243.8 " +
            "L 36,233.8 L 36.5,207.5 L 38,170 L 40,132.5 L 42,100 L 44.5,87.5 Z",
        ],
        [new(54.5, 95, 411.8, 133.8, 40), new(110, 131.2, 77.5, 77.5, 38.8)], [],
        [B("up", 136.2, 130.8, 25, 22.5), B("down", 136.2, 186.8, 25, 22.5), B("left", 108.2, 158.8, 25, 22.5), B("right", 164.2, 158.8, 25, 22.5)],
        [C("a", 250, 163.8, 18.8, Grey),
         C("b", 305.5, 163.8, 18.8, Grey),
         C("x", 362.5, 163.8, 18.8, Grey),
         C("y", 418, 163.8, 18.8, Grey)]),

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

        // The Watara Supervision (grey), scanned from the front (supplied by the project owner, 581 x 1000). The outline is traced from the picture's pixels (the silhouette
        // simplified to within 1.5 pixels): 572 x 1000 in the picture, so 0.57 : 1 (about 180 x 315 here). It is held upright, not on its side: a tall slab with the black
        // screen bezel across the top, Select and Start as two small pills under it, four round black D-pad buttons at the lower left, and the two blue buttons on a slant at
        // the lower right (B left, A right). Centre as % of width / height: D-pad 27/73, Select 50/59, Start 76/59, B 63/76, A 83/69.
        ["supervision"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 214.8,15.8 L 293.5,16.1 L 341.4,15.5 L 345.2,16.4 L 348,19.6 L 348.4,61.8 L 347.4,173.9 L 347.1,187.5 L 346.2,189.4 " +
            "L 347.1,193.5 L 346.2,196.3 L 346.8,199.1 L 346.8,202.6 L 346.2,203.5 L 346.8,209.8 L 345.8,211.4 L 346.8,217.4 " +
            "L 345.5,219.3 L 346.8,224.3 L 345.5,226.5 L 346.5,232.5 L 345.2,234.4 L 346.2,240.1 L 345.2,241.3 L 345.8,247.3 " +
            "L 344.9,249.9 L 346.2,253.3 L 344.6,256.5 L 345.5,259.3 L 345.5,262.5 L 344.6,264 L 345.5,266.9 L 345.5,273.5 " +
            "L 344.6,275.1 L 345.2,276.6 L 345.2,299.6 L 347.3,310.2 L 347.3,316.5 L 345.4,319.9 L 341.6,321.8 L 334,322.8 " +
            "L 324.7,322.9 L 304.9,322.9 L 303.3,322 L 299.8,322.9 L 297.3,322.9 L 295.8,322 L 289.8,322.9 L 286.9,322 L 284.1,323.2 " +
            "L 280.6,322 L 277.5,322.9 L 275,322.9 L 273.1,322 L 267.4,322.9 L 264.6,322 L 262.7,322.9 L 251.3,323.2 L 245,322.9 " +
            "L 243.5,322 L 240,322.9 L 237.8,322.9 L 235.9,322 L 232.4,322.9 L 230.2,322.9 L 228.3,322 L 224.9,322.9 L 223,322.9 " +
            "L 221.4,322 L 215.1,322.9 L 212.6,321.7 L 207.9,322.9 L 190.9,322.9 L 183.9,321.4 L 178.3,317.9 L 174.8,314.4 L 173.8,310 " +
            "L 171.6,308.1 L 170.7,303.7 L 170.7,279.8 L 170.1,276.3 L 170.1,234.4 L 170.7,232.8 L 170.1,229.1 L 170.7,224 " +
            "L 170.1,221.8 L 170.7,218 L 170.1,212.4 L 170.7,210.8 L 170.4,203.9 L 171,201.3 L 170.4,199.5 L 171,194.4 L 170.4,189.4 " +
            "L 171,188.1 L 172.3,158.5 L 171.6,20.5 L 174.8,16.4 L 176.7,15.8 L 200.3,15.5 Z",
        ],
        [new(184.4, 38.3, 152.8, 140.5, 4), new(202.4, 51.9, 115.3, 115, 2)], [],
        [C("up", 215.9, 225.1, 8.5), C("down", 215.9, 260.4, 8.5), C("left", 198.3, 242.8, 8.5), C("right", 233.5, 242.8, 8.5)],
        [C("b", 282.7, 251, 12.9, Blue),
         C("a", 318.3, 230.5, 12.9, Blue),
         B("select", 251.2, 194.6, 16.4, 7.6, Grey),
         B("start", 297.5, 194.6, 16.4, 7.6, Grey)]),

        // The Pokémon Mini (clear lime), photographed from the front on white (supplied by the project owner, 1600 x 1600). The outline is traced from the picture's pixels (the
        // silhouette, with the lime side button, simplified to within 1.5 pixels): 1158 x 1474 in the picture, so 0.79 : 1 (about 243 x 310 here). A rounded upright body with a
        // wider top, a long curved lower right edge, and the screen in a black oval at the top. The D-pad (a cross in a round well) is at the lower left, A and B are two round
        // buttons on a slant at the lower right, and the Power button sits between them. The C button is the lime tab on the right edge; Shake is not a button and is drawn as a
        // bar on the top left. Centre as % of width / height: D-pad 31/70, A 75/66, B 61/74, Power 50/68.
        ["pokemini"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 246,15.5 L 291.2,16 L 320,17.9 L 328.4,19.1 L 333,20.6 L 339.5,23.5 L 344.9,26.9 L 350.8,31.5 L 355.7,31.7 L 357.8,32.6 " +
            "L 360.1,34.7 L 363.2,39.1 L 367.6,47.7 L 369.9,55.2 L 371,61.3 L 374.3,88.4 L 375.6,104.4 L 375.6,110 L 374.3,113 " +
            "L 374.3,114.5 L 378.3,148.5 L 380.9,187.7 L 381.5,215.7 L 381.1,242.3 L 379.6,277.4 L 377.7,298.8 L 376.7,304.5 " +
            "L 374.1,310.4 L 371,314.8 L 366.2,319.4 L 359.6,323 L 351.7,324.9 L 345.8,324.9 L 339.5,323.6 L 334,321.5 L 329,318.4 " +
            "L 322.3,315.2 L 316.4,312.9 L 314.1,312.5 L 309.5,310.4 L 289.1,304.5 L 279.8,302.6 L 260.9,300.1 L 235.1,299 " +
            "L 209.7,297.2 L 193.3,295.1 L 177.8,292.3 L 170.4,289.8 L 163.1,286.2 L 156.4,281.4 L 152.2,277.2 L 147.1,270.5 " +
            "L 142.7,261.7 L 140.2,252.6 L 139.1,239.6 L 138.5,198 L 139.6,164.2 L 141.7,136.1 L 145.4,101.6 L 151.3,64.5 L 153,56.3 " +
            "L 155.3,48.9 L 160.8,39.3 L 166.2,32.8 L 170,29.4 L 175.5,25.6 L 185.3,21.2 L 191.9,19.5 L 204.2,18.1 L 222.3,17 " +
            "L 226.1,16.4 Z",
        ],
        [new(186.5, 61.9, 142.8, 123.9, 62), new(197, 82.4, 122.8, 92.2, 6), new(156.7, 191, 79.8, 79.8, 39.9)], [],
        CrossDPad(196.6, 229.8, 22, 19.4),
        [C("a", 342.5, 218.3, 14.7, Green),
         C("b", 296.8, 245.6, 14.7, Green),
         C("select", 259.6, 224.6, 11.5, Grey),
         B("r", 354, 31.4, 9.4, 39.9, Grey),
         B("l", 192.8, 29.7, 33.6, 7.6, Grey)]),

        // The Philips CD-i controller (grey), photographed from above on a grey cloth (supplied by the project owner, 698 x 333). The cable is left out. The outline is traced
        // from the picture's pixels (the silhouette simplified to within 1.5 pixels): 648 x 285 in the picture, so 2.3 : 1 (about 441 x 194 here). Two round ends joined by a
        // narrower middle, with the right end larger than the left. A round thumb disc in the left end (drawn as four arms) and four round buttons in a diamond in the
        // right end (S top, A left, X right, Z bottom). Centre as % of width / height: disc 19/50, S 75/40, A 68/53, X 85/54, Z 76/69.
        ["philips-cd-i"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 118.2,76.5 L 137.3,76.5 L 150.9,79.2 L 168.5,86.7 L 182.1,96.2 L 188.3,98.3 L 272.6,96.9 L 397.7,98.3 L 409.9,100.3 " +
            "L 424.2,105.1 L 443.3,115.9 L 454.1,125.5 L 464.3,138.4 L 472.5,154 L 477.9,173.7 L 478.6,192.8 L 475.9,208.4 L 471.8,220 " +
            "L 459.6,239.7 L 442.6,256 L 422.2,266.9 L 407.9,269.6 L 385.5,268.3 L 369.8,264.9 L 354.9,258.7 L 335.8,245.8 L 329,243.8 " +
            "L 99.9,246.5 L 91.7,244.5 L 80.8,239.7 L 62.5,226.1 L 55.7,218.6 L 46.8,204.3 L 40,185.3 L 38.7,176.5 L 40,152.7 " +
            "L 42.1,143.1 L 49.5,124.1 L 59.1,109.8 L 69.3,98.9 L 82.2,89.4 L 93.7,83.3 Z",
        ],
        [new(81.2, 121.7, 89.8, 89.8, 44.9)], [],
        [B("up", 115.2, 128.5, 21.8, 21.8), B("down", 115.2, 182.9, 21.8, 21.8), B("left", 88, 155.7, 21.8, 21.8), B("right", 142.4, 155.7, 21.8, 21.8)],
        [C("x", 379.7, 144.8, 17, Blue),
         C("a", 421.8, 180.2, 17, Blue),
         C("b", 382.4, 214.2, 17, Blue),
         C("y", 341.6, 178.8, 18.4, Blue)]),

        // The Atari 5200 controller (black), photographed upright from the front on grey (supplied by the project owner, 512 x 512). The cable and the shadow are left out.
        // The outline is traced from the picture's pixels (simplified to within 2 pixels): 158 x 369 in the picture, so 1 : 2.3 (about 134 x 314 here). A tall pad, not
        // a wide one: Start, Pause and Reset in a row across the top, the round stick well below them, the 12-key keypad under that, narrowing towards the bottom, and a
        // red fire button on each side of the top. Centre as % of width / height: Start 24/8, Pause 50/8, Reset 76/8, stick 50/36 (an analog stick, drawn as four arms),
        // the keypad 3 across and 4 down from 40/58 to 63/94, the left fire button 1/13 and the right 99/12. The keypad and Reset are drawn but not mapped.
        ["atari5200"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 275.7,14 L 297.8,14 L 300.4,16.6 L 321.6,16.6 L 322.5,32.7 L 326.7,35.3 L 327.6,77.8 L 322.5,88 L 322.5,144.9 " +
            "L 324.2,196.8 L 315.7,326 L 314,329.4 L 207.7,329.4 L 206,327.7 L 204.3,287.7 L 197.5,196.8 L 199.2,144.9 L 199.2,88 " +
            "L 194.1,77.8 L 195,35.3 L 199.2,32.7 L 200.1,16.6 L 274,16.6 Z",
        ],
        [new(218.4, 66.3, 88.4, 88.4, 44.2), new(219.2, 205.7, 25.5, 20.4, 3), new(248.1, 205.7, 25.5, 20.4, 3), new(276.2, 205.7, 25.5, 20.4, 3), new(219.2, 231.2, 25.5, 20.4, 3), new(248.1, 231.2, 25.5, 20.4, 3), new(276.2, 231.2, 25.5, 20.4, 3), new(219.2, 256.7, 25.5, 20.4, 3), new(248.1, 256.7, 25.5, 20.4, 3), new(276.2, 256.7, 25.5, 20.4, 3), new(219.2, 283, 25.5, 20.4, 3), new(248.1, 283, 25.5, 20.4, 3), new(276.2, 283, 25.5, 20.4, 3), new(278.7, 28.1, 34, 14.4, 3)], [(262.6, 110.5, 19.5)],
        [B("up", 251.5, 70.6, 22.1, 22.1), B("down", 251.5, 128.4, 22.1, 22.1), B("left", 222.6, 99.4, 22.1, 22.1), B("right", 280.4, 99.4, 22.1, 22.1)],
        [B("b", 193.7, 32.3, 8.5, 44.2, Red),
         B("a", 319.5, 26.4, 8.5, 44.2, Red),
         B("start", 209.8, 27.6, 34, 14.4, Blue),
         B("select", 243.8, 27.6, 34, 14.4, Yellow)]),

        // The Atari Lynx, photographed from the front on white (supplied by the project owner, 1379 x 720). The outline is traced from the picture's pixels
        // (the silhouette simplified to within 2 pixels): 1377 x 645 in the picture, so 2.1 : 1 (about 449 x 210 here). A wide handheld with the screen in the middle,
        // a cross D-pad in a well at the left, two big buttons at the top right (B left, A right) with a mirrored pair under them for left-handed play, and three
        // small buttons down each side of the screen: Option 1, Pause and Option 2 on the right (ON, POWER and BACKLIGHT on the left are not mapped). Centre as % of
        // width / height: D-pad 12/49, B 81/20, A 89/15, Option 1 74/34, Pause 75/49, Option 2 74/62.
        ["lynx"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 62.9,65.5 L 134,65.5 L 155.8,70.7 L 161.1,69.8 L 359.6,70.1 L 364.2,71.4 L 388,65.8 L 459.3,66.8 L 461.6,69.1 " +
            "L 466.5,80.2 L 476.3,110.5 L 481.8,140.2 L 484.1,166.6 L 482.8,193.6 L 478.6,222.3 L 473.4,242.9 L 462.3,272.5 " +
            "L 459.3,275.1 L 402,275.5 L 386.3,274.8 L 373.3,271.5 L 362.9,270.2 L 359.6,272.2 L 160.7,272.2 L 157.8,269.6 " +
            "L 155.8,270.9 L 151,270.6 L 133.7,274.8 L 123.2,275.5 L 59,274.5 L 55.1,268 L 49.6,253.3 L 41.4,224.6 L 36.5,191.7 " +
            "L 35.5,162.7 L 39.1,129.7 L 44.4,106.3 L 49.6,89.6 L 57.4,70.1 L 60,66.5 Z",
        ],
        [new(177.2, 102.2, 172.8, 132, 30), new(384.5, 224.8, 28.7, 28.7, 14.3), new(422.7, 233.9, 28.7, 28.7, 14.3)], [],
        CrossDPad(88.2, 169, 20.9, 18.9),
        [C("b", 397.9, 99.6, 14.3),
         C("a", 437, 88.5, 14.3),
         B("l", 363.7, 121.1, 13, 26.1),
         B("start", 364.6, 156.6, 13, 22.8, Grey),
         B("r", 363.7, 187, 13, 26.1)]),

        // The TurboGrafx-16 pad (black), photographed from above on white (supplied by the project owner, 708 x 421). The cable is left out. The outline is traced from the picture's pixels
        // (the silhouette simplified to within 1.5 pixels): 698 x 321 in the picture, so 2.2 : 1 (about 440 x 202 here). A wide, low pad with a rounded dome at the top in the middle and
        // slanted shoulders. A round D-pad at the left, Select and Run as two small pills under the dome, and II and I as two round buttons at the right (the two slide switches above them are
        // not mapped). The PC Engine pad has the same layout. Centre as % of width / height: D-pad 16/74, Select 44/80, Run 56/80, II 74/80, I 85/80.
        ["tg16"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 221.9,69.5 L 247.1,69.5 L 251.5,72 L 269.8,72 L 274.2,69.5 L 321.4,70.1 L 323.9,72.7 L 323.9,75.8 L 329,79 L 456.2,92.2 " +
            "L 471.4,94.7 L 477,97.2 L 479.6,101 L 480.2,264.8 L 478.9,267.3 L 475.8,269.9 L 469.5,271.1 L 51.8,271.1 L 43.6,268.6 " +
            "L 41.1,264.8 L 41.7,101 L 43,98.5 L 49.9,94.7 L 65,92.2 L 192.3,79 L 196.1,77.1 L 197.3,72 L 199.8,70.1 Z",
        ],
        [new(68.5, 168.7, 78.1, 78.1, 39.1)], [],
        CrossDPad(107.5, 207.8, 22.7, 20.2),
        [B("select", 217.2, 216, 32.8, 13.9, Grey),
         B("start", 269.4, 216, 32.8, 13.9, Grey),
         C("b", 367.1, 222.9, 18.9, Red),
         C("a", 418.8, 222.9, 18.9, Red)]),

        // The PC-FX pad (light grey), photographed from above on white (supplied by the project owner, 1020 x 500). The cable is left out. The outline is traced from the picture's
        // pixels (the silhouette simplified to within 1.5 pixels): 980 x 445 in the picture, so 2.2 : 1 (about 441 x 200 here). A wide pad with a shallow dip in the bottom edge between two
        // big rounded ends. A cross D-pad on a round disc at the left, the two mode switches and Select and Run in the middle, and six round buttons at the right in two rows climbing
        // to the right (IV and V and VI above, III and II and I below). The mode switches are drawn but not mapped. Centre as % of width / height: D-pad 20/54, Select 45/72, Run 54/72,
        // IV 70/49, V 77/42, VI 85/36, III 73/66, II 80/59, I 88/54.
        ["pc-fx"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 255.5,70.3 L 265.4,70.3 L 268.1,73 L 310,73.9 L 369.4,79.3 L 419.3,87.9 L 431.9,88.8 L 446.3,96.9 L 454,105.9 " +
            "L 463,123.4 L 474.2,157.2 L 478.7,180.6 L 480.5,199.5 L 480.1,214.8 L 475.6,229.6 L 467,243.1 L 460.3,249.9 L 452.2,255.7 " +
            "L 444.1,259.8 L 434.2,262.9 L 393.7,267 L 350.5,269.7 L 341.9,269.7 L 337.4,267.9 L 325.7,256.6 L 315.8,251.2 " +
            "L 305.9,248.5 L 282.5,246.3 L 248.3,245.8 L 220.9,247.6 L 209.6,249.4 L 196.6,255.3 L 190.7,259.8 L 182.6,268.3 " +
            "L 177.7,270.1 L 137.6,268.3 L 92.6,264.7 L 79.1,261.6 L 69.2,257.1 L 62.5,252.6 L 51.7,241.8 L 47.6,235.9 L 43.1,226 " +
            "L 40,211.6 L 40.4,193.6 L 43.6,169.8 L 51.2,140.5 L 63.4,111.7 L 67.4,105 L 72.8,99.1 L 77.8,95.5 L 85.9,91.9 L 161.5,78 " +
            "L 184.9,75.7 L 192.1,76.2 L 217.7,73.9 L 249.7,73 Z",
        ],
        [new(78.4, 133.6, 88.2, 88.2, 44.1), new(246.3, 143, 27, 14.8, 10), new(246.3, 173.2, 27, 14.8, 10)], [],
        CrossDPad(122.5, 177.6, 21.6, 17.3),
        [B("select", 226.9, 211, 27.9, 10.8, Grey),
         B("start", 262.9, 211, 27.9, 10.8, Grey),
         C("x", 352, 165.5, 17.1),
         C("l", 382.2, 148.8, 17.1),
         C("r", 420.4, 136.7, 17.1),
         C("y", 364.2, 203.8, 17.1),
         C("a", 400.2, 188, 17.1),
         C("b", 436.6, 176.8, 17.1)]),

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
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 372.6,59.8 L 390.6,60.8 L 391.6,61.7 L 395.4,61.7 L 403,64.6 L 405.8,64.6 L 424.8,73.1 L 436.2,80.7 L 444.8,89.3 " +
            "L 454.3,102.6 L 457.1,109.2 L 459,111.1 L 461.9,116.8 L 461.9,118.7 L 463.8,120.6 L 464.7,124.4 L 467.6,129.2 " +
            "L 467.6,131.1 L 469.5,133.9 L 469.5,135.8 L 471.4,138.7 L 473.3,146.3 L 475.2,149.1 L 475.2,151 L 477.1,154.8 " +
            "L 477.1,157.7 L 479.9,165.3 L 480.9,173.8 L 481.8,174.8 L 481.8,179.5 L 482.8,180.5 L 481.8,182.4 L 482.8,183.3 " +
            "L 482.8,194.7 L 481.8,195.7 L 482.8,197.6 L 481.8,198.5 L 481.8,204.2 L 479.9,209 L 479,216.6 L 477.1,219.4 L 477.1,222.3 " +
            "L 476.1,223.2 L 473.3,233.7 L 464.7,247.9 L 452.4,259.3 L 443.8,265 L 441,266 L 439.1,267.9 L 421,276.4 L 415.3,277.4 " +
            "L 407.7,280.2 L 403,280.2 L 402,281.2 L 381.1,281.2 L 380.2,280.2 L 369.7,279.3 L 368.8,278.3 L 365,278.3 L 364,277.4 " +
            "L 361.2,277.4 L 360.2,276.4 L 357.4,276.4 L 352.6,274.5 L 348.8,274.5 L 347.9,273.6 L 343.1,273.6 L 342.2,272.6 " +
            "L 336.5,272.6 L 335.5,271.7 L 323.2,270.7 L 322.2,269.8 L 316.5,269.8 L 315.6,268.8 L 309.9,268.8 L 308.9,267.9 " +
            "L 301.3,267.9 L 300.4,266.9 L 299.4,267.9 L 298.5,266.9 L 287.1,266.9 L 286.1,266 L 233.9,266 L 232.9,266.9 L 216.8,266.9 " +
            "L 215.8,267.9 L 207.3,267.9 L 206.3,268.8 L 197.8,268.8 L 196.8,269.8 L 189.2,269.8 L 188.3,270.7 L 179.7,270.7 " +
            "L 178.8,271.7 L 164.5,272.6 L 163.6,273.6 L 159.8,273.6 L 150.3,277.4 L 142.7,278.3 L 141.7,279.3 L 137,279.3 L 136,280.2 " +
            "L 116.1,280.2 L 115.1,279.3 L 109.4,279.3 L 108.5,278.3 L 104.7,278.3 L 100.9,276.4 L 95.2,275.5 L 78.1,266.9 " +
            "L 66.7,256.5 L 65.7,256.5 L 58.1,247.9 L 57.2,247.9 L 48.6,236.5 L 48.6,234.6 L 44.8,228.9 L 44.8,227 L 42,220.4 " +
            "L 41,210.9 L 40.1,209.9 L 40.1,204.2 L 39.1,203.3 L 39.1,180.5 L 40.1,179.5 L 40.1,173.8 L 41,172.9 L 42,164.3 " +
            "L 42.9,163.4 L 42.9,160.5 L 43.9,159.6 L 46.7,145.3 L 47.7,144.4 L 52.4,128.2 L 55.3,123.5 L 55.3,121.6 L 61,110.2 " +
            "L 62.9,108.3 L 63.8,105.4 L 69.5,96.9 L 85.7,80.7 L 98,72.2 L 109.4,66.5 L 111.3,66.5 L 115.1,64.6 L 118,64.6 " +
            "L 121.8,62.7 L 131.3,61.7 L 132.2,60.8 L 151.2,60.8 L 152.2,61.7 L 158.8,61.7 L 159.8,62.7 L 169.3,63.6 L 170.2,64.6 " +
            "L 173.1,64.6 L 174,65.5 L 176.9,65.5 L 177.8,66.5 L 180.7,66.5 L 181.6,67.4 L 184.5,67.4 L 189.2,69.3 L 193,69.3 " +
            "L 194,70.3 L 198.7,70.3 L 199.7,71.2 L 203.5,71.2 L 204.4,72.2 L 211.1,72.2 L 212,73.1 L 217.7,73.1 L 218.7,74.1 " +
            "L 224.4,74.1 L 225.3,75 L 232.9,75 L 233.9,76 L 238.6,76 L 239.6,76.9 L 284.2,76.9 L 288,75 L 296.6,75 L 297.5,74.1 " +
            "L 304.2,74.1 L 305.1,73.1 L 309.9,73.1 L 310.8,72.2 L 317.5,72.2 L 318.4,71.2 L 328.9,70.3 L 329.8,69.3 L 337.4,68.4 " +
            "L 344.1,65.5 L 346.9,65.5 L 347.9,64.6 L 357.4,62.7 L 358.3,61.7 L 362.1,61.7 L 363.1,60.8 L 371.6,60.8 Z",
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

        // The 3DO pad (black, Panasonic), photographed from above on a pale ground (supplied by the project owner, 750 x 350). The cable is left out. The outline is traced from the
        // picture's pixels (the silhouette simplified to within 1.5 pixels): 733 x 331 in the picture, so 2.2 : 1 (about 440 x 199 here). Two big round lobes joined by a narrower waist that
        // dips at the bottom, with two shoulder bumps on top. A cross D-pad in a round well on the left lobe, X (stop) and P (play / pause) as two small pills in the middle, and
        // A, B and C as three round buttons climbing to the right on the right lobe. L and R are the shoulder bumps and are drawn as bars on them. Centre as % of width / height:
        // D-pad 22/47, X 42/48, P 57/48, A 71/61, B 78/47, C 87/36.
        ["3do"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 236.9,74.3 L 242.3,74.3 L 245.3,76.7 L 247.7,76.7 L 249.5,74.9 L 304.7,76.1 L 310.1,76.7 L 314.9,80.9 L 320.9,81.5 " +
            "L 327.5,81.5 L 331.7,78.5 L 338.3,80.3 L 349.1,78.5 L 381.5,84.5 L 415.7,93.5 L 421.1,101.3 L 430.7,105.5 L 440.9,112.1 " +
            "L 458.3,127.7 L 469.1,143.3 L 476.9,161.3 L 479.9,176.3 L 479.9,193.7 L 478.1,204.5 L 473.9,217.1 L 461.3,238.1 " +
            "L 448.7,250.7 L 431.3,261.5 L 414.5,265.1 L 409.1,267.5 L 398.9,268.7 L 373.1,266.3 L 330.5,252.5 L 311.3,251.3 " +
            "L 301.7,248.9 L 296.3,245.9 L 282.5,244.1 L 268.7,244.7 L 266.3,245.9 L 239.9,244.1 L 220.1,246.5 L 194.9,251.9 " +
            "L 157.7,264.5 L 146.9,266.9 L 127.1,268.7 L 106.7,266.9 L 95.9,263.9 L 81.5,257.3 L 71.9,250.7 L 57.5,235.7 L 49.7,223.7 " +
            "L 43.7,208.1 L 40.7,191.9 L 41.3,173.3 L 46.7,153.5 L 53.9,139.7 L 64.7,125.3 L 81.5,110.9 L 99.5,101.3 L 102.5,98.3 " +
            "L 102.5,95.3 L 109.1,91.7 L 171.5,78.5 L 176.9,78.5 L 180.5,80.9 L 193.1,79.7 L 197.9,81.5 L 202.1,80.9 L 206.3,84.5 " +
            "L 232.7,84.5 L 235.1,82.1 L 235.1,76.1 Z",
        ],
        [new(82.4, 116.6, 105.6, 105.6, 52.8)], [],
        CrossDPad(135.2, 169.4, 24, 20.4),
        [B("select", 213.8, 163.4, 26.4, 14.4, Grey),
         B("start", 278.6, 164, 26.4, 14.4, Grey),
         C("b", 354.2, 198.2, 18.6),
         C("a", 388.4, 168.2, 18.6),
         C("y", 427.4, 145.4, 19.8),
         B("l", 102.2, 81.8, 78, 13.2),
         B("r", 342.2, 81.8, 78, 13.2)]),

        // The Virtual Boy pad (black), photographed from above on a pale ground (supplied by the project owner, 1296 x 968). The cable and the shadow are left out. The outline is traced from the
        // picture's pixels (the silhouette simplified to within 1.5 pixels): 934 x 819 in the picture, so 1.1 : 1 (about 364 x 319 here). Two angled pods meeting at a V in the middle, each
        // with a cross D-pad (the left one is the main D-pad, the right one is the second pad), and two long grips running down from them. Select and Start are two round buttons on the
        // left pod and B and A are two red buttons on the right pod. The L and R triggers are underneath and are drawn as bars on the tops of the pods. Centre as % of width / height: left
        // D-pad 31/28, Select 45/33, Start 52/35, B 66/37, A 73/33, right D-pad 77/28; both D-pads are the same size, 10% of the width across.
        ["virtualboy"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 136.4,13.2 L 155.9,14.8 L 179.3,25.7 L 202.7,41.3 L 211.2,47.9 L 308,47.9 L 327.5,38.2 L 343.1,24.5 L 359.4,12.8 " +
            "L 389.9,10.1 L 413.3,14.8 L 428.1,30.4 L 432.8,53.8 L 433.6,78 L 426.9,92.8 L 414,112.3 L 414,131.8 L 428.9,159.1 " +
            "L 438.2,194.2 L 442.5,233.2 L 441.4,287.8 L 433.6,312 L 421.1,321.3 L 405.5,321.3 L 394.6,315.1 L 385.2,295.6 " +
            "L 380.1,272.2 L 374.3,244.9 L 368.8,217.6 L 364.1,186.4 L 362.6,159.1 L 357.9,137.6 L 345,134.9 L 327.5,139.6 " +
            "L 324.4,147.4 L 324.4,208.2 L 195.6,209 L 195.6,147.4 L 192.9,139.6 L 175.4,135.7 L 160.6,131.8 L 152.8,147.4 L 150,178.6 " +
            "L 151.2,209.8 L 151.2,248.8 L 146.5,280 L 138.3,311.2 L 130.5,328.7 L 114.9,329.9 L 99.3,323.7 L 85.7,307.3 L 79.8,272.2 " +
            "L 78.6,233.2 L 85.7,194.2 L 93.5,159.1 L 103.2,127.9 L 101.3,108.4 L 83.7,81.1 L 81.8,53.8 L 89.6,34.3 L 109.1,20.6 Z",
        ],
        [], [],
        CrossDPad(132.5, 65.5, 17.2, 16.8),
        [B("rs_up", 363.7, 40.1, 17.2, 16.8, Red), B("rs_down", 363.7, 74.1, 17.2, 16.8, Red), B("rs_left", 347, 56.9, 16.8, 17.2, Red), B("rs_right", 380.9, 56.9, 16.8, 17.2, Red)],
        [C("a", 332.5, 81.9, 11.7, Red),
         C("b", 304.1, 95.9, 11.7, Red),
         C("select", 181.2, 88.9, 10.9, Grey),
         C("start", 212.4, 98.6, 10.9, Grey),
         B("l", 128.6, 18.7, 42.9, 9.4),
         B("r", 366.5, 14.8, 42.9, 9.4)]),

        // The Neo Geo Pocket Color (blue), shown from the front (supplied by the project owner, 1170 x 656). The outline is traced from the picture's pixels
        // (the silhouette simplified to within 1.5 pixels): 1107 x 653 in the picture, so 1.7 : 1 (about 443 x 261 here). A wide body with rounded corners, the screen in
        // the middle, the click stick in a round well at the left, and two round buttons stepped at the right (A lower left, B upper right) with Option above them.
        // Centre as % of width / height: stick 15/39, A 80/44, B 89/33, Option 88/13. Power and the speaker are not drawn.
        ["ngp"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 218.2,38.2 L 356.6,38.6 L 358.2,39.4 L 417.4,39.8 L 470.2,42.2 L 473.8,42.6 L 478.2,44.6 L 481.4,49 L 481.4,265.8 " +
            "L 480.2,270.6 L 477,276.2 L 471,282.2 L 466.2,284.6 L 456.6,287.4 L 430.2,291 L 370.6,295.8 L 279.8,299 L 211,298.2 " +
            "L 139.4,295 L 75,289 L 63.4,287 L 49.4,281.8 L 44.2,276.6 L 40.6,270.6 L 39,258.6 L 39,50.2 L 40.6,46.6 L 45.8,43 " +
            "L 76.2,40.6 Z",
        ],
        [new(155.6, 58.8, 214.8, 210.4, 10), new(60.8, 104, 72, 72, 36)], [],
        [B("up", 87.6, 107.6, 18.4, 18.4), B("down", 87.6, 154, 18.4, 18.4), B("left", 64.4, 130.8, 18.4, 18.4), B("right", 110.8, 130.8, 18.4, 18.4)],
        [C("b", 400.8, 153.2, 16.8),
         C("a", 442.8, 124, 16.8),
         B("start", 429.6, 63.2, 17.6, 17.6, Grey)]),

        // The WonderSwan (smoke black), photographed from the front on a grey ground and held on its side (supplied by the project owner, 1600 x 1600). The outline is traced from
        // the picture's pixels (the silhouette simplified to within 1.5 pixels): 1410 x 882 in the picture, so 1.6 : 1 (about 440 x 275 here). A wide body with a bulge at the right
        // and a flatter left side, a silver bezel with the screen in the middle, and the buttons at the sides. Held on its side both four-button groups are at the left: the X buttons
        // above the Y buttons, each a small diamond of four rounded triangles. A and B are two buttons on a slant at the right, and Start is the pill under the screen (Sound, beside
        // it, is not mapped). Centre as % of width / height: X group 20/32, Y group 20/70, A 88/62, B 83/69, Start 49/74.
        ["wonderswan"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 421.1,32.9 L 448,33.2 L 456.1,35.4 L 466.4,41.9 L 473.6,49.4 L 477.6,56.9 L 480.1,68.1 L 479.2,125.5 L 477.3,180.8 " +
            "L 477.3,208.8 L 475.7,254.4 L 472.9,262.8 L 469.8,268.1 L 464.2,274.4 L 453.9,281.5 L 452.3,290 L 451.4,291.8 " +
            "L 444.2,300.6 L 438.3,302.4 L 435.8,302.4 L 432.1,303.7 L 428,303.7 L 424,304.9 L 417.4,304.9 L 398.1,306.8 L 352.2,307.7 " +
            "L 294.8,305.6 L 204.9,298.1 L 95.1,294.3 L 88.2,293.4 L 81.4,290.9 L 78.3,287.5 L 76.4,281.5 L 68,275.3 L 61.1,267.2 " +
            "L 58.3,261.6 L 52.7,242.9 L 44.9,206.3 L 41.1,172 L 40.5,156.4 L 40.8,136.1 L 41.8,120.5 L 44.3,100.3 L 47.4,81.9 " +
            "L 51.7,62.5 L 55.5,53.8 L 59.2,48.5 L 64.2,43.8 L 73.6,37.6 L 79.5,35.4 L 89.8,34.4 L 336.3,33.8 Z",
        ],
        [new(164.5, 72.7, 184.1, 204.4, 30), new(181.7, 91.4, 149.8, 127.9, 4), new(202, 254.2, 34.3, 12.5, 6)], [],
        [B("up", 96.2, 80.8, 20, 20), B("down", 96.2, 119.5, 20, 20), B("left", 76.9, 100.1, 20, 20), B("right", 115.5, 100.1, 20, 20)],
        [B("rs_up", 96.8, 194.6, 20, 20), B("rs_down", 96.8, 233.3, 20, 20), B("rs_left", 77.5, 214, 20, 20), B("rs_right", 116.2, 214, 20, 20)],
        [C("a", 445.3, 214.6, 17.2),
         C("b", 421.9, 241.1, 17.2),
         B("start", 234.7, 254.2, 31.2, 12.5, Grey)]),

        // The ColecoVision controller (black), photographed upright from the front on grey (supplied by the project owner, 512 x 512). The coiled cable and the shadow are left out. The
        // outline is traced from the picture's pixels (the silhouette simplified to within 1.5 pixels): 175 x 381 in the picture, so 1 : 2.2 (about 138 x 301 here). A tall slab with the
        // knob (the stick) on a block at the top and the 12-key keypad below it. The two side buttons are not seen from the front; they are drawn as bars on the left and right edges. The
        // knob is drawn as four arms. The keypad keys are drawn but not mapped.
        ["colecovision"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 204.3,17.9 L 319.6,17.9 L 326,24.2 L 327.5,77.2 L 322,93 L 322,118.3 L 327.5,133.3 L 329.1,307.9 L 326.8,315.8 " +
            "L 323.6,318.1 L 197.2,318.1 L 193.2,314.2 L 191.7,307.1 L 193.2,132.5 L 197.2,119 L 197.2,95.3 L 193.2,78.8 L 194,27.4 " +
            "L 198.8,19.5 Z",
        ],
        [new(229.2, 16.7, 53.7, 53.7, 26.9), new(211, 162.1, 28.4, 25.3, 4), new(244.2, 162.1, 28.4, 25.3, 4), new(278.2, 162.1, 28.4, 25.3, 4), new(211, 197.6, 28.4, 25.3, 4), new(244.2, 197.6, 28.4, 25.3, 4), new(278.2, 197.6, 28.4, 25.3, 4), new(211, 234.8, 28.4, 25.3, 4), new(244.2, 234.8, 28.4, 25.3, 4), new(278.2, 234.8, 28.4, 25.3, 4), new(211, 271.9, 28.4, 25.3, 4), new(244.2, 271.9, 28.4, 25.3, 4), new(278.2, 271.9, 28.4, 25.3, 4)], [],
        CrossDPad(256, 43.6, 20.5, 13.4),
        [B("b", 192.9, 88.6, 7.9, 44.2, Red),
         B("a", 319.2, 88.6, 7.9, 44.2, Red)]),

        // The black Saturn 3D Control Pad, photographed square-on from above (supplied by the project owner; roughly square-on, a little
        // wider on the right). Overall 0.97 : 1 (about 313 x 320 here). The main frame is a circle (the outline's upper half is that circle, and the
        // whole circle is drawn), with a base and two short feet running out below it and a shallow flat gap between the feet. Centre as % of width / height: analog stick 31/36 (a
        // round well, 15% of the width across), D-pad 35/58 (a cross on a round disc, 12% across), Start 50/70 (a round button), the mode
        // switch 50/87 (a small slider under Start), the face buttons in two rows rising to the right: X 55/42, Y 66/38, Z 77/33 over
        // A 58/60, B 73/53, C 88/49 (each 9% across). L and R are on the back of the pad and cannot be seen from above: they are drawn as bars
        // on the shoulders. The cable is not drawn.
        ["saturn"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 247.2,13.6 L 266.5,13.6 L 267.6,15.5 L 269.1,16.2 L 273.9,16.2 L 283.2,17.3 L 300.6,21 L 322.1,28.8 L 332.2,33.7 " +
            "L 342.2,39.6 L 352.9,47 L 360.4,52.9 L 372.2,64.5 L 377.8,70.8 L 384.1,78.9 L 392.6,91.9 L 398.2,102.3 L 403,113.4 " +
            "L 406.7,124.2 L 410.4,138.3 L 413,159.1 L 412.7,183.5 L 410.8,197.6 L 408.2,207.7 L 407.8,216.2 L 405.6,234.7 " +
            "L 398.9,268.1 L 391.1,294.1 L 384.1,311.9 L 377.4,325.6 L 374.5,329 L 371.5,330.5 L 364.8,331.9 L 351.1,333.8 L 344,334.2 " +
            "L 341.8,333.4 L 335.1,328.2 L 328.1,309.3 L 326.2,307.5 L 325.1,307.5 L 312.5,312.3 L 293.9,317.8 L 282.4,320.1 " +
            "L 268.3,321.6 L 251.3,321.6 L 237.6,320.1 L 219.7,316.4 L 207.1,312.3 L 203.1,310.4 L 199.3,310.1 L 197.1,313.4 " +
            "L 192.3,329.3 L 190.1,332.3 L 186.4,334.9 L 183,336.4 L 179.3,336.8 L 158.9,334.2 L 154.1,332.7 L 151.9,331.2 " +
            "L 147.4,324.9 L 140,311.9 L 132.9,297.8 L 128.1,286.7 L 122.5,271.1 L 116.6,249.6 L 112.5,229.2 L 111,219.9 L 111,216.6 " +
            "L 108.8,210.6 L 105.8,199.5 L 103.6,188.4 L 102.1,176.9 L 101.8,152 L 102.9,133.8 L 106.2,107.5 L 108.8,98.6 L 112.5,92.3 " +
            "L 116.2,88.2 L 121.4,84.5 L 132.6,78.2 L 138.1,74.1 L 144.8,68.5 L 162.6,51.5 L 170.8,45.2 L 180.8,38.5 L 199,28.8 " +
            "L 209,24.8 L 222,20.7 L 230.1,18.8 L 246.1,16.6 L 247.2,14.7 Z",
            // The main frame is a circle (about 93% of the width across, centred 262.6, 159.2): drawn whole, so its lower rim shows
            // where the base and feet run out below it.
            "M 117.2,159.2 A 145.4,145.4 0 1 1 408,159.2 A 145.4,145.4 0 1 1 117.2,159.2 Z",
        ],
            [new(148.7, 177.7, 78, 78, 39)], [(156.1, 125.9, 40)],
            CrossDPad(187.7, 216.7, 25, 22), Stick("ls", 156.1, 125.9, 26),
            [C("y", 297.1, 153.7, 14.8), C("x", 329.7, 138.8, 14.8), C("l", 362, 127.7, 14.8), C("b", 305.3, 194.5, 14.8), C("a", 340.5, 175.9, 14.8), C("r", 376.9, 161.8, 14.8),
             B("l2", 146, 52, 52, 18), B("r2", 322, 52, 52, 18), C("start", 260, 250.1, 16.7, Grey), B("select", 239.6, 280.7, 44.5, 13, Grey)]),

        // The Wii U Pro Controller (black), photographed from the front on white (supplied by the project owner, 1200 x 877). The outline is traced from the
        // picture's pixels (the silhouette, ZL, ZR, L and R tabs included, simplified to within 1.2 pixels): 827 x 604 in the picture, so 1.37 : 1 (about 440 x
        // 321 here). A wide, glossy body with two long grips, a dipped top edge with the four shoulder tabs standing above it, two sticks, a cross D-pad and four
        // round face buttons in a diamond (X top, Y left, A right, B bottom) with Minus, Home and Plus in a row above the Power button. Centre as % of width /
        // height: left stick 21/34 (cap 12% across), right stick 74/32, D-pad 31/53 (a cross 16% across), X 71/46, Y 61/54, A 76/54, B 71/65, Minus 43/37, Home 50/37,
        // Plus 57/37. The Power button, the battery light and the names are not drawn.
        ["wiiu"] = MakeOutlined(
        [
            "M 136,9.6 L 143,9.6 L 148.8,11.7 L 151.5,14.4 L 152.5,16.5 L 152.5,20.8 L 154.7,22.9 L 162.1,25 L 188.2,37.3 L 213.7,44.2 " +
            "L 236.1,47.4 L 252,48.4 L 277,47.9 L 301,45.2 L 320.6,41 L 333.4,36.7 L 354.7,26.6 L 365.9,22.9 L 367.5,21.3 L 369.1,13.9 " +
            "L 371.7,11.7 L 377.6,9.6 L 384,9.6 L 390.3,11.7 L 393,14.4 L 394.6,20.8 L 397.3,23.4 L 403.6,26.1 L 418,35.7 L 421.7,39.4 " +
            "L 423.9,44.7 L 428.1,49.5 L 436.6,62.8 L 447.8,86.7 L 458.4,119.2 L 469.6,167.1 L 476.5,217.1 L 479.7,270.3 L 479.7,301.1 " +
            "L 478.1,309.1 L 473.9,317.6 L 465.9,325.1 L 456.3,329.3 L 452.1,330.4 L 442.5,330.4 L 436.1,328.8 L 424.9,321.9 " +
            "L 386.1,284.6 L 364.3,266.6 L 348.8,257 L 330.2,249.5 L 311.6,245.8 L 290.9,244.2 L 229.7,244.2 L 208.9,245.8 " +
            "L 196.2,247.9 L 180.7,252.7 L 168.5,258.6 L 148.3,272.4 L 130.7,287.8 L 94,323 L 83.9,328.8 L 77.5,330.4 L 68.5,330.4 " +
            "L 60.5,328.3 L 52,323.5 L 44.5,315 L 40.8,304.3 L 40.8,258 L 43.5,218.1 L 47.7,183.6 L 53.1,154.3 L 61,121.9 L 70.6,91 " +
            "L 75.9,77.7 L 86,58.5 L 96.1,45.2 L 97.7,39.4 L 101.5,36.2 L 107.8,33 L 112.6,28.8 L 123.3,23.4 L 125.9,19.7 L 127.5,13.9 " +
            "L 130.2,11.7 Z",
        ],
        [new(100.1, 84.3, 66, 66, 33), new(359.8, 77.4, 66, 66, 33)], [(133.1, 117.3, 27), (392.7, 110.4, 27)],
        CrossDPad(177.3, 181.2, 24.5, 22.9),
        Stick("ls", 133.1, 117.3, 22.3), Stick("rs", 392.7, 110.4, 22.3),
        [B("zl", 127.8, 10.4, 26.6, 13.8), B("zr", 367.2, 10.4, 26.6, 13.8), B("l", 98.5, 28, 69.2, 13.8), B("r", 352.8, 28, 69.2, 13.8),
         C("lsc", 133.1, 117.3, 26.6), C("rsc", 392.7, 110.4, 25.5), C("minus", 223.6, 129, 10.6, Grey), C("plus", 297, 129, 10.6, Grey), C("home", 260.3, 129, 10.6, Grey),
         C("x", 343.3, 155.6, 13.8), C("y", 311.9, 184.4, 13.8), C("a", 373, 184.4, 13.8), C("b", 342.7, 213.1, 13.8)]),

        // The PSP (black, the 3000 series), photographed from the front on white (supplied by the project owner, 1500 x 1500). The outline is traced from the
        // picture's pixels (the silhouette, silver corner trim included, simplified to within 2 pixels): 1384 x 584 in the picture, so 2.4 : 1 (about 440 x 186
        // here). A wide body with a raised middle and rounded ends; the screen fills the middle. The D-pad (four arms in a ring) and the analog nub sit at the left,
        // the four symbol buttons (triangle top, square left, circle right, cross bottom) at the right, and Select and Start along the bottom edge. L and R are on
        // the top edge and cannot be seen from the front: they are drawn as bars at the top corners. The PS button, volume, the music button, the screen and the
        // names are not drawn.
        ["psp"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 388.9,77.3 L 404.2,77.6 L 417.6,91.3 L 420.1,92.6 L 439.8,94.2 L 455.4,94.2 L 463.7,106.2 L 471.6,123.1 L 477,141.2 " +
            "L 479.3,154.9 L 479.9,172.7 L 478.9,187 L 476.1,197.2 L 474.5,210.2 L 470.7,219.4 L 467.2,226.8 L 463,231.5 L 458.3,241.7 " +
            "L 453.8,245.8 L 419.8,247.8 L 415.3,250 L 404.8,261.1 L 402.3,262.1 L 391.8,262.7 L 188,262.4 L 84.3,261.1 L 76,257.9 " +
            "L 68.1,250 L 57.6,234.7 L 48.7,216.9 L 43,198.8 L 40.1,177.8 L 40.4,157.1 L 44.2,135.2 L 50.6,115.8 L 60.1,98.9 " +
            "L 63.3,94.5 L 67.1,92.6 L 75.7,82.7 L 80.5,79.8 L 84.6,78.6 L 112.3,78.9 L 115.5,77.6 L 196.6,78.9 L 336.5,78.9 " +
            "L 385.8,78.3 Z",
        ],
        [new(55.8, 125.2, 64.9, 64.9, 32.4), new(131.5, 90.8, 255, 145.6, 6)], [(89.6, 217.1, 9.9)],
        [B("up", 76.8, 125.8, 21, 21), B("down", 76.8, 168.7, 21, 21), B("left", 55.8, 147.1, 21, 21), B("right", 97.8, 147.1, 21, 21)],
        Stick("ls", 89.6, 217.1, 15.9),
        [C("triangle", 433.3, 132.5, 12.1), C("square", 407.6, 158.9, 12.1), C("circle", 459.4, 158.9, 12.1), C("cross", 433.3, 185.3, 12.1),
         B("select", 341.6, 246, 23.8, 10.2, Grey), B("start", 370.2, 246, 23.8, 10.2, Grey), B("l1", 68.6, 78.7, 57.2, 8.9), B("r1", 405.6, 78.7, 57.2, 8.9)]),
        ["psx"] = PsxDualShock(),
        ["ps2"] = Ps2DualShock(),
        ["ps3"] = Ps3DualShock(),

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
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 249.3,2.9 L 281.3,3.4 L 311.3,6.6 L 313.2,4.5 L 317.6,5 L 328.2,7 L 328.4,9.1 L 329.3,9.6 L 354.2,15.1 L 371.3,20.7 " +
            "L 374.3,18.1 L 381.7,18.1 L 387.2,14.9 L 396.9,12.1 L 405.9,11.7 L 413.5,13.3 L 412.6,12.1 L 406.4,10.3 L 395.8,10.7 " +
            "L 399.5,9.8 L 407.8,10 L 417,13 L 426.2,18.6 L 435.4,28.7 L 445.1,45.8 L 444.7,48.8 L 445.6,55.5 L 455.5,65 L 461.7,72.6 " +
            "L 471,89.9 L 474.9,101.6 L 477.7,113.9 L 482,145.9 L 489.7,232.7 L 489.4,268.7 L 487.6,285 L 483.9,298.4 L 477,312.5 " +
            "L 468.7,321.5 L 463.8,324 L 458.5,325.4 L 447,324.7 L 438.7,320.1 L 431.5,311.8 L 426.9,303 L 420.2,285 L 405,224.4 " +
            "L 402.5,217 L 398.5,209.4 L 396,210.5 L 392.3,216.1 L 388.8,223.4 L 385.2,235.7 L 378.7,247.2 L 372.7,254.6 L 363.9,261.3 " +
            "L 356.5,265.4 L 341.3,270 L 323.6,270 L 309.9,266.1 L 302.8,262.4 L 294.5,256.2 L 285.3,245.8 L 278.3,231.7 L 275.6,217.4 " +
            "L 276.3,204.1 L 278.3,195.5 L 283.9,183.8 L 290.6,175 L 302.1,164.2 L 307.4,156.8 L 310.4,150.3 L 309,148.9 L 293.3,145.7 " +
            "L 268.7,143.4 L 251.6,143.4 L 236.4,144.5 L 217.2,147.5 L 210.3,149.6 L 210.3,151.2 L 215.8,160.9 L 229.9,175 " +
            "L 236.8,184.2 L 242.1,195.8 L 244.7,207.3 L 244.4,221.8 L 242.8,229.4 L 239.6,238.2 L 231,251.1 L 221.8,259.7 " +
            "L 209.4,266.6 L 201.5,269.1 L 193,270.5 L 177.5,269.8 L 171.1,268.2 L 161.6,264.3 L 151,257.1 L 141.8,247.2 L 135.5,236.4 " +
            "L 131.6,223.4 L 128.2,216.1 L 124.9,211.2 L 122.4,209.4 L 118.9,214.9 L 115.7,223.4 L 100,286.4 L 92.6,304.9 L 87.1,314.3 " +
            "L 81.6,320.3 L 76,323.8 L 70.5,325.4 L 62.4,325.6 L 59.2,325.2 L 51.8,321.5 L 44.6,314.1 L 38.4,303 L 34.5,291 " +
            "L 32.2,277.7 L 30.8,254.6 L 30.8,235.7 L 32.4,209.4 L 40.3,129.1 L 45.6,101.6 L 51.3,85.3 L 61.3,68.9 L 65.9,63.3 " +
            "L 74.9,55.3 L 77.6,42.8 L 75.6,51.8 L 76.5,52.3 L 79.7,42.8 L 88.7,27.8 L 95.2,21.1 L 103.9,15.4 L 116.2,11.9 " +
            "L 124.7,12.1 L 134.2,14.4 L 134.2,13.5 L 126.5,10.7 L 116.6,10 L 126.5,10.5 L 131.6,11.9 L 139,15.4 L 146.6,21.4 " +
            "L 167.1,14.9 L 204.3,5.9 L 207.3,5.7 L 209.4,6.6 L 224.4,4.5 Z",
            // The L and R triggers, showing behind the top corners.
            "M 76.1,48.2 C 74.9,26.7 98.8,10.5 122.7,11.4 C 137,12.4 146.6,19.6 141.8,31.5 L 134.6,48.2 Z",
            "M 443.9,48.2 C 445.1,26.7 421.2,10.5 397.3,11.4 C 383,12.4 373.4,19.6 378.2,31.5 L 385.4,48.2 Z",
        ],
            [], [(127.5, 117.5, 45), (332.4, 215.4, 29)],
            CrossDPad(188.4, 213, 20, 20), Stick("ls", 127.5, 117.5, 30), Stick("rs", 332.4, 215.4, 24, Yellow),
            [C("a", 394.2, 118.7, 26.7, Green), C("b", 344.8, 142.5, 16.2, Red), B("x", 430.9, 83.7, 26, 46, Grey), B("y", 357.6, 56.7, 46, 26, Grey),
             B("z", 368, 30, 32, 16, Blue), B("l", 80, 14, 40, 18, Grey), B("r", 404, 14, 40, 18, Grey), C("start", 260, 117.5, 10, Grey)]),

        // The Wii Remote (white) on the left, the pointer between, and the Nunchuk (red) on the right, each photographed from the front on white (supplied by the project
        // owner: 1366 x 1366 and 1500 x 1500). The Nunchuk's cable and plug are left out. Each outline is traced from the picture's pixels (simplified to within 1.5
        // pixels) and both are drawn at the same scale: the Remote 327 x 1297 in its picture, so 1 : 4 (about 78 x 311 here), the Nunchuk 392 x 1162, so 1 : 3 (about 94 x
        // 279 here). The Remote has a cross D-pad near the top, the big A button, Minus, Home and Plus in a row, the speaker, and buttons 1 and 2 near the bottom; B is the
        // trigger underneath and is drawn as a bar on the right edge. The Nunchuk has its stick near the top; C and Z are under its front tip and are drawn on the body.
        // The pointer's four spots sit in the gap between the two.
        ["wii"] = MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 101.8,15.6 L 157.5,15.6 L 161.3,16.5 L 164.2,18 L 167.1,20.8 L 169,24.9 L 169.2,76.3 L 168,314.8 L 165.6,322.3 " +
            "L 160.6,325.6 L 137.8,326.6 L 114.5,326.4 L 102.3,325.6 L 99.2,324.9 L 96.5,323.5 L 93.6,319.9 L 92.4,316.5 L 91,25.6 " +
            "L 92.4,21.8 L 94.6,19.2 L 97.5,17 Z",
            "M 380.6,31.2 L 392.6,31.6 L 401.4,33.8 L 405,35.5 L 410.1,38.8 L 417.5,46.3 L 422.8,54.7 L 428.1,68.1 L 430.7,80.4 " +
            "L 432.2,95 L 431.9,116.1 L 428.6,152.6 L 422.6,195.8 L 413.4,248.4 L 407.9,273.3 L 404.1,286.8 L 399.5,295.9 L 396.4,300 " +
            "L 391.6,304.8 L 391.1,308.4 L 389.9,309.8 L 374.6,309.8 L 373.8,309.1 L 373.1,304 L 368.3,299.2 L 363.8,291.6 " +
            "L 359.2,277.2 L 353.9,251.5 L 345.5,192 L 340.7,151.6 L 338.3,117.1 L 338.6,96 L 340.2,79.6 L 343.6,64.8 L 347.7,54.7 " +
            "L 352.7,46.5 L 359.9,39.1 L 364.5,36 L 369,33.8 L 375.5,31.9 Z",
        ],
        [new(102.9, 23.6, 14.4, 14.4, 7.2), new(117.5, 100.4, 25, 25, 12.5), new(354.5, 54.8, 62.4, 62.4, 31.2)], [(385.7, 86, 18)],
        CrossDPad(130, 67.3, 13.4, 13.1),
        Stick("ls", 385.7, 86, 21.6),
        Stick("rs", 257.5, 125, 26, Yellow),
        [C("a", 130, 112.9, 12),
         C("minus", 108.9, 165.2, 6.7),
         C("home", 130, 165.2, 6.7),
         C("plus", 151.6, 165.2, 6.7),
         C("one", 130, 245.6, 8.2),
         C("two", 130.5, 272.7, 8.2),
         B("b", 165.3, 62, 4.3, 48, Grey),
         C("shake", 130, 203.6, 10.1),
         C("c", 384.5, 157.5, 13.2, Grey),
         B("z", 365.3, 184.5, 38.4, 13.2, Grey),
         C("nshake", 384.5, 251.1, 9.1),
         C("recenter", 257.5, 125, 10, Yellow)]),

        // The Nintendo DS Lite, photographed open from above on white (supplied by the project owner, 2000 x 2000). The outline is traced from the picture's pixels
        // (the silhouette, hinge included, simplified to within 2.5 pixels): 1175 x 1193 in the picture, so about 1 : 1 (about 329 x 334 here). The lid with the upper screen,
        // the hinge bar with the microphone, and the lower half with the lower screen between the controls: a cross D-pad at the left, four round face buttons in a
        // diamond at the right (X top, Y left, A right, B bottom), and Start above Select under them. L and R sit at the ends of the hinge bar. The speakers, the power
        // light and the names are not drawn.
        ["nds"] = MakeOutlined(
        [
            "M 117.6,3 L 402.7,5.2 L 410.2,5.8 L 415.5,9.7 L 417.2,13.6 L 415,20.1 L 415.3,31.3 L 417.5,40.2 L 417.2,152.2 " +
            "L 414.7,154.5 L 408.3,154.7 L 407.4,156.7 L 410.5,159.2 L 409.9,165.7 L 413.6,169.6 L 415.5,199.8 L 413.6,205.4 " +
            "L 416.4,211.9 L 424.2,317.7 L 424.2,325.5 L 420.9,331.4 L 414.4,333.9 L 374.9,335.1 L 365.4,336.7 L 355.9,335.3 " +
            "L 335.7,336.2 L 329.9,334.5 L 309.1,334.8 L 306.3,335.9 L 291.8,334.8 L 283.1,335.9 L 194.9,334.8 L 183.1,336.5 " +
            "L 155.1,336.5 L 148.1,335.1 L 137.5,335.3 L 117.1,332 L 104.2,331.7 L 97.5,327.8 L 95.5,323 L 95.5,316.6 L 110.1,175.7 " +
            "L 109.8,166.5 L 111.2,159.5 L 114.3,154.7 L 113.1,152.8 L 109.2,152.5 L 107,150 L 108.4,14.7 L 108.9,10.3 L 111.2,6.3 Z",
        ],
        [new(183.8, 29.1, 159.4, 116.5, 8), new(190.5, 35.5, 145.5, 103.8, 3), new(176.5, 183.3, 165.8, 129, 8), new(182.9, 190.6, 153.1, 113.1, 3)], [],
        CrossDPad(140, 227.7, 15.1, 14.2),
        [C("x", 381.2, 209.4, 9.6), C("y", 363.5, 226.8, 9.6), C("a", 399.2, 226.8, 9.6), C("b", 382.9, 244.8, 9.6),
         C("start", 361.5, 285.6, 5.8, Grey), C("select", 362.9, 305.1, 5.8, Grey), B("l", 111.3, 158.7, 31.9, 11.6), B("r", 375.1, 158.7, 31.9, 11.6)]),

        // The Nintendo 3DS (the original model, black), photographed open from the front on white (supplied by the project owner, 580 x 580). The outline is traced
        // from the picture's pixels (the silhouette simplified to within 1.2 pixels): 570 x 580 in the picture, so about 1 : 1 (about 325 x 331 here). Two halves joined
        // by a hinge: the top lid with the upper screen, the lower half with the lower screen between the controls. The circle pad sits in a round well at the left above the
        // D-pad; the four face buttons are a diamond at the right (X top, Y left, A right, B bottom); Select, Home and Start are small buttons under the screen. On the back edge of the lower half (a diagram of the New 3DS XL, supplied by the project owner, gives their order and widths) L and R are at the outer ends and ZL and ZR just inside them, so they are drawn as four bars along the hinge, which is where they sit seen from the front;
        // the C-stick (New 3DS) is not on this model and
        // is drawn as a small ring in the free space below the face buttons. The power button, the speakers and the cameras are not drawn.
        ["3ds"] = MakeOutlined(
        [
            "M 382.8,5 L 408.5,5 L 415.3,8.4 L 418.7,11.8 L 421,17 L 421.6,160 L 420.5,161.2 L 414.2,161.7 L 414.2,162.9 L 420.5,169.1 " +
            "L 422.2,174.8 L 421.6,179.4 L 417,183.4 L 418.2,207.9 L 417.6,325.3 L 415.3,330.5 L 409.6,335 L 116.1,335 L 114.4,333.9 " +
            "L 112.1,335 L 108.7,332.7 L 104.7,327.6 L 103,317.3 L 103,182.3 L 97.8,178.3 L 97.8,175.4 L 99.5,172 L 101.8,170.9 " +
            "L 109.2,171.4 L 110.4,170.3 L 105.8,165.7 L 105.2,164 L 107,162.9 L 105.8,161.2 L 100.7,161.2 L 99.5,160 L 101.3,19.2 " +
            "L 104.1,14.1 L 107.5,10.7 L 116.1,7.3 L 119.5,7.8 L 128.6,6.7 L 368.6,7.3 L 381.1,6.1 Z",
        ],
        [new(103.2, 9.3, 314.1, 152.2, 20), new(166.5, 40, 186.4, 114, 4), new(175.1, 184.2, 168.1, 142.5, 6), new(185.3, 193.9, 149.3, 121.4, 4), new(111.2, 194.5, 59.3, 59.3, 29.6)], [],
        CrossDPad(142, 284, 17.1, 15.7),
        Stick("ls", 140.9, 224.2, 18.2), Stick("rs", 380.3, 282.9, 13.7),
        [C("x", 379.1, 212.8, 9.1), C("y", 361.5, 231, 9.1), C("a", 396.8, 231, 9.1), C("b", 379.1, 249.8, 9.1),
         B("select", 189.6, 317.1, 31.4, 8, Grey), C("home", 254.9, 321, 8, Grey), B("start", 281.9, 317.1, 31.4, 8, Grey),
         B("l", 97.6, 169.4, 43.3, 10.3), B("r", 378.6, 169.4, 43.3, 10.3), B("zl", 140.6, 169.4, 40.5, 10.3), B("zr", 338.4, 169.4, 40.5, 10.3)]),
    };

    /// <summary>A joystick seen from above: a square base, the stick in the middle and the fire button(s), with the console's switches when it has them.</summary>
    private static Art Joystick(bool console, bool twoFire)
    {
        List<Spot> spots = new() { C("b", 175, 95, 22, Red) };
        if (twoFire) spots.Add(C("a", 345, 95, 22, Red));
        if (console) { spots.Add(B("select", 190, 262, 64, 20, Grey)); spots.Add(B("start", 266, 262, 64, 20, Grey)); }
        return Make([new(140, 55, 240, 240, 24)], [new(222, 135, 76, 80, 38)], [], DPad(260, 175), spots);
    }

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
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 246.7,58.3 L 247.2,61.5 L 274.9,61.5 L 275.1,60.3 L 305.4,63.6 L 328.9,68.2 L 340.5,71.2 L 340.9,72.4 L 343,71.9 " +
            "L 356.6,76 L 372.3,82.5 L 393.3,93.8 L 413,107.4 L 422.4,115.8 L 438.8,133.1 L 451.8,150.9 L 460.5,167.5 L 464.5,178.3 " +
            "L 466.8,187.8 L 468.8,206.7 L 468.6,216.2 L 467,226.8 L 464.5,235.8 L 461,243.7 L 456.8,250.6 L 450.4,258.7 L 439.8,267.9 " +
            "L 433.5,271.8 L 424.5,276 L 410.7,279.5 L 395.9,279.5 L 382.5,275.8 L 376.3,272.5 L 361.2,262.2 L 345.3,252.9 " +
            "L 336.1,248.5 L 316,240.9 L 301.4,237 L 285.3,234 L 268,232.4 L 250,232.4 L 236.3,233.5 L 221.8,235.8 L 195.9,243 " +
            "L 183,248.1 L 169.8,254.5 L 138.9,274.2 L 130.8,277.4 L 123.4,279 L 110.5,279.2 L 96.6,276.2 L 83.5,270 L 71.7,261 " +
            "L 61.3,248.3 L 55.1,235.6 L 51.2,219 L 50.9,199.8 L 54.4,180 L 60.2,164.3 L 70.8,145.8 L 81.9,131.2 L 97.1,115.3 " +
            "L 112.8,102.4 L 129,91.7 L 150,81.1 L 168.2,74.2 L 175.8,71.9 L 177.7,72.4 L 177.9,71.4 L 179.3,71 L 191.1,68 " +
            "L 218.3,62.9 L 245.6,60.3 Z",
        ],
        [new(83.9, 95.4, 141, 141, 70.5), new(118.5, 130, 70.5, 70.5, 35), new(284.6, 99, 151.8, 137.4, 68)], [],
        CrossDPad(153.2, 164.7, 24, 23),
        [B("select", 237, 213, 46, 14, Grey), B("start", 236.7, 147.6, 33.5, 19.1, Grey),
         C("y", 330, 200.6, 18.6), C("b", 367.1, 180.3, 17.9), C("a", 410.1, 168.3, 18.6),
         C("l", 315.7, 157.6, 15.5), C("x", 351.5, 138.5, 14.3), C("r", 387.4, 127.7, 13.1)]);

    // The Dreamcast pad (white), drawn from a picture on a wood background (supplied by the project owner, 800 x 600). The cable is left out. The outline is traced from
    // the picture's pixels (the silhouette simplified to within 1.5 pixels): 498 x 530 in the picture, so 0.94 : 1 (about 309 x 329 here). A round body with a rounded
    // top where the memory card sits, two long legs that run down and out, and wings at the top corners. The analog stick is at the top left and the D-pad below it;
    // A, B, X and Y are in a diamond at the right (Y top, X left, B right, A bottom) and Start is the small triangle at the bottom. The triggers are under the top
    // corners and are drawn as bars on the wings. Centre as % of width / height: stick 30/37, D-pad 30/52, Y 72/34, X 66/41, B 78/41, A 72/49, Start 50/70.
    private static Art Dreamcast() => MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 251,8.5 L 278.9,9.7 L 292.6,12.8 L 309.9,19.7 L 316.1,30.2 L 319.8,29.6 L 333.5,38.9 L 356.4,62.4 L 393,71.1 " +
            "L 400.4,76.7 L 406.6,87.2 L 411.6,105.2 L 414.1,128.2 L 413.5,178.4 L 408.5,226.7 L 401.1,265.8 L 391.1,299.3 L 380,321.6 " +
            "L 375,328.4 L 367,335.9 L 363.2,335.9 L 359.5,331.5 L 348.4,294.3 L 344,289.4 L 309.3,281.3 L 278.9,278.2 L 241.7,278.2 " +
            "L 199.6,283.2 L 176,289.4 L 172.3,293.1 L 160.5,331.5 L 155.5,336.5 L 151.2,335.2 L 142.5,325.3 L 137.6,317.9 " +
            "L 127.6,296.2 L 120.8,273.9 L 113.4,238.5 L 107.2,188.3 L 105.9,126.9 L 108.4,105.2 L 113.4,87.2 L 119.6,76.7 L 127,71.1 " +
            "L 163.6,62.4 L 183.4,41.4 L 198.9,30.2 L 203.9,30.2 L 210.1,19.7 L 227.5,12.8 Z",
        ],
        [new(204.2, 13.1, 111.6, 168.6, 40), new(225.9, 75.1, 68.2, 62, 6), new(111.2, 89.4, 64.5, 64.5, 32.2)], [(143.4, 121.6, 22.5)],
        CrossDPad(162, 185.5, 19.8, 19.5),
        Stick("ls", 143.4, 121.6, 32.2),
        [B("l2", 111.2, 63.4, 43.4, 8.7),
         B("r2", 365.4, 63.4, 43.4, 8.7),
         B("start", 244.5, 238.8, 31, 22.3, Grey),
         C("x", 369.1, 115.4, 13.6),
         C("y", 340.6, 141.5, 13.6),
         C("a", 397, 141.5, 13.6),
         C("b", 369.1, 171.2, 13.6)]);

    // The Atari Jaguar pad (dark grey), photographed from above on white (supplied by the project owner, 742 x 605). The cable and the watermark are left out. The outline
    // is traced from the picture's pixels (the silhouette simplified to within 1.5 pixels): 728 x 550 in the picture, so 1.3 : 1 (about 397 x 300 here). A broad pad with
    // two rounded shoulders, a flat top with a notch for the logo, and grips that curve in at the bottom. A round D-pad in a well at the top left, Pause and Option as two
    // slanted pills beside it, and six orange buttons in a hex layout at the top right (A, B and C are the three big ones; X, Y and Z the three small ones, which are the Pro Controller's). Under them
    // sits the 12-key keypad between two ribbed grips. Centre as % of width / height: D-pad 23/26, Pause 46/40, Option 53/39, A 80/27, B 72/34, C 65/42, X 74/19, Y 67/25,
    // Z 60/32. The keypad is drawn but not mapped.
    private static Art Jaguar() => MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 250.2,20.4 L 268.7,20.4 L 270.9,23.7 L 271.4,29.7 L 273.6,31.8 L 306.3,31.8 L 320,23.1 L 333.6,23.7 L 346.7,26.4 " +
            "L 349.9,26.4 L 354.3,23.7 L 358.1,23.7 L 372.3,28.6 L 388.1,36.2 L 401.7,44.9 L 409.9,52 L 413.1,64 L 429,84.7 " +
            "L 440.4,107.1 L 451.8,140.8 L 456.7,168.1 L 458.9,209.5 L 455.7,247.7 L 449.1,279.3 L 446.1,294.8 L 442.3,307.9 " +
            "L 437.9,315.5 L 431.4,319.3 L 372.8,319.6 L 343.4,320.7 L 184.2,319.6 L 89.4,320.7 L 84.5,317.4 L 73.6,287.4 L 67.6,264 " +
            "L 63.3,238.4 L 61.1,204.1 L 62.2,179 L 66,150.1 L 74.7,118.5 L 86.1,92.3 L 94.9,78.2 L 107.4,62.9 L 107.9,56.4 " +
            "L 110.1,50.9 L 125.4,39.5 L 140.6,31.3 L 160.8,23.7 L 166.3,23.7 L 170.1,26.4 L 172.3,26.4 L 183.7,23.7 L 199.5,22.6 " +
            "L 202.8,23.7 L 208.8,29.1 L 214.2,31.8 L 245.8,31.8 L 248,29.7 L 248.6,22 Z",
        ],
        [new(110.4, 39.2, 80.7, 80.7, 40.3), new(179.1, 172.2, 165.1, 144.4, 8), new(193.2, 186.9, 34.9, 14.2, 7), new(243.4, 186.9, 34.9, 14.2, 7), new(294.1, 186.9, 34.9, 14.2, 7), new(193.2, 218.5, 34.9, 14.2, 7), new(243.4, 218.5, 34.9, 14.2, 7), new(294.1, 218.5, 34.9, 14.2, 7), new(193.2, 250.1, 34.9, 14.2, 7), new(243.4, 250.1, 34.9, 14.2, 7), new(294.1, 250.1, 34.9, 14.2, 7), new(193.2, 282.3, 34.9, 14.2, 7), new(243.4, 282.3, 34.9, 14.2, 7), new(294.1, 282.3, 34.9, 14.2, 7)], [],
        CrossDPad(150.7, 79.5, 21.8, 18.5),
        [B("select", 227.6, 119.3, 29.4, 13.1, Grey),
         B("start", 259.2, 118.2, 29.4, 13.1, Grey),
         C("a", 383.4, 85, 15.8),
         C("b", 350.2, 106.8, 15.8),
         C("y", 321.9, 135.1, 15.8),
         C("x", 356.7, 56.6, 12),
         C("l2", 327.9, 77.9, 12),
         C("r2", 302.2, 101.3, 12)]);

    // The Xbox 360 wired pad (black), photographed from the front on white (supplied by the project owner, 680 x 680). The cable is left out. The outline is traced from
    // the picture's pixels (the silhouette simplified to within 1.5 pixels): 497 x 347 in the picture, so 1.43 : 1 (about 437 x 305 here). Two bumpers on a dipped top
    // edge and two long grips running down and inward, with an asymmetric layout: the left stick high at the left, the D-pad (a round disc with a cross) below it, the
    // right stick low at the right, the lit Xbox button in the middle with Back and Start either side, and the coloured A, B, X and Y in a diamond (Y top, X left, B
    // right, A bottom). Centre as % of width / height: left stick 30/25, D-pad 41/50, right stick 66/50, Guide 50/25, Y 79/15, X 70/25, B 89/25, A 79/35.
    // LB and RB are the bumpers; LT and RT sit behind them and are drawn as thin bars above them.
    private static Art Xbox360() => MakeOutlined(
        [
            "M 352.8,17.3 L 381.9,18.2 L 398.6,23.5 L 416.2,33.2 L 419.7,38.4 L 420.6,44.6 L 429.4,58.7 L 440.8,86.8 L 454.9,128.2 " +
            "L 466.4,171.3 L 476,229.4 L 477.8,250.5 L 476,283.1 L 472.5,296.3 L 464.6,312.1 L 455.8,319.2 L 448.8,321.8 L 438.2,321.8 " +
            "L 418.8,316.5 L 391.6,299.8 L 348.4,262 L 335.2,254 L 316.8,247 L 292.1,242.6 L 220.8,242.6 L 190.9,248.8 L 173.3,256.7 " +
            "L 156.6,269 L 120.5,304.2 L 96.8,317.4 L 82.7,321.8 L 70.4,321.8 L 59.8,317.4 L 54.5,312.1 L 47.5,298.9 L 42.2,276.9 " +
            "L 41.3,242.6 L 44.8,203.9 L 51.9,161.6 L 64.2,114.1 L 80.9,69.2 L 95.9,37.6 L 106.4,29.6 L 127.6,20.8 L 142.5,18.2 " +
            "L 158.4,18.2 L 163.6,20 L 169.8,26.1 L 174.2,26.1 L 199.7,39.3 L 212.9,42.8 L 242,43.7 L 247.2,38.4 L 264,38.4 " +
            "L 270.1,43.7 L 295.6,42.8 L 314.1,38.4 L 334.4,27 L 344.9,24.4 Z",
        ],
        [new(86.6, 53, 81, 81, 40.5), new(139.4, 122.5, 95, 95, 47.5), new(266.2, 124.2, 88, 88, 44), new(225.7, 68.8, 49.3, 49.3, 24.6)], [],
        CrossDPad(187, 170, 26.4, 24.2),
        Stick("ls", 127.1, 93.4, 33.4),
        Stick("rs", 310.2, 168.2, 31.7),
        [B("lt", 91.9, 18.6, 88, 8.8),
         B("rt", 340.1, 18.6, 88, 8.8),
         B("lb", 92.8, 28.3, 95, 14.1),
         B("rb", 333, 28.3, 95, 14.1),
         C("lsc", 127.1, 93.4, 26.4),
         C("rsc", 310.2, 168.2, 24.6),
         C("back", 209, 95.2, 9.7, Grey),
         C("start", 298.7, 95.2, 9.7, Grey),
         C("guide", 250.3, 93.4, 21.1, Green),
         C("xy", 378.8, 61.8, 15.8, Yellow),
         C("xx", 345.4, 94.3, 15.8, Blue),
         C("xb", 412.2, 94.3, 15.8, Red),
         C("xa", 378.8, 126.9, 15.8, Green)]);

    // The original Xbox pad (the "Duke"), photographed from the front on white (supplied by the project owner, 474 x 266, small). The outline is
    // traced from the picture's pixels (the silhouette followed round and simplified to within 1.2 pixels): 308 x 244 in the picture, so 1.26 : 1
    // (about 400 x 317 here); outline score 0.99. A wide body with a dipped top edge between two pointed shoulders, a big round jewel with the Xbox
    // logo in the middle, a rounded dip along the bottom of the body, and two grips that run down and inward to blunt tips. Centre as % of width /
    // height: left stick 17/29 (a cap 14% across in a well 21% across), D-pad 26/58 (a round rocker 18% across, in a round well), right stick 74/58
    // (cap and well like the left), the jewel 50/35 (a ring 36% across), Back 41/78 and Start 62/78 (small pills), the face buttons in two columns,
    // each about 7% across: Y 50/32 and X 50/46 on the left, B 62/38 and A 62/52 on the right, then White 44/14 above Black 54/20 (small round
    // buttons). The picture is small, so the control positions are good to a few percent. The Microsoft name and the cable are not drawn.
    private static Art XboxOriginal() => MakeOutlined(
        [
            // The whole silhouette, traced from the picture (see the platform-work skill).
            "M 139.8,12.1 L 148.9,18.6 L 160.6,13.4 L 167.1,17.3 L 176.2,17.3 L 187.9,23.8 L 211.3,31.6 L 259.4,38.1 L 299.7,34.2 " +
            "L 323.1,27.7 L 345.2,17.3 L 351.7,18.6 L 363.4,13.4 L 372.5,18.6 L 382.9,12.1 L 405,31.6 L 424.5,56.3 L 437.5,79.7 " +
            "L 450.5,117.4 L 457,152.5 L 459.6,179.8 L 458.3,276 L 451.8,305.9 L 438.8,322.8 L 425.8,328 L 410.2,328 L 353,259.1 " +
            "L 328.3,272.1 L 310.1,278.6 L 272.4,285.1 L 249,285.1 L 221.7,281.2 L 203.5,276 L 169.7,259.1 L 165.8,259.1 L 111.2,325.4 " +
            "L 91.7,326.7 L 82.6,322.8 L 73.5,315 L 64.4,294.2 L 60.5,260.4 L 60.5,187.6 L 69.6,122.6 L 78.7,91.4 L 93,62.8 " +
            "L 109.9,39.4 Z",
        ],
        [new(193.6, 50.4, 112, 112, 56), new(203.9, 60.7, 91.4, 91.4, 45.7), new(90.7, 66.9, 86, 86, 43), new(315.8, 151.6, 86, 86, 43), new(118.7, 162.6, 85, 85, 42.5)], [],
        CrossDPad(161.2, 205.1, 22, 20),
        [C("lsc", 133.9, 106.3, 22), C("rsc", 358.8, 194.7, 22),
         C("lb", 406.1, 71.1, 8.5, Grey), C("rb", 374.9, 51.6, 9.5, Grey),
         B("back", 221, 223.3, 28.6, 15.6, Grey), B("start", 270.4, 223.3, 28.6, 15.6, Grey),
         C("xy", 358.8, 89.4, 14.3, Yellow), C("xb", 390, 107.6, 14.3, Red), C("xx", 358.8, 125.8, 14.3, Blue), C("xa", 390, 142.7, 14.3, Green)]);

    // The PlayStation 3 DualShock 3 (black), photographed from the front on white (supplied by the project owner, 500 x 500). The outline is traced from the
    // picture's pixels (the silhouette simplified to within 1.5 pixels): 493 x 296 in the picture, so 1.67 : 1 (about 440 x 264 here). Unlike the PlayStation
    // and PlayStation 2 pad it has a flat top with two short shoulder bumps and fuller grips. D-pad 21/50 (four arms), face buttons round, 7% across: triangle
    // 80/32, square 71/50, circle 87/50, cross 80/68; Select 41/49, Start 59/48, the PS button 50/60; sticks 35/80 and 65/80 (caps 12% across). L1 and L2
    // and R1 and R2 are drawn as bars on the shoulder bumps (L2 above L1), since they are on the front edge. The cable and the names are not drawn.
    private static Art Ps3DualShock() => MakeOutlined(
    [
            "M 380.4,38.4 L 393.8,38.4 L 411.6,42 L 422.3,53.6 L 425,58.9 L 429.5,83 L 449.1,103.5 L 458.9,125.8 L 479.4,248.1 " +
            "L 479.4,260.5 L 475.9,273 L 469.6,283.7 L 460.7,292.7 L 452.7,298 L 440.2,301.6 L 426.8,301.6 L 411.6,298 L 394.7,283.7 " +
            "L 364.4,238.2 L 350.1,248.9 L 338.5,253.4 L 318,253.4 L 296.6,243.6 L 280.5,224 L 240.4,224.9 L 227,242.7 L 212.7,251.6 " +
            "L 200.2,255.2 L 187.7,255.2 L 176.2,251.6 L 164.6,244.5 L 156.5,236.5 L 125.3,283.7 L 110.1,297.1 L 100.3,300.7 " +
            "L 78.9,301.6 L 71.8,299.8 L 60.2,293.5 L 49.5,282.8 L 43.2,272.1 L 40.6,262.3 L 40.6,245.4 L 62,125.8 L 69.1,108 " +
            "L 80.7,92.8 L 90.5,84.8 L 95,58.9 L 107.5,43.8 L 120.8,40.2 L 138.7,40.2 L 152.1,42.9 L 164.6,54.5 L 172.6,80.4 " +
            "L 270.7,81.2 L 277.8,79.5 L 347.4,79.5 L 355.4,53.6 L 363.5,47.4 L 365.3,42 Z",
    ],
    [], [(195.3, 209.2, 35), (328.2, 209.2, 35)],
    [B("up", 117.7, 107.6, 25, 25), B("down", 117.7, 159.3, 25, 25), B("left", 94.5, 133.4, 25, 25), B("right", 140.9, 133.4, 25, 25)],
    Stick("ls", 195.3, 209.2, 25), Stick("rs", 328.2, 209.2, 25),
    [B("l2", 99.9, 40.7, 62.4, 10.7), B("r2", 358.6, 40.7, 62.4, 10.7), B("l1", 99.9, 55.8, 62.4, 14.3), B("r1", 358.6, 55.8, 62.4, 14.3),
     C("triangle", 390.7, 109.3, 15.2), C("square", 354.1, 145.9, 15.2), C("circle", 427.2, 145.9, 15.2), C("cross", 390.7, 181.6, 15.2),
     B("select", 210.5, 137, 21.4, 12.5, Grey), B("start", 287.2, 135.2, 25, 16.1, Grey), C("analog", 260.4, 168.2, 10.7, Grey),
     C("l3", 195.3, 209.2, 27.7), C("r3", 328.2, 209.2, 27.7)]);


    // The PlayStation DualShock (the grey PSone model), photographed from above (supplied by the project owner, 600 x 445, white background). The
    // outline is traced from the picture's pixels (the pad's silhouette with the cable cut out, followed round and simplified to within 0.8 pixel),
    // not estimated: 528 x 343 in the picture, so 1.5 : 1 (about 442 x 287 here); outline score 0.994. A wide body with a flat top edge between two raised shoulders and two long rounded grips.
    // The DualShock 2 has the same shape and layout and uses this drawing too; the PlayStation 3 pad does not and keeps the older one. Centre as
    // % of width / height: D-pad 17/34 (four arms, 14% across in all), face buttons round, 8% across: triangle 80/20, square 71/32, circle 92/32,
    // cross 80/44; Select 41/34 and Start 59/34 (small), Analog 50/47; sticks 36/56 and 64/56 (round caps in wells 18% across). L1 and L2 on the
    // left shoulder and R1 and R2 on the right are drawn as bars on the shoulders (L2 above L1), since they are on the front edge. The cable and
    // the printed names are not drawn.
    private static Art PsxDualShock() => MakeOutlined(
        [
            "M 387.8,27.1 L 409.6,27.1 L 410.4,28 L 414.6,28 L 420.5,29.6 L 423.8,32.1 L 430.5,34.7 L 434.7,39.7 L 441.4,61.5 " +
            "L 454,69.9 L 464.9,80.8 L 471.6,90 L 478.3,105.1 L 480.8,118.5 L 480.8,143.6 L 481.7,144.4 L 481.7,260.1 L 482.5,260.9 " +
            "L 481.7,262.6 L 481.7,272.7 L 479.1,282.7 L 474.9,291.1 L 469.9,297.8 L 460.7,306.2 L 452.3,310.4 L 439.8,313.7 " +
            "L 425.5,313.7 L 413.8,310.4 L 401.2,302.8 L 390.3,290.3 L 377.7,268.5 L 370.2,252.5 L 361.8,240 L 352.6,247.5 " +
            "L 343.4,251.7 L 332.5,254.2 L 311.5,253.4 L 297.3,247.5 L 288.9,240.8 L 282.2,232.4 L 278,224.9 L 276.3,219 L 271.3,217.3 " +
            "L 269.6,218.2 L 268.8,217.3 L 242.8,217.3 L 235.3,230.8 L 226.9,240 L 213.5,249.2 L 206.8,250.9 L 202.6,253.4 " +
            "L 197.6,253.4 L 196.7,254.2 L 178.3,253.4 L 166.6,248.4 L 157.3,240 L 150.6,250 L 136.4,278.5 L 127.2,292.8 L 117.1,302.8 " +
            "L 104.6,309.5 L 90.3,312.9 L 76.1,312 L 61.8,306.2 L 54.3,300.3 L 49.2,294.4 L 44.2,285.2 L 40.9,273.5 L 41.7,142.8 " +
            "L 42.5,141.9 L 42.5,121 L 43.4,120.1 L 43.4,115.9 L 47.6,102.5 L 53.4,91.6 L 66.8,75.7 L 82.8,64.8 L 89.5,43.9 " +
            "L 95.3,37.2 L 110.4,30.5 L 123.8,28 L 138.9,28 L 154.8,31.3 L 164.9,42.2 L 167.4,43 L 170.8,52.3 L 170.8,57.3 L 173.3,69 " +
            "L 178.3,73.2 L 179.1,72.4 L 181.6,73.2 L 184.2,72.4 L 191.7,72.4 L 192.5,73.2 L 201.8,73.2 L 202.6,72.4 L 205.9,73.2 " +
            "L 207.6,72.4 L 211.8,73.2 L 216,72.4 L 217.7,73.2 L 219.4,72.4 L 346.7,72.4 L 350.9,67.3 L 351.8,59 L 353.4,53.9 " +
            "L 361,39.7 L 370.2,31.3 Z",
        ],
        [], [(192.1, 187.6, 40), (332.9, 187.6, 40)],
        [B("up", 114.3, 81.2, 30, 25), B("down", 114.3, 131.5, 30, 25), B("left", 85.8, 105.5, 30, 25), B("right", 141.9, 105.5, 30, 25)],
        Stick("ls", 192.1, 187.6, 24), Stick("rs", 332.9, 187.6, 24),
        [B("l2", 90.6, 28, 75, 15), B("r2", 383.9, 28, 75, 15), B("l1", 90.6, 45, 75, 17), B("r1", 383.9, 45, 75, 17),
         C("triangle", 399.9, 82.8, 17.6), C("square", 355.5, 118, 17.6), C("circle", 444.4, 118, 17.6), C("cross", 400.8, 154.1, 17.6),
         B("select", 211, 118.2, 21, 13, Grey), B("start", 294.8, 116.6, 21, 13, Grey), B("analog", 252, 156.5, 21, 12, Grey),
         C("l3", 192.1, 187.6, 13), C("r3", 332.9, 187.6, 13)]);

    // The PlayStation 2 pad (a black DualShock 2 style pad), photographed from the front on white (supplied by the project owner, 1024 x 964). The cable and the
    // reflection under the grips are left out. The outline is traced from the picture's pixels (the silhouette simplified to within 1.5 pixels): 993 x 636 in the
    // picture, so 1.56 : 1 (about 441 x 282 here). Two raised shoulder bumps, a flat top edge, and two long rounded grips; the sticks sit in round wells low in the
    // body. D-pad 23/45 (four arms), face buttons round, 7% across: triangle 79/38, square 72/45, circle 87/45, cross 82/52; Select 43/46, Start 60/46, Analog 52/54;
    // sticks 38/58 and 67/58 (caps 12% across). L1 and L2 and R1 and R2 are drawn as bars on the shoulder bumps (L2 above L1), since they are on the front edge.
    // The cable and the printed names are not drawn.
    private static Art Ps2DualShock() => MakeOutlined(
        [
            "M 126.1,31.7 L 140.3,31.7 L 150.6,33 L 157.7,34.8 L 167.4,39.2 L 170.1,41.5 L 172.3,45.5 L 177.2,61 L 179,63.2 L 187,68.5 " +
            "L 341,69 L 344.6,66.8 L 349,61.4 L 351.2,47.7 L 353,42.8 L 363.7,35.2 L 377.9,32.6 L 393.4,32.6 L 404.1,34.4 L 416.5,40.1 " +
            "L 421,45.9 L 425.8,59.7 L 439.2,69.4 L 450.7,81.9 L 457.4,93.4 L 461.4,105.4 L 468.5,174.2 L 480.9,260.8 L 479.6,275 " +
            "L 477.3,281.2 L 473.3,287.9 L 464,297.2 L 458.7,300.8 L 445.4,307 L 424.1,307.4 L 420.1,304.3 L 408.5,298.5 L 400.1,290.1 " +
            "L 389.4,273.7 L 365.5,229.7 L 363.7,229.7 L 353,236.8 L 343.7,240.8 L 331.7,243 L 319.3,242.2 L 309.1,239 L 297.1,231.9 " +
            "L 286.9,220.4 L 282.9,212 L 281.5,206.2 L 279.3,204 L 248.2,203.5 L 245.1,207.1 L 242,218.2 L 237.1,226.2 L 226,235.9 " +
            "L 214,241.3 L 204.7,243 L 189.6,242.2 L 178.5,238.6 L 161.7,228.4 L 159.9,229.3 L 130.6,282.1 L 121.3,295.4 L 113.7,302.1 " +
            "L 101.7,307.4 L 73.7,307.4 L 60.9,301.2 L 53.3,294.5 L 45.8,284.3 L 40.9,271 L 40.4,260.8 L 56.4,172.4 L 67.1,103.2 " +
            "L 71.1,90.3 L 77.7,78.8 L 88,67.7 L 98.6,59.2 L 101.3,47.2 L 104.4,40.6 L 115.5,33.5 Z",
        ],
        [], [(204.1, 163.8, 38.4), (332.4, 161.1, 38.4)],
        [B("up", 124.1, 72.3, 24.9, 22.2), B("down", 124.1, 118.5, 24.9, 22.2), B("left", 101, 95.4, 24.9, 22.2), B("right", 147.2, 95.4, 24.9, 22.2)],
        Stick("ls", 204.1, 163.8, 23.1),
        Stick("rs", 332.4, 161.1, 23.1),
        [B("l2", 104.6, 32.8, 66.6, 13.3),
         B("r2", 353.2, 32.8, 66.6, 13.3),
         B("l1", 104.6, 49.7, 66.6, 15.1),
         B("r1", 353.2, 49.7, 66.6, 15.1),
         C("triangle", 391.9, 78.5, 16),
         C("square", 359, 107.4, 16),
         C("circle", 428.7, 107.4, 16),
         C("cross", 402.1, 134.9, 16),
         B("select", 219.6, 106.1, 16, 9.8, Grey),
         B("start", 293.7, 105.2, 16.9, 10.7, Grey),
         B("analog", 259.1, 142, 15.1, 10.7, Grey),
         C("l3", 204.1, 163.8, 27.5),
         C("r3", 332.4, 161.1, 27.5)]);

    /// <summary>The drawing of this platform's controller, or null when it has none (it is then shown on a standard gamepad).</summary>
    public static Art? For(string platformSlug) => ByPlatform.GetValueOrDefault(PlatformCatalog.Canonical(platformSlug));
}
