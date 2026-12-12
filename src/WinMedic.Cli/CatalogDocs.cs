using System.Text;
using System.Text.Json;
using WinMedic.Core.Catalog;

namespace WinMedic.Cli;

/// <summary>One public Markdown page per tweak: what it changes, its source and how to undo it.</summary>
internal static class CatalogDocs
{
    public static void Write(IReadOnlyList<TweakDefinition> tweaks, string folder)
    {
        Directory.CreateDirectory(folder);
        var index = new StringBuilder("# WinMedic settings\n\n| Setting | Module | Risk | Recommended |\n| --- | --- | --- | --- |\n");
        foreach (var t in tweaks.OrderBy(t => t.Module, StringComparer.Ordinal).ThenBy(t => t.Id, StringComparer.Ordinal))
        {
            index.Append($"| [{t.Title.En}]({t.Id}.md) | {t.Module} | {t.Risk} | {(t.Recommended ? "yes" : "")} |\n");
            File.WriteAllText(Path.Combine(folder, t.Id + ".md"), Page(t));
        }

        File.WriteAllText(Path.Combine(folder, "README.md"), index.ToString());
    }

    private static string Page(TweakDefinition t)
    {
        var md = new StringBuilder();
        md.Append($"# {t.Title.En}\n\n{t.Description.En}\n\n");
        if (!string.IsNullOrWhiteSpace(t.Title.Es))
        {
            md.Append($"**Español:** {t.Title.Es}. {t.Description.Es}\n\n");
        }

        md.Append($"- Id: `{t.Id}`\n- Risk: {t.Risk} of 3\n- Restart: {t.Restart}\n- Documented by Microsoft: {(t.Documented ? "yes" : "no")}\n");
        if (t.Requires.MinBuild is int build)
        {
            md.Append($"- Minimum Windows build: {build}\n");
        }

        md.Append($"- Source: <{t.Source}>\n\n## What it changes\n\n");
        foreach (var a in t.Apply)
        {
            md.Append("- ").Append(Describe(a)).Append('\n');
        }

        md.Append("\n## How to undo it\n\n");
        md.Append(t.Undo switch
        {
            "store" => $"Reinstall it from the Microsoft Store (search for \"{t.StoreQuery ?? t.Title.En}\").\n",
            "actions" => string.Concat(t.UndoActions.Select(a => "- " + Describe(a) + "\n")),
            _ => "WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:\n\n" +
                 string.Concat(t.Defaults.Select(a => "- " + Describe(a) + "\n")),
        });
        return md.ToString();
    }

    private static string Describe(TweakAction a) => a.Type switch
    {
        "registry.set" => $"`{a.Hive}\\{a.Path}\\{a.Name}` = `{Value(a.Value)}` ({a.Kind})",
        "registry.delete" => $"Delete `{a.Hive}\\{a.Path}\\{a.Name}`",
        "registry.deletekey" => $"Delete key `{a.Hive}\\{a.Path}`",
        "service.start" => $"Service `{a.Name}` start type {Value(a.Value)}",
        "appx.remove" => $"Uninstall the app `{a.Name}` for the current user",
        "run" => $"Run `{a.Command} {a.Args}`",
        _ => a.Type,
    };

    private static string Value(JsonElement v) => v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.GetRawText();
}
