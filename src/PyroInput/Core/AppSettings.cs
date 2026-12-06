using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Win32;

namespace PyroInput.Core;

public enum CloseBehavior { MinimizeToTray, Quit }

/// <summary>What the Identify button does to the controller.</summary>
public enum IdentifyMode { Vibration, VibrationAndSound }

/// <summary>App-wide preferences, saved to %AppData%\PyroByte\PyroInput\settings.json.</summary>
public sealed partial class AppSettings : ObservableObject
{
    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PyroByte", "PyroInput");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "PyroInput";

    // Must be declared before Current: static initializers run in order, and Load() needs it.
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static AppSettings Current { get; } = Load();

    /// <summary>What the window's close button does.</summary>
    [ObservableProperty] public partial CloseBehavior CloseBehavior { get; set; } = CloseBehavior.MinimizeToTray;
    /// <summary>When started with Windows, stay hidden in the tray.</summary>
    [ObservableProperty] public partial bool StartHiddenWithWindows { get; set; } = true;
    /// <summary>Look for a new release on GitHub every time the app starts.</summary>
    [ObservableProperty] public partial bool CheckUpdatesOnLaunch { get; set; } = true;
    /// <summary>New controllers (no saved profile yet) start emulating right away.</summary>
    [ObservableProperty] public partial bool EmulateNewControllers { get; set; } = true;
    /// <summary>Identify only buzzes, or also plays a chime through the haptic actuators.</summary>
    [ObservableProperty] public partial IdentifyMode IdentifyMode { get; set; } = IdentifyMode.Vibration;
    /// <summary>Tray notification when a controller connects or disconnects.</summary>
    [ObservableProperty] public partial bool NotifyOnConnect { get; set; } = true;
    /// <summary>Pop up a warning when the right stick also moves the mouse (Steam's desktop layout).</summary>
    [ObservableProperty] public partial bool WarnDesktopInput { get; set; } = true;
    /// <summary>UI language: "" follows Windows, otherwise "en" or "ru".</summary>
    [ObservableProperty] public partial string Language { get; set; } = "";
    /// <summary>Set once the "still running in the tray" hint has been shown.</summary>
    [ObservableProperty] public partial bool TrayHintShown { get; set; }

    /// <summary>Stored in the registry (HKCU Run), not in the JSON file.</summary>
    [JsonIgnore]
    public bool StartWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string s && s.Contains(Environment.ProcessPath ?? "\0", StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\" --autostart");
            else key.DeleteValue(RunValue, false);
            OnPropertyChanged();
        }
    }

    private static AppSettings Load()
    {
        AppSettings s;
        try { s = File.Exists(FilePath) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new() : new(); }
        catch { s = new(); }
        s.PropertyChanged += (_, e) => { if (e.PropertyName != nameof(StartWithWindows)) s.Save(); };
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch { /* non-fatal */ }
    }
}
