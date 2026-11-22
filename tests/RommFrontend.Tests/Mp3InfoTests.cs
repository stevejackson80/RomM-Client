using RommFrontend.Core.Audio;

namespace RommFrontend.Tests;

/// <summary>Tests for MP3 info.</summary>
public sealed class Mp3InfoTests
{
    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Fact]
    public void A_file_with_a_frame_count_header_gives_the_exact_length()
    {
        byte[] bytes = Fixture("tone.mp3");
        TimeSpan? length = Mp3Info.EstimateDuration(bytes.AsSpan(0, 8192), bytes.Length);
        Assert.InRange(length!.Value.TotalSeconds, 0.99, 1.06);
    }

    [Fact]
    public void A_steady_bit_rate_file_without_the_header_is_worked_out_from_its_size_after_skipping_the_tag()
    {
        byte[] bytes = Fixture("cbr.mp3");
        Assert.Equal((byte)'I', bytes[0]);                    // it starts with an ID3 tag
        TimeSpan? length = Mp3Info.EstimateDuration(bytes.AsSpan(0, 8192), bytes.Length);
        Assert.InRange(length!.Value.TotalSeconds, 0.95, 1.1);
    }

    [Fact]
    public void Without_the_total_size_a_steady_bit_rate_file_has_no_estimate_but_one_with_a_header_still_does()
    {
        Assert.Null(Mp3Info.EstimateDuration(Fixture("cbr.mp3").AsSpan(0, 8192), null));
        Assert.NotNull(Mp3Info.EstimateDuration(Fixture("tone.mp3").AsSpan(0, 8192), null));
    }

    [Fact]
    public void Bytes_that_are_not_an_mp3_give_no_estimate()
    {
        Assert.Null(Mp3Info.EstimateDuration(new byte[4000], 4000));
        Assert.Null(Mp3Info.EstimateDuration(System.Text.Encoding.ASCII.GetBytes("RIFFxxxxWAVE"), 12));
        Assert.Null(Mp3Info.EstimateDuration([], null));
    }
}
