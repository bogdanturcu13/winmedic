using System.Text.Json;
using System.Text.RegularExpressions;

namespace WinMedic.Core.Catalog;

public sealed record CatalogLoadResult(IReadOnlyList<TweakDefinition> Tweaks, IReadOnlyList<string> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>Loads and validates catalog/tweaks/*.json. Invalid tweaks are reported and skipped.</summary>
public static partial class CatalogLoader
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Executables a "run" action may call. Anything else is rejected.</summary>
    public static readonly IReadOnlySet<string> AllowedCommands =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "powercfg", "fsutil" };

    private static readonly HashSet<string> Hives = new(StringComparer.Ordinal) { "HKCU", "HKLM" };
    private static readonly HashSet<string> Kinds = new(StringComparer.Ordinal) { "dword", "qword", "string" };
    private static readonly HashSet<string> Modules = new(StringComparer.Ordinal)
    {
        "privacy", "debloat", "ai", "edge", "search", "start", "explorer", "personalization", "power", "storage", "network", "performance", "gaming", "startup", "update",
    };

    private static readonly HashSet<string> Restarts = new(StringComparer.Ordinal) { "none", "explorer", "signout", "reboot" };

    [GeneratedRegex("^[A-Za-z0-9_.-]+$")]
    private static partial Regex ServiceName();

    // A package name, never a wildcard: "Microsoft.BingNews", "Clipchamp.Clipchamp".
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9.-]*$")]
    private static partial Regex PackageName();

    [GeneratedRegex("^[a-z0-9]+(\\.[a-z0-9-]+)+$")]
    private static partial Regex IdPattern();

    public static CatalogLoadResult LoadDirectory(string directory)
    {
        var errors = new List<string>();
        var tweaks = new List<TweakDefinition>();
        if (!Directory.Exists(directory))
        {
            return new CatalogLoadResult(tweaks, [$"Catalog directory not found: {directory}"]);
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal))
        {
            TweakDefinition? tweak;
            try
            {
                tweak = JsonSerializer.Deserialize<TweakDefinition>(File.ReadAllText(file), JsonOptions);
            }
            catch (JsonException ex)
            {
                errors.Add($"{Path.GetFileName(file)}: invalid JSON ({ex.Message})");
                continue;
            }

            if (tweak is null)
            {
                errors.Add($"{Path.GetFileName(file)}: empty file");
                continue;
            }

            tweak = tweak with { SourceFile = file };
            var problems = Validate(tweak);
            if (problems.Count > 0)
            {
                errors.AddRange(problems.Select(p => $"{Path.GetFileName(file)}: {p}"));
                continue;
            }

            tweaks.Add(tweak);
        }

        foreach (var dup in tweaks.GroupBy(t => t.Id).Where(g => g.Count() > 1))
        {
            errors.Add($"Duplicate tweak id '{dup.Key}'");
        }

        return new CatalogLoadResult(tweaks, errors);
    }

    /// <summary>Returns the list of problems; empty means valid.</summary>
    public static IReadOnlyList<string> Validate(TweakDefinition t)
    {
        var p = new List<string>();
        if (!IdPattern().IsMatch(t.Id))
        {
            p.Add($"id '{t.Id}' must look like 'module.name' (lowercase, digits, dashes)");
        }

        if (string.IsNullOrWhiteSpace(t.Title.En) || string.IsNullOrWhiteSpace(t.Title.Es))
        {
            p.Add("title needs both 'en' and 'es'");
        }

        if (string.IsNullOrWhiteSpace(t.Description.En) || string.IsNullOrWhiteSpace(t.Description.Es))
        {
            p.Add("description needs both 'en' and 'es'");
        }

        if (!Modules.Contains(t.Module))
        {
            p.Add($"unknown module '{t.Module}'");
        }

        if (t.Risk is < 0 or > 3)
        {
            p.Add("risk must be 0-3");
        }

        if (!t.Source.StartsWith("https://", StringComparison.Ordinal))
        {
            p.Add("source must be an https URL");
        }

        if (t.Detect.Count == 0)
        {
            p.Add("detect needs at least one condition, so the current state can be shown");
        }

        if (t.Apply.Count == 0)
        {
            p.Add("apply needs at least one action");
        }

        if (!Restarts.Contains(t.Restart))
        {
            p.Add("restart must be none, explorer, signout or reboot");
        }

        if (t.Recommended && t.Risk > 1)
        {
            p.Add("only risk 0-1 tweaks can be recommended");
        }

        foreach (var c in t.Detect)
        {
            switch (c.Type)
            {
                case "registry":
                    if (!Hives.Contains(c.Hive) || string.IsNullOrWhiteSpace(c.Path) || string.IsNullOrWhiteSpace(c.Name) ||
                        c.Expected.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                    {
                        p.Add("each registry condition needs hive (HKCU/HKLM), path, name and equals");
                    }

                    break;
                case "service":
                    if (!ServiceName().IsMatch(c.Name) || c.Expected.ValueKind != JsonValueKind.Number)
                    {
                        p.Add("a service condition needs the service name and the start type number in equals");
                    }

                    break;
                case "appx":
                    if (!PackageName().IsMatch(c.Name))
                    {
                        p.Add("an appx condition needs an exact package name");
                    }

                    break;
                default:
                    p.Add($"unknown condition type '{c.Type}'");
                    break;
            }
        }

        var all = t.Apply.Concat(t.UndoActions).Concat(t.Defaults).ToList();
        var touchesMachine = t.Detect.Any(c => c.Hive == "HKLM" || c.Type == "service") ||
                             all.Any(a => a.Hive == "HKLM" || a.Type is "run" or "service.start");
        if (touchesMachine && !t.Requires.Admin)
        {
            p.Add("tweaks that change HKLM, services or run commands must set requires.admin = true");
        }

        foreach (var a in all)
        {
            p.AddRange(ValidateAction(a));
        }

        switch (t.Undo)
        {
            case "snapshot":
                if (t.Apply.Any(a => a.Type is "run" or "appx.remove" or "registry.deletekey"))
                {
                    p.Add("'run', 'appx.remove' and 'registry.deletekey' cannot be undone by snapshot; use undo = \"actions\" or \"store\"");
                }

                if (t.Defaults.Count == 0)
                {
                    p.Add("undo = \"snapshot\" needs defaults: the actions that put the Windows default back");
                }

                break;
            case "actions":
                if (t.UndoActions.Count == 0)
                {
                    p.Add("undo = \"actions\" needs undoActions");
                }

                break;
            case "store":
                if (t.Apply.Any(a => a.Type != "appx.remove") || t.Detect.Any(c => c.Type != "appx"))
                {
                    p.Add("undo = \"store\" is only for tweaks that remove apps (appx.remove, appx conditions)");
                }

                if (string.IsNullOrWhiteSpace(t.StoreQuery))
                {
                    p.Add("undo = \"store\" needs storeQuery, the name to search for in the Microsoft Store");
                }

                break;
            default:
                p.Add("undo must be \"snapshot\", \"actions\" or \"store\"");
                break;
        }

        if (t.Defaults.Any(a => a.Type is "run" or "appx.remove"))
        {
            p.Add("defaults can only set or delete registry values and service start types");
        }

        return p;
    }

    private static IEnumerable<string> ValidateAction(TweakAction a)
    {
        switch (a.Type)
        {
            case "registry.set":
                if (a.Hive is null || !Hives.Contains(a.Hive) || string.IsNullOrWhiteSpace(a.Path) || string.IsNullOrWhiteSpace(a.Name))
                {
                    yield return "registry.set needs hive (HKCU/HKLM), path and name";
                }

                if (a.Kind is null || !Kinds.Contains(a.Kind))
                {
                    yield return "registry.set needs kind: dword, qword or string";
                }

                if (a.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                {
                    yield return "registry.set needs a value";
                }

                break;
            case "registry.delete":
                if (a.Hive is null || !Hives.Contains(a.Hive) || string.IsNullOrWhiteSpace(a.Path) || string.IsNullOrWhiteSpace(a.Name))
                {
                    yield return "registry.delete needs hive (HKCU/HKLM), path and name";
                }

                break;
            case "registry.deletekey":
                if (a.Hive != "HKCU" || string.IsNullOrWhiteSpace(a.Path) || !a.Path.StartsWith(@"Software\Classes\CLSID\{", StringComparison.OrdinalIgnoreCase))
                {
                    yield return @"registry.deletekey is limited to HKCU\Software\Classes\CLSID\{...} keys";
                }

                break;
            case "service.start":
                if (a.Name is null || !ServiceName().IsMatch(a.Name))
                {
                    yield return "service.start needs the service name";
                }

                if (a.Value.ValueKind != JsonValueKind.Number || !a.Value.TryGetInt32(out var start) || start is < 2 or > 4)
                {
                    yield return "service.start value must be 2 (automatic), 3 (manual) or 4 (disabled)";
                }

                break;
            case "appx.remove":
                if (a.Name is null || !PackageName().IsMatch(a.Name))
                {
                    yield return "appx.remove needs an exact package name (no wildcards)";
                }

                break;
            case "run":
                if (a.Command is null || !AllowedCommands.Contains(a.Command))
                {
                    yield return $"run: command must be one of {string.Join(", ", AllowedCommands)}";
                }

                break;
            default:
                yield return $"unknown action type '{a.Type}'";
                break;
        }
    }
}
