using RommFrontend.Core.Audio;

namespace RommFrontend.Tests;

/// <summary>Tests for PCM source.</summary>
public sealed class PcmSourceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-pcm-" + Guid.NewGuid().ToString("N"));

    public PcmSourceTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static (int samples, float peak) ReadAll(IPcmSource source)
    {
        float[] buffer = new float[4096];
        int total = 0; float peak = 0f;
        int n;
        while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += n;
            for (int i = 0; i < n; i++) peak = Math.Max(peak, Math.Abs(buffer[i]));
        }
        return (total, peak);
    }

    [Theory]
    [InlineData("tone.mp3", 44100, 2)]
    [InlineData("tone.ogg", 44100, 2)]
    [InlineData("tone.wav", 22050, 1)]
    public void Each_supported_format_decodes_to_about_a_second_of_audible_sound(string file, int rate, int channels)
    {
        using (IPcmSource source = PcmSources.Open(Fixture(file)))
        {

            Assert.Equal(rate, source.SampleRate);
            Assert.Equal(channels, source.Channels);
            Assert.InRange(source.Duration.TotalSeconds, 0.9, 1.2);

            (int samples, float peak) = ReadAll(source);
            double seconds = (double)samples / channels / rate;
            Assert.InRange(seconds, 0.9, 1.2);
            Assert.InRange(peak, 0.05, 1.0);                      // a tone (a quiet one), not silence
        }
    }

    /// <summary>
    /// A decoder that produced one constant tone whatever it was given would pass the checks above. This file is four notes in a
    /// row (C, E, G, high C, 0.6 s each), so the pitch heard in each quarter must be the right one.
    /// </summary>
    [Fact]
    public void A_melody_decodes_with_each_note_at_its_own_pitch()
    {
        using (IPcmSource source = PcmSources.Open(Fixture("melody.mp3")))
        {
            Assert.Equal(2, source.Channels);
            List<float> all = new();
            float[] buffer = new float[4096];
            int n;
            while ((n = source.Read(buffer, 0, buffer.Length)) > 0) all.AddRange(buffer.Take(n));

            float[] perChannel = all.Where((_, i) => i % 2 == 0).ToArray();            // the left channel
            int perNote = source.SampleRate * 6 / 10;
            double[] expected = [262, 330, 392, 523];
            for (int note = 0; note < 4; note++)
            {
                // measure the middle of the note, clear of the joins
                float[] segment = perChannel.Skip(note * perNote + perNote / 4).Take(perNote / 2).ToArray();
                int crossings = 0;
                for (int i = 1; i < segment.Length; i++) if (segment[i - 1] < 0 != segment[i] < 0) crossings++;
                double hertz = crossings / 2.0 / (segment.Length / (double)source.SampleRate);
                Assert.InRange(hertz, expected[note] * 0.97, expected[note] * 1.03);
            }
        }
    }

    [Theory]
    [InlineData("tone.mp3")]
    [InlineData("tone.ogg")]
    [InlineData("tone.wav")]
    public void Seeking_moves_the_position_and_leaves_the_rest_to_play(string file)
    {
        using (IPcmSource source = PcmSources.Open(Fixture(file)))
        {
            source.Seek(TimeSpan.FromSeconds(0.5));

            Assert.InRange(source.Position.TotalSeconds, 0.45, 0.6);
            (int samples, float _) = ReadAll(source);
            double seconds = (double)samples / source.Channels / source.SampleRate;
            Assert.InRange(seconds, 0.35, 0.65);                  // about half a second was left
        }
    }

    [Fact]
    public void Wav_files_of_other_sample_sizes_are_converted()
    {
        foreach (int bits in new[] { 8, 16, 24, 32 })
        {
            string path = Path.Combine(_dir, $"w{bits}.wav");
            File.WriteAllBytes(path, MakeWav(bits, frames: 100, value: 0.5));
            using (IPcmSource source = PcmSources.Open(path))
            {
                float[] buffer = new float[100];
                Assert.Equal(100, source.Read(buffer, 0, 100));
                Assert.All(buffer, s => Assert.InRange(s, 0.49, 0.51));
            }
        }
    }

    [Fact]
    public void An_unsupported_format_says_so_and_names_what_is_supported()
    {
        string path = Path.Combine(_dir, "x.m4a");
        File.WriteAllText(path, "not audio");
        NotSupportedException ex = Assert.Throws<NotSupportedException>(() => PcmSources.Open(path));
        Assert.Contains("M4A", ex.Message);
        Assert.Contains("MP3", ex.Message);
        Assert.False(PcmSources.IsSupported("song.flac"));
        Assert.True(PcmSources.IsSupported("SONG.MP3"));
    }

    [Fact]
    public void A_damaged_file_is_reported_as_unreadable_not_as_a_crash()
    {
        string path = Path.Combine(_dir, "broken.mp3");
        File.WriteAllBytes(path, new byte[2000]);
        Assert.Throws<InvalidDataException>(() => PcmSources.Open(path));

        string wav = Path.Combine(_dir, "broken.wav");
        File.WriteAllText(wav, "RIFFnope");
        Assert.ThrowsAny<Exception>(() => PcmSources.Open(wav));
    }

    private static byte[] MakeWav(int bits, int frames, double value)
    {
        using (MemoryStream ms = new())
        {
            using (BinaryWriter w = new(ms))
            {
                int bytes = bits / 8;
                w.Write("RIFF"u8); w.Write(36 + frames * bytes); w.Write("WAVE"u8);
                w.Write("fmt "u8); w.Write(16); w.Write((short)(bits == 32 ? 1 : 1)); w.Write((short)1); w.Write(8000); w.Write(8000 * bytes); w.Write((short)bytes); w.Write((short)bits);
                w.Write("data"u8); w.Write(frames * bytes);
                for (int i = 0; i < frames; i++)
                {
                    switch (bits)
                    {
                        case 8: w.Write((byte)(128 + value * 127)); break;
                        case 16: w.Write((short)(value * 32767)); break;
                        case 24: { int v = (int)(value * 8388607); w.Write((byte)v); w.Write((byte)(v >> 8)); w.Write((byte)(v >> 16)); break; }
                        default: w.Write((int)(value * 2147483647)); break;
                    }
                }
                return ms.ToArray();
            }
        }
    }
}
