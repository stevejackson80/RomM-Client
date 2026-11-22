using Avalonia;

namespace RommFrontend.Desktop.Views;

/// <summary>A control on a platform's controller: where it is on the 520 by 340 drawing, its shape and an optional colour.</summary>
internal sealed record Spot(string Slot, double X, double Y, double Width, double Height, bool Round, string? Color = null)
{
    public Rect Rect => new(X, Y, Width, Height);
}
