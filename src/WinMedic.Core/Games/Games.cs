using System.Text.Json;
using System.Text.RegularExpressions;

namespace WinMedic.Core.Games;

/// <summary>An installed game and the program that runs it.</summary>
public sealed record GameEntry(string Name, string Exe, string Store);

/// <summary>Finds installed games and sets which graphics card each one uses.</summary>
public interface IGameManager
{
    IReadOnlyList<GameEntry> Find();

    /// <summary>True when Windows runs this program on the dedicated (high-performance) graphics card.</summary>
    bool UsesDedicatedGpu(string exe);

    /// <summary>The same setting as Settings &gt; Display &gt; Graphics. False restores "Let Windows decide".</summary>
    void SetDedicatedGpu(string exe, bool on);

    /// <summary>Programs already set to the dedicated graphics card, so games added by hand come back after a restart.</summary>
    IReadOnlyList<string> DedicatedGpuPrograms();
}

/// <summary>Empties the Recycle Bin of every drive.</summary>
public interface IRecycleBin
{
    /// <summary>Bytes and items in the Recycle Bin of every drive.</summary>
    (long Bytes, long Items) Measure();

    void Empty();
}

public static partial class GameLibrary
{
    /// <summary>Library folders listed in Steam's libraryfolders.vdf.</summary>
    public static IReadOnlyList<string> SteamLibraries(string vdf) =>
        [.. PathRegex().Matches(vdf).Select(m => m.Groups[1].Value.Replace(@"\\", @"\"))];

    /// <summary>Name and install folder from an appmanifest_*.acf file.</summary>
    public static (string Name, string InstallDir)? SteamManifest(string acf)
    {
        var name = Value(acf, "name");
        var dir = Value(acf, "installdir");
        return name is null || dir is null || IsSteamTool(name) ? null : (name, dir);
    }

    /// <summary>Name, install folder and executable from an Epic Games launcher .item manifest.</summary>
    public static GameEntry? EpicManifest(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            var name = r.TryGetProperty("DisplayName", out var n) ? n.GetString() : null;
            var dir = r.TryGetProperty("InstallLocation", out var d) ? d.GetString() : null;
            var exe = r.TryGetProperty("LaunchExecutable", out var e) ? e.GetString() : null;
            return string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(exe)
                ? null
                : new GameEntry(name, Path.Combine(dir, exe.Replace('/', Path.DirectorySeparatorChar)), "Epic");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The game's own program among the .exe files of its folder: the largest one that is not a crash reporter, installer,
    /// anti-cheat service or runtime.
    /// </summary>
    public static string? PickExe(IEnumerable<(string Path, long Bytes)> exes) =>
        exes.Where(e => !NotTheGame().IsMatch(System.IO.Path.GetFileNameWithoutExtension(e.Path)))
            .OrderByDescending(e => e.Bytes)
            .Select(e => e.Path)
            .FirstOrDefault();

    private static bool IsSteamTool(string name) =>
        name.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Redistributable", StringComparison.OrdinalIgnoreCase);

    private static string? Value(string text, string key)
    {
        var m = Regex.Match(text, "\"" + key + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex PathRegex();

    [GeneratedRegex("crash|unins|setup|redist|install|report|helper|easyanticheat|battleye|beservice|dxsetup|dotnet|ue4prereq|cefprocess|webhelper|launcherhelper",
        RegexOptions.IgnoreCase)]
    private static partial Regex NotTheGame();
}
