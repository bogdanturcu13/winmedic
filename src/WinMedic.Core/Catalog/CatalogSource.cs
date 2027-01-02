using System.Reflection;

namespace WinMedic.Core.Catalog;

/// <summary>One JSON file of the catalog: its name (or path) and its text.</summary>
public sealed record CatalogFile(string Name, string Text);

/// <summary>
/// Where the catalog comes from. The desktop app reads the copy embedded in its own .exe, so nothing another program
/// writes to disk can change what WinMedic applies with administrator rights. The command line and the tests use a folder.
/// </summary>
public sealed class CatalogSource
{
    private readonly Func<string, IReadOnlyList<CatalogFile>?> _read;

    private CatalogSource(Func<string, IReadOnlyList<CatalogFile>?> read) => _read = read;

    /// <summary>The files of one section ("tweaks", "cleaners"…), by name. Null if the section does not exist.</summary>
    public IReadOnlyList<CatalogFile>? Files(string section) => _read(section);

    public static CatalogSource FromFolder(string root) => new(section => ReadFolder(Path.Combine(root, section)));

    /// <summary>Resources named "catalog/SECTION/FILE.json" (MSBuild may write the separators as backslashes).</summary>
    public static CatalogSource FromAssembly(Assembly assembly) => new(section =>
    {
        var prefix = "catalog/" + section + "/";
        var files = new List<CatalogFile>();
        foreach (var resource in assembly.GetManifestResourceNames())
        {
            var name = resource.Replace('\\', '/');
            if (!name.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            files.Add(new CatalogFile(name[prefix.Length..], reader.ReadToEnd()));
        }

        return files.Count == 0 ? null : [.. files.OrderBy(f => f.Name, StringComparer.Ordinal)];
    });

    internal static IReadOnlyList<CatalogFile>? ReadFolder(string directory) =>
        Directory.Exists(directory)
            ? [.. Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal).Select(f => new CatalogFile(f, File.ReadAllText(f)))]
            : null;
}
