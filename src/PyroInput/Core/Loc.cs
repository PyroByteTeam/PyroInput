using System.ComponentModel;
using System.Globalization;

namespace PyroInput.Core;

/// <summary>
/// UI language. Strings live in <see cref="Strings"/> (code, not .resx, so single-file publish keeps them).
/// XAML binds through <c>{v:Tr Key}</c>, which updates live when the language changes.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();

    /// <summary>"en" or "ru".</summary>
    public static string Current { get; private set; } = "en";
    public static bool IsRussian => Current == "ru";

    /// <summary>Raised on the UI thread after the language changed.</summary>
    public static event Action? Changed;
    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => T(key);

    /// <summary>"" = follow Windows, otherwise "en" / "ru".</summary>
    public static void Apply(string? setting)
    {
        string lang = setting is "en" or "ru" ? setting : SystemLanguage();
        if (lang == Current) return;
        Current = lang;
        var culture = CultureInfo.GetCultureInfo(lang);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs("Item[]"));
        Changed?.Invoke();
    }

    // Captured before Apply() overrides CurrentUICulture.
    private static readonly string SystemLang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? "ru" : "en";

    public static string SystemLanguage() => SystemLang;

    public static string T(string key) =>
        Strings.Table.TryGetValue(key, out var s) ? (IsRussian ? s.Ru : s.En) : key;

    public static string F(string key, params object?[] args) => string.Format(T(key), args);
}
