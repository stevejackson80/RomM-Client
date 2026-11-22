using Avalonia;
using Avalonia.Headless;


namespace RommFrontend.Desktop.Tests;

/// <summary>Builds the app for the headless UI tests.</summary>
public sealed class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
