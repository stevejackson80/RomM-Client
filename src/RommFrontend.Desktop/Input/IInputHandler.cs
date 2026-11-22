using RommFrontend.Core.Input;

namespace RommFrontend.Desktop.Input;

/// <summary>Anything that can react to navigation input (views and dialogs).</summary>
public interface IInputHandler
{
    /// <returns>true if the action was consumed.</returns>
    bool Handle(InputAction action);
}
