using RommFrontend.Core.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Input;

/// <summary>A screen of the app that takes input and shows the hints for it in the footer.</summary>
public interface IView : IInputHandler
{
    /// <summary>Controller/keyboard legend shown in the footer.</summary>
    IReadOnlyList<Hint> Hints { get; }

    /// <summary>Called whenever the view becomes the top-most view.</summary>
    void OnShown();

    /// <summary>The player switched between keyboard, Xbox and PlayStation: refresh any text naming buttons.</summary>
    void OnDeviceChanged(InputSource device) { }
}
