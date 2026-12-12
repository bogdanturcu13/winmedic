using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;
using WinMedic.Core.Programs;

namespace WinMedic.Windows;

[SupportedOSPlatform("windows")]
internal static class WinGet
{
    /// <summary>The App Installer alias. WinGet is never looked up on PATH.</summary>
    public static string Path => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe");

    public static bool Exists => File.Exists(Path);

    public static readonly string[] Agreements = ["--accept-source-agreements", "--disable-interactivity"];
}

/// <summary>WinGet for installing and updating, the Uninstall registry keys for the list of installed programs.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsProgramManager : IProgramManager
{
    private const string UninstallPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    public bool WinGetAvailable => WinGet.Exists;

    public async Task<IReadOnlySet<string>> InstalledIdsAsync(CancellationToken ct)
    {
        var file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"winmedic-winget-{Guid.NewGuid():N}.json");
        try
        {
            await ProcessRunner.CaptureAsync(WinGet.Path, ["export", "--output", file, "--source", "winget", .. WinGet.Agreements], Encoding.UTF8, ct)
                .ConfigureAwait(false);
            return File.Exists(file)
                ? WinGetOutput.ParseExport(await File.ReadAllTextAsync(file, ct).ConfigureAwait(false))
                : new HashSet<string>();
        }
        finally
        {
            File.Delete(file);
        }
    }

    public async Task<IReadOnlyList<AvailableUpgrade>> UpgradesAsync(CancellationToken ct)
    {
        var (_, output) = await ProcessRunner.CaptureAsync(WinGet.Path,
            ["upgrade", "--source", "winget", .. WinGet.Agreements], Encoding.UTF8, ct).ConfigureAwait(false);
        return WinGetOutput.ParseUpgrades(output);
    }

    public Task<int> InstallAsync(string id, bool upgrade, IProgress<string> output, CancellationToken ct)
    {
        if (!AppCatalog.IdPattern.IsMatch(id))
        {
            throw new ArgumentException($"Invalid package id {id}", nameof(id));
        }

        string[] args =
        [
            upgrade ? "upgrade" : "install", "--id", id, "--exact", "--source", "winget", "--silent",
            "--accept-package-agreements", .. WinGet.Agreements,
        ];
        return ProcessRunner.RunAsync(WinGet.Path, args, Encoding.UTF8, output, ct);
    }

    public IReadOnlyList<InstalledProgram> ListInstalled()
    {
        var programs = new List<InstalledProgram>();
        Read(programs, RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64), allUsers: true);
        Read(programs, RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32), allUsers: true);
        Read(programs, Registry.CurrentUser, allUsers: false);
        return [.. programs
            .GroupBy(p => (p.Name, p.Version))
            .Select(g => g.First())
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public async Task<int> UninstallAsync(InstalledProgram program, CancellationToken ct)
    {
        var command = program.UninstallCommand ?? program.QuietUninstallCommand
            ?? throw new InvalidOperationException("No uninstaller");
        var (exe, args) = SplitCommand(command);
        if (System.IO.Path.GetFileName(exe).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) || exe.Equals("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            // Some MSI entries open the "modify" dialog (/I); uninstall is /X with the same product code.
            exe = System.IO.Path.Combine(Environment.SystemDirectory, "msiexec.exe");
            args = args.Replace("/I{", "/X{", StringComparison.OrdinalIgnoreCase).Replace("/I {", "/X {", StringComparison.OrdinalIgnoreCase);
        }

        // The program's own uninstaller, with its own window: the user sees and answers its questions.
        using var process = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true })
            ?? throw new InvalidOperationException($"Could not start {exe}");
        await process.WaitForExitAsync(ct).ConfigureAwait(false);
        return process.ExitCode;
    }

    public IReadOnlyList<string> FindLeftovers(InstalledProgram program)
    {
        var candidates = new List<string>();
        if (IsOwnFolder(program.InstallLocation))
        {
            candidates.Add(program.InstallLocation!.TrimEnd('\\'));
        }

        var names = NameVariants(program.Name).ToList();
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        };
        foreach (var root in roots.Where(r => !string.IsNullOrEmpty(r)))
        {
            foreach (var name in names)
            {
                candidates.Add(System.IO.Path.Combine(root, name));
                if (!string.IsNullOrWhiteSpace(program.Publisher) && Clean(program.Publisher!).Length > 0)
                {
                    candidates.Add(System.IO.Path.Combine(root, Clean(program.Publisher!), name));
                }
            }
        }

        // Folders another installed program uses are never offered.
        var others = ListInstalled()
            .Where(p => p.Key != program.Key && !string.IsNullOrWhiteSpace(p.InstallLocation))
            .Select(p => p.InstallLocation!.TrimEnd('\\'))
            .ToList();

        return [.. candidates
            .Where(Directory.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(c => !others.Any(o => o.StartsWith(c, StringComparison.OrdinalIgnoreCase) || c.StartsWith(o + "\\", StringComparison.OrdinalIgnoreCase)))];
    }

    public void RecycleFolder(string path) =>
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path,
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);

    private static void Read(List<InstalledProgram> programs, RegistryKey root, bool allUsers)
    {
        using (root)
        using (var uninstall = root.OpenSubKey(UninstallPath, writable: false))
        {
            if (uninstall is null)
            {
                return;
            }

            foreach (var name in uninstall.GetSubKeyNames())
            {
                using var key = uninstall.OpenSubKey(name, writable: false);
                if (key?.GetValue("DisplayName") is not string display || string.IsNullOrWhiteSpace(display) ||
                    key.GetValue("SystemComponent") is 1 || key.GetValue("ParentKeyName") is string ||
                    key.GetValue("ReleaseType") is string release && release.Contains("Update", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var size = key.GetValue("EstimatedSize") is int kb ? kb * 1024L : 0;
                DateTime? date = key.GetValue("InstallDate") is string d &&
                                 DateTime.TryParseExact(d, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                    ? parsed
                    : null;
                programs.Add(new InstalledProgram(
                    $@"{(allUsers ? "HKLM" : "HKCU")}\{name}", display.Trim(),
                    (key.GetValue("Publisher") as string)?.Trim(), (key.GetValue("DisplayVersion") as string)?.Trim(),
                    size, date, key.GetValue("UninstallString") as string, key.GetValue("QuietUninstallString") as string,
                    key.GetValue("InstallLocation") as string, allUsers, key.GetValue("DisplayIcon") as string));
            }
        }
    }

    /// <summary>"C:\x\u.exe" /S → (C:\x\u.exe, /S). MsiExec.exe /X{...} → (MsiExec.exe, /X{...}).</summary>
    internal static (string Exe, string Args) SplitCommand(string command)
    {
        var c = Environment.ExpandEnvironmentVariables(command).Trim();
        if (c.StartsWith('"'))
        {
            var end = c.IndexOf('"', 1);
            return end > 0 ? (c[1..end], c[(end + 1)..].Trim()) : (c.Trim('"'), string.Empty);
        }

        var exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe > 0)
        {
            return (c[..(exe + 4)], c[(exe + 4)..].Trim());
        }

        var space = c.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 ? (c[..space], c[(space + 1)..]) : (c, string.Empty);
    }

    /// <summary>A folder that belongs to one program: not a drive root, not Windows, not Program Files itself.</summary>
    private static bool IsOwnFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var full = path.Trim().Trim('"').TrimEnd('\\');
        if (!Directory.Exists(full) || full.Length < 4 || System.IO.Path.GetPathRoot(full)?.TrimEnd('\\') == full)
        {
            return false;
        }

        string[] protectedFolders =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
        ];
        return !protectedFolders.Any(p => !string.IsNullOrEmpty(p) &&
            (full.Equals(p, StringComparison.OrdinalIgnoreCase) || p.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase) ||
             full.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Folder names that are shared by many programs and are never offered, even if a program is named so.</summary>
    private static readonly HashSet<string> SharedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Google", "Mozilla", "Adobe", "Intel", "NVIDIA", "NVIDIA Corporation", "AMD", "Apple", "Packages",
        "Programs", "Temp", "Microsoft Corporation", "Windows", "Common Files", "Steam", "Epic Games", "Package Cache",
        "Oracle", "Java", "Python", "Realtek", "ASUS", "Dell", "HP", "Lenovo", "Acer", "MSI",
    };

    /// <summary>The exact name as shown, when it is specific enough to be the program's own folder.</summary>
    private static IEnumerable<string> NameVariants(string name)
    {
        var clean = Clean(name);
        if (clean.Length >= 4 && !SharedNames.Contains(clean))
        {
            yield return clean;
        }
    }

    private static string Clean(string text) =>
        new string(text.Where(c => !System.IO.Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim();
}
