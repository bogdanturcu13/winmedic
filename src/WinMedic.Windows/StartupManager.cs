using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using WinMedic.Core.Startup;

namespace WinMedic.Windows;

/// <summary>Startup programs from the Run keys and Startup folders, switched through StartupApproved like Task Manager.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsStartupManager : IStartupManager
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32Path = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>WinMedic's own sign-in check is managed in its settings, not here.</summary>
    public const string GuardValueName = "WinMedic Guardian";

    public IReadOnlyList<StartupEntry> List()
    {
        var entries = new List<StartupEntry>();
        ReadRun(entries, Registry.CurrentUser, RunPath, StartupLocation.UserRun);
        ReadRun(entries, Registry.LocalMachine, RunPath, StartupLocation.MachineRun);
        ReadRun(entries, Registry.LocalMachine, Run32Path, StartupLocation.MachineRun32);
        ReadFolder(entries, Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartupLocation.UserFolder);
        ReadFolder(entries, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), StartupLocation.CommonFolder);
        return [.. entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
        var (hive, path) = StartupRules.ApprovedKey(entry.Location);
        var root = hive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine;
        using var key = root.CreateSubKey(path, writable: true);
        key.SetValue(entry.Name, StartupRules.ApprovedValue(enabled, DateTimeOffset.Now), RegistryValueKind.Binary);
    }

    private static void ReadRun(List<StartupEntry> entries, RegistryKey root, string path, StartupLocation location)
    {
        using var key = root.OpenSubKey(path, writable: false);
        if (key is null)
        {
            return;
        }

        var (_, approvedPath) = StartupRules.ApprovedKey(location);
        using var approved = (location == StartupLocation.UserRun ? Registry.CurrentUser : Registry.LocalMachine).OpenSubKey(approvedPath, writable: false);
        foreach (var name in key.GetValueNames())
        {
            if (string.IsNullOrEmpty(name) || name == GuardValueName || key.GetValue(name) is not string command)
            {
                continue;
            }

            var file = StartupRules.ExecutableOf(command);
            entries.Add(new StartupEntry(name, command, location, StartupRules.IsEnabled(approved?.GetValue(name) as byte[]),
                file, Publisher(file)));
        }
    }

    private static void ReadFolder(List<StartupEntry> entries, string folder, StartupLocation location)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            return;
        }

        var (_, approvedPath) = StartupRules.ApprovedKey(location);
        using var approved = (location == StartupLocation.UserFolder ? Registry.CurrentUser : Registry.LocalMachine).OpenSubKey(approvedPath, writable: false);
        foreach (var path in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(path);
            if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            entries.Add(new StartupEntry(name, path, location, StartupRules.IsEnabled(approved?.GetValue(name) as byte[]),
                path, Publisher(path)));
        }
    }

    private static string? Publisher(string? file)
    {
        try
        {
            return file is not null && File.Exists(file) ? FileVersionInfo.GetVersionInfo(file).CompanyName?.Trim() is { Length: > 0 } c ? c : null : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
