using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace PyroInput.Shared;

public enum DriverResult { Ok, RestartNeeded, Cancelled, Failed, SetupMissing }

/// <summary>
/// Finds, installs and removes the ViGEmBus driver. Shared by the app and the setup (linked into both projects).
/// The driver setup ships next to PyroInput.exe as <see cref="SetupFileName"/>; build.ps1 puts it there.
/// </summary>
public static class ViGEmDriver
{
    // Keep in sync with build.ps1.
    public const string Version = "1.22.0";
    public const string SetupFileName = "ViGEmBus_Setup.exe";
    public const string DownloadUrl = "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe";
    private const string Sha256 = "89220a7865076b342892f98865f3499fb7c4cfd673159e89d352c360fd014c6a";

    private const string DisplayName = "ViGEm Bus Driver";
    private const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>The driver's service is registered. The app double-checks by actually connecting to the bus.</summary>
    public static bool IsInstalled
    {
        get
        {
            try
            {
                using var svc = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\ViGEmBus");
                return svc != null;
            }
            catch { return false; }
        }
    }

    /// <summary>True when the file is the exact driver setup this build was made with.</summary>
    public static bool IsGenuineSetup(string path)
    {
        try
        {
            using var s = File.OpenRead(path);
            return Convert.ToHexStringLower(SHA256.HashData(s)) == Sha256;
        }
        catch { return false; }
    }

    /// <summary>Runs the driver setup silently. Windows asks for administrator permission first.</summary>
    public static async Task<(DriverResult Result, int Code)> InstallAsync(string setupPath)
    {
        // The setup runs elevated, so never start a file that someone could have swapped.
        if (!File.Exists(setupPath) || !IsGenuineSetup(setupPath)) return (DriverResult.SetupMissing, 0);
        return await RunElevatedAsync(setupPath, "/qn /norestart");
    }

    /// <summary>Removes the driver through its Windows uninstall entry. Ok when it isn't installed at all.</summary>
    public static async Task<(DriverResult Result, int Code)> UninstallAsync()
    {
        var (productCode, uninstallString) = FindUninstallEntry();
        if (productCode != null) return await RunElevatedAsync("msiexec.exe", $"/x {productCode} /qn /norestart");
        if (uninstallString == null) return (DriverResult.Ok, 0);

        // Not an MSI entry (older setups): run its own uninstaller, with its own UI.
        var (exe, args) = SplitCommand(uninstallString);
        return await RunElevatedAsync(exe, args);
    }

    private static async Task<(DriverResult, int)> RunElevatedAsync(string exe, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, Verb = "runas" });
            if (p == null) return (DriverResult.Failed, -1);
            await p.WaitForExitAsync();
            return p.ExitCode switch
            {
                0 => (DriverResult.Ok, 0),
                3010 or 1641 => (DriverResult.RestartNeeded, p.ExitCode), // msi: done, restart required
                1602 => (DriverResult.Cancelled, p.ExitCode),             // msi: user cancelled
                _ => (DriverResult.Failed, p.ExitCode),
            };
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return (DriverResult.Cancelled, 1223); } // UAC declined
        catch (Exception) { return (DriverResult.Failed, -1); }
    }

    /// <summary>The MSI product code if the entry is an MSI, otherwise its raw uninstall command.</summary>
    private static (string? ProductCode, string? UninstallString) FindUninstallEntry()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var root = hklm.OpenSubKey(UninstallRoot);
                if (root == null) continue;
                foreach (var name in root.GetSubKeyNames())
                {
                    using var key = root.OpenSubKey(name);
                    if (key?.GetValue("DisplayName") is not string dn || !dn.StartsWith(DisplayName, StringComparison.OrdinalIgnoreCase)) continue;
                    var cmd = key.GetValue("UninstallString") as string;
                    bool msi = Guid.TryParse(name, out _) && cmd?.Contains("msiexec", StringComparison.OrdinalIgnoreCase) != false;
                    if (msi) return (name, cmd);
                    if (!string.IsNullOrWhiteSpace(cmd)) return (null, cmd);
                }
            }
            catch { }
        }
        return (null, null);
    }

    private static (string Exe, string Args) SplitCommand(string cmd)
    {
        cmd = cmd.Trim();
        if (cmd.StartsWith('"'))
        {
            int end = cmd.IndexOf('"', 1);
            if (end > 0) return (cmd[1..end], cmd[(end + 1)..].Trim());
        }
        int space = cmd.IndexOf(' ');
        return space < 0 ? (cmd, "") : (cmd[..space], cmd[(space + 1)..].Trim());
    }
}
