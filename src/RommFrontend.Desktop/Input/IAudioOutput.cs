namespace RommFrontend.Desktop.Input;

/// <summary>Somewhere decoded sound can be sent to be heard. The real one uses SDL3; tests use a stand-in.</summary>
internal interface IAudioOutput : IDisposable
{
    /// <summary>Opens the default sound device for this format. False (with a reason) if there is no usable device.</summary>
    bool Open(int sampleRate, int channels, out string? error);

    void Write(ReadOnlySpan<float> samples);

    /// <summary>How many samples (frames x channels) have been written but not yet played.</summary>
    int QueuedSamples { get; }

    void Pause();
    void Resume();

    /// <summary>Drops everything waiting to be played.</summary>
    void Clear();

    float Volume { set; }
}
