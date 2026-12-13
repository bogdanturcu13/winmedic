using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using WinMedic.Core.Games;

namespace WinMedic.Windows;

[SupportedOSPlatform("windows")]
public sealed class WindowsGameManager : IGameManager
{
    private const string GpuKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    public IReadOnlyList<GameEntry> Find()
    {
        var games = new List<GameEntry>();
        try
        {
            games.AddRange(Steam());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
        }

        try
        {
            games.AddRange(Epic());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return [.. games.Where(g => File.Exists(g.Exe))
            .DistinctBy(g => g.Exe, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public bool UsesDedicatedGpu(string exe)
    {
        using var key = Registry.CurrentUser.OpenSubKey(GpuKey);
        return key?.GetValue(exe) is string v && v.Contains("GpuPreference=2", StringComparison.OrdinalIgnoreCase);
    }

    public void SetDedicatedGpu(string exe, bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(GpuKey);
        if (on)
        {
            key.SetValue(exe, "GpuPreference=2;", RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(exe, throwOnMissingValue: false);
        }
    }

    public IReadOnlyList<string> DedicatedGpuPrograms()
    {
        using var key = Registry.CurrentUser.OpenSubKey(GpuKey);
        return key is null
            ? []
            : [.. key.GetValueNames().Where(n => key.GetValue(n) is string v && v.Contains("GpuPreference=2", StringComparison.OrdinalIgnoreCase))];
    }

    private static IEnumerable<GameEntry> Steam()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        if (key?.GetValue("SteamPath") is not string steam)
        {
            yield break;
        }

        steam = steam.Replace('/', '\\');
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        var libraries = new List<string> { steam };
        if (File.Exists(vdf))
        {
            libraries.AddRange(GameLibrary.SteamLibraries(File.ReadAllText(vdf)));
        }

        foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps))
            {
                continue;
            }

            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                if (GameLibrary.SteamManifest(File.ReadAllText(acf)) is not { } m)
                {
                    continue;
                }

                var dir = Path.Combine(apps, "common", m.InstallDir);
                if (Directory.Exists(dir) && PickExe(dir) is { } exe)
                {
                    yield return new GameEntry(m.Name, exe, "Steam");
                }
            }
        }
    }

    private static IEnumerable<GameEntry> Epic()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(folder))
        {
            yield break;
        }

        foreach (var item in Directory.EnumerateFiles(folder, "*.item"))
        {
            if (GameLibrary.EpicManifest(File.ReadAllText(item)) is { } game)
            {
                yield return game;
            }
        }
    }

    private static string? PickExe(string dir)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };
        return GameLibrary.PickExe(Directory.EnumerateFiles(dir, "*.exe", options).Select(f => (f, new FileInfo(f).Length)));
    }
}

[SupportedOSPlatform("windows")]
public sealed partial class WindowsRecycleBin : IRecycleBin
{
    private const uint NoConfirmation = 0x1;
    private const uint NoProgressUi = 0x2;
    private const uint NoSound = 0x4;

    public (long Bytes, long Items) Measure()
    {
        var info = new QueryInfo { Size = Marshal.SizeOf<QueryInfo>() };
        return SHQueryRecycleBinW(null, ref info) == 0 ? (info.Bytes, info.Items) : (0, 0);
    }

    public void Empty()
    {
        var hr = SHEmptyRecycleBinW(0, null, NoConfirmation | NoProgressUi | NoSound);

        // E_UNEXPECTED is returned when it was already empty.
        if (hr != 0 && hr != unchecked((int)0x8000FFFF))
        {
            Marshal.ThrowExceptionForHR(hr);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryInfo
    {
        public int Size;
        public long Bytes;
        public long Items;
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHQueryRecycleBinW(string? rootPath, ref QueryInfo info);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHEmptyRecycleBinW(nint window, string? rootPath, uint flags);
}
