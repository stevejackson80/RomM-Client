namespace RommFrontend.Core.Audio;

/// <summary>Decoded audio, read as interleaved 32-bit floats. Implementations are managed code, so they work the same on every system.</summary>
public interface IPcmSource : IDisposable
{
    int SampleRate { get; }
    int Channels { get; }

    /// <summary>Length of the track, or zero if it can't be known without decoding it all.</summary>
    TimeSpan Duration { get; }

    /// <summary>How far into the track the next <see cref="Read"/> will start.</summary>
    TimeSpan Position { get; }

    /// <summary>Fills <paramref name="buffer"/> with up to <paramref name="count"/> samples (frames × channels); returns how many, 0 at the end.</summary>
    int Read(float[] buffer, int offset, int count);

    void Seek(TimeSpan position);
}

/// <summary>Opens a sound file for playing. Supported: MP3, OGG Vorbis and WAV.</summary>
public static class PcmSources
{
    public const string SupportedText = "MP3, OGG and WAV";

    /// <summary>Formats that can start playing while still downloading (the others are saved first).</summary>
    public static bool CanStream(string fileName) => Path.GetExtension(fileName).Equals(".mp3", StringComparison.OrdinalIgnoreCase);

    public static bool IsSupported(string fileName) =>
        Path.GetExtension(fileName).ToLowerInvariant() is ".mp3" or ".ogg" or ".oga" or ".wav";

    /// <summary>
    /// Opens an MP3 that is still arriving as a forward-only stream (see <see cref="ProgressiveDownload"/>). It can't be
    /// sought; <paramref name="duration"/> (see <see cref="Mp3Info"/>) is what it reports as its length.
    /// </summary>
    public static IPcmSource OpenMp3Stream(Stream stream, TimeSpan? duration) => new Mp3Source(stream, duration);

    /// <exception cref="NotSupportedException">The format isn't one of the supported ones.</exception>
    /// <exception cref="InvalidDataException">The file is damaged.</exception>
    public static IPcmSource Open(string path)
    {
        try
        {
            return Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".mp3" => new Mp3Source(path),
                ".ogg" or ".oga" => new OggSource(path),
                ".wav" => new WavSource(path),
                string other => throw new NotSupportedException(
                    $"{(other.Length == 0 ? "This" : other.TrimStart('.').ToUpperInvariant())} audio isn't supported on this system yet (supported: {SupportedText})."),
            };
        }
        catch (Exception ex) when (ex is not NotSupportedException and not InvalidDataException and not FileNotFoundException and not DirectoryNotFoundException)
        {
            throw new InvalidDataException("This audio file couldn't be read: " + ex.Message, ex);
        }
    }

    private sealed class Mp3Source : IPcmSource
    {
        private readonly NLayer.MpegFile _file;
        private readonly Stream? _stream;
        private readonly TimeSpan? _knownDuration;   // for a track that is still downloading: finding the length would mean reading all of it

        public Mp3Source(string path) => _file = new NLayer.MpegFile(path);

        public Mp3Source(Stream stream, TimeSpan? knownDuration)
        {
            _stream = stream;
            _file = new NLayer.MpegFile(stream);
            _knownDuration = knownDuration ?? TimeSpan.Zero;
        }

        public int SampleRate => _file.SampleRate;
        public int Channels => _file.Channels;
        public TimeSpan Duration => _knownDuration ?? _file.Duration;
        public TimeSpan Position => _file.Time;
        public int Read(float[] buffer, int offset, int count) => _file.ReadSamples(buffer, offset, count);
        public void Seek(TimeSpan position) => _file.Time = position;
        public void Dispose() { _file.Dispose(); _stream?.Dispose(); }
    }

    private sealed class OggSource : IPcmSource
    {
        private readonly NVorbis.VorbisReader _reader;
        public OggSource(string path) => _reader = new NVorbis.VorbisReader(path);
        public int SampleRate => _reader.SampleRate;
        public int Channels => _reader.Channels;
        public TimeSpan Duration => _reader.TotalTime;
        public TimeSpan Position => _reader.TimePosition;
        public int Read(float[] buffer, int offset, int count) => _reader.ReadSamples(buffer, offset, count);
        public void Seek(TimeSpan position) => _reader.TimePosition = position;
        public void Dispose() => _reader.Dispose();
    }
}

/// <summary>Plain PCM (8, 16, 24 or 32-bit integer, or 32-bit float) in a RIFF/WAVE file.</summary>
internal sealed class WavSource : IPcmSource
{
    private readonly FileStream _stream;
    private readonly long _dataStart;
    private readonly long _dataLength;
    private readonly int _bits;
    private readonly bool _float;
    private long _consumed;

    public int SampleRate { get; }
    public int Channels { get; }

    public WavSource(string path)
    {
        _stream = File.OpenRead(path);
        try
        {
            using (BinaryReader reader = new(_stream, System.Text.Encoding.ASCII, leaveOpen: true))
            {
                if (new string(reader.ReadChars(4)) != "RIFF") throw new InvalidDataException("Not a WAV file.");
                reader.ReadUInt32();
                if (new string(reader.ReadChars(4)) != "WAVE") throw new InvalidDataException("Not a WAV file.");

                int channels = 0; int rate = 0; int bits = 0; bool isFloat = false; long dataStart = -1; long dataLength = 0;
                while (_stream.Position + 8 <= _stream.Length)
                {
                    string id = new(reader.ReadChars(4));
                    uint size = reader.ReadUInt32();
                    long next = _stream.Position + size + (size & 1);
                    if (id == "fmt ")
                    {
                        ushort tag = reader.ReadUInt16();
                        channels = reader.ReadUInt16();
                        rate = (int)reader.ReadUInt32();
                        reader.ReadUInt32(); reader.ReadUInt16();
                        bits = reader.ReadUInt16();
                        isFloat = tag == 3;   // 1 = integer PCM, 3 = float; anything else (ADPCM, MP3-in-WAV) isn't supported
                        if (tag is not (1 or 3 or 0xFFFE)) throw new NotSupportedException("This kind of WAV file isn't supported.");
                    }
                    else if (id == "data")
                    {
                        dataStart = _stream.Position;
                        dataLength = Math.Min(size, _stream.Length - dataStart);
                        break;
                    }
                    _stream.Position = next;
                }
                if (channels == 0 || dataStart < 0) throw new InvalidDataException("The WAV file has no audio data.");
                if (bits is not (8 or 16 or 24 or 32)) throw new NotSupportedException($"{bits}-bit WAV audio isn't supported.");

                Channels = channels; SampleRate = rate; _bits = bits; _float = isFloat;
                _dataStart = dataStart; _dataLength = dataLength;
                _stream.Position = dataStart;
            }
        }
        catch { _stream.Dispose(); throw; }
    }

    private int FrameBytes => Channels * _bits / 8;

    public TimeSpan Duration => TimeSpan.FromSeconds((double)(_dataLength / FrameBytes) / SampleRate);

    public TimeSpan Position => TimeSpan.FromSeconds((double)(_consumed / FrameBytes) / SampleRate);

    public int Read(float[] buffer, int offset, int count)
    {
        int bytesPerSample = _bits / 8;
        int wanted = (int)Math.Min((long)count * bytesPerSample, _dataLength - _consumed);
        wanted -= wanted % bytesPerSample;
        if (wanted <= 0) return 0;

        byte[] raw = new byte[wanted];
        int got = _stream.Read(raw, 0, wanted);
        got -= got % bytesPerSample;
        _consumed += got;

        int samples = got / bytesPerSample;
        for (int i = 0; i < samples; i++)
        {
            int at = i * bytesPerSample;
            buffer[offset + i] = _bits switch
            {
                8 => (raw[at] - 128) / 128f,
                16 => BitConverter.ToInt16(raw, at) / 32768f,
                24 => ((raw[at] << 8 | raw[at + 1] << 16 | raw[at + 2] << 24) >> 8) / 8388608f,
                _ when _float => BitConverter.ToSingle(raw, at),
                _ => BitConverter.ToInt32(raw, at) / 2147483648f,
            };
        }
        return samples;
    }

    public void Seek(TimeSpan position)
    {
        long frame = (long)Math.Clamp(position.TotalSeconds * SampleRate, 0, _dataLength / FrameBytes);
        _consumed = frame * FrameBytes;
        _stream.Position = _dataStart + _consumed;
    }

    public void Dispose() => _stream.Dispose();
}
