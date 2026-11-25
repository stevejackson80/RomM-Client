namespace RommFrontend.Desktop.Views;

/// <summary>
/// The drawing of one platform's controller: its body (the outer edge of the parts together), things drawn on it, rings for sticks and
/// its controls. <paramref name="Outlines"/> are body shapes given as SVG path data in drawing units, for a silhouette that rounded
/// rectangles cannot make (curved or tapering handles); it is drawn with the body and is empty for a pad drawn from parts alone.
/// </summary>
internal sealed record Art(IReadOnlyList<Part> Body, IReadOnlyList<Part> Decor, IReadOnlyList<(double X, double Y, double R)> Rings, IReadOnlyList<Spot> Spots,
    IReadOnlyList<string>? Outlines = null);
