using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PyroInput.Core;

namespace PyroInput.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ControllerManager _manager;
    private readonly VirtualBus _bus;
    private readonly List<ControllerViewModel> _all = [];
    private readonly Stopwatch _steamCheck = Stopwatch.StartNew();
    private bool _firstTick = true;

    /// <summary>Controllers that are actually connected (empty receiver slots are hidden).</summary>
    public ObservableCollection<ControllerViewModel> Controllers { get; } = [];

    /// <summary>Raised when a controller connects / disconnects (UI thread). Not raised for the initial scan.</summary>
    public event Action<ControllerViewModel>? ControllerShown;
    public event Action<ControllerViewModel>? ControllerHidden;

    [ObservableProperty] public partial ControllerViewModel? Selected { get; set; }
    [ObservableProperty] public partial bool BusAvailable { get; set; }
    [ObservableProperty] public partial string BusStatus { get; set; } = "";
    [ObservableProperty] public partial bool SteamRunning { get; set; }
    [ObservableProperty] public partial string ListeningText { get; set; } = Loc.T("Scanning");
    [ObservableProperty] public partial bool ShowSettings { get; set; }
    /// <summary>The "update in the app or download it" choice is open.</summary>
    [ObservableProperty] public partial bool ShowUpdatePrompt { get; set; }

    public AppSettings Settings => AppSettings.Current;

    public static IReadOnlyList<Option<CloseBehavior>> CloseBehaviors { get; } =
    [
        new(CloseBehavior.MinimizeToTray, "CloseMinimize"),
        new(CloseBehavior.Quit, "CloseQuit"),
    ];

    /// <summary>Language names are shown in their own language.</summary>
    public static IReadOnlyList<Option<string>> Languages { get; } =
    [
        new("", "LanguageSystem"),
        new("en", () => "English"),
        new("ru", () => "Русский"),
    ];

    public string Version => Updater.CurrentVersionText;
    public Updater Updates => Updater.Instance;

    public bool HasControllers => Controllers.Count > 0;
    public bool HasSelection => Selected != null;
    public bool ShowController => HasSelection && !ShowSettings;
    public bool ShowEmpty => !HasSelection && !ShowSettings;

    public MainViewModel()
    {
        _bus = VirtualBus.Open();
        BusAvailable = _bus.IsAvailable;
        BusStatus = _bus.Status;
        Loc.Changed += () => BusStatus = _bus.Status;

        _manager = new ControllerManager(_bus);
        _manager.SessionAdded += s => Application.Current.Dispatcher.BeginInvoke(() => _all.Add(new ControllerViewModel(s)));
        _manager.SessionRemoved += s => Application.Current.Dispatcher.BeginInvoke(() =>
        {
            var vm = _all.FirstOrDefault(v => v.Session == s);
            if (vm == null) return;
            _all.Remove(vm);
            if (Controllers.Remove(vm)) ControllerHidden?.Invoke(vm);
            if (Selected == vm) Selected = Controllers.FirstOrDefault();
        });
        Controllers.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasControllers));
        _manager.Start();
        CheckSteam();
        // Give the initial scan a moment so already-connected controllers don't pop notifications.
        _ = Task.Delay(2500).ContinueWith(_ => _firstTick = false);
    }

    partial void OnSelectedChanged(ControllerViewModel? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(ShowController));
        OnPropertyChanged(nameof(ShowEmpty));
    }

    partial void OnShowSettingsChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowController));
        OnPropertyChanged(nameof(ShowEmpty));
    }

    /// <summary>Called ~60 times per second from the UI thread.</summary>
    public void Tick(bool visible)
    {
        foreach (var vm in _all)
        {
            bool shown = Controllers.Contains(vm);
            if (vm.Session.IsConnected && !shown)
            {
                Controllers.Add(vm);
                if (!_firstTick) ControllerShown?.Invoke(vm);
            }
            else if (!vm.Session.IsConnected && shown)
            {
                Controllers.Remove(vm);
                if (Selected == vm) Selected = null;
                ControllerHidden?.Invoke(vm);
            }
        }
        Selected ??= Controllers.FirstOrDefault();

        // Hidden in the tray: keep status fresh but skip the per-frame visuals.
        foreach (var vm in Controllers) vm.Tick(detailed: visible && !ShowSettings && vm == Selected);

        int listening = _all.Count;
        ListeningText = listening == 0
            ? Loc.T("NoneFound")
            : Loc.F(listening == 1 ? "ListeningOne" : "ListeningMany", Controllers.Count, listening);

        if (_steamCheck.ElapsedMilliseconds > 3000) { _steamCheck.Restart(); CheckSteam(); }
    }

    private void CheckSteam()
    {
        try { SteamRunning = Process.GetProcessesByName("steam").Length > 0; }
        catch { SteamRunning = false; }
    }

    [RelayCommand]
    private void ToggleSettings() => ShowSettings = !ShowSettings;

    [RelayCommand]
    private static async Task CheckForUpdates() => await Updater.Instance.CheckAsync();

    [RelayCommand]
    private void PromptUpdate() => ShowUpdatePrompt = Updater.Instance.HasUpdate;

    [RelayCommand]
    private void CancelUpdate() => ShowUpdatePrompt = false;

    /// <param name="mode">"Automatic" or "Manual", from the prompt's buttons.</param>
    [RelayCommand]
    private async Task ApplyUpdate(string? mode)
    {
        ShowUpdatePrompt = false;
        await Updater.Instance.ApplyAsync(Enum.TryParse<UpdateMode>(mode, out var m) ? m : UpdateMode.Manual);
    }

    [RelayCommand]
    private static void OpenReleaseNotes()
    {
        if (Updater.Instance.Available is { } u) Open(u.PageUrl);
    }

    [RelayCommand]
    private static void GetDriver() => Open("https://github.com/nefarius/ViGEmBus/releases/latest");

    [RelayCommand]
    private static void OpenProfiles()
    {
        Directory.CreateDirectory(ProfileStore.Folder);
        Open(ProfileStore.Folder);
    }

    [RelayCommand]
    private static void OpenDataFolder()
    {
        Directory.CreateDirectory(AppSettings.Folder);
        Open(AppSettings.Folder);
    }

    [RelayCommand]
    private void EmulateAll(string? enable)
    {
        bool on = bool.TryParse(enable, out var b) && b;
        foreach (var vm in Controllers) vm.Profile.EmulationEnabled = on;
    }

    private static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }

    public void Dispose() => _manager.Dispose();
}
