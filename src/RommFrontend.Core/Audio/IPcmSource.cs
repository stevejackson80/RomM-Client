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
