using RommFrontend.Core.Api;

namespace RommFrontend.Core.Emulators;

/// <summary>One update (patch) Sony offers for a PlayStation 3 game.</summary>
public sealed record Ps3Patch(string Version, long Size, string Sha1, string Url, RommRomFile? ServerFile = null)
{
    /// <summary>The update's file name: what Sony serves it as, or what it is called on the RomM server.</summary>
    public string FileName => ServerFile?.FileName ?? Path.GetFileName(new Uri(Url).LocalPath);
}
