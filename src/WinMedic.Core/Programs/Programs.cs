using System.Text.Json;
using System.Text.RegularExpressions;
using WinMedic.Core.Catalog;

namespace WinMedic.Core.Programs;

/// <summary>An app of the install catalog (catalog/apps/*.json), installed with WinGet by its exact id.</summary>
public sealed record AppDefinition
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public LocalizedText Description { get; init; } = new();
    public string? Website { get; init; }
}

/// <summary>A program with a newer version in WinGet.</summary>
public sealed record AvailableUpgrade(string Name, string Id, string Version, string Available);

/// <summary>A program as Windows lists it in "Installed apps" (the Uninstall registry keys).</summary>
public sealed record InstalledProgram(
    string Key,
    string Name,
    string? Publisher,
    string? Version,
    long Bytes,
    DateTime? InstalledOn,
    string? UninstallCommand,
    string? QuietUninstallCommand,
    string? InstallLocation,
    bool AllUsers,
    string? DisplayIcon = null)
{
    public bool CanUninstall => !string.IsNullOrWhiteSpace(UninstallCommand) || !string.IsNullOrWhiteSpace(QuietUninstallCommand);
}

/// <summary>WinGet and the installed programs of Windows. Implemented for Windows; faked in tests.</summary>
public interface IProgramManager
{
    /// <summary>False when WinGet (App Installer) is missing.</summary>
    bool WinGetAvailable { get; }

    /// <summary>WinGet ids of the installed programs that WinGet knows.</summary>
    Task<IReadOnlySet<string>> InstalledIdsAsync(CancellationToken ct);

    Task<IReadOnlyList<AvailableUpgrade>> UpgradesAsync(CancellationToken ct);

    /// <summary>Installs or upgrades one package by exact id. Returns the exit code; output goes to <paramref name="output"/>.</summary>
    Task<int> InstallAsync(string id, bool upgrade, IProgress<string> output, CancellationToken ct);

    IReadOnlyList<InstalledProgram> ListInstalled();

    /// <summary>Starts the program's own uninstaller and waits for it to finish. Returns its exit code.</summary>
    Task<int> UninstallAsync(InstalledProgram program, CancellationToken ct);

    /// <summary>Folders the program left behind after uninstalling, safe mode: only its own install folder and app data folders named after it.</summary>
    IReadOnlyList<string> FindLeftovers(InstalledProgram program);

    /// <summary>Moves a leftover folder to the Recycle Bin.</summary>
    void RecycleFolder(string path);
}

/// <summary>Where a program's icon is: a file and the icon's index inside it.</summary>
public sealed record IconLocation(string Path, int Index);

public static class AppIcons
{
    /// <summary>
    /// Reads a DisplayIcon value: <c>"C:\a\app.exe",0</c>, <c>C:\a\app.exe,-101</c>, <c>C:\a\app.ico</c>.
    /// Returns null when it names no file.
    /// </summary>
    public static IconLocation? Parse(string? value, Func<string, string>? expand = null)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var v = (expand ?? Environment.ExpandEnvironmentVariables)(value).Trim();
        var index = 0;
        var comma = v.LastIndexOf(',');
        if (comma > 0 && int.TryParse(v[(comma + 1)..].Trim(), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var parsed))
        {
            index = parsed;
            v = v[..comma];
        }

        v = v.Trim().Trim('"').Trim();
        return v.Length == 0 ? null : new IconLocation(v, index);
    }

    /// <summary>File name of an app's logo: its WinGet id in lower case, with "+" as "p".</summary>
    public static string LogoName(string id) => id.ToLowerInvariant().Replace('+', 'p');

    /// <summary>Where the icon of an installed program is: what it declares or, if it declares nothing, the program of its folder named like it.</summary>
    public static IconLocation? For(InstalledProgram? program)
    {
        if (program is null)
        {
            return null;
        }

        if (Parse(program.DisplayIcon) is { } declared)
        {
            return declared;
        }

        var folder = program.InstallLocation?.Trim().Trim('"');
        if (string.IsNullOrEmpty(folder))
        {
            return null;
        }

        try
        {
            static string Key(string s) => new([.. s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);
            var name = Key(program.Name);
            return Directory.EnumerateFiles(folder, "*.exe")
                .Select(f => (File: f, Key: Key(Path.GetFileNameWithoutExtension(f))))
                .Where(f => f.Key.Length >= 3 && (name.Contains(f.Key, StringComparison.Ordinal) || f.Key.Contains(name, StringComparison.Ordinal)))
                .OrderByDescending(f => f.Key.Length)
                .Select(f => new IconLocation(f.File, 0))
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The installed program with the same name, ignoring case and a trailing "…" that WinGet adds to long names.</summary>
    public static InstalledProgram? MatchByName(IEnumerable<InstalledProgram> installed, string name)
    {
        var n = name.Trim().TrimEnd('…').Trim();
        if (n.Length < 3)
        {
            return null;
        }

        var list = installed as IReadOnlyCollection<InstalledProgram> ?? [.. installed];
        return list.FirstOrDefault(p => p.Name.Equals(n, StringComparison.OrdinalIgnoreCase))
               ?? list.FirstOrDefault(p => p.Name.StartsWith(n, StringComparison.OrdinalIgnoreCase))
               ?? list.FirstOrDefault(p => n.StartsWith(p.Name, StringComparison.OrdinalIgnoreCase) && p.Name.Length >= 4);
    }
}

public static class AppCatalog
{
    /// <summary>WinGet ids: letters, digits, dots, dashes, underscores and plus signs.</summary>
    public static readonly Regex IdPattern = new("^[A-Za-z0-9][A-Za-z0-9._+-]*$", RegexOptions.CultureInvariant);

    public static readonly IReadOnlyList<string> Categories =
        ["browsers", "communication", "media", "productivity", "utilities", "development", "games", "security"];

    public static (IReadOnlyList<AppDefinition> Apps, IReadOnlyList<string> Errors) LoadDirectory(string directory) =>
        CatalogSource.ReadFolder(directory) is { } files ? Load(files) : ([], [$"App directory not found: {directory}"]);

    public static (IReadOnlyList<AppDefinition> Apps, IReadOnlyList<string> Errors) Load(IReadOnlyList<CatalogFile> files)
    {
        var apps = new List<AppDefinition>();
        var errors = new List<string>();
        foreach (var (file, text) in files)
        {
            try
            {
                foreach (var app in JsonSerializer.Deserialize<List<AppDefinition>>(text, CatalogLoader.JsonOptions) ?? [])
                {
                    var problem = !IdPattern.IsMatch(app.Id) ? "invalid id"
                        : string.IsNullOrWhiteSpace(app.Name) ? "name is required"
                        : !Categories.Contains(app.Category) ? $"unknown category '{app.Category}'"
                        : string.IsNullOrWhiteSpace(app.Description.En) || string.IsNullOrWhiteSpace(app.Description.Es) ? "description needs en and es"
                        : null;
                    if (problem is null)
                    {
                        apps.Add(app);
                    }
                    else
                    {
                        errors.Add($"{Path.GetFileName(file)} [{app.Id}]: {problem}");
                    }
                }
            }
            catch (JsonException ex)
            {
                errors.Add($"{Path.GetFileName(file)}: invalid JSON ({ex.Message})");
            }
        }

        foreach (var dup in apps.GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            errors.Add($"Duplicate app id '{dup.Key}'");
        }

        return (apps, errors);
    }
}

/// <summary>Reads WinGet's text output, which has no machine-readable form for upgrades.</summary>
public static class WinGetOutput
{
    /// <summary>
    /// Parses the table of "winget upgrade". The header is localized, so columns are found by position: the line of
    /// dashes marks the table, and the header line above it gives where each column starts.
    /// </summary>
    public static IReadOnlyList<AvailableUpgrade> ParseUpgrades(string output)
    {
        var lines = Clean(output);
        var dash = lines.FindIndex(l => l.Length > 10 && l.Trim().All(c => c == '-'));
        if (dash < 1)
        {
            return [];
        }

        var starts = ColumnStarts(lines[dash - 1]);
        if (starts.Count < 4)
        {
            return [];
        }

        var result = new List<AvailableUpgrade>();
        foreach (var line in lines.Skip(dash + 1))
        {
            if (string.IsNullOrWhiteSpace(line) || line.Length < starts[3])
            {
                // A blank line ends the table; what follows is a summary ("3 upgrades available").
                if (string.IsNullOrWhiteSpace(line))
                {
                    break;
                }

                continue;
            }

            var name = Cut(line, 0, starts[1]);
            var id = Cut(line, starts[1], starts[2]);
            var version = Cut(line, starts[2], starts[3]);
            var available = Cut(line, starts[3], starts.Count > 4 ? starts[4] : line.Length);
            if (AppCatalog.IdPattern.IsMatch(id) && available.Length > 0)
            {
                result.Add(new AvailableUpgrade(name, id, version, available));
            }
        }

        return result;
    }

    /// <summary>Ids of an "winget export" file: {"Sources":[{"Packages":[{"PackageIdentifier":"..."}]}]}.</summary>
    public static IReadOnlySet<string> ParseExport(string json)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("Sources", out var sources))
        {
            foreach (var source in sources.EnumerateArray())
            {
                if (source.TryGetProperty("Packages", out var packages))
                {
                    foreach (var p in packages.EnumerateArray())
                    {
                        if (p.TryGetProperty("PackageIdentifier", out var id) && id.GetString() is { Length: > 0 } s)
                        {
                            ids.Add(s);
                        }
                    }
                }
            }
        }

        return ids;
    }

    /// <summary>Keeps what a terminal would show: text after the last carriage return of each line (spinners and progress bars overwrite themselves).</summary>
    internal static List<string> Clean(string output) =>
        [.. output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Select(l => l.Contains('\r', StringComparison.Ordinal) ? l[(l.LastIndexOf('\r') + 1)..] : l)
            .Select(l => l.TrimEnd())];

    private static List<int> ColumnStarts(string header)
    {
        var starts = new List<int> { 0 };
        for (var i = 1; i < header.Length; i++)
        {
            if (header[i] != ' ' && header[i - 1] == ' ')
            {
                starts.Add(i);
            }
        }

        return starts;
    }

    private static string Cut(string line, int start, int end) =>
        start >= line.Length ? string.Empty : line[start..Math.Min(end, line.Length)].Trim();
}
