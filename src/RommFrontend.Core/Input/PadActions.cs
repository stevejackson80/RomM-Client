namespace RommFrontend.Core.Input;

/// <summary>
/// What a controller is doing right now, in terms that don't depend on the system's controller API: the buttons are named
/// by position (South is A on an Xbox pad and Cross on a PlayStation pad), and the stick is "up is positive".
/// </summary>
public readonly record struct PadState(
    bool Up = false, bool Down = false, bool Left = false, bool Right = false,
    bool South = false, bool East = false, bool West = false, bool North = false,
    bool Back = false, bool Start = false, bool LeftShoulder = false, bool RightShoulder = false,
    short StickX = 0, short StickY = 0, short RightTrigger = 0);

/// <summary>Turns <see cref="PadState"/> into the app's navigation actions.</summary>
public static class PadMapper
{
    public const short StickDeadzone = 16000;
    public const short TriggerThreshold = 16000;

    public static void Map(in PadState p, ISet<InputAction> actions)
    {
        void If(bool condition, InputAction action) { if (condition) actions.Add(action); }
        If(p.Up || p.StickY > StickDeadzone, InputAction.Up);
        If(p.Down || p.StickY < -StickDeadzone, InputAction.Down);
        If(p.Left || p.StickX < -StickDeadzone, InputAction.Left);
        If(p.Right || p.StickX > StickDeadzone, InputAction.Right);
        If(p.South, InputAction.Accept);       // A / Cross
        If(p.East, InputAction.Back);          // B / Circle
        If(p.West, InputAction.Search);        // X / Square
        If(p.North, InputAction.Options);      // Y / Triangle
        If(p.LeftShoulder, InputAction.PageLeft);
        If(p.RightShoulder, InputAction.PageRight);
        If(p.Start, InputAction.Menu);
        If(p.RightTrigger > TriggerThreshold, InputAction.Soundtrack);
    }

    /// <summary>Back (Share) and Start (Options) together: the "quit the game" chord (see <see cref="QuitCombo"/>).</summary>
    public static bool IsQuitChord(in PadState p) => p.Back && p.Start;
}

/// <summary>
/// Holding a direction keeps moving: the first press fires at once, then after a short delay it repeats at a steady rate.
/// Buttons that should only fire once per press (accept, back...) never repeat.
/// </summary>
public sealed class ActionRepeater
{
    public static readonly TimeSpan RepeatDelay = TimeSpan.FromMilliseconds(380);
    public static readonly TimeSpan RepeatRate = TimeSpan.FromMilliseconds(70);

    private readonly Dictionary<InputAction, DateTime> _next = new();

    public static bool IsRepeatable(InputAction a) =>
        a is InputAction.Up or InputAction.Down or InputAction.Left or InputAction.Right
          or InputAction.PageLeft or InputAction.PageRight;

    /// <summary>The actions to raise now, given everything currently held.</summary>
    public IReadOnlyList<InputAction> Update(IReadOnlySet<InputAction> held, DateTime now)
    {
        foreach (InputAction gone in _next.Keys.Where(k => !held.Contains(k)).ToList()) _next.Remove(gone);

        List<InputAction> fire = new();
        foreach (InputAction action in held)
        {
            if (!_next.TryGetValue(action, out DateTime next))
            {
                _next[action] = now + RepeatDelay;
                fire.Add(action);
            }
            else if (IsRepeatable(action) && now >= next)
            {
                _next[action] = now + RepeatRate;
                fire.Add(action);
            }
        }
        return fire;
    }

    public void Reset() => _next.Clear();
}
