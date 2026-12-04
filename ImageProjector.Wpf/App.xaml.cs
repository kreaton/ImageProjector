using System.Windows;

namespace ImageProjector.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // A .iptl file opens as the tray; images and folders go into a new tray.
        var window = new MainWindow(e.Args);
        MainWindow = window;
        window.Show();
    }
}
