namespace RommFrontend.Desktop.Views;

/// <summary>The drawing of one platform's controller: its body (the outer edge of the parts together), things drawn on it, rings for sticks and its controls.</summary>
internal sealed record Art(IReadOnlyList<Part> Body, IReadOnlyList<Part> Decor, IReadOnlyList<(double X, double Y, double R)> Rings, IReadOnlyList<Spot> Spots);
