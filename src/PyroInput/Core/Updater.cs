using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Win32;

namespace PyroInput.Core;

public enum UpdateMode { Automatic, Manual }

public enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, Installing, Failed }

/// <summary>A release found on GitHub that is newer than this build.</summary>
public sealed record UpdateInfo(Version Version, string Tag, string PageUrl, string AssetName, string AssetUrl, long AssetSize, string? Sha256);

/// <summary>
/// Finds new versions in the GitHub releases and installs them. An installed copy updates through
/// PyroInput.Setup.exe (run with --update in automatic mode, or opened normally in manual mode);
/// a portable copy swaps its own files from the release's portable zip.
/// </summary>
public sealed partial class Updater : ObservableObject
{
    private const string Repo = "PyroByteTeam/PyroInput";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PyroInput"; // see PyroInput.Setup.InstallerCore

    // Must be declared before Http: static initializers run in order, and CreateClient() needs it.
    public static string CurrentVersionText { get; } =
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "1.0.0";

    private static readonly HttpClient Http = CreateClient();

    public static Updater Instance { get; } = new();

    private static Version CurrentVersion => Version.TryParse(CurrentVersionText, out var v) ? v : new Version(0, 0);

    [ObservableProperty] public partial UpdateState State { get; private set; }
    [ObservableProperty] public partial UpdateInfo? Available { get; private set; }
    /// <summary>Download progress, 0 to 1.</summary>
    [ObservableProperty] public partial double Progress { get; private set; }
    [ObservableProperty] public partial string? Error { get; private set; }

    public bool IsBusy => State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing;
    public bool HasUpdate => Available != null;

    /// <summary>The manual choice in the update prompt: the setup for installed copies, the zip for portable ones.</summary>
    public string ManualTitle => Loc.T(IsInstalled ? "UpdateManualSetup" : "UpdateManualZip");
    public string ManualHint => Loc.T(IsInstalled ? "UpdateManualSetupHint" : "UpdateManualZipHint");
    public string PromptTitle => Loc.F("UpdatePromptTitle", Available?.Version);

    /// <summary>One line for the About card.</summary>
    public string StatusText => State switch
    {
        UpdateState.Checking => Loc.T("UpdateChecking"),
        UpdateState.UpToDate => Loc.T("UpdateUpToDate"),
        UpdateState.Available => Loc.F("UpdateAvailable", Available?.Version),
        UpdateState.Downloading => Loc.F("UpdateDownloading", (int)Math.Round(Progress * 100)),
        UpdateState.Installing => Loc.T("UpdateInstalling"),
        UpdateState.Failed => Loc.F("UpdateFailed", Error),
        _ => "",
    };

    /// <summary>Raised when a portable update is ready and the app should quit so its files can be replaced.</summary>
    public event Action? QuitRequested;

    /// <summary>Installed through the setup (as opposed to an unzipped portable copy).</summary>
    public static bool IsInstalled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
                if (key?.GetValue("InstallLocation") is not string path) return false;
                var dir = Path.GetDirectoryName(Environment.ProcessPath ?? "");
                return dir != null && string.Equals(Path.GetFullPath(path).TrimEnd('\\'), Path.GetFullPath(dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }

    private static string RuntimeId => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.Arm64 => "win-arm64",
        Architecture.X86 => "win-x86",
        _ => "win-x64",
    };

    private Updater() => Loc.Changed += () =>
    {
        foreach (var name in new[] { nameof(StatusText), nameof(ManualTitle), nameof(ManualHint), nameof(PromptTitle) }) OnPropertyChanged(name);
    };

    partial void OnStateChanged(UpdateState value)
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(StatusText));
    }

    partial void OnProgressChanged(double value) => OnPropertyChanged(nameof(StatusText));
    partial void OnAvailableChanged(UpdateInfo? value)
    {
        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(PromptTitle));
    }

    // ---------- check ----------

    /// <summary>Asks GitHub for the latest release. Returns the update when one is newer than this build.</summary>
    public async Task<UpdateInfo?> CheckAsync()
    {
        if (IsBusy) return null;
        State = UpdateState.Checking;
        Error = null;
        CleanupOldDownloads();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases/latest");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await Http.SendAsync(request);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) throw new InvalidOperationException(Loc.T("UpdateNoRelease"));
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version) || version <= CurrentVersion)
            {
                Available = null;
                State = UpdateState.UpToDate;
                return null;
            }

            // The setup for installed copies, the portable zip otherwise; both are built per runtime by build.ps1.
            string wanted = IsInstalled ? $"PyroInput-Setup-{version}-{RuntimeId}.exe" : $"PyroInput-{version}-{RuntimeId}-portable.zip";
            string suffix = IsInstalled ? $"-{RuntimeId}.exe" : $"-{RuntimeId}-portable.zip";
            JsonElement? asset = null;
            foreach (var a in root.GetProperty("assets").EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                if (name.Equals(wanted, StringComparison.OrdinalIgnoreCase)) { asset = a; break; }
                if (asset == null && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) asset = a; // tag and <Version> out of step
            }
            if (asset is not JsonElement found) throw new InvalidOperationException(Loc.F("UpdateNoAsset", RuntimeId));

            string? sha = found.TryGetProperty("digest", out var d) && d.GetString() is string dg && dg.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                ? dg[7..] : null;
            Available = new UpdateInfo(version, tag, root.GetProperty("html_url").GetString() ?? $"https://github.com/{Repo}/releases",
                found.GetProperty("name").GetString()!, found.GetProperty("browser_download_url").GetString()!,
                found.GetProperty("size").GetInt64(), sha);
            State = UpdateState.Available;
            return Available;
        }
        catch (Exception e)
        {
            Fail(e);
            return null;
        }
    }

    // ---------- install ----------

    /// <summary>
    /// Automatic: downloads and installs by itself, then PyroInput restarts.
    /// Manual: downloads into Downloads and opens the setup (or shows the zip) for the user to finish.
    /// The user picks one in the update prompt.
    /// </summary>
    public async Task ApplyAsync(UpdateMode mode)
    {
        if (Available is not { } info || IsBusy) return;
        try
        {
            if (mode == UpdateMode.Manual)
            {
                var file = await DownloadAsync(info, DownloadsFolder());
                State = UpdateState.Available;
                if (IsInstalled) Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                else Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
                return;
            }

            var temp = Path.Combine(Path.GetTempPath(), $"PyroInput-update-{Guid.NewGuid():N}");
            Directory.CreateDirectory(temp);
            var downloaded = await DownloadAsync(info, temp);
            State = UpdateState.Installing;

            if (IsInstalled)
            {
                // The setup closes this app through SingleInstance's quit event, updates, then starts it again.
                Process.Start(new ProcessStartInfo(downloaded, "--update") { UseShellExecute = true });
                return;
            }

            await Task.Run(() => System.IO.Compression.ZipFile.ExtractToDirectory(downloaded, Path.Combine(temp, "app")));
            StartPortableSwap(temp);
            QuitRequested?.Invoke();
        }
        catch (Exception e) { Fail(e); }
    }

    private async Task<string> DownloadAsync(UpdateInfo info, string folder)
    {
        State = UpdateState.Downloading;
        Progress = 0;
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, info.AssetName);

        using (var response = await Http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? info.AssetSize;
            await using var input = await response.Content.ReadAsStreamAsync();
            await using var output = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
            var buffer = new byte[81920];
            long done = 0;
            int n;
            while ((n = await input.ReadAsync(buffer)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, n));
                done += n;
                if (total > 0) Progress = Math.Min(1, done / (double)total);
            }
        }

        if (info.Sha256 != null)
        {
            await using var check = File.OpenRead(file);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(check));
            if (!hash.Equals(info.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(file);
                throw new InvalidOperationException(Loc.T("UpdateBadHash"));
            }
        }
        Progress = 1;
        return file;
    }

    /// <summary>A hidden PowerShell waits for this process to exit, copies the new files over and starts PyroInput again.</summary>
    private static void StartPortableSwap(string temp)
    {
        var exe = Environment.ProcessPath!;
        var script = Path.Combine(temp, "swap.ps1");
        File.WriteAllText(script, """
            param([int]$ProcessId, [string]$Source, [string]$Target, [string]$Exe, [string]$Temp)
            try { Wait-Process -Id $ProcessId -Timeout 30 -ErrorAction Stop } catch { }
            for ($i = 0; $i -lt 20; $i++) {
                try { Copy-Item -Path (Join-Path $Source '*') -Destination $Target -Recurse -Force -ErrorAction Stop; break }
                catch { Start-Sleep -Milliseconds 500 }
            }
            Start-Process -FilePath $Exe -WorkingDirectory $Target
            Start-Sleep -Seconds 2
            Remove-Item -LiteralPath $Temp -Recurse -Force -ErrorAction SilentlyContinue
            """);
        var psi = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", script,
                     "-ProcessId", Environment.ProcessId.ToString(), "-Source", Path.Combine(temp, "app"),
                     "-Target", Path.GetDirectoryName(exe)!, "-Exe", exe, "-Temp", temp })
            psi.ArgumentList.Add(a);
        Process.Start(psi);
    }

    // ---------- helpers ----------

    private void Fail(Exception e)
    {
        Error = e is HttpRequestException or TaskCanceledException ? Loc.T("UpdateOffline") : e.Message;
        State = UpdateState.Failed;
    }

    /// <summary>Removes temp folders left by earlier automatic updates (the setup can't delete itself).</summary>
    private static void CleanupOldDownloads()
    {
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(Path.GetTempPath(), "PyroInput-update-*"))
                try { Directory.Delete(dir, true); } catch { /* still in use */ }
        }
        catch { }
    }

    private static string DownloadsFolder()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
            // {374DE290-123F-4565-9164-39C4925E467B} is the Downloads known folder.
            if (key?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") is string s && Directory.Exists(Environment.ExpandEnvironmentVariables(s)))
                return Environment.ExpandEnvironmentVariables(s);
        }
        catch { }
        var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return Directory.Exists(fallback) ? fallback : Path.GetTempPath();
    }

    /// <summary>
    /// Downloads the ViGEmBus setup into %TEMP% for copies that don't ship it (dev builds, or a deleted file).
    /// Returns null unless the download is the exact pinned file.
    /// </summary>
    public static async Task<string?> DownloadDriverSetupAsync()
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "PyroInput");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, Shared.ViGEmDriver.SetupFileName);
            if (Shared.ViGEmDriver.IsGenuineSetup(file)) return file;
            await using (var input = await Http.GetStreamAsync(Shared.ViGEmDriver.DownloadUrl))
            await using (var output = File.Create(file))
                await input.CopyToAsync(output);
            if (Shared.ViGEmDriver.IsGenuineSetup(file)) return file;
            File.Delete(file);
        }
        catch { }
        return null;
    }

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"PyroInput/{CurrentVersionText}"); // GitHub rejects requests without one
        return http;
    }
}
