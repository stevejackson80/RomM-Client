namespace RommFrontend.Core.Audio;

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

    /// <summary>Decodes an MP3 file or stream to samples.</summary>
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

    /// <summary>Decodes an Ogg Vorbis file to samples.</summary>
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
