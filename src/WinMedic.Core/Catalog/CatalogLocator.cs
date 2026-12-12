namespace WinMedic.Core.Catalog;

/// <summary>Finds the catalog folder (the one that contains tweaks/ and cleaners/).</summary>
public static class CatalogLocator
{
    /// <summary>
    /// Used when no catalog folder is found: the copy the portable app extracts from itself.
    /// </summary>
    public static string? Fallback { get; set; }

    /// <summary>
    /// Order: the explicit path, next to the executable, then walking up from the
    /// executable and the current folder (useful with `dotnet run`).
    /// </summary>
    public static string? Find(string? explicitPath = null)
    {
        if (explicitPath is not null)
        {
            return Directory.Exists(Path.Combine(explicitPath, "tweaks")) ? explicitPath : null;
        }

        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "catalog");
                if (Directory.Exists(Path.Combine(candidate, "tweaks")))
                {
                    return candidate;
                }
            }
        }

        return Fallback is not null && Directory.Exists(Path.Combine(Fallback, "tweaks")) ? Fallback : null;
    }
}
