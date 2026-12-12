using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinMedic.Core.Catalog;

/// <summary>A ready-made selection of settings ("Privacy", "Gaming"...), loaded from catalog/profiles/*.json.</summary>
public sealed record TweakProfile
{
    public string Id { get; init; } = string.Empty;
    public LocalizedText Name { get; init; } = new();
    public LocalizedText Description { get; init; } = new();

    /// <summary>Settings this profile turns on. Settings not listed are left as they are.</summary>
    public IReadOnlyList<string> Tweaks { get; init; } = [];

    /// <summary>Order on screen.</summary>
    public int Order { get; init; }
}

/// <summary>A selection saved by the user to a file, to reuse on this PC after a reinstall or on another PC.</summary>
public sealed record ProfileFile
{
    public const string FormatName = "winmedic-profile";

    public string Format { get; init; } = FormatName;
    public int Version { get; init; } = 1;
    public string? Name { get; init; }
    public DateTimeOffset Created { get; init; } = DateTimeOffset.Now;

    /// <summary>Settings to have applied.</summary>
    public IReadOnlyList<string> Tweaks { get; init; } = [];
}

public sealed record ProfileImport(IReadOnlyList<string> Known, IReadOnlyList<string> Unknown);

public static class ProfileCatalog
{
    private static readonly JsonSerializerOptions FileOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Loads the built-in profiles. Ids that are not in the tweak catalog are reported as errors.</summary>
    public static (IReadOnlyList<TweakProfile> Profiles, IReadOnlyList<string> Errors) LoadDirectory(
        string directory, IReadOnlyCollection<string> knownTweaks)
    {
        var profiles = new List<TweakProfile>();
        var errors = new List<string>();
        if (!Directory.Exists(directory))
        {
            return (profiles, [$"Profile directory not found: {directory}"]);
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                var profile = JsonSerializer.Deserialize<TweakProfile>(File.ReadAllText(file), CatalogLoader.JsonOptions);
                if (profile is null || string.IsNullOrWhiteSpace(profile.Id) || string.IsNullOrWhiteSpace(profile.Name.En) ||
                    string.IsNullOrWhiteSpace(profile.Name.Es) || profile.Tweaks.Count == 0)
                {
                    errors.Add($"{Path.GetFileName(file)}: id, name (en and es) and at least one tweak are required");
                    continue;
                }

                var unknown = profile.Tweaks.Where(t => !knownTweaks.Contains(t)).ToList();
                errors.AddRange(unknown.Select(t => $"{Path.GetFileName(file)}: unknown tweak '{t}'"));
                profiles.Add(profile with { Tweaks = [.. profile.Tweaks.Where(knownTweaks.Contains).Distinct()] });
            }
            catch (JsonException ex)
            {
                errors.Add($"{Path.GetFileName(file)}: invalid JSON ({ex.Message})");
            }
        }

        return ([.. profiles.OrderBy(p => p.Order)], errors);
    }

    public static string Export(IEnumerable<string> tweakIds, string? name = null) =>
        JsonSerializer.Serialize(new ProfileFile { Name = name, Tweaks = [.. tweakIds.Distinct().Order(StringComparer.Ordinal)] }, FileOptions);

    /// <summary>Reads a profile file. Throws <see cref="InvalidDataException"/> with a readable message when it is not one.</summary>
    public static ProfileImport Import(string json, IReadOnlyCollection<string> knownTweaks)
    {
        ProfileFile? file;
        try
        {
            file = JsonSerializer.Deserialize<ProfileFile>(json, FileOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(ex.Message, ex);
        }

        if (file is null || file.Format != ProfileFile.FormatName)
        {
            throw new InvalidDataException("not a WinMedic profile");
        }

        if (file.Version > 1)
        {
            throw new InvalidDataException($"profile version {file.Version} is newer than this WinMedic");
        }

        var ids = file.Tweaks.Distinct().ToList();
        return new ProfileImport([.. ids.Where(knownTweaks.Contains)], [.. ids.Where(i => !knownTweaks.Contains(i))]);
    }
}
