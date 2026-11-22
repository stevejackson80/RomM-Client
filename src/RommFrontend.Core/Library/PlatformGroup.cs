using RommFrontend.Core.Api;

namespace RommFrontend.Core.Library;

/// <summary>The platforms on one manufacturer's heading (Nintendo, Sega, Sony...) in the order they are shown.</summary>
public sealed record PlatformGroup(string Manufacturer, IReadOnlyList<RommPlatform> Platforms);
