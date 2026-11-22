namespace RommFrontend.Core.Audio;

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
