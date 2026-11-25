using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RommFrontend.Core.Controllers;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// An outline drawing of a controller with its buttons, sticks, bumpers and triggers. It is used twice on the controller screen: for
/// the pad in the player's hands (a standard gamepad, every control there) and for the platform's own controller, drawn as that
/// controller looks (<see cref="ControllerArt"/>), or on the standard gamepad where the platform has no drawing of its own. A spot is
/// named by a key: the control's place on the pad for the player's pad, the slot id for the platform's controller.
/// </summary>
internal sealed class ControllerDiagram : Canvas
{
    public const double DrawingWidth = 520, DrawingHeight = 340;

    private static readonly IBrush Outline = Palette.Hex("#6E7681");
    private static readonly IBrush Ring = Palette.Hex("#30363D");
    private static readonly IBrush AssignedFill = new SolidColorBrush(Color.FromArgb(0x55, 0x58, 0xA6, 0xFF));

    /// <summary>Where each place on a standard gamepad is, and whether it is round or a rounded bar.</summary>
    private static readonly Dictionary<PadControl, (Rect Rect, bool Round)> Places = Build();

    private static Rect Circle(double cx, double cy, double r) => new(cx - r, cy - r, 2 * r, 2 * r);

    private static Dictionary<PadControl, (Rect, bool)> Build() => new()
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

    private readonly Dictionary<string, (Border Border, TextBlock Text, string? Color)> _spots = new();
    private readonly Dictionary<string, SpotState> _states = new();

    /// <summary>A standard gamepad (every control placed with <see cref="ShowPlace"/> or <see cref="ShowAll"/>), or the drawing in <paramref name="art"/>.</summary>
    /// <param name="sticks">For a standard gamepad: whether to draw the ring each stick sits in (left, right).</param>
    public ControllerDiagram(Art? art = null, bool leftStick = true, bool rightStick = true)
    {
        Width = DrawingWidth;
        Height = DrawingHeight;
        if (art is null) DrawStandardBody(leftStick, rightStick);
        else DrawArt(art);
    }

    private void Add(Control c, double x, double y, double w, double h)
    {
        c.Width = w; c.Height = h;
        SetLeft(c, x); SetTop(c, y);
        Children.Add(c);
    }

    /// <summary>The outline is the outer edge of the parts drawn together: each part a little larger in the outline colour, then all of them in the panel colour on top.</summary>
    private void DrawBody(IReadOnlyList<Part> parts)
    {
        foreach (Part p in parts)
            Add(new Border { Background = Outline, CornerRadius = new CornerRadius(p.Radius + 3) }, p.X - 3, p.Y - 3, p.Width + 6, p.Height + 6);
        foreach (Part p in parts)
            Add(new Border { Background = Palette.Panel, CornerRadius = new CornerRadius(p.Radius) }, p.X, p.Y, p.Width, p.Height);
    }

    private void DrawRing(double cx, double cy, double r) =>
        Add(new Border { BorderBrush = Ring, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(r + 6) }, cx - r - 6, cy - r - 6, 2 * r + 12, 2 * r + 12);

    private void DrawStandardBody(bool leftStick, bool rightStick)
    {
        DrawBody([new(60, 50, 400, 215, 95), new(40, 170, 140, 150, 70), new(340, 170, 140, 150, 70)]);
        if (leftStick) DrawRing(150, 120, 30);
        if (rightStick) DrawRing(330, 225, 30);
    }

    private void DrawArt(Art art)
    {
        DrawBody(art.Body);
        foreach (string outline in art.Outlines ?? [])
        {
            Children.Add(new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(outline), Fill = Palette.Panel, Stroke = Outline, StrokeThickness = 3, StrokeJoin = PenLineJoin.Round,
            });
        }
        foreach (Part d in art.Decor)
            Add(new Border { BorderBrush = Ring, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(d.Radius) }, d.X, d.Y, d.Width, d.Height);
        foreach ((double x, double y, double r) in art.Rings) DrawRing(x, y, r);
        foreach (Spot spot in art.Spots) ShowSpot(spot.Slot, spot.Rect, spot.Round, spot.Color);
    }

    /// <summary>Draws a spot at <paramref name="rect"/>.</summary>
    public void ShowSpot(string key, Rect rect, bool round, string? color = null)
    {
        if (_spots.ContainsKey(key)) return;
        TextBlock text = new()
        {
            FontSize = Math.Clamp(Math.Min(rect.Width, rect.Height) * 0.4, 9, 13), Foreground = Palette.Fg, TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        Border border = new()
        {
            BorderThickness = new Thickness(1.5), BorderBrush = Outline, Child = text,
            CornerRadius = new CornerRadius(round ? rect.Width / 2 : 7),
        };
        Add(border, rect.X, rect.Y, rect.Width, rect.Height);
        _spots[key] = (border, text, color);
    }

    /// <summary>Draws a spot at the place <paramref name="place"/> on a standard gamepad, named <paramref name="key"/>.</summary>
    public void ShowPlace(string key, PadControl place)
    {
        if (Places.TryGetValue(place, out (Rect Rect, bool Round) p)) ShowSpot(key, p.Rect, p.Round);
    }

    /// <summary>Draws every place of a standard gamepad (the player's own pad).</summary>
    public void ShowAll()
    {
        foreach (PadControl place in PadControls.All) ShowPlace(place.ToString(), place);
    }

    public bool Has(string key) => _spots.ContainsKey(key);

    public bool Has(PadControl place) => Has(place.ToString());

    /// <summary>What is written on a spot, and how it is shown (for tests).</summary>
    internal string Caption(string key) => _spots[key].Text.Text ?? "";

    internal SpotState StateOf(string key) => _states.GetValueOrDefault(key);

    public void Set(PadControl place, string label, SpotState state) => Set(place.ToString(), label, state);

    /// <summary>Writes <paramref name="label"/> on a spot, or draws <paramref name="glyph"/> (a button as printed on the player's pad) in its place.</summary>
    public void Set(string key, string label, SpotState state, Control? glyph = null)
    {
        if (!_spots.TryGetValue(key, out (Border Border, TextBlock Text, string? Color) spot)) return;
        Color? tint = spot.Color is null ? null : Color.Parse(spot.Color);
        spot.Text.Text = label;
        spot.Border.Child = glyph is null ? spot.Text : new Viewbox { Child = glyph, Margin = new Thickness(2) };
        _states[key] = state;
        spot.Border.Background = state switch
        {
            SpotState.Selected => Palette.Accent,
            SpotState.Changed => new SolidColorBrush(Color.FromArgb(0x66, 0xD2, 0x99, 0x22)),
            SpotState.Assigned => tint is { } t ? new SolidColorBrush(Color.FromArgb(0x55, t.R, t.G, t.B)) : AssignedFill,
            _ => Brushes.Transparent,
        };
        spot.Border.BorderBrush = state switch
        {
            SpotState.Idle => Outline,
            SpotState.Changed => Palette.Hex("#D29922"),
            SpotState.Assigned when tint is { } c => new SolidColorBrush(c),
            _ => Palette.Accent,
        };
        spot.Text.Foreground = state == SpotState.Selected ? Brushes.Black : Palette.Fg;
    }

    /// <summary>A few characters to write on a spot: arrows for directions, the name for anything short.</summary>
    public static string ShortLabel(ControllerSlot slot) => slot.Id switch
    {
        "up" or "ls_up" or "rs_up" => "↑", "down" or "ls_down" or "rs_down" => "↓",
        "left" or "ls_left" or "rs_left" => "←", "right" or "ls_right" or "rs_right" => "→",
        "lsc" => "LS", "rsc" => "RS", "xa" => "A", "xb" => "B", "xx" => "X", "xy" => "Y", "guide" => "●", "back" => "Back",
        "c" => "C", "z" => "Z", "shake" or "nshake" => "~", "recenter" => "•", "home" => "H", "one" => "1", "two" => "2", "minus" => "−", "plus" => "+",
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
