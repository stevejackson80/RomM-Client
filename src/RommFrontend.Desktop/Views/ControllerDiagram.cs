using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RommFrontend.Core.Controllers;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>How a spot on a controller drawing is shown.</summary>
internal enum SpotState { Idle, Assigned, Selected }

/// <summary>
/// An outline drawing of a gamepad with its buttons, sticks, bumpers and triggers. It is used twice on the controller screen: for the
/// pad in the player's hands (every spot is there) and for the platform's own controller (only the spots that controller has).
/// A spot is named by the place it is on the pad, so the platform's controls are drawn where they sit by default.
/// </summary>
internal sealed class ControllerDiagram : Canvas
{
    public const double DrawingWidth = 520, DrawingHeight = 340;

    private static readonly IBrush Outline = Palette.Hex("#6E7681");
    private static readonly IBrush Ring = Palette.Hex("#30363D");
    private static readonly IBrush AssignedFill = new SolidColorBrush(Color.FromArgb(0x55, 0x58, 0xA6, 0xFF));

    /// <summary>Where each place on the pad is, and whether it is round or a rounded bar.</summary>
    private static readonly Dictionary<PadControl, (Rect Rect, bool Round)> Places = Build();

    private static Dictionary<PadControl, (Rect, bool)> Build()
    {
        static Rect Circle(double cx, double cy, double r) => new(cx - r, cy - r, 2 * r, 2 * r);
        var places = new Dictionary<PadControl, (Rect, bool)>
        {
            [PadControl.LeftTrigger] = (new Rect(90, 6, 100, 26), false),
            [PadControl.RightTrigger] = (new Rect(330, 6, 100, 26), false),
            [PadControl.LeftShoulder] = (new Rect(85, 38, 110, 24), false),
            [PadControl.RightShoulder] = (new Rect(325, 38, 110, 24), false),

            [PadControl.LeftStick] = (Circle(150, 120, 15), true),
            [PadControl.LeftStickUp] = (Circle(150, 70, 11), true), [PadControl.LeftStickDown] = (Circle(150, 170, 11), true),
            [PadControl.LeftStickLeft] = (Circle(100, 120, 11), true), [PadControl.LeftStickRight] = (Circle(200, 120, 11), true),
            [PadControl.RightStick] = (Circle(330, 225, 15), true),
            [PadControl.RightStickUp] = (Circle(330, 175, 11), true), [PadControl.RightStickDown] = (Circle(330, 275, 11), true),
            [PadControl.RightStickLeft] = (Circle(280, 225, 11), true), [PadControl.RightStickRight] = (Circle(380, 225, 11), true),

            [PadControl.DPadUp] = (new Rect(177, 189, 26, 30), false), [PadControl.DPadDown] = (new Rect(177, 231, 26, 30), false),
            [PadControl.DPadLeft] = (new Rect(148, 212, 30, 26), false), [PadControl.DPadRight] = (new Rect(202, 212, 30, 26), false),

            [PadControl.North] = (Circle(385, 88, 16), true), [PadControl.West] = (Circle(353, 120, 16), true),
            [PadControl.East] = (Circle(417, 120, 16), true), [PadControl.South] = (Circle(385, 152, 16), true),

            [PadControl.Back] = (new Rect(212, 109, 54, 24), false), [PadControl.Start] = (new Rect(276, 109, 54, 24), false),
            [PadControl.Guide] = (Circle(260, 78, 14), true),
        };
        return places;
    }

    private readonly Dictionary<PadControl, (Border Border, TextBlock Text)> _spots = new();

    /// <param name="sticks">Which sticks to draw a ring for: left, right.</param>
    public ControllerDiagram(bool leftStick = true, bool rightStick = true)
    {
        Width = DrawingWidth;
        Height = DrawingHeight;
        DrawBody(leftStick, rightStick);
    }

    private void Add(Control c, double x, double y, double w, double h)
    {
        c.Width = w; c.Height = h;
        SetLeft(c, x); SetTop(c, y);
        Children.Add(c);
    }

    private void DrawBody(bool leftStick, bool rightStick)
    {
        // The outline is the outer edge of three shapes drawn together: each is drawn a little larger in the outline colour,
        // then all three again in the panel colour on top, which leaves only the outer edge of their union.
        (double X, double Y, double W, double H, double R)[] shapes = [(60, 50, 400, 215, 95), (40, 170, 140, 150, 70), (340, 170, 140, 150, 70)];
        foreach (var (x, y, w, h, r) in shapes)
            Add(new Border { Background = Outline, CornerRadius = new CornerRadius(r + 3) }, x - 3, y - 3, w + 6, h + 6);
        foreach (var (x, y, w, h, r) in shapes)
            Add(new Border { Background = Palette.Panel, CornerRadius = new CornerRadius(r) }, x, y, w, h);

        // The ring each stick sits in.
        foreach (var (cx, cy) in new[] { (150.0, 120.0, leftStick), (330.0, 225.0, rightStick) }.Where(s => s.Item3).Select(s => (s.Item1, s.Item2)))
            Add(new Border { BorderBrush = Ring, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(36) }, cx - 36, cy - 36, 72, 72);
    }

    /// <summary>Draws a spot at the place <paramref name="where"/> on the pad.</summary>
    public void Show(PadControl where)
    {
        if (_spots.ContainsKey(where) || !Places.TryGetValue(where, out var place)) return;
        var text = new TextBlock
        {
            FontSize = place.Round ? 17 : 15, Foreground = Palette.Fg, TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var border = new Border
        {
            BorderThickness = new Thickness(1.5), BorderBrush = Outline, Child = text,
            CornerRadius = new CornerRadius(place.Round ? place.Rect.Width / 2 : 7),
        };
        Add(border, place.Rect.X, place.Rect.Y, place.Rect.Width, place.Rect.Height);
        _spots[where] = (border, text);
    }

    /// <summary>Draws every spot a pad has.</summary>
    public void ShowAll()
    {
        foreach (var place in PadControls.All) Show(place);
    }

    public bool Has(PadControl where) => _spots.ContainsKey(where);

    public void Set(PadControl where, string label, SpotState state)
    {
        if (!_spots.TryGetValue(where, out var spot)) return;
        spot.Text.Text = label;
        spot.Border.Background = state switch { SpotState.Selected => Palette.Accent, SpotState.Assigned => AssignedFill, _ => Brushes.Transparent };
        spot.Border.BorderBrush = state == SpotState.Idle ? Outline : Palette.Accent;
        spot.Text.Foreground = state == SpotState.Selected ? Brushes.Black : Palette.Fg;
    }

    /// <summary>
    /// Where on the pad a control of a platform's controller is drawn: the place it is by default. Slots are named after the
    /// RetroPad control, or for the PlayStation controllers after the button.
    /// </summary>
    public static PadControl PlaceOf(string slotId) => slotId switch
    {
        "up" => PadControl.DPadUp, "down" => PadControl.DPadDown, "left" => PadControl.DPadLeft, "right" => PadControl.DPadRight,
        "ls_up" => PadControl.LeftStickUp, "ls_down" => PadControl.LeftStickDown, "ls_left" => PadControl.LeftStickLeft, "ls_right" => PadControl.LeftStickRight,
        "rs_up" => PadControl.RightStickUp, "rs_down" => PadControl.RightStickDown, "rs_left" => PadControl.RightStickLeft, "rs_right" => PadControl.RightStickRight,
        "b" or "cross" => PadControl.South, "a" or "circle" => PadControl.East, "y" or "square" => PadControl.West, "x" or "triangle" => PadControl.North,
        "l" or "l1" => PadControl.LeftShoulder, "r" or "r1" => PadControl.RightShoulder, "l2" => PadControl.LeftTrigger, "r2" => PadControl.RightTrigger,
        "l3" => PadControl.LeftStick, "r3" => PadControl.RightStick,
        "select" => PadControl.Back, "start" => PadControl.Start, "analog" => PadControl.Guide,
        _ => PadControl.Guide,
    };

    /// <summary>A few characters to write on a spot: arrows for directions, the name for anything short.</summary>
    public static string ShortLabel(ControllerSlot slot) => slot.Id switch
    {
        "up" or "ls_up" or "rs_up" => "↑", "down" or "ls_down" or "rs_down" => "↓",
        "left" or "ls_left" or "rs_left" => "←", "right" or "ls_right" or "rs_right" => "→",
        "analog" => "PS", "cross" => "×", "circle" => "○", "square" => "□", "triangle" => "△",
        _ => slot.Label.Length <= 8 ? slot.Label : slot.Label[..7] + "…",
    };

    /// <summary>What to write on a place of the player's pad that drives <paramref name="labels"/>.</summary>
    public static string Join(IReadOnlyList<string> labels) => labels.Count switch
    {
        0 => "",
        1 => labels[0],
        2 => labels[0] + "/" + labels[1],
        _ => labels[0] + "+" + (labels.Count - 1),
    };
}
