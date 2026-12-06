using System.Windows;

namespace PyroInput.Setup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Uninstalling from the copy inside the install folder: hand over to a temp copy first.
        if (e.Args.Contains("--uninstall", StringComparer.OrdinalIgnoreCase) && InstallerCore.RelocateIfInsideInstall(e.Args))
        {
            Shutdown();
            return;
        }

        var window = new MainWindow(startWithUninstall: e.Args.Contains("--uninstall", StringComparer.OrdinalIgnoreCase));
        MainWindow = window;
        window.Show();

        // Started by the app's automatic updater: update the existing install right away, then relaunch it.
        if (e.Args.Contains("--update", StringComparer.OrdinalIgnoreCase)) window.StartAutoUpdate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Only the temp copy made by RelocateIfInsideInstall cleans itself up.
        if (Environment.GetCommandLineArgs().Contains("--relocated")) InstallerCore.ScheduleSelfDelete();
        base.OnExit(e);
    }
}
