using System.Windows;
using RommFrontend.Core;
using RommFrontend.App.Services;

namespace RommFrontend.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.ToString(), "RomM Frontend - unexpected error");
            args.Handled = true;
        };
        var window = new MainWindow(AppServices.Create());
        MainWindow = window;
        window.Show();
    }
}
