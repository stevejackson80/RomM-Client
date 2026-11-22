using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Desktop.Services;

/// <summary>Where a problem happened, to put in an error report: the platform and emulator involved, if any.</summary>
internal sealed record ProblemInfo(string? Platform, string? Emulator, string? Details = null)
{
    /// <summary>The platform and emulator for a game.</summary>
    public static ProblemInfo For(AppServices services, RommRom rom)
    {
        RommPlatform? platform = services.Library.Current?.Platforms.FirstOrDefault(p => p.Id == rom.PlatformId);
        EmulatorRequirement? req = platform is null ? null : services.Emulators.GetRequirement(platform.Slug, rom.Id);
        return new ProblemInfo(platform?.Title, req?.Emulator.Name);
    }
}
