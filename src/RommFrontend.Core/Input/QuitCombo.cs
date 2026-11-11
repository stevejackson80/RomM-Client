namespace RommFrontend.Core.Input;

/// <summary>
/// "Hold Back + Start (Xbox) or Share + Options (PlayStation) to quit" while a game is running. Emulators like Xenia
/// have no controller exit of their own, so the frontend watches for this and closes the game.
/// </summary>
public sealed class QuitCombo(TimeSpan? hold = null)
{
    public static readonly TimeSpan DefaultHold = TimeSpan.FromSeconds(2);

    private readonly TimeSpan _hold = hold ?? DefaultHold;
    private DateTime? _since;
    private bool _fired;

    /// <summary>XInput: Back (0x0020) and Start (0x0010) together.</summary>
    public static bool IsXboxCombo(ushort buttons) => (buttons & 0x0030) == 0x0030;

    /// <summary>DualShock 4 / DualSense via winmm: Share/Create (bit 8) and Options (bit 9) together.</summary>
    public static bool IsSonyCombo(uint buttons) => (buttons & 0x300u) == 0x300u;

    /// <summary>Call every poll. True exactly once per hold, after the buttons have been held long enough.</summary>
    public bool Update(bool down, DateTime now)
    {
        if (!down) { _since = null; _fired = false; return false; }
        _since ??= now;
        if (_fired || now - _since < _hold) return false;
        _fired = true;
        return true;
    }

    public void Reset() { _since = null; _fired = false; }
}
