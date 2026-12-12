using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using WinMedic.Core.Catalog;

namespace WinMedic.Windows;

/// <summary>Real registry access for the tweak engine.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRegistry : IRegistryAccess
{
    public object? GetValue(string hive, string path, string name)
    {
        using var key = Root(hive).OpenSubKey(path, writable: false);
        return key?.GetValue(Name(name), null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    public void SetValue(string hive, string path, string name, string kind, object value)
    {
        using var key = Root(hive).CreateSubKey(path, writable: true);
        var valueKind = kind switch
        {
            "dword" => RegistryValueKind.DWord,
            "qword" => RegistryValueKind.QWord,
            "binary" => RegistryValueKind.Binary,
            "multistring" => RegistryValueKind.MultiString,
            _ => RegistryValueKind.String,
        };
        key.SetValue(Name(name), value, valueKind);
    }

    public void DeleteValue(string hive, string path, string name)
    {
        using var key = Root(hive).OpenSubKey(path, writable: true);
        key?.DeleteValue(Name(name), throwOnMissingValue: false);
    }

    public bool KeyExists(string hive, string path)
    {
        using var key = Root(hive).OpenSubKey(path, writable: false);
        return key is not null;
    }

    public void DeleteKey(string hive, string path) => Root(hive).DeleteSubKeyTree(path, throwOnMissingSubKey: false);

    /// <summary>The catalog writes "(default)" for a key's default value, which the registry API names "".</summary>
    private static string Name(string name) => name == "(default)" ? string.Empty : name;

    private static RegistryKey Root(string hive) => hive switch
    {
        "HKCU" => Registry.CurrentUser,
        "HKLM" => Registry.LocalMachine,
        _ => throw new ArgumentException($"Unsupported hive {hive}", nameof(hive)),
    };
}

/// <summary>Runs allow-listed tools from System32 only, never from PATH.</summary>
[SupportedOSPlatform("windows")]
public sealed class System32CommandRunner : ICommandRunner
{
    public int Run(string command, string? args)
    {
        if (!CatalogLoader.AllowedCommands.Contains(command))
        {
            throw new InvalidOperationException($"Command not allowed: {command}");
        }

        var exe = Path.Combine(Environment.SystemDirectory, command + ".exe");
        using var process = Process.Start(new ProcessStartInfo(exe, args ?? string.Empty)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        }) ?? throw new InvalidOperationException($"Could not start {exe}");
        process.WaitForExit();
        return process.ExitCode;
    }
}

/// <summary>Store apps of the current user, through Windows PowerShell's Appx module (no admin needed).</summary>
[SupportedOSPlatform("windows")]
public sealed class PowerShellAppxManager : IAppxManager
{
    public IReadOnlySet<string> InstalledPackages()
    {
        var (code, output, error) = PowerShell.Run("Get-AppxPackage | ForEach-Object { $_.Name }");
        if (code != 0)
        {
            throw new InvalidOperationException(error.Trim());
        }

        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public void Remove(string packageName)
    {
        // The name was validated by the catalog loader (letters, digits, dots, dashes); quoted as a literal anyway.
        if (!System.Text.RegularExpressions.Regex.IsMatch(packageName, "^[A-Za-z0-9][A-Za-z0-9.-]*$"))
        {
            throw new ArgumentException($"Invalid package name {packageName}", nameof(packageName));
        }

        var (code, _, error) = PowerShell.Run($"Get-AppxPackage -Name '{packageName}' | Remove-AppxPackage -ErrorAction Stop");
        if (code != 0)
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? $"Remove-AppxPackage {packageName} failed" : error.Trim());
        }
    }
}

/// <summary>
/// Windows restore points through Checkpoint-Computer. Windows normally allows one restore point every 24 hours and
/// skips the rest without an error, so the limit is lifted for this call and put back afterwards.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRestorePoint : IRestorePointService
{
    private const string Key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
    private const string Frequency = "SystemRestorePointCreationFrequency";

    public void Create(string description)
    {
        var safe = new string(description.Where(c => char.IsLetterOrDigit(c) || c is ' ' or ':' or '-' or '(' or ')' or ',').ToArray());
        using var key = Registry.LocalMachine.CreateSubKey(Key, writable: true);
        var previous = key.GetValue(Frequency);
        key.SetValue(Frequency, 0, RegistryValueKind.DWord);
        try
        {
            var (code, _, error) = PowerShell.Run($"Checkpoint-Computer -Description '{safe}' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop");
            if (code != 0)
            {
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? "Checkpoint-Computer failed" : FirstLine(error));
            }
        }
        finally
        {
            if (previous is null)
            {
                key.DeleteValue(Frequency, throwOnMissingValue: false);
            }
            else
            {
                key.SetValue(Frequency, previous, RegistryValueKind.DWord);
            }
        }
    }

    private static string FirstLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? text;
}

/// <summary>Runs a fixed script in Windows PowerShell 5.1 from System32, without profiles or prompts.</summary>
[SupportedOSPlatform("windows")]
internal static class PowerShell
{
    public static (int Code, string Output, string Error) Run(string script)
    {
        var exe = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-Command");
        psi.ArgumentList.Add("[Console]::OutputEncoding = [Text.Encoding]::UTF8; " + script);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {exe}");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, output.Result, error.Result);
    }
}
