using RommFrontend.Core.Emulators;

namespace RommFrontend.Core.Library;

/// <summary>Picks a recognisable accent colour for each platform so the library has visual identity.</summary>
public static class PlatformStyle
{
    // Per platform (canonical keys from PlatformCatalog): the colour people associate with the system.
    private static readonly Dictionary<string, string> BySlug = new(StringComparer.OrdinalIgnoreCase)
    {
        ["nes"] = "#E5484D", ["snes"] = "#8E7CC3", ["n64"] = "#3FB950", ["ngc"] = "#7C6CF0", ["wii"] = "#4CC2F0",
        ["wiiu"] = "#2AA9E0", ["switch"] = "#F04B4B", ["gb"] = "#9BBC0F", ["gbc"] = "#B36CF0", ["gba"] = "#6A5ACD",
        ["nds"] = "#B8C0CC", ["3ds"] = "#E0364A",
        ["genesis"] = "#3B82F6", ["sms"] = "#E5484D", ["segacd"] = "#4F8CFF", ["sega32"] = "#C0392B", ["saturn"] = "#5B7FC4",
        ["dc"] = "#F58220", ["gamegear"] = "#3B82F6",
        ["psx"] = "#8FA3BF", ["ps2"] = "#3B6FD6", ["ps3"] = "#4A5FC1", ["psp"] = "#5C8DD6", ["psvita"] = "#2E6DFF",
        ["xbox"] = "#52B043", ["xbox360"] = "#6CC24A",
        ["atari2600"] = "#E8742C", ["atari7800"] = "#D9632B", ["lynx"] = "#E0A030", ["jaguar"] = "#C94F3D",
        ["tg16"] = "#F2994A", ["neogeo"] = "#D4A017", ["arcade"] = "#F0B429", ["3do"] = "#3FB6B6",
    };

    // Fallback by manufacturer when the platform itself isn't listed.
    private static readonly Dictionary<string, string> ByFamily = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Nintendo"] = "#E5484D", ["Sega"] = "#3B82F6", ["Sony"] = "#3B6FD6", ["Microsoft"] = "#52B043",
        ["Atari"] = "#E8742C", ["NEC"] = "#F2994A", ["SNK"] = "#D4A017",
    };

    /// <summary>"#RRGGBB" accent for the platform. Always valid and stable between runs.</summary>
    public static string AccentHex(string slug, string? family = null)
    {
        if (BySlug.TryGetValue(PlatformCatalog.Canonical(slug), out string? hex)) return hex;
        if (!string.IsNullOrWhiteSpace(family) && ByFamily.TryGetValue(family.Trim(), out hex)) return hex;
        return FromHash(slug);
    }

    /// <summary>Unknown platform: derive a pleasant colour from the name (stable FNV-1a hash to a hue).</summary>
    private static string FromHash(string text)
    {
        uint h = 2166136261;
        foreach (char c in text.ToLowerInvariant()) h = (h ^ c) * 16777619;
        return HslToHex(h % 360, 0.55, 0.58);
    }

    private static string HslToHex(double hue, double s, double l)
    {
        double chroma = (1 - Math.Abs(2 * l - 1)) * s;
        double x = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        double m = l - chroma / 2;
        (double r, double g, double b) = hue switch
        {
            < 60 => (chroma, x, 0.0),
            < 120 => (x, chroma, 0.0),
            < 180 => (0.0, chroma, x),
            < 240 => (0.0, x, chroma),
            < 300 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x),
        };
        byte ToByte(double v) => (byte)Math.Round((v + m) * 255);
        return $"#{ToByte(r):X2}{ToByte(g):X2}{ToByte(b):X2}";
    }
}
