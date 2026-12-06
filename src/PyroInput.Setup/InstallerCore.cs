using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using PyroInput.Shared;

namespace PyroInput.Setup;

/// <summary>An existing installation found through the Apps &amp; Features registry entry.</summary>
public sealed record InstalledInfo(string Path, string? Version)
{
    public bool ExeExists => File.Exists(System.IO.Path.Combine(Path, InstallerCore.ExeName));
}

public enum SetupMode { Install, Repair, Uninstall }

/// <summary>Per-user install, repair and uninstall of PyroInput. No admin rights required.</summary>
public static class InstallerCore
{
    public const string AppName = "PyroInput";
    public const string ExeName = "PyroInput.exe";
    public const string SetupName = "PyroInput.Setup.exe";
    private const string ManifestName = "install.manifest";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PyroInput";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string DriverFlag = "PyroInputInstalledViGEmBus";
    private const string QuitEventName = @"Local\PyroByte.PyroInput.Quit"; // see PyroInput.Core.SingleInstance

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    private static string DataFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PyroByte", AppName);

    private static string StartMenuShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), $"{AppName}.lnk");

    private static string DesktopShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk");

    // ---------- payload ----------

    public static bool HasPayload => typeof(InstallerCore).Assembly.GetManifestResourceInfo("payload.zip") != null;

    private static ZipArchive? OpenPayload()
    {
        var s = typeof(InstallerCore).Assembly.GetManifestResourceStream("payload.zip");
        return s == null ? null : new ZipArchive(s, ZipArchiveMode.Read);
    }

    public static string? PayloadVersion()
    {
        using var zip = OpenPayload();
        var e = zip?.GetEntry("version.txt");
        if (e == null) return null;
        using var r = new StreamReader(e.Open());
        return r.ReadToEnd().Trim();
    }

    public static long PayloadSize()
    {
        using var zip = OpenPayload();
        return zip?.Entries.Sum(e => e.Length) ?? 0;
    }

    // ---------- detection ----------

    public static InstalledInfo? Detect()
    {
        using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
        if (key?.GetValue("InstallLocation") is not string path || string.IsNullOrWhiteSpace(path)) return null;
        return new InstalledInfo(path.TrimEnd('\\'), key.GetValue("DisplayVersion") as string);
    }

    /// <summary>Set when this setup installed ViGEmBus, so uninstall offers to remove it again.</summary>
    public static bool DriverInstalledBySetup
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
            return key?.GetValue(DriverFlag) is int i && i != 0;
        }
    }

    /// <summary>Always install into a dedicated "PyroInput" folder so uninstall never touches anything else.</summary>
    public static string NormalizeTarget(string chosen)
    {
        var full = Path.GetFullPath(chosen.Trim().Trim('"'));
        return string.Equals(Path.GetFileName(full.TrimEnd('\\')), AppName, StringComparison.OrdinalIgnoreCase)
            ? full.TrimEnd('\\')
            : Path.Combine(full, AppName);
    }

    /// <summary>Returns null when files can be written there, otherwise a reason.</summary>
    public static string? CheckWritable(string target)
    {
        try
        {
            var probeDir = target;
            while (!Directory.Exists(probeDir))
            {
                var parent = Path.GetDirectoryName(probeDir);
                if (parent == null) return Loc.T("DriveMissing");
                probeDir = parent;
            }
            var probe = Path.Combine(probeDir, $".pyroinput-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return null;
        }
        catch (UnauthorizedAccessException) { return Loc.T("NoWriteAccess"); }
        catch (Exception e) { return e.Message; }
    }

    public static long? FreeSpace(string target)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(target));
            return root == null ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch { return null; }
    }

    // ---------- running app ----------

    /// <summary>Asks a running PyroInput to quit cleanly (unplugging its virtual pads), then force-closes leftovers.</summary>
    public static async Task CloseRunningAppAsync()
    {
        if (Process.GetProcessesByName(AppName).Length == 0) return;
        try
        {
            if (EventWaitHandle.TryOpenExisting(QuitEventName, out var quit)) using (quit) quit.Set();
        }
        catch { }
        for (int i = 0; i < 40 && Process.GetProcessesByName(AppName).Length > 0; i++) await Task.Delay(150);
        foreach (var p in Process.GetProcessesByName(AppName))
        {
            try { p.Kill(); p.WaitForExit(3000); } catch { }
            p.Dispose();
        }
    }

    // ---------- install / repair ----------

    /// <returns>What happened to the driver, or null when it wasn't asked for or was already there.</returns>
    public static async Task<(DriverResult Result, int Code)?> InstallAsync(string target, bool desktopShortcut, bool startWithWindows,
        bool installDriver, IProgress<(string msg, double pct)> progress)
    {
        progress.Report((Loc.T("PClosingIfRunning"), 0.02));
        await CloseRunningAppAsync();

        progress.Report((Loc.T("PPreparingFolder"), 0.06));
        Directory.CreateDirectory(target);
        var oldFiles = ReadManifest(target);

        using var zip = OpenPayload() ?? throw new InvalidOperationException(Loc.T("NoPayload"));
        long total = Math.Max(1, zip.Entries.Sum(e => e.Length)), done = 0;
        var written = new List<string>();
        var fullTarget = Path.GetFullPath(target) + Path.DirectorySeparatorChar;

        await Task.Run(() =>
        {
            var buffer = new byte[81920];
            foreach (var entry in zip.Entries)
            {
                var dest = Path.GetFullPath(Path.Combine(target, entry.FullName));
                if (!dest.StartsWith(fullTarget, StringComparison.OrdinalIgnoreCase)) continue; // no zip-slip
                if (entry.FullName.EndsWith('/')) { Directory.CreateDirectory(dest); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                progress.Report((Loc.F("PCopying", entry.Name), 0.08 + 0.74 * done / total));

                using var input = entry.Open();
                using var output = OpenForWrite(dest);
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, n);
                    done += n;
                    progress.Report((Loc.F("PCopying", entry.Name), 0.08 + 0.74 * done / total));
                }
                written.Add(entry.FullName.Replace('/', '\\'));
            }
        });

        // Files from an older version that this one no longer ships.
        foreach (var stale in oldFiles.Except(written, StringComparer.OrdinalIgnoreCase))
            TryDelete(Path.Combine(target, stale));

        progress.Report((Loc.T("PKeepingSetup"), 0.86));
        var self = Environment.ProcessPath!;
        var setupCopy = Path.Combine(target, SetupName);
        if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(setupCopy), StringComparison.OrdinalIgnoreCase))
            File.Copy(self, setupCopy, overwrite: true);
        written.Add(SetupName);
        WriteManifest(target, written);

        progress.Report((Loc.T("PShortcuts"), 0.92));
        var exe = Path.Combine(target, ExeName);
        CreateShortcut(StartMenuShortcut, exe, target);
        if (desktopShortcut) CreateShortcut(DesktopShortcut, exe, target);
        else TryDelete(DesktopShortcut);

        // Only ever turned on here; turning it off is the app's own setting (a repair keeps the user's choice).
        if (startWithWindows)
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            run.SetValue(AppName, $"\"{exe}\" --autostart");
        }

        progress.Report((Loc.T("PRegistering"), 0.97));
        Register(target, exe, setupCopy);

        // Last, so declining the Windows prompt never leaves a half-installed app.
        (DriverResult, int)? driver = null;
        if (installDriver && !ViGEmDriver.IsInstalled)
        {
            progress.Report((Loc.T("PDriver"), 0.98));
            driver = await InstallDriverAsync(target);
        }

        await Task.Delay(250);
        progress.Report((Loc.T("PDone"), 1.0));
        return driver;
    }

    /// <summary>Installs ViGEmBus from the copy of its setup in the install folder.</summary>
    public static async Task<(DriverResult Result, int Code)> InstallDriverAsync(string target)
    {
        var result = await ViGEmDriver.InstallAsync(Path.Combine(target, ViGEmDriver.SetupFileName));
        if (result.Result is DriverResult.Ok or DriverResult.RestartNeeded)
        {
            using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
            key.SetValue(DriverFlag, 1, RegistryValueKind.DWord);
        }
        return result;
    }

    private static FileStream OpenForWrite(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None); }
            catch (IOException) when (attempt < 20) { Thread.Sleep(150); } // file still held by a closing process
        }
    }

    private static void Register(string target, string exe, string setupCopy)
    {
        long size = 0;
        try { size = new DirectoryInfo(target).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); } catch { }
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", PayloadVersion() ?? "1.0.0");
        key.SetValue("Publisher", "PyroByte");
        key.SetValue("InstallLocation", target);
        key.SetValue("DisplayIcon", exe);
        key.SetValue("UninstallString", $"\"{setupCopy}\" --uninstall");
        key.SetValue("ModifyPath", $"\"{setupCopy}\"");
        key.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
    }

    /// <summary>
    /// Makes the app start in the language picked in setup, unless the user already chose one in the app.
    /// Writes "Language" into the app's settings.json (see PyroInput.Core.AppSettings).
    /// </summary>
    public static void SeedLanguage(string lang)
    {
        try
        {
            var file = Path.Combine(DataFolder, "settings.json");
            var obj = File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file)) as JsonObject ?? [] : [];
            if (obj["Language"]?.GetValue<string>() is { Length: > 0 }) return;
            obj["Language"] = lang;
            Directory.CreateDirectory(DataFolder);
            File.WriteAllText(file, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* non-fatal: the app falls back to the Windows language */ }
    }

    // ---------- uninstall ----------

    /// <returns>What happened to the driver, or null when it wasn't asked for or wasn't there.</returns>
    public static async Task<(DriverResult Result, int Code)?> UninstallAsync(InstalledInfo info, bool removeData, bool removeDriver,
        IProgress<(string msg, double pct)> progress)
    {
        progress.Report((Loc.T("PClosing"), 0.05));
        await CloseRunningAppAsync();

        progress.Report((Loc.T("PRemovingShortcuts"), 0.15));
        TryDelete(StartMenuShortcut);
        TryDelete(DesktopShortcut);
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            if (run?.GetValue(AppName) is string s && s.Contains(info.Path, StringComparison.OrdinalIgnoreCase))
                run.DeleteValue(AppName, false);

        var files = ReadManifest(info.Path);
        if (files.Count == 0 && File.Exists(Path.Combine(info.Path, ExeName)))
            files = [ExeName, SetupName, "version.txt"]; // manifest lost: remove only what we know is ours
        int i = 0;
        await Task.Run(async () =>
        {
            foreach (var f in files)
            {
                progress.Report((Loc.F("PRemoving", Path.GetFileName(f)), 0.2 + 0.6 * i++ / Math.Max(1, files.Count)));
                TryDelete(Path.Combine(info.Path, f));
                await Task.Delay(40); // lets the animation breathe on tiny installs
            }
        });
        TryDelete(Path.Combine(info.Path, ManifestName));
        RemoveEmptyDirectories(info.Path);

        if (removeData)
        {
            progress.Report((Loc.T("PDeletingData"), 0.88));
            try { if (Directory.Exists(DataFolder)) Directory.Delete(DataFolder, true); } catch { }
            var parent = Path.GetDirectoryName(DataFolder)!;
            try { if (Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any()) Directory.Delete(parent); } catch { }
        }

        (DriverResult, int)? driver = null;
        if (removeDriver && ViGEmDriver.IsInstalled)
        {
            progress.Report((Loc.T("PRemovingDriver"), 0.92));
            driver = await ViGEmDriver.UninstallAsync();
        }

        progress.Report((Loc.T("PUnregistering"), 0.96));
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        await Task.Delay(250);
        progress.Report((Loc.T("PDone"), 1.0));
        return driver;
    }

    // ---------- helpers ----------

    private static List<string> ReadManifest(string dir)
    {
        var path = Path.Combine(dir, ManifestName);
        try { return File.Exists(path) ? [.. File.ReadAllLines(path).Where(l => !string.IsNullOrWhiteSpace(l) && !Path.IsPathRooted(l) && !l.Contains(".."))] : []; }
        catch { return []; }
    }

    private static void WriteManifest(string dir, IEnumerable<string> files) =>
        File.WriteAllLines(Path.Combine(dir, ManifestName), files.Distinct(StringComparer.OrdinalIgnoreCase));

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void RemoveEmptyDirectories(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            foreach (var sub in Directory.GetDirectories(dir)) RemoveEmptyDirectories(sub);
            if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }
        catch { }
    }

    private static void CreateShortcut(string lnkPath, string target, string workDir)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            Directory.CreateDirectory(Path.GetDirectoryName(lnkPath)!);
            dynamic lnk = shell.CreateShortcut(lnkPath);
            lnk.TargetPath = target;
            lnk.WorkingDirectory = workDir;
            lnk.IconLocation = target + ",0";
            lnk.Description = Loc.T("ShortcutDescription");
            lnk.Save();
        }
        catch { /* a missing shortcut shouldn't fail the install */ }
    }

    /// <summary>
    /// Uninstalling from the copy inside the install folder can't delete itself, so relaunch from %TEMP%.
    /// Returns true if this process should exit.
    /// </summary>
    public static bool RelocateIfInsideInstall(string[] args)
    {
        var info = Detect();
        var self = Environment.ProcessPath;
        if (info == null || self == null || args.Contains("--relocated")) return false;
        var selfDir = Path.GetDirectoryName(Path.GetFullPath(self))!.TrimEnd('\\');
        if (!string.Equals(selfDir, Path.GetFullPath(info.Path).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;

        var temp = Path.Combine(Path.GetTempPath(), $"PyroInput.Setup-{Guid.NewGuid():N}.exe");
        File.Copy(self, temp, true);
        Process.Start(new ProcessStartInfo(temp) { UseShellExecute = false, Arguments = string.Join(' ', args.Append("--relocated").Select(a => $"\"{a}\"")) });
        return true;
    }

    /// <summary>A relocated temp copy removes itself a moment after exiting.</summary>
    public static void ScheduleSelfDelete()
    {
        var self = Environment.ProcessPath;
        if (self == null || !self.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 > nul & del /f /q \"{self}\"")
            { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
        }
        catch { }
    }

    public static void Launch(string target)
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(target, ExeName)) { UseShellExecute = true, WorkingDirectory = target }); } catch { }
    }
}
