namespace RommFrontend.Core.Input;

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
