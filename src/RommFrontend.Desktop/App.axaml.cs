using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using RommFrontend.Core;

namespace RommFrontend.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow(AppServices.Create());
            window.StartControllers();
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
