using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using PyroInput.Core;
using PyroInput.ViewModels;
using PyroInput.Views;

namespace PyroInput;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _timer;
    private readonly TrayIcon _tray;
    private bool _quitting;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
        _tray = new TrayIcon(this, _vm);

        // ~60 Hz UI refresh; HID input itself runs on background threads at full rate.
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render,
            (_, _) => _vm.Tick(visible: IsVisible && WindowState != WindowState.Minimized), Dispatcher);
        _timer.Start();

        StateChanged += (_, _) =>
            Frame.BorderThickness = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(1);

        Updater.Instance.QuitRequested += () => Dispatcher.BeginInvoke(QuitApp);
        if (AppSettings.Current.CheckUpdatesOnLaunch) Dispatcher.BeginInvoke(CheckUpdatesOnLaunchAsync, DispatcherPriority.ApplicationIdle);
    }

    // ---------- updates ----------

    private async void CheckUpdatesOnLaunchAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(5)); // let controllers connect first
        if (await Updater.Instance.CheckAsync() is not { } update) return;
        _tray.Notify(Loc.T("UpdateNotifyTitle"), Loc.F("UpdateNotifyText", update.Version), force: true, onClick: OpenUpdatePrompt);
    }

    /// <summary>Clicking the "update available" notification: open Settings with the install choice on top.</summary>
    private void OpenUpdatePrompt()
    {
        _vm.ShowSettings = true;
        _vm.ShowUpdatePrompt = true;
        ShowFromTray();
    }

    /// <summary>Starts hidden: only the tray icon is visible.</summary>
    public void StartInTray() => new WindowInteropHelper(this).EnsureHandle();

    public void ShowFromTray()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true; Topmost = false; // reliably come to the front
        Focus();
    }

    /// <summary>Really exits: unplugs virtual pads, hands controllers back, removes the tray icon.</summary>
    public void QuitApp()
    {
        _quitting = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_quitting && AppSettings.Current.CloseBehavior == CloseBehavior.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            if (!AppSettings.Current.TrayHintShown)
            {
                AppSettings.Current.TrayHintShown = true;
                _tray.Notify(Loc.T("StillRunning"), Loc.T("StillRunningText"), force: true);
            }
            return;
        }

        _timer.Stop();
        _tray.Dispose();
        _vm.Dispose();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Application.Current.Shutdown();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ControllerList_PreviewMouseDown(object sender, MouseButtonEventArgs e) => _vm.ShowSettings = false;
}
