using System.Text.Json;
using WinMedic.Core.Catalog;

namespace WinMedic.Core.Storage;

public enum CleanerCategory
{
    /// <summary>Rebuilt automatically by the app that created it.</summary>
    Cache,

    /// <summary>Temporary files.</summary>
    Temp,

    /// <summary>Downloaded installers and package caches.</summary>
    Download,

    /// <summary>Virtual disks (Docker, WSL, VMs): never deleted, only reported.</summary>
    VirtualDisk,

    /// <summary>System files with a dedicated action (hibernation, page file).</summary>
    System,

    /// <summary>User data: never deleted by WinMedic.</summary>
    UserData,
}

/// <summary>A known location that takes space, loaded from catalog/cleaners/*.json.</summary>
public sealed record CleanerDefinition
{
    public string Id { get; init; } = string.Empty;
    public LocalizedText Name { get; init; } = new();
    public CleanerCategory Category { get; init; }

    /// <summary>Paths with environment variables, e.g. %LOCALAPPDATA%\NVIDIA\DXCache.</summary>
    public IReadOnlyList<string> Paths { get; init; } = [];

    /// <summary>True when the owner app recreates the content as needed.</summary>
    public bool Regenerates { get; init; }

    /// <summary>Whether WinMedic may offer to delete the contents (never for VirtualDisk, System or UserData).</summary>
    public bool Deletable { get; init; }

    public LocalizedText? Notes { get; init; }
}

public static class CleanerCatalog
{
    public static (IReadOnlyList<CleanerDefinition> Cleaners, IReadOnlyList<string> Errors) LoadDirectory(string directory) =>
        CatalogSource.ReadFolder(directory) is { } files ? Load(files) : ([], [$"Cleaner directory not found: {directory}"]);

    public static (IReadOnlyList<CleanerDefinition> Cleaners, IReadOnlyList<string> Errors) Load(IReadOnlyList<CatalogFile> files)
    {
        var errors = new List<string>();
        var cleaners = new List<CleanerDefinition>();
        var options = new JsonSerializerOptions(CatalogLoader.JsonOptions);
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());

        foreach (var (file, text) in files)
        {
            try
            {
                var items = JsonSerializer.Deserialize<List<CleanerDefinition>>(text, options) ?? [];
                foreach (var c in items)
                {
                    var problems = Validate(c);
                    errors.AddRange(problems.Select(p => $"{Path.GetFileName(file)} [{c.Id}]: {p}"));
                    if (problems.Count == 0)
                    {
                        cleaners.Add(c);
                    }
                }
            }
            catch (JsonException ex)
            {
                errors.Add($"{Path.GetFileName(file)}: invalid JSON ({ex.Message})");
            }
        }

        foreach (var dup in cleaners.GroupBy(c => c.Id).Where(g => g.Count() > 1))
        {
            errors.Add($"Duplicate cleaner id '{dup.Key}'");
        }

        return (cleaners, errors);
    }

    public static IReadOnlyList<string> Validate(CleanerDefinition c)
    {
        var p = new List<string>();
        if (string.IsNullOrWhiteSpace(c.Id))
        {
            p.Add("id is required");
        }

        if (string.IsNullOrWhiteSpace(c.Name.En) || string.IsNullOrWhiteSpace(c.Name.Es))
        {
            p.Add("name needs both 'en' and 'es'");
        }

        if (c.Paths.Count == 0)
        {
            p.Add("at least one path is required");
        }

        if (c.Deletable && c.Category is CleanerCategory.VirtualDisk or CleanerCategory.System or CleanerCategory.UserData)
        {
            p.Add($"category {c.Category} can never be deletable");
        }

        if (c.Deletable && !c.Regenerates && c.Category != CleanerCategory.Temp && c.Category != CleanerCategory.Download)
        {
            p.Add("only regenerable caches, temp files or downloads can be deletable");
        }

        return p;
    }

    /// <summary>
    /// The existing folders and files of a cleaner: variables expanded, then any path segment with "*" matched
    /// against the folders on disk (e.g. %LOCALAPPDATA%\Google\Chrome\User Data\*\Cache). Links are not followed.
    /// </summary>
    public static IReadOnlyList<string> ResolvePaths(CleanerDefinition cleaner, Func<string, string?>? environment = null) =>
        [.. cleaner.Paths
            .Select(p => ExpandPath(p, environment))
            .Where(p => !p.Contains('%', StringComparison.Ordinal))
            .SelectMany(ExpandWildcards)
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    private static IEnumerable<string> ExpandWildcards(string path)
    {
        if (!path.Contains('*', StringComparison.Ordinal))
        {
            return Directory.Exists(path) || File.Exists(path) ? [path] : [];
        }

        var separators = new[] { '\\', '/' };
        var root = Path.GetPathRoot(path) ?? string.Empty;
        var segments = path[root.Length..].Split(separators, StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<string> current = [root.Length == 0 ? "." : root];
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            var last = i == segments.Length - 1;
            current = current.SelectMany(dir =>
            {
                if (!segment.Contains('*', StringComparison.Ordinal))
                {
                    var next = Path.Combine(dir, segment);
                    return Directory.Exists(next) || (last && File.Exists(next)) ? [next] : Array.Empty<string>();
                }

                try
                {
                    var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
                    var dirs = Directory.EnumerateDirectories(dir, segment, options);
                    return last ? dirs.Concat(Directory.EnumerateFiles(dir, segment, options)).ToArray() : dirs.ToArray();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return [];
                }
            }).ToList();
        }

        return current;
    }

    /// <summary>Expands %VARIABLES% using the given lookup (defaults to the process environment).</summary>
    public static string ExpandPath(string path, Func<string, string?>? lookup = null)
    {
        lookup ??= Environment.GetEnvironmentVariable;
        var result = new System.Text.StringBuilder();
        var i = 0;
        while (i < path.Length)
        {
            var start = path.IndexOf('%', i);
            if (start < 0)
            {
                result.Append(path, i, path.Length - i);
                break;
            }

            var end = path.IndexOf('%', start + 1);
            if (end < 0)
            {
                result.Append(path, i, path.Length - i);
                break;
            }

            result.Append(path, i, start - i);
            var name = path[(start + 1)..end];
            result.Append(lookup(name) ?? $"%{name}%");
            i = end + 1;
        }

        return result.ToString();
    }
}
