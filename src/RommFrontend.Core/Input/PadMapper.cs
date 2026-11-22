namespace RommFrontend.Core.Input;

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
