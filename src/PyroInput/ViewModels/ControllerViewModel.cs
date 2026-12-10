using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PyroInput.Core;
using PyroInput.Hid;

namespace PyroInput.ViewModels;

/// <summary>A ComboBox entry whose label follows the UI language.</summary>
public sealed class Option<T> : ObservableObject
{
    private readonly Func<string> _label;

    public Option(T value, Func<string> label)
    {
        Value = value;
        _label = label;
        Loc.Changed += () => OnPropertyChanged(nameof(Label));
    }

    /// <param name="key">A <see cref="Strings"/> key.</param>
    public Option(T value, string key) : this(value, () => Loc.T(key)) { }

    public T Value { get; }
    public string Label => _label();
    public override string ToString() => Label; // shown in the closed ComboBox
}

public sealed partial class ButtonRowViewModel : ObservableObject
{
    private readonly Profile profile;

    public ButtonRowViewModel(Profile profile, SteamButtons source, ControllerFamily family)
    {
        this.profile = profile;
        Source = source;
        _family = family;
        Loc.Changed += () => OnPropertyChanged(nameof(Name));
    }

    private readonly ControllerFamily _family;
    public SteamButtons Source { get; }
    public string Name => InputNames.Of(Source, _family);

    public XboxTarget Target
    {
        get => profile.GetBinding(Source);
        set { if (profile.GetBinding(Source) != value) { profile.SetBinding(Source, value); OnPropertyChanged(); } }
    }

    [ObservableProperty] public partial bool IsPressed { get; set; }

    public void Refresh() => OnPropertyChanged(nameof(Target));
}

public sealed partial class AnalogRowViewModel : ObservableObject
{
    private readonly Profile profile;
    private readonly string _nameKey, _hintKey;

    public AnalogRowViewModel(Profile profile, AnalogSource source, string nameKey, string hintKey)
    {
        this.profile = profile;
        Source = source;
        _nameKey = nameKey;
        _hintKey = hintKey;
        Loc.Changed += () => { OnPropertyChanged(nameof(Name)); OnPropertyChanged(nameof(Hint)); };
    }

    public AnalogSource Source { get; }
    public string NameKey => _nameKey;
    public string Name => Loc.T(_nameKey);
    public string Hint => Loc.T(_hintKey);

    public StickTarget Target
    {
        get => profile.GetStick(Source);
        set { if (profile.GetStick(Source) != value) { profile.SetStick(Source, value); OnPropertyChanged(); } }
    }

    public void Refresh() => OnPropertyChanged(nameof(Target));
}

public sealed partial class TriggerRowViewModel : ObservableObject
{
    private readonly Profile profile;
    private readonly int side;

    public TriggerRowViewModel(Profile profile, int side)
    {
        this.profile = profile;
        this.side = side;
        Loc.Changed += () => OnPropertyChanged(nameof(Name));
    }

    public string Name => Loc.T(side == 0 ? "LeftTrigger" : "RightTrigger");

    public TriggerTarget Target
    {
        get => profile.GetTrigger(side);
        set { if (profile.GetTrigger(side) != value) { profile.SetTrigger(side, value); OnPropertyChanged(); } }
    }

    public void Refresh() => OnPropertyChanged(nameof(Target));
}

public sealed partial class ControllerViewModel : ObservableObject
{
    private long _lastPackets;
    private readonly Stopwatch _rateClock = Stopwatch.StartNew();

    public ControllerSession Session { get; }
    public Profile Profile => Session.Profile;
    public SteamEndpoint Endpoint => Session.Endpoint;

    public ObservableCollection<ButtonRowViewModel> Buttons { get; } = [];
    public ObservableCollection<AnalogRowViewModel> Analogs { get; } = [];
    public ObservableCollection<TriggerRowViewModel> Triggers { get; } = [];

    public static IReadOnlyList<Option<XboxTarget>> XboxTargets { get; } =
        [.. Enum.GetValues<XboxTarget>().Select(t => new Option<XboxTarget>(t, () => InputNames.Of(t)))];

    public static IReadOnlyList<Option<StickTarget>> StickTargets { get; } =
    [
        new(StickTarget.None, "Unbound"),
        new(StickTarget.LeftStick, "LeftStick"),
        new(StickTarget.RightStick, "RightStick"),
        new(StickTarget.Dpad, "Dpad8"),
    ];

    public static IReadOnlyList<Option<TriggerTarget>> TriggerTargets { get; } =
    [
        new(TriggerTarget.None, "Unbound"),
        new(TriggerTarget.LeftTrigger, "LeftTriggerLt"),
        new(TriggerTarget.RightTrigger, "RightTriggerRt"),
    ];

    public static IReadOnlyList<Option<TriggerMode>> TriggerModes { get; } =
    [
        new(TriggerMode.Analog, "ModeAnalog"),
        new(TriggerMode.HairTrigger, "ModeHair"),
    ];

    public IReadOnlyList<Option<AnalogSource>> SensitivitySources { get; }

    public ControllerViewModel(ControllerSession session)
    {
        Session = session;
        var fam = Endpoint.Family;
        foreach (var b in InputNames.ButtonsFor(fam))
            Buttons.Add(new ButtonRowViewModel(Profile, b, fam));

        if (fam == ControllerFamily.Triton)
        {
            Analogs.Add(new AnalogRowViewModel(Profile, AnalogSource.LeftStick, "LeftStick", "Thumbstick"));
            Analogs.Add(new AnalogRowViewModel(Profile, AnalogSource.RightStick, "RightStick", "Thumbstick"));
        }
        else
        {
            Analogs.Add(new AnalogRowViewModel(Profile, AnalogSource.LeftStick, "Thumbstick", "OnlyStick"));
        }
        Analogs.Add(new AnalogRowViewModel(Profile, AnalogSource.LeftPad, "LeftTrackpad", "AbsoluteWhileTouched"));
        Analogs.Add(new AnalogRowViewModel(Profile, AnalogSource.RightPad, "RightTrackpad", "AbsoluteWhileTouched"));
        Triggers.Add(new TriggerRowViewModel(Profile, 0));
        Triggers.Add(new TriggerRowViewModel(Profile, 1));

        SensitivitySources = [.. Analogs.Select(a => new Option<AnalogSource>(a.Source, a.NameKey))];
        SelectedSource = AnalogSource.LeftStick;
        SelectedSettings = Profile.SettingsFor(SelectedSource);

        Session.StatusChanged += _ => System.Windows.Application.Current?.Dispatcher.BeginInvoke(RefreshStatus);
        Profile.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Profile.Nickname)) OnPropertyChanged(nameof(DisplayName));
        };
        Loc.Changed += () =>
        {
            RefreshStatus();
            OnPropertyChanged(nameof(ConnectionText));
            OnPropertyChanged(nameof(DeviceInfo));
        };
        RefreshStatus();
    }

    // ---------- identity / status ----------

    public string Model => Endpoint.Family == ControllerFamily.Triton ? "Steam Controller (2026)" : "Steam Controller";

    public string DisplayName => string.IsNullOrWhiteSpace(Profile.Nickname) ? Model : Profile.Nickname;

    public string ConnectionText => Endpoint.Connection switch
    {
        ConnectionKind.Usb => Loc.T("UsbCable"),
        ConnectionKind.Bluetooth => Loc.T("Bluetooth"),
        _ => Loc.F("ReceiverSlot", Endpoint.Family == ControllerFamily.Original ? Endpoint.Interface : Endpoint.Interface - 1),
    };

    public string DeviceInfo =>
        $"VID 28DE · PID {Endpoint.ProductId:X4} · {Loc.T("Interface")} {(Endpoint.Interface < 0 ? "-" : Endpoint.Interface.ToString())}" +
        (string.IsNullOrEmpty(Endpoint.Serial) ? "" : $" · S/N {Endpoint.Serial}");

    public string DevicePath => Endpoint.Path;
    public string ProfileKey => Endpoint.Key;
    public ControllerFamily Family => Endpoint.Family;
    public bool IsTriton => Endpoint.Family == ControllerFamily.Triton;
    public bool IsOriginal => !IsTriton;

    [ObservableProperty] public partial bool IsConnected { get; set; }
    [ObservableProperty] public partial bool IsEmulating { get; set; }
    [ObservableProperty] public partial string VirtualText { get; set; } = "";
    [ObservableProperty] public partial string BatteryText { get; set; } = "";
    [ObservableProperty] public partial string BatteryTip { get; set; } = "";
    [ObservableProperty] public partial bool IsCharging { get; set; }
    [ObservableProperty] public partial string RateText { get; set; } = "";

    private bool _slotPending;

    private void RefreshStatus()
    {
        IsConnected = Session.IsConnected;
        IsEmulating = Session.IsEmulating;
        int slot = Session.XInputSlot;
        _slotPending = Session.IsEmulating && slot < 0;
        VirtualText = !Session.IsEmulating
            ? Loc.T(Profile.EmulationEnabled ? "VirtualUnavailable" : "NotEmulating")
            : slot >= 0 ? Loc.F("VirtualPlayer", slot + 1) : Loc.T("VirtualConnecting");
    }

    // ---------- live state (updated by the UI timer) ----------

    [ObservableProperty] public partial double LeftStickX { get; set; }
    [ObservableProperty] public partial double LeftStickY { get; set; }
    [ObservableProperty] public partial double RightStickX { get; set; }
    [ObservableProperty] public partial double RightStickY { get; set; }
    [ObservableProperty] public partial double LeftPadX { get; set; }
    [ObservableProperty] public partial double LeftPadY { get; set; }
    [ObservableProperty] public partial double RightPadX { get; set; }
    [ObservableProperty] public partial double RightPadY { get; set; }
    [ObservableProperty] public partial bool LeftPadTouched { get; set; }
    [ObservableProperty] public partial bool RightPadTouched { get; set; }
    [ObservableProperty] public partial double LeftTrigger { get; set; }
    [ObservableProperty] public partial double RightTrigger { get; set; }
    [ObservableProperty] public partial SteamButtons PressedButtons { get; set; }

    [ObservableProperty] public partial double OutLeftX { get; set; }
    [ObservableProperty] public partial double OutLeftY { get; set; }
    [ObservableProperty] public partial double OutRightX { get; set; }
    [ObservableProperty] public partial double OutRightY { get; set; }
    [ObservableProperty] public partial double OutLeftTrigger { get; set; }
    [ObservableProperty] public partial double OutRightTrigger { get; set; }
    [ObservableProperty] public partial string OutButtonsText { get; set; } = "";

    // ---------- sensitivity tab: the selected analog source ----------
    [ObservableProperty] public partial AnalogSource SelectedSource { get; set; }
    [ObservableProperty] public partial StickSettings? SelectedSettings { get; set; }
    [ObservableProperty] public partial double SelX { get; set; }
    [ObservableProperty] public partial double SelY { get; set; }
    [ObservableProperty] public partial double SelOutX { get; set; }
    [ObservableProperty] public partial double SelOutY { get; set; }
    [ObservableProperty] public partial double SelMagnitude { get; set; }

    partial void OnSelectedSourceChanged(AnalogSource value) => SelectedSettings = Profile.SettingsFor(value);

    public void Tick(bool detailed)
    {
        if (Session.IsConnected != IsConnected || Session.IsEmulating != IsEmulating) RefreshStatus();
        else if (IsEmulating && _slotPending) RefreshStatus();

        int bat = Endpoint.Battery;
        var charge = bat >= 0 ? Endpoint.Charge : ChargeState.Unknown;
        IsCharging = charge is ChargeState.Charging or ChargeState.Charged;
        BatteryText = bat < 0 ? "" : IsCharging ? $"{bat}% ⚡" : $"{bat}%";
        BatteryTip = charge switch
        {
            ChargeState.Charging => Loc.T("BatteryCharging"),
            ChargeState.Charged => Loc.T("BatteryCharged"),
            _ => "",
        };

        if (_rateClock.ElapsedMilliseconds >= 1000)
        {
            long now = Session.PacketCount;
            RateText = IsConnected ? $"{(now - _lastPackets) * 1000 / _rateClock.ElapsedMilliseconds} Hz" : "";
            _lastPackets = now;
            _rateClock.Restart();
        }

        if (!detailed) return;
        var (raw, o) = Session.Snapshot();
        LeftStickX = raw.LeftStickX; LeftStickY = raw.LeftStickY;
        RightStickX = raw.RightStickX; RightStickY = raw.RightStickY;
        LeftPadX = raw.LeftPadX; LeftPadY = raw.LeftPadY;
        RightPadX = raw.RightPadX; RightPadY = raw.RightPadY;
        LeftPadTouched = raw.Has(SteamButtons.LeftPadTouch);
        RightPadTouched = raw.Has(SteamButtons.RightPadTouch);
        LeftTrigger = raw.LeftTrigger; RightTrigger = raw.RightTrigger;
        PressedButtons = raw.Buttons;
        OutLeftX = o.LeftX; OutLeftY = o.LeftY; OutRightX = o.RightX; OutRightY = o.RightY;
        OutLeftTrigger = o.LeftTrigger; OutRightTrigger = o.RightTrigger;
        OutButtonsText = o.Buttons == XboxButtons.None ? "-" : o.Buttons.ToString().Replace(",", " ");

        foreach (var row in Buttons) row.IsPressed = raw.Has(row.Source);

        var (sx, sy) = SelectedSource switch
        {
            AnalogSource.LeftStick => (raw.LeftStickX, raw.LeftStickY),
            AnalogSource.RightStick => (raw.RightStickX, raw.RightStickY),
            AnalogSource.LeftPad => (raw.LeftPadX, raw.LeftPadY),
            _ => (raw.RightPadX, raw.RightPadY),
        };
        var shaped = Profile.SettingsFor(SelectedSource).Apply(sx, sy);
        SelX = sx; SelY = sy; SelOutX = shaped.X; SelOutY = shaped.Y;
        SelMagnitude = Math.Min(1, Math.Sqrt(sx * sx + sy * sy));
    }

    // ---------- commands ----------

    [RelayCommand]
    private void Identify() => Endpoint.Identify(AppSettings.Current.IdentifyMode == IdentifyMode.VibrationAndSound);

    [RelayCommand]
    private async Task TestRumble()
    {
        float k = (float)Profile.RumbleStrength;
        Endpoint.SetRumble(k, 0); await Task.Delay(400);
        Endpoint.SetRumble(0, k); await Task.Delay(400);
        Endpoint.SetRumble(0, 0);
    }

    [RelayCommand]
    private void ResetBindings()
    {
        Profile.ResetBindings(Endpoint.Family);
        foreach (var r in Buttons) r.Refresh();
        foreach (var r in Analogs) r.Refresh();
        foreach (var r in Triggers) r.Refresh();
    }

    [RelayCommand]
    private void ResetSensitivity()
    {
        var d = Profile.CreateDefault(Endpoint.Family);
        Profile.LeftStick.CopyFrom(d.LeftStick); Profile.RightStick.CopyFrom(d.RightStick);
        Profile.LeftPad.CopyFrom(d.LeftPad); Profile.RightPad.CopyFrom(d.RightPad);
        Profile.LeftTrigger.CopyFrom(d.LeftTrigger); Profile.RightTrigger.CopyFrom(d.RightTrigger);
        Profile.RumbleStrength = d.RumbleStrength;
    }

    [RelayCommand]
    private void ToggleEmulation() => Profile.EmulationEnabled = !Profile.EmulationEnabled;
}
