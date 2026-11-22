using Avalonia.Input;

namespace RommFrontend.Desktop.Ui;

/// <summary>
/// The mouse pointer. While a controller is what is being used the pointer must not show at all, wherever it happens to be
/// resting; the moment the mouse is moved again it comes back.
/// Everything that shows a hand over clickable things takes its cursor from here, so one switch changes all of it.
/// </summary>
internal static class UiCursor
{
    /// <summary>The cursor that shows nothing.</summary>
    public static readonly Cursor Hidden = new(StandardCursorType.None);

    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);

    /// <summary>A cursor setting that changes with whether the mouse or a pad is in use.</summary>
    private sealed class Source : IObservable<Cursor?>
    {
        private readonly List<IObserver<Cursor?>> _observers = [];
        private readonly Cursor? _whenMouse;
        private Cursor? _current;

        public Source(Cursor? whenMouse) { _whenMouse = whenMouse; _current = whenMouse; }

        public void Set(bool padInUse)
        {
            _current = padInUse ? Hidden : _whenMouse;
            foreach (IObserver<Cursor?>? o in _observers.ToList()) o.OnNext(_current);
        }

        public IDisposable Subscribe(IObserver<Cursor?> observer)
        {
            _observers.Add(observer);
            observer.OnNext(_current);
            return new Unsubscribe(() => _observers.Remove(observer));
        }

        /// <summary>Stops a cursor setting's observer from being told about changes.</summary>
        private sealed class Unsubscribe(Action action) : IDisposable { public void Dispose() => action(); }
    }

    private static readonly Source Clickable = new(HandCursor);
    private static readonly Source Anywhere = new(null);

    /// <summary>True while a controller is in use.</summary>
    public static bool PadInUse { get; private set; }

    public static void SetPadInUse(bool padInUse)
    {
        PadInUse = padInUse;
        Clickable.Set(padInUse);
        Anywhere.Set(padInUse);
    }

    /// <summary>Shows a hand over this control with the mouse, and nothing with a controller.</summary>
    public static T Hand<T>(this T control) where T : InputElement
    {
        control.Bind(InputElement.CursorProperty, Clickable);
        return control;
    }

    /// <summary>Gives a control (the window) the normal pointer with the mouse, and nothing with a controller.</summary>
    public static void Follow(InputElement control) => control.Bind(InputElement.CursorProperty, Anywhere);
}
