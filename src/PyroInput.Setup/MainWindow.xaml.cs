using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using PyroInput.Shared;

namespace PyroInput.Setup;

public partial class MainWindow : Window
{
    private readonly InstalledInfo? _installed;
    private readonly string? _payloadVersion = InstallerCore.PayloadVersion();
    private readonly long _payloadSize = InstallerCore.PayloadSize();
    private SetupMode _mode = SetupMode.Install;
    private string _target = InstallerCore.DefaultPath;
    private bool _busy;
    private bool _hasResult;
    private bool _autoUpdate;
    private Exception? _error;
    private (DriverResult Result, int Code)? _driver;

    public MainWindow(bool startWithUninstall)
    {
        InitializeComponent();
        VersionText.Text = "v" + (_payloadVersion ?? "dev");
        _installed = InstallerCore.Detect();
        bool hasDriver = ViGEmDriver.IsInstalled;
        DriverCheck.Visibility = hasDriver ? Visibility.Collapsed : Visibility.Visible;
        RemoveDriverCheck.Visibility = hasDriver ? Visibility.Visible : Visibility.Collapsed;
        RemoveDriverCheck.IsChecked = hasDriver && InstallerCore.DriverInstalledBySetup;

        if (_installed != null)
        {
            // Already installed: offer repair/update or uninstall instead of a fresh install.
            _target = _installed.Path;
            if (!InstallerCore.HasPayload) { RepairOption.IsEnabled = false; UninstallOption.IsChecked = true; }
            if (startWithUninstall) UninstallOption.IsChecked = true;
            UpdateModeUi();
            ShowPage(MaintainPage, animate: false);
        }
        else
        {
            PathBox.Text = InstallerCore.DefaultPath;
            ShowPage(InstallPage, animate: false);
        }

        RefreshTexts();
        Loc.Changed += RefreshTexts;
    }

    private bool IsUpdate => IsNewer(_payloadVersion, _installed?.Version);

    /// <summary>Re-applies every text set from code (XAML texts follow the language by themselves).</summary>
    private void RefreshTexts()
    {
        LangText.Text = Loc.IsRussian ? "EN" : "RU";
        if (_installed != null)
        {
            string where = _installed.ExeExists ? _installed.Path : _installed.Path + Loc.T("FilesMissing");
            InstalledText.Text = Loc.F("InstalledInfo", _installed.Version ?? Loc.T("Unknown"), where);
            RepairTitle.Text = IsUpdate ? Loc.F("UpdateTo", _payloadVersion) : Loc.T("Repair");
            RepairText.Text = Loc.T(IsUpdate ? "UpdateText" : "RepairText");
            UpdateModeUi();
        }
        else ValidatePath();
        if (ProgressPage.Visibility == Visibility.Visible) SetProgressTitle();
        if (_hasResult) SetResultTexts();
    }

    private void Lang_Click(object sender, RoutedEventArgs e) => Loc.Set(Loc.IsRussian ? "en" : "ru");

    private static bool IsNewer(string? a, string? b) =>
        Version.TryParse(a, out var va) && Version.TryParse(b, out var vb) && va > vb;

    // ---------- install page ----------

    private void PathBox_TextChanged(object sender, TextChangedEventArgs e) => ValidatePath();

    private void ValidatePath()
    {
        string? error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(PathBox.Text)) error = Loc.T("ChooseLocation");
            else
            {
                _target = InstallerCore.NormalizeTarget(PathBox.Text);
                error = InstallerCore.CheckWritable(_target);
                var free = InstallerCore.FreeSpace(_target);
                string drive = Path.GetPathRoot(_target) ?? "";
                SpaceText.Text = Loc.F("InstallsTo", _target) +
                                 (_payloadSize > 0 ? Loc.F("Needs", Mb(_payloadSize)) : "") +
                                 (free is long f ? Loc.F("FreeOn", Gb(f), drive.TrimEnd('\\')) : "");
                if (error == null && free is long fr && fr < _payloadSize * 1.2) error = Loc.T("NotEnoughSpace");
            }
        }
        catch (Exception ex) { error = Loc.T("InvalidPath") + ex.Message; }

        PathError.Text = error ?? "";
        PathError.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
        InstallButton.IsEnabled = error == null;
    }

    private static string Mb(long b) => $"{Math.Max(1, Math.Round(b / 1024d / 1024d)):0} {Loc.T("MB")}";
    private static string Gb(long b) => b >= 1L << 40 ? $"{b / (double)(1L << 40):0.0} {Loc.T("TB")}" : $"{b / (double)(1L << 30):0.#} {Loc.T("GB")}";

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Loc.T("BrowseTitle") };
        try
        {
            var start = Path.GetDirectoryName(InstallerCore.NormalizeTarget(PathBox.Text));
            if (start != null && Directory.Exists(start)) dlg.InitialDirectory = start;
        }
        catch { }
        if (dlg.ShowDialog(this) == true) PathBox.Text = InstallerCore.NormalizeTarget(dlg.FolderName);
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        ValidatePath();
        if (!InstallButton.IsEnabled) return;
        _mode = SetupMode.Install;
        await RunAsync();
    }

    // ---------- maintenance page ----------

    private void Mode_Changed(object sender, RoutedEventArgs e) => UpdateModeUi();

    private void UpdateModeUi()
    {
        if (ContinueButton == null) return; // during InitializeComponent
        bool uninstall = UninstallOption.IsChecked == true;
        _mode = uninstall ? SetupMode.Uninstall : SetupMode.Repair;
        ContinueButton.Content = Loc.T(uninstall ? "Uninstall" : IsUpdate ? "Update" : "Repair");
        UninstallOptions.Visibility = uninstall ? Visibility.Visible : Visibility.Hidden;
        RepairDriverCheck.Visibility = !uninstall && !ViGEmDriver.IsInstalled ? Visibility.Visible : Visibility.Hidden;
    }

    private async void Continue_Click(object sender, RoutedEventArgs e) => await RunAsync();

    /// <summary>Repairs the existing install with this payload without asking, then starts PyroInput and closes.</summary>
    public async void StartAutoUpdate()
    {
        if (_installed == null || !InstallerCore.HasPayload) return; // nothing to update: stay on the normal page
        _autoUpdate = true;
        _mode = SetupMode.Repair;
        _target = _installed.Path;
        await RunAsync();
    }

    // ---------- work ----------

    private async Task RunAsync()
    {
        _busy = true;
        CloseButton.IsEnabled = false;
        Orb.Reset();
        ProgressStatus.Text = Loc.T("Preparing");
        SetProgressTitle();
        ShowPage(ProgressPage);

        var progress = new Progress<(string msg, double pct)>(p =>
        {
            ProgressStatus.Text = p.msg;
            Orb.Progress = p.pct;
        });

        Exception? error = null;
        _driver = null;
        var sw = Stopwatch.StartNew();
        try
        {
            if (_mode == SetupMode.Uninstall)
                _driver = await InstallerCore.UninstallAsync(_installed!, RemoveDataCheck.IsChecked == true,
                    RemoveDriverCheck.IsVisible && RemoveDriverCheck.IsChecked == true, progress);
            else
                _driver = await InstallerCore.InstallAsync(_target, _mode == SetupMode.Install ? DesktopCheck.IsChecked == true : HasDesktopShortcut(),
                    _mode == SetupMode.Install && AutostartCheck.IsChecked == true, WantsDriver(), progress);
        }
        catch (Exception ex) { error = ex; }
        if (error == null && _mode == SetupMode.Install && Loc.IsOverridden) InstallerCore.SeedLanguage(Loc.Current);

        // Let the ring visibly finish before switching pages.
        var minimum = TimeSpan.FromSeconds(1.6) - sw.Elapsed;
        if (minimum > TimeSpan.Zero) await Task.Delay(minimum);
        if (error == null) { Orb.Progress = 1; await Task.Delay(650); }

        _busy = false;
        CloseButton.IsEnabled = true;
        ShowResult(error);
    }

    /// <summary>The automatic update never installs the driver: it would pop up a Windows prompt unasked.</summary>
    private bool WantsDriver() => !_autoUpdate && (_mode == SetupMode.Install
        ? DriverCheck.IsVisible && DriverCheck.IsChecked == true
        : RepairDriverCheck.IsVisible && RepairDriverCheck.IsChecked == true);

    private void SetProgressTitle() => ProgressTitle.Text = Loc.T(_mode switch
    {
        SetupMode.Uninstall => "Uninstalling",
        SetupMode.Repair when IsUpdate => "Updating",
        SetupMode.Repair => "Repairing",
        _ => "Installing",
    });

    private static bool HasDesktopShortcut() => File.Exists(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{InstallerCore.AppName}.lnk"));

    private void ShowResult(Exception? error)
    {
        bool ok = error == null;
        DoneCheck.Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
        DoneCross.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
        LaunchButton.Visibility = ok && _mode != SetupMode.Uninstall ? Visibility.Visible : Visibility.Collapsed;
        UpdateDriverButton();

        _error = error;
        _hasResult = true;
        SetResultTexts();

        ShowPage(DonePage);
        AnimateMark(ok);

        bool launchAfterInstall = _mode == SetupMode.Install && LaunchCheck.IsChecked == true;
        if (ok && (_autoUpdate || launchAfterInstall)) _ = LaunchAndCloseAsync();
    }

    private void UpdateDriverButton() =>
        DoneDriverButton.Visibility = _error == null && _mode != SetupMode.Uninstall && !ViGEmDriver.IsInstalled
            ? Visibility.Visible : Visibility.Collapsed;

    private async Task LaunchAndCloseAsync()
    {
        InstallerCore.Launch(_target);
        await Task.Delay(1500); // let the check mark finish drawing
        Close();
    }

    private void SetResultTexts()
    {
        if (_error != null)
        {
            DoneTitle.Text = Loc.T(_mode == SetupMode.Uninstall ? "UninstallFailed" : "SetupFailed");
            DoneText.Text = _error.Message;
        }
        else switch (_mode)
        {
            case SetupMode.Uninstall:
                DoneTitle.Text = Loc.T("Removed");
                DoneText.Text = Loc.T(RemoveDataCheck.IsChecked == true ? "RemovedWithData" : "RemovedKeptData");
                break;
            case SetupMode.Repair:
                DoneTitle.Text = IsUpdate ? Loc.F("UpdatedTo", _payloadVersion) : Loc.T("Repaired");
                DoneText.Text = Loc.F("RepairedText", _target);
                break;
            default:
                DoneTitle.Text = Loc.T("Installed");
                DoneText.Text = Loc.F(DesktopCheck.IsChecked == true ? "InstalledToDesktop" : "InstalledTo", _target);
                break;
        }
        if (_error == null && DriverText() is { } driver) DoneText.Text += "\n" + driver;
    }

    private string? DriverText()
    {
        if (_driver is not var (result, code)) return null;
        if (_mode == SetupMode.Uninstall) return result switch
        {
            DriverResult.Ok => Loc.T("DriverRemoved"),
            DriverResult.RestartNeeded => Loc.T("DriverRemoveRestart"),
            DriverResult.Cancelled => Loc.T("DriverKept"),
            _ => Loc.F("DriverRemoveFailed", code),
        };
        return result switch
        {
            DriverResult.Ok => Loc.T("DriverInstalled"),
            DriverResult.RestartNeeded => Loc.T("DriverRestart"),
            DriverResult.Cancelled => Loc.T("DriverCancelled"),
            DriverResult.SetupMissing => Loc.T("DriverSetupMissing"),
            _ => Loc.F("DriverFailed", code),
        };
    }

    private void AnimateMark(bool ok)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        DoneRing.BeginAnimation(Shape_DashOffset, new DoubleAnimation(93, 0, TimeSpan.FromMilliseconds(650)) { EasingFunction = ease });
        var mark = ok ? DoneCheck : DoneCross;
        double len = ok ? 16 : 12;
        mark.BeginAnimation(Shape_DashOffset, new DoubleAnimation(len, 0, TimeSpan.FromMilliseconds(420))
            { BeginTime = TimeSpan.FromMilliseconds(450), EasingFunction = ease });
    }

    private static readonly DependencyProperty Shape_DashOffset = System.Windows.Shapes.Shape.StrokeDashOffsetProperty;

    // ---------- pages ----------

    private FrameworkElement? _current;

    private void ShowPage(FrameworkElement page, bool animate = true)
    {
        foreach (var p in new FrameworkElement[] { InstallPage, MaintainPage, ProgressPage, DonePage })
            if (p != page) p.Visibility = Visibility.Collapsed;
        page.Visibility = Visibility.Visible;
        _current = page;
        if (!animate) return;

        var dur = TimeSpan.FromMilliseconds(380);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var shift = new TranslateTransform(24, 0);
        page.RenderTransform = shift;
        shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(24, 0, dur) { EasingFunction = ease });
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
    }

    // ---------- chrome ----------

    private void Frame_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not TextBox) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy) Close();
    }

    private void Launch_Click(object sender, RoutedEventArgs e)
    {
        InstallerCore.Launch(_target);
        Close();
    }

    private async void InstallDriver_Click(object sender, RoutedEventArgs e)
    {
        DoneDriverButton.IsEnabled = false;
        _driver = await InstallerCore.InstallDriverAsync(_target);
        DoneDriverButton.IsEnabled = true;
        SetResultTexts();
        UpdateDriverButton();
    }
}
