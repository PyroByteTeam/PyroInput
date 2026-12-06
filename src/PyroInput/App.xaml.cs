using System.Windows;
using PyroInput.Core;

namespace PyroInput;

public partial class App : Application
{
    private SingleInstance? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown; // the window may live in the tray

        MainWindow? window = null;
        _instance = new SingleInstance(
            onShow: () => Dispatcher.BeginInvoke(() => window?.ShowFromTray()),
            onQuit: () => Dispatcher.BeginInvoke(() => window?.QuitApp()));

        if (!_instance.IsFirst)
        {
            // Already running (maybe hidden in the tray): bring that one forward instead.
            _instance.SignalShow();
            Shutdown();
            return;
        }

        base.OnStartup(e);
        Loc.Apply(AppSettings.Current.Language);
        AppSettings.Current.PropertyChanged += (_, a) =>
        {
            if (a.PropertyName == nameof(AppSettings.Language)) Loc.Apply(AppSettings.Current.Language);
        };
        bool autostart = e.Args.Contains("--autostart", StringComparer.OrdinalIgnoreCase);
        window = new MainWindow();
        MainWindow = window;
        if (autostart && AppSettings.Current.StartHiddenWithWindows) window.StartInTray();
        else window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }
}
