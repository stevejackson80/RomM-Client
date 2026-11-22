namespace RommFrontend.Core.Audio;

/// <summary>
/// A file being downloaded that can already be read from the start while the rest is still arriving.
/// The bytes go into a ".part" file as they come; when the download finishes it is renamed to the real name, so a finished
/// download becomes an ordinary cached file and an unfinished one is never mistaken for a cache hit.
/// </summary>
public sealed class ProgressiveDownload : IDisposable
{
    private readonly string _destination;
    private readonly string _part;
    private readonly CancellationTokenSource _cts;
    private readonly object _gate = new();
    private long _written;
    private bool _complete;
    private Exception? _error;
    private int _readers;

    private ProgressiveDownload(string destination, CancellationToken ct)
    {
        _destination = destination;
        _part = destination + ".part";
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _cts.Token.Register(() => { lock (_gate) Monitor.PulseAll(_gate); });
    }

    /// <summary>The size of the whole file, once the server has said.</summary>
    public long? Total { get; private set; }

    public long Written { get { lock (_gate) return _written; } }

    public bool IsComplete { get { lock (_gate) return _complete; } }

    /// <summary>Why the download stopped early, or null.</summary>
    public Exception? Error { get { lock (_gate) return _error; } }

    /// <summary>Finishes when the download has (or has failed, or was cancelled).</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Starts downloading. <paramref name="open"/> is called once to get the body and its length; the first bytes are
    /// available to <see cref="OpenReader"/> as soon as they arrive.
    /// </summary>
    public static ProgressiveDownload Start(Func<CancellationToken, Task<(Stream body, long? length)>> open, string destination, CancellationToken ct)
    {
        ProgressiveDownload download = new(destination, ct);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        // Readers may open the file while it is being written, and the rename at the end must work while they hold it.
        FileStream file = new(download._part, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.None);
        download.Completion = Task.Run(() => download.RunAsync(open, file));
        return download;
    }

    private async Task RunAsync(Func<CancellationToken, Task<(Stream body, long? length)>> open, FileStream file)
    {
        bool finished = false;
        try
        {
            (Stream? body, long? length) = await open(_cts.Token);
            await using (body)
            {
                Total = length;
                byte[] buffer = new byte[16 * 1024];
                int n;
                while ((n = await body.ReadAsync(buffer, _cts.Token)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, n), _cts.Token);
                    await file.FlushAsync(_cts.Token);
                    lock (_gate) { _written += n; Monitor.PulseAll(_gate); }
                }
            }
            if (Total is { } expected && Written != expected)
                throw new IOException("The download ended early.");
            await file.DisposeAsync();
            File.Move(_part, _destination, overwrite: true);
            finished = true;
            lock (_gate) { _complete = true; Monitor.PulseAll(_gate); }
        }
        catch (Exception ex)
        {
            lock (_gate) { _error = ex; Monitor.PulseAll(_gate); }
            if (!finished) { await file.DisposeAsync(); TryDelete(_part); }
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Waits until at least <paramref name="bytes"/> have arrived (or the download is over). False on failure or timeout.</summary>
    public bool WaitForBytes(long bytes, TimeSpan timeout)
    {
        DateTime until = DateTime.UtcNow + timeout;
        lock (_gate)
        {
            while (_written < bytes && !_complete && _error == null)
            {
                TimeSpan left = until - DateTime.UtcNow;
                if (left <= TimeSpan.Zero || _cts.IsCancellationRequested) return false;
                Monitor.Wait(_gate, left < TimeSpan.FromMilliseconds(200) ? left : TimeSpan.FromMilliseconds(200));
            }
            return _error == null && (_written >= bytes || _complete);
        }
    }

    /// <summary>
    /// Opens the file for reading: the ".part" file while the download runs, the real file once it has finished. The download
    /// can finish and rename its file at any moment, so if the name that was tried has just gone, the other one is used.
    /// </summary>
    private FileStream OpenForReading()
    {
        for (int attempt = 0; ; attempt++)
        {
            string first = IsComplete ? _destination : _part;
            string second = first == _part ? _destination : _part;
            foreach (string? path in new[] { first, second })
            {
                try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
                catch (FileNotFoundException) { }
            }
            // Neither exists: either the rename is a moment away from showing, or the download failed and cleaned up.
            if (attempt >= 20 || Error != null) throw new FileNotFoundException("The downloaded file is not available.", _destination);
            Thread.Sleep(5);
        }
    }

    /// <summary>The first bytes of the file (up to <paramref name="count"/>), for reading headers.</summary>
    public byte[] PeekHead(int count)
    {
        int available = (int)Math.Min(count, Written);
        using (FileStream file = OpenForReading())
        {
            byte[] buffer = new byte[available];
            int read = 0;
            while (read < available)
            {
                int n = file.Read(buffer, read, available - read);
                if (n == 0) break;
                read += n;
            }
            return read == available ? buffer : buffer[..read];
        }
    }

    /// <summary>A forward-only stream over what has been downloaded; reads wait for bytes that haven't arrived yet.</summary>
    public Stream OpenReader()
    {
        Interlocked.Increment(ref _readers);
        return new Reader(this, OpenForReading());
    }

    /// <summary>Stops the download (and deletes the partial file) if it hasn't finished.</summary>
    public void Cancel() => _cts.Cancel();

    public void Dispose() => Cancel();

    /// <summary>A stream over the file while it is still being downloaded: a read waits for the bytes it needs and ends at the true end.</summary>
    private sealed class Reader(ProgressiveDownload owner, FileStream file) : Stream
    {
        private long _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty) return 0;
            long available;
            lock (owner._gate)
            {
                while (_position >= owner._written && !owner._complete && owner._error == null)
                {
                    if (owner._cts.IsCancellationRequested) throw new OperationCanceledException();
                    Monitor.Wait(owner._gate, 200);
                }
                if (owner._error is { } error)
                {
                    if (error is OperationCanceledException) throw new OperationCanceledException();
                    throw new IOException("The download failed: " + error.Message, error);
                }
                available = owner._written - _position;
            }
            if (available <= 0) return 0;   // the end of the file

            int n = file.Read(buffer[..(int)Math.Min(buffer.Length, available)]);
            _position += n;
            return n;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) file.Dispose();
            base.Dispose(disposing);
        }
    }
}
