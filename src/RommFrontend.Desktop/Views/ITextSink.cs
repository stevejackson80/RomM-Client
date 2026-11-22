namespace RommFrontend.Desktop.Views;

/// <summary>Receives typed characters when a physical keyboard is used while a dialog is open.</summary>
public interface ITextSink
{
    void TypeText(string text);
    void Backspace();
}
