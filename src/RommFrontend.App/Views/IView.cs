using RommFrontend.App.Input;

namespace RommFrontend.App.Views;

public interface IView : IInputHandler
{
    /// <summary>Controller/keyboard legend shown in the footer.</summary>
    IReadOnlyList<Hint> Hints { get; }
    /// <summary>Called whenever the view becomes the top-most view.</summary>
    void OnShown();
}
