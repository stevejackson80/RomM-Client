using RommFrontend.Core.Audio;

namespace RommFrontend.Tests;

public sealed class ProgressiveDownloadTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-prog-" + Guid.NewGuid().ToString("N"));

    public ProgressiveDownloadTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>A body that hands out its bytes a little at a time, like a slow connection.</summary>
    private sealed class SlowStream(byte[] data, int chunk, int delayMs, int failAfter = -1) : Stream
    {
        private int _position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;
        public override long Position { get => _position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (failAfter >= 0 && _position >= failAfter) throw new IOException("connection lost");
            if (_position >= data.Length) return 0;
            await Task.Delay(delayMs, ct);
            int n = Math.Min(Math.Min(chunk, buffer.Length), data.Length - _position);
            data.AsMemory(_position, n).CopyTo(buffer);
            _position += n;
            return n;
        }
    }

    private static Func<CancellationToken, Task<(Stream, long?)>> Source(byte[] data, int chunk = 1024, int delayMs = 20, int failAfter = -1) =>
        _ => Task.FromResult<(Stream, long?)>((new SlowStream(data, chunk, delayMs, failAfter), data.Length));

    [Fact]
    public async Task The_start_of_the_file_can_be_read_while_the_rest_is_still_arriving()
    {
        byte[] data = Enumerable.Range(0, 20000).Select(i => (byte)(i % 251)).ToArray();
        string dest = Path.Combine(_dir, "song.bin");
        using (ProgressiveDownload download = ProgressiveDownload.Start(Source(data, chunk: 2000, delayMs: 60), dest, default))
        {

            using (Stream reader = download.OpenReader())
            {
                byte[] first = new byte[1000];
                int n = reader.Read(first, 0, first.Length);

                Assert.True(n > 0);
                Assert.False(download.IsComplete);                     // reading started before the download finished
                Assert.Equal(data[..n], first[..n]);
                Assert.False(File.Exists(dest));                       // and the file is not offered as cached yet

                MemoryStream rest = new();
                rest.Write(first, 0, n);
                await reader.CopyToAsync(rest);                        // reads wait for bytes that haven't arrived
                Assert.Equal(data, rest.ToArray());

                await download.Completion;
                Assert.True(download.IsComplete);
                Assert.Equal(data, await File.ReadAllBytesAsync(dest));   // now it is an ordinary cached file
                Assert.False(File.Exists(dest + ".part"));
            }
        }
    }

    [Fact]
    public async Task A_reader_that_has_the_file_open_does_not_stop_it_being_finished()
    {
        byte[] data = new byte[5000];
        new Random(1).NextBytes(data);
        string dest = Path.Combine(_dir, "held.bin");
        using (ProgressiveDownload download = ProgressiveDownload.Start(Source(data, chunk: 1000, delayMs: 30), dest, default))
        {
            using (Stream reader = download.OpenReader())
            {
                reader.ReadExactly(new byte[100]);                     // holds the partial file open across the rename

                await download.Completion;
                Assert.True(File.Exists(dest));
                MemoryStream tail = new();
                await reader.CopyToAsync(tail);
                Assert.Equal(data.Length - 100, tail.Length);
            }
        }
    }

    [Fact]
    public async Task A_failed_download_stops_the_reader_and_leaves_no_partial_file()
    {
        byte[] data = new byte[8000];
        string dest = Path.Combine(_dir, "fail.bin");
        using (ProgressiveDownload download = ProgressiveDownload.Start(Source(data, chunk: 1000, delayMs: 10, failAfter: 3000), dest, default))
        {
            using (Stream reader = download.OpenReader())
            {

                IOException ex = Assert.Throws<IOException>(() => reader.CopyTo(Stream.Null));
                Assert.Contains("failed", ex.Message);
                await download.Completion;
                Assert.False(File.Exists(dest));
                Assert.False(File.Exists(dest + ".part"));
                Assert.False(download.IsComplete);
            }
        }
    }

    [Fact]
    public async Task Cancelling_stops_waiting_readers_and_removes_the_partial_file()
    {
        byte[] data = new byte[100000];
        string dest = Path.Combine(_dir, "cancel.bin");
        using (CancellationTokenSource cts = new())
        {
            using (ProgressiveDownload download = ProgressiveDownload.Start(Source(data, chunk: 500, delayMs: 50), dest, cts.Token))
            {
                using (Stream reader = download.OpenReader())
                {
                    reader.ReadExactly(new byte[100]);

                    cts.Cancel();
                    Assert.ThrowsAny<OperationCanceledException>(() => reader.CopyTo(Stream.Null));
                    await download.Completion;
                    Assert.False(File.Exists(dest + ".part"));
                    Assert.False(File.Exists(dest));
                }
            }
        }
    }

    [Fact]
    public async Task Waiting_for_bytes_returns_once_enough_have_arrived_and_gives_up_on_a_stalled_download()
    {
        byte[] data = new byte[10000];
        string dest = Path.Combine(_dir, "wait.bin");
        using (ProgressiveDownload download = ProgressiveDownload.Start(Source(data, chunk: 1000, delayMs: 20), dest, default))
        {
            Assert.True(download.WaitForBytes(3000, TimeSpan.FromSeconds(5)));
            Assert.True(download.Written >= 3000);
            await download.Completion;

            string stalled = Path.Combine(_dir, "stalled.bin");
            using (ProgressiveDownload slow = ProgressiveDownload.Start(Source(data, chunk: 10, delayMs: 500), stalled, default))
            {
                Assert.False(slow.WaitForBytes(5000, TimeSpan.FromMilliseconds(300)));
            }
        }
    }

    [Fact]
    public async Task Reading_never_fails_when_the_download_finishes_and_renames_its_file_at_that_moment()
    {
        byte[] bytes = new byte[40_000];
        new Random(7).NextBytes(bytes);
        for (int i = 0; i < 300; i++)
        {
            using (ProgressiveDownload download = ProgressiveDownload.Start(Source(bytes, chunk: 40_000, delayMs: 0), Path.Combine(_dir, $"race{i}.bin"), default))
            {
                Assert.True(download.WaitForBytes(bytes.Length, TimeSpan.FromSeconds(5)));
                // The bytes are all in; the rename to the real name is happening right now on another thread.
                Assert.Equal(bytes[..8192], download.PeekHead(8192));
                using (Stream reader = download.OpenReader())
                {
                    byte[] first = new byte[16];
                    Assert.Equal(16, await reader.ReadAsync(first));
                    Assert.Equal(bytes[..16], first);
                }
            }
        }
    }

    [Fact]
    public async Task A_song_can_be_decoded_while_it_is_still_downloading()
    {
        byte[] bytes = await File.ReadAllBytesAsync(Fixture("tone.mp3"));
        string dest = Path.Combine(_dir, "tone.mp3");
        // Slow enough that setting up the decoder (slow on a busy CI machine) is done before the last byte arrives.
        using (ProgressiveDownload download = ProgressiveDownload.Start(Source(bytes, chunk: 1000, delayMs: 150), dest, default))
        {
            Assert.True(download.WaitForBytes(2000, TimeSpan.FromSeconds(5)));

            TimeSpan? duration = Mp3Info.EstimateDuration(download.PeekHead(8192), download.Total);
            Assert.InRange(duration!.Value.TotalSeconds, 0.9, 1.1);

            using (IPcmSource source = PcmSources.OpenMp3Stream(download.OpenReader(), duration))
            {
                Assert.Equal(44100, source.SampleRate);
                Assert.Equal(2, source.Channels);
                Assert.Equal(duration, source.Duration);

                float[] buffer = new float[4096];
                int total = 0; int n;
                bool downloadWasStillGoing = false;
                while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (total == 0 && !download.IsComplete) downloadWasStillGoing = true;
                    total += n;
                }
                Assert.True(downloadWasStillGoing);                    // sound came out before the last byte arrived
                Assert.InRange((double)total / 2 / 44100, 0.9, 1.2);
            }
        }
    }
}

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
