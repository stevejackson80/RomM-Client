using RommFrontend.Core.Audio;

namespace RommFrontend.Tests;

public sealed class PcmSourceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-pcm-" + Guid.NewGuid().ToString("N"));

    public PcmSourceTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static (int samples, float peak) ReadAll(IPcmSource source)
    {
        var buffer = new float[4096];
        var total = 0; var peak = 0f;
        int n;
        while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += n;
            for (var i = 0; i < n; i++) peak = Math.Max(peak, Math.Abs(buffer[i]));
        }
        return (total, peak);
    }

    [Theory]
    [InlineData("tone.mp3", 44100, 2)]
    [InlineData("tone.ogg", 44100, 2)]
    [InlineData("tone.wav", 22050, 1)]
    public void Each_supported_format_decodes_to_about_a_second_of_audible_sound(string file, int rate, int channels)
    {
        using var source = PcmSources.Open(Fixture(file));

        Assert.Equal(rate, source.SampleRate);
        Assert.Equal(channels, source.Channels);
        Assert.InRange(source.Duration.TotalSeconds, 0.9, 1.2);

        var (samples, peak) = ReadAll(source);
        var seconds = (double)samples / channels / rate;
        Assert.InRange(seconds, 0.9, 1.2);
        Assert.InRange(peak, 0.05, 1.0);                      // a tone (a quiet one), not silence
    }

    [Theory]
    [InlineData("tone.mp3")]
    [InlineData("tone.ogg")]
    [InlineData("tone.wav")]
    public void Seeking_moves_the_position_and_leaves_the_rest_to_play(string file)
    {
        using var source = PcmSources.Open(Fixture(file));
        source.Seek(TimeSpan.FromSeconds(0.5));

        Assert.InRange(source.Position.TotalSeconds, 0.45, 0.6);
        var (samples, _) = ReadAll(source);
        var seconds = (double)samples / source.Channels / source.SampleRate;
        Assert.InRange(seconds, 0.35, 0.65);                  // about half a second was left
    }

    [Fact]
    public void Wav_files_of_other_sample_sizes_are_converted()
    {
        foreach (var bits in new[] { 8, 16, 24, 32 })
        {
            var path = Path.Combine(_dir, $"w{bits}.wav");
            File.WriteAllBytes(path, MakeWav(bits, frames: 100, value: 0.5));
            using var source = PcmSources.Open(path);
            var buffer = new float[100];
            Assert.Equal(100, source.Read(buffer, 0, 100));
            Assert.All(buffer, s => Assert.InRange(s, 0.49, 0.51));
        }
    }

    [Fact]
    public void An_unsupported_format_says_so_and_names_what_is_supported()
    {
        var path = Path.Combine(_dir, "x.m4a");
        File.WriteAllText(path, "not audio");
        var ex = Assert.Throws<NotSupportedException>(() => PcmSources.Open(path));
        Assert.Contains("M4A", ex.Message);
        Assert.Contains("MP3", ex.Message);
        Assert.False(PcmSources.IsSupported("song.flac"));
        Assert.True(PcmSources.IsSupported("SONG.MP3"));
    }

    [Fact]
    public void A_damaged_file_is_reported_as_unreadable_not_as_a_crash()
    {
        var path = Path.Combine(_dir, "broken.mp3");
        File.WriteAllBytes(path, new byte[2000]);
        Assert.Throws<InvalidDataException>(() => PcmSources.Open(path));

        var wav = Path.Combine(_dir, "broken.wav");
        File.WriteAllText(wav, "RIFFnope");
        Assert.ThrowsAny<Exception>(() => PcmSources.Open(wav));
    }

    private static byte[] MakeWav(int bits, int frames, double value)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        var bytes = bits / 8;
        w.Write("RIFF"u8); w.Write(36 + frames * bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)(bits == 32 ? 1 : 1)); w.Write((short)1); w.Write(8000); w.Write(8000 * bytes); w.Write((short)bytes); w.Write((short)bits);
        w.Write("data"u8); w.Write(frames * bytes);
        for (var i = 0; i < frames; i++)
        {
            switch (bits)
            {
                case 8: w.Write((byte)(128 + value * 127)); break;
                case 16: w.Write((short)(value * 32767)); break;
                case 24: { var v = (int)(value * 8388607); w.Write((byte)v); w.Write((byte)(v >> 8)); w.Write((byte)(v >> 16)); break; }
                default: w.Write((int)(value * 2147483647)); break;
            }
        }
        return ms.ToArray();
    }
}
