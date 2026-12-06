using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PyroInput.Core;

/// <summary>Response shaping for a stick or a trackpad used as a stick.</summary>
public sealed partial class StickSettings : ObservableObject
{
    /// <summary>Inner radial deadzone, 0..0.5.</summary>
    [ObservableProperty] public partial double Deadzone { get; set; } = 0.08;
    /// <summary>Deflection (0.5..1) at which output reaches 100%.</summary>
    [ObservableProperty] public partial double OuterLimit { get; set; } = 0.95;
    /// <summary>Response exponent: &lt;1 snappier, &gt;1 finer aim near center.</summary>
    [ObservableProperty] public partial double Curve { get; set; } = 1.0;
    /// <summary>Output multiplier.</summary>
    [ObservableProperty] public partial double Sensitivity { get; set; } = 1.0;
    [ObservableProperty] public partial bool InvertX { get; set; }
    [ObservableProperty] public partial bool InvertY { get; set; }

    /// <summary>Maps an input magnitude (0..1) to an output magnitude (0..1).</summary>
    public double Response(double m)
    {
        double dz = Math.Clamp(Deadzone, 0, 0.9);
        double outer = Math.Max(dz + 0.01, Math.Clamp(OuterLimit, 0.1, 1));
        if (m <= dz) return 0;
        double t = Math.Clamp((m - dz) / (outer - dz), 0, 1);
        return Math.Clamp(Math.Pow(t, Math.Clamp(Curve, 0.2, 5)) * Sensitivity, 0, 1);
    }

    public Vector2 Apply(float x, float y)
    {
        double m = Math.Sqrt(x * x + y * y);
        if (m < 1e-6) return Vector2.Zero;
        double scale = Response(Math.Min(m, 1)) / m;
        float ox = (float)(x * scale), oy = (float)(y * scale);
        if (InvertX) ox = -ox;
        if (InvertY) oy = -oy;
        return new Vector2(ox, oy);
    }

    public void CopyFrom(StickSettings o)
    {
        Deadzone = o.Deadzone; OuterLimit = o.OuterLimit; Curve = o.Curve;
        Sensitivity = o.Sensitivity; InvertX = o.InvertX; InvertY = o.InvertY;
    }
}

/// <summary>Response shaping for an analog trigger.</summary>
public sealed partial class TriggerSettings : ObservableObject
{
    [ObservableProperty] public partial double Deadzone { get; set; } = 0.03;
    /// <summary>Pull (0.2..1) at which output reaches 100%, which shortens the throw.</summary>
    [ObservableProperty] public partial double MaxRange { get; set; } = 1.0;
    [ObservableProperty] public partial double Curve { get; set; } = 1.0;
    [ObservableProperty] public partial TriggerMode Mode { get; set; } = TriggerMode.Analog;
    /// <summary>Hair-trigger actuation point (0.01..0.9).</summary>
    [ObservableProperty] public partial double HairThreshold { get; set; } = 0.12;

    public double Response(double v)
    {
        if (Mode == TriggerMode.HairTrigger) return v >= HairThreshold ? 1 : 0;
        double dz = Math.Clamp(Deadzone, 0, 0.9);
        double max = Math.Max(dz + 0.01, Math.Clamp(MaxRange, 0.1, 1));
        if (v <= dz) return 0;
        return Math.Pow(Math.Clamp((v - dz) / (max - dz), 0, 1), Math.Clamp(Curve, 0.2, 5));
    }

    public void CopyFrom(TriggerSettings o)
    {
        Deadzone = o.Deadzone; MaxRange = o.MaxRange; Curve = o.Curve; Mode = o.Mode; HairThreshold = o.HairThreshold;
    }
}

/// <summary>Per-controller configuration. Read from the HID thread, written from the UI thread.</summary>
public sealed partial class Profile : ObservableObject
{
    private readonly XboxTarget[] _buttons = new XboxTarget[64];
    private readonly StickTarget[] _sticks = new StickTarget[4];
    private readonly TriggerTarget[] _triggers = new TriggerTarget[2];

    [ObservableProperty] public partial bool EmulationEnabled { get; set; } = true;
    [ObservableProperty] public partial double RumbleStrength { get; set; } = 1.0;
    [ObservableProperty] public partial bool PadDpadRequiresClick { get; set; } = true;
    [ObservableProperty] public partial bool RestoreLizardOnExit { get; set; } = true;
    [ObservableProperty] public partial string Nickname { get; set; } = "";

    public StickSettings LeftStick { get; set; } = new();
    public StickSettings RightStick { get; set; } = new();
    public StickSettings LeftPad { get; set; } = new() { Deadzone = 0.04, OuterLimit = 0.85 };
    public StickSettings RightPad { get; set; } = new() { Deadzone = 0.04, OuterLimit = 0.85 };
    public TriggerSettings LeftTrigger { get; set; } = new();
    public TriggerSettings RightTrigger { get; set; } = new();

    /// <summary>Raised when any binding changes (bindings are not observable properties).</summary>
    public event Action? BindingsChanged;

    public XboxTarget GetBinding(SteamButtons b) => _buttons[Bit(b)];
    public void SetBinding(SteamButtons b, XboxTarget t) { _buttons[Bit(b)] = t; BindingsChanged?.Invoke(); }
    public StickTarget GetStick(AnalogSource s) => _sticks[(int)s];
    public void SetStick(AnalogSource s, StickTarget t) { _sticks[(int)s] = t; BindingsChanged?.Invoke(); }
    public TriggerTarget GetTrigger(int side) => _triggers[side];
    public void SetTrigger(int side, TriggerTarget t) { _triggers[side] = t; BindingsChanged?.Invoke(); }

    public StickSettings SettingsFor(AnalogSource s) => s switch
    {
        AnalogSource.LeftStick => LeftStick,
        AnalogSource.RightStick => RightStick,
        AnalogSource.LeftPad => LeftPad,
        _ => RightPad,
    };

    internal static int Bit(SteamButtons b) => BitOperations.TrailingZeroCount((ulong)b);

    public static Profile CreateDefault(ControllerFamily family)
    {
        var p = new Profile();
        p.ResetBindings(family);
        if (family == ControllerFamily.Original)
        {
            // The right pad stands in for the missing right stick; give it a bit more reach.
            p.RightPad.Sensitivity = 1.25;
        }
        return p;
    }

    public void ResetBindings(ControllerFamily family)
    {
        Array.Clear(_buttons);
        Set(SteamButtons.A, XboxTarget.A); Set(SteamButtons.B, XboxTarget.B);
        Set(SteamButtons.X, XboxTarget.X); Set(SteamButtons.Y, XboxTarget.Y);
        Set(SteamButtons.LeftBumper, XboxTarget.LB); Set(SteamButtons.RightBumper, XboxTarget.RB);
        Set(SteamButtons.View, XboxTarget.Back); Set(SteamButtons.Menu, XboxTarget.Start);
        Set(SteamButtons.Steam, XboxTarget.Guide);
        Set(SteamButtons.LeftStickClick, XboxTarget.LS);
        Set(SteamButtons.DpadUp, XboxTarget.DpadUp); Set(SteamButtons.DpadDown, XboxTarget.DpadDown);
        Set(SteamButtons.DpadLeft, XboxTarget.DpadLeft); Set(SteamButtons.DpadRight, XboxTarget.DpadRight);

        _sticks[(int)AnalogSource.LeftStick] = StickTarget.LeftStick;
        _triggers[0] = TriggerTarget.LeftTrigger;
        _triggers[1] = TriggerTarget.RightTrigger;

        if (family == ControllerFamily.Original)
        {
            // No right stick: right pad becomes the right stick, its click is R3.
            Set(SteamButtons.RightPadClick, XboxTarget.RS);
            Set(SteamButtons.L4, XboxTarget.None);
            Set(SteamButtons.R4, XboxTarget.None);
            _sticks[(int)AnalogSource.RightStick] = StickTarget.None;
            _sticks[(int)AnalogSource.RightPad] = StickTarget.RightStick;
            _sticks[(int)AnalogSource.LeftPad] = StickTarget.None; // its clicks already arrive as D-pad
        }
        else
        {
            Set(SteamButtons.RightStickClick, XboxTarget.RS);
            _sticks[(int)AnalogSource.RightStick] = StickTarget.RightStick;
            _sticks[(int)AnalogSource.LeftPad] = StickTarget.None;
            _sticks[(int)AnalogSource.RightPad] = StickTarget.None;
        }
        BindingsChanged?.Invoke();

        void Set(SteamButtons b, XboxTarget t) => _buttons[Bit(b)] = t;
    }

    // ---------- persistence ----------

    private sealed class Dto
    {
        public bool EmulationEnabled { get; set; } = true;
        public double RumbleStrength { get; set; } = 1;
        public bool PadDpadRequiresClick { get; set; } = true;
        public bool RestoreLizardOnExit { get; set; } = true;
        public string Nickname { get; set; } = "";
        public Dictionary<string, XboxTarget> Buttons { get; set; } = [];
        public Dictionary<string, StickTarget> Sticks { get; set; } = [];
        public TriggerTarget[] Triggers { get; set; } = [];
        public StickSettings LeftStick { get; set; } = new();
        public StickSettings RightStick { get; set; } = new();
        public StickSettings LeftPad { get; set; } = new();
        public StickSettings RightPad { get; set; } = new();
        public TriggerSettings LeftTrigger { get; set; } = new();
        public TriggerSettings RightTrigger { get; set; } = new();
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson()
    {
        var dto = new Dto
        {
            EmulationEnabled = EmulationEnabled, RumbleStrength = RumbleStrength,
            PadDpadRequiresClick = PadDpadRequiresClick, RestoreLizardOnExit = RestoreLizardOnExit, Nickname = Nickname,
            Triggers = [.. _triggers],
            LeftStick = LeftStick, RightStick = RightStick, LeftPad = LeftPad, RightPad = RightPad,
            LeftTrigger = LeftTrigger, RightTrigger = RightTrigger,
        };
        foreach (SteamButtons b in Enum.GetValues<SteamButtons>())
            if (b != SteamButtons.None) dto.Buttons[b.ToString()] = _buttons[Bit(b)];
        foreach (AnalogSource s in Enum.GetValues<AnalogSource>())
            dto.Sticks[s.ToString()] = _sticks[(int)s];
        return JsonSerializer.Serialize(dto, JsonOptions);
    }

    public static Profile FromJson(string json, ControllerFamily family)
    {
        var p = CreateDefault(family);
        var dto = JsonSerializer.Deserialize<Dto>(json, JsonOptions);
        if (dto == null) return p;
        p.EmulationEnabled = dto.EmulationEnabled;
        p.RumbleStrength = dto.RumbleStrength;
        p.PadDpadRequiresClick = dto.PadDpadRequiresClick;
        p.RestoreLizardOnExit = dto.RestoreLizardOnExit;
        p.Nickname = dto.Nickname ?? "";
        foreach (var (k, v) in dto.Buttons)
            if (Enum.TryParse<SteamButtons>(k, out var b) && b != SteamButtons.None) p._buttons[Bit(b)] = v;
        foreach (var (k, v) in dto.Sticks)
            if (Enum.TryParse<AnalogSource>(k, out var s)) p._sticks[(int)s] = v;
        for (int i = 0; i < Math.Min(2, dto.Triggers.Length); i++) p._triggers[i] = dto.Triggers[i];
        p.LeftStick.CopyFrom(dto.LeftStick); p.RightStick.CopyFrom(dto.RightStick);
        p.LeftPad.CopyFrom(dto.LeftPad); p.RightPad.CopyFrom(dto.RightPad);
        p.LeftTrigger.CopyFrom(dto.LeftTrigger); p.RightTrigger.CopyFrom(dto.RightTrigger);
        return p;
    }
}

public static class ProfileStore
{
    public static string Folder { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PyroByte", "PyroInput", "profiles");

    private static string PathFor(string key) =>
        System.IO.Path.Combine(Folder, string.Concat(key.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_')) + ".json");

    public static Profile Load(string key, ControllerFamily family)
    {
        try
        {
            var path = PathFor(key);
            if (File.Exists(path)) return Profile.FromJson(File.ReadAllText(path), family);
        }
        catch { /* corrupt profile: fall back to defaults */ }
        var p = Profile.CreateDefault(family);
        p.EmulationEnabled = AppSettings.Current.EmulateNewControllers;
        return p;
    }

    public static void Save(string key, Profile p)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(PathFor(key), p.ToJson());
        }
        catch { /* non-fatal */ }
    }
}
