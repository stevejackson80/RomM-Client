namespace RommFrontend.Core.Audio;

/// <summary>
/// Works out how long an MP3 is from its first bytes and its total size, so a track that is still downloading can show a length
/// without reading all of it. Uses the encoder's own frame count when it left one (Xing/Info header), else assumes a steady bit rate.
/// </summary>
public static class Mp3Info
{
    private static readonly int[] BitratesMpeg1L3 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0];
    private static readonly int[] BitratesMpeg2L3 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0];

    /// <summary>The track length, or null if the bytes don't look like an MP3 we can read.</summary>
    /// <param name="head">The start of the file (a few kilobytes is enough).</param>
    /// <param name="totalLength">The size of the whole file, if known.</param>
    public static TimeSpan? EstimateDuration(ReadOnlySpan<byte> head, long? totalLength)
    {
        int start = SkipId3v2(head);
        for (int i = start; i + 4 <= head.Length && i < start + 8192; i++)
        {
            if (head[i] != 0xFF || (head[i + 1] & 0xE0) != 0xE0) continue;
            if (!TryParseHeader(head.Slice(i, 4), out Frame frame)) continue;

            // A Xing/Info header sits right after the side information and says how many frames there are.
            int xing = i + 4 + frame.SideInfoBytes;
            if (xing + 12 <= head.Length && (Is(head, xing, "Xing") || Is(head, xing, "Info")))
            {
                byte flags = head[xing + 7];
                if ((flags & 1) != 0)
                {
                    long frames = (long)(head[xing + 8] << 24 | head[xing + 9] << 16 | head[xing + 10] << 8 | head[xing + 11]);
                    if (frames > 0) return TimeSpan.FromSeconds((double)frames * frame.SamplesPerFrame / frame.SampleRate);
                }
            }

            if (totalLength is not { } length || frame.BitrateKbps <= 0) return null;
            long audioBytes = Math.Max(0, length - i);
            return TimeSpan.FromSeconds(audioBytes * 8.0 / (frame.BitrateKbps * 1000.0));
        }
        return null;
    }

    private static bool Is(ReadOnlySpan<byte> data, int at, string tag) =>
        data[at] == tag[0] && data[at + 1] == tag[1] && data[at + 2] == tag[2] && data[at + 3] == tag[3];

    private static int SkipId3v2(ReadOnlySpan<byte> head)
    {
        if (head.Length < 10 || head[0] != 'I' || head[1] != 'D' || head[2] != '3') return 0;
        int size = (head[6] & 0x7F) << 21 | (head[7] & 0x7F) << 14 | (head[8] & 0x7F) << 7 | (head[9] & 0x7F);
        return 10 + size;
    }

    /// <summary>What the header of one MP3 frame says: bit rate, sample rate and size, used to estimate a track's length.</summary>
    private readonly record struct Frame(int BitrateKbps, int SampleRate, int SamplesPerFrame, int SideInfoBytes);

    private static bool TryParseHeader(ReadOnlySpan<byte> h, out Frame frame)
    {
        frame = default;
        int versionBits = (h[1] >> 3) & 3;     // 3 = MPEG1, 2 = MPEG2, 0 = MPEG2.5, 1 = reserved
        int layerBits = (h[1] >> 1) & 3;       // 1 = Layer III
        int bitrateIndex = h[2] >> 4;
        int rateIndex = (h[2] >> 2) & 3;
        bool mono = ((h[3] >> 6) & 3) == 3;
        if (versionBits == 1 || layerBits != 1 || bitrateIndex is 0 or 15 || rateIndex == 3) return false;

        bool mpeg1 = versionBits == 3;
        int baseRate = rateIndex switch { 0 => 44100, 1 => 48000, _ => 32000 };
        int rate = mpeg1 ? baseRate : versionBits == 2 ? baseRate / 2 : baseRate / 4;
        int bitrate = (mpeg1 ? BitratesMpeg1L3 : BitratesMpeg2L3)[bitrateIndex];
        int side = mpeg1 ? (mono ? 17 : 32) : (mono ? 9 : 17);
        frame = new Frame(bitrate, rate, mpeg1 ? 1152 : 576, side);
        return true;
    }
}
