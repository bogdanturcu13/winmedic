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
        string directory, IReadOnlyCollection<string> knownTweaks) =>
        CatalogSource.ReadFolder(directory) is { } files ? Load(files, knownTweaks) : ([], [$"Profile directory not found: {directory}"]);

    public static (IReadOnlyList<TweakProfile> Profiles, IReadOnlyList<string> Errors) Load(
        IReadOnlyList<CatalogFile> files, IReadOnlyCollection<string> knownTweaks)
    {
        var profiles = new List<TweakProfile>();
        var errors = new List<string>();
        foreach (var (file, text) in files)
        {
            try
            {
                var profile = JsonSerializer.Deserialize<TweakProfile>(text, CatalogLoader.JsonOptions);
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

}
