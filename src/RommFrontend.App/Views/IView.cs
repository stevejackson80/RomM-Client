using RommFrontend.App.Input;
using RommFrontend.Core.Input;

namespace RommFrontend.App.Views;

/// <summary>A main page that redraws itself from the library after a sync.</summary>
public interface IReloadable
{
    void Reload();
}

public interface IView : IInputHandler
{
    /// <summary>Controller/keyboard legend shown in the footer.</summary>
    IReadOnlyList<Hint> Hints { get; }
    /// <summary>Called whenever the view becomes the top-most view.</summary>
    void OnShown();
    /// <summary>The player switched between keyboard, Xbox and PlayStation: refresh any text naming buttons.</summary>
    void OnDeviceChanged(InputSource device) { }
}
