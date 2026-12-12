using System.Text.Json;
using WinMedic.Core.Catalog;
using WinMedic.Core.Storage;

namespace WinMedic.Tests;

[TestClass]
public static class CatalogTests
{
    public static void RepositoryTweakCatalogIsValid()
    {
        var result = CatalogLoader.LoadDirectory(Path.Combine(Repo.Catalog, "tweaks"));
        Assert.Empty(result.Errors, "catalog errors");
        Assert.True(result.Tweaks.Count >= 10, $"expected at least 10 tweaks, got {result.Tweaks.Count}");
    }

    public static void EveryTweakFileIsNamedAfterItsId()
    {
        foreach (var t in CatalogLoader.LoadDirectory(Path.Combine(Repo.Catalog, "tweaks")).Tweaks)
        {
            Assert.Equal(t.Id + ".json", Path.GetFileName(t.SourceFile), "file name");
        }
    }

    public static void RepositoryCleanerCatalogIsValid()
    {
        var (cleaners, errors) = CleanerCatalog.LoadDirectory(Path.Combine(Repo.Catalog, "cleaners"));
        Assert.Empty(errors, "cleaner errors");
        Assert.True(cleaners.Count >= 20, $"expected at least 20 cleaners, got {cleaners.Count}");
        Assert.None(cleaners, c => c.Deletable && c.Category is CleanerCategory.UserData or CleanerCategory.VirtualDisk or CleanerCategory.System, "unsafe deletable");
    }

    internal static System.Text.Json.JsonElement Json(string raw) => System.Text.Json.JsonDocument.Parse(raw).RootElement.Clone();

    public static void ValidatorRejectsUnsafeDefinitions()
    {
        var good = Parse("""
            { "id": "privacy.x", "title": {"en":"X","es":"X"}, "description": {"en":"X","es":"X"}, "module": "privacy", "risk": 1,
              "source": "https://learn.microsoft.com/x",
              "detect": [{"hive":"HKCU","path":"Software\\X","name":"A","equals":0}],
              "apply": [{"type":"registry.set","hive":"HKCU","path":"Software\\X","name":"A","kind":"dword","value":0}],
              "defaults": [{"type":"registry.delete","hive":"HKCU","path":"Software\\X","name":"A"}] }
            """);
        Assert.Empty(CatalogLoader.Validate(good), "good tweak");
        Assert.True(CatalogLoader.Validate(good with { Defaults = [] }).Count > 0, "snapshot undo without Windows defaults");
        Assert.True(CatalogLoader.Validate(good with { Risk = 2, Recommended = true }).Count > 0, "advanced tweaks cannot be recommended");
        Assert.True(CatalogLoader.Validate(good with { Restart = "later" }).Count > 0, "unknown restart");

        var app = good with
        {
            Module = "debloat", Undo = "store", StoreQuery = "News", Defaults = [],
            Detect = [new RegistryCondition { Type = "appx", Name = "Microsoft.BingNews" }],
            Apply = [new TweakAction { Type = "appx.remove", Name = "Microsoft.BingNews" }],
        };
        Assert.Empty(CatalogLoader.Validate(app), "app removal");
        Assert.True(CatalogLoader.Validate(app with { Apply = [new TweakAction { Type = "appx.remove", Name = "*Xbox*" }] }).Count > 0, "wildcard package");
        Assert.True(CatalogLoader.Validate(app with { StoreQuery = null }).Count > 0, "store undo without a query");

        var service = good with
        {
            Requires = new TweakRequirements { Admin = true },
            Detect = [new RegistryCondition { Type = "service", Name = "Fax", Expected = Json("4") }],
            Apply = [new TweakAction { Type = "service.start", Name = "Fax", Value = Json("4") }],
            Defaults = [new TweakAction { Type = "service.start", Name = "Fax", Value = Json("3") }],
        };
        Assert.Empty(CatalogLoader.Validate(service), "service tweak");
        Assert.True(CatalogLoader.Validate(service with { Requires = new TweakRequirements() }).Count > 0, "service without admin");
        Assert.True(CatalogLoader.Validate(service with { Apply = [new TweakAction { Type = "service.start", Name = "Fax", Value = Json("1") }] }).Count > 0,
            "boot start type");
        Assert.True(CatalogLoader.Validate(good with { Undo = "actions", UndoActions = [new TweakAction { Type = "registry.deletekey", Hive = "HKCU", Path = "Software\\Microsoft" }] }).Count > 0,
            "deleting a key outside CLSID");

        Assert.True(CatalogLoader.Validate(good with { Source = "http://example.com" }).Count > 0, "http source");
        Assert.True(CatalogLoader.Validate(good with { Risk = 4 }).Count > 0, "risk out of range");
        Assert.True(CatalogLoader.Validate(good with { Id = "NoModule" }).Count > 0, "bad id");
        Assert.True(CatalogLoader.Validate(good with { Title = new LocalizedText { En = "X" } }).Count > 0, "missing Spanish");

        var hklm = good with { Apply = [good.Apply[0] with { Hive = "HKLM" }] };
        Assert.True(CatalogLoader.Validate(hklm).Count > 0, "HKLM without admin");
        Assert.Empty(CatalogLoader.Validate(hklm with { Requires = new TweakRequirements { Admin = true } }), "HKLM with admin");

        var run = good with { Requires = new TweakRequirements { Admin = true }, Apply = [new TweakAction { Type = "run", Command = "powercfg", Args = "/x" }] };
        Assert.True(CatalogLoader.Validate(run).Count > 0, "run with snapshot undo");
        Assert.True(CatalogLoader.Validate(run with { Apply = [new TweakAction { Type = "run", Command = "cmd", Args = "/c del" }], Undo = "actions", UndoActions = [new TweakAction { Type = "run", Command = "powercfg" }] }).Count > 0,
            "command not on the allow-list");
    }

    public static void CleanerValidatorRejectsDeletingUserData()
    {
        var c = new CleanerDefinition { Id = "x", Name = new() { En = "X", Es = "X" }, Category = CleanerCategory.UserData, Paths = ["%TEMP%"], Deletable = true };
        Assert.True(CleanerCatalog.Validate(c).Count > 0, "user data deletable");
        Assert.True(CleanerCatalog.Validate(c with { Category = CleanerCategory.Cache, Regenerates = false }).Count > 0, "non-regenerable cache deletable");
        Assert.Empty(CleanerCatalog.Validate(c with { Category = CleanerCategory.Cache, Regenerates = true }), "regenerable cache");
    }

    public static void ExpandPathReplacesVariables()
    {
        var env = new Dictionary<string, string> { ["LOCALAPPDATA"] = @"C:\Users\me\AppData\Local" };
        Assert.Equal(@"C:\Users\me\AppData\Local\NVIDIA\DXCache", CleanerCatalog.ExpandPath(@"%LOCALAPPDATA%\NVIDIA\DXCache", n => env.GetValueOrDefault(n)));
        Assert.Equal(@"%UNKNOWN%\x", CleanerCatalog.ExpandPath(@"%UNKNOWN%\x", _ => null));
        Assert.Equal("100%", CleanerCatalog.ExpandPath("100%", _ => null));
    }

    internal static TweakDefinition Parse(string json) =>
        JsonSerializer.Deserialize<TweakDefinition>(json, CatalogLoader.JsonOptions)!;
}
