using WinMedic.Core.Catalog;

namespace WinMedic.Tests;

internal sealed class InMemoryRegistry : IRegistryAccess
{
    public Dictionary<string, object> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Keys that exist without values (e.g. a service key).</summary>
    public HashSet<string> Keys { get; } = new(StringComparer.OrdinalIgnoreCase);

    private static string Key(string hive, string path, string name) => $@"{hive}\{path}\{name}";

    public object? GetValue(string hive, string path, string name) => Values.GetValueOrDefault(Key(hive, path, name));

    public void SetValue(string hive, string path, string name, string kind, object value) => Values[Key(hive, path, name)] = value;

    public void DeleteValue(string hive, string path, string name) => Values.Remove(Key(hive, path, name));

    public bool KeyExists(string hive, string path)
    {
        var prefix = $@"{hive}\{path}\";
        return Keys.Contains($@"{hive}\{path}") || Values.Keys.Any(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    public void DeleteKey(string hive, string path)
    {
        var prefix = $@"{hive}\{path}\";
        foreach (var k in Values.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            Values.Remove(k);
        }

        Keys.RemoveWhere(k => k.Equals($@"{hive}\{path}", StringComparison.OrdinalIgnoreCase) || k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }
}

internal sealed class FakeAppx(params string[] installed) : IAppxManager
{
    public HashSet<string> Installed { get; } = new(installed, StringComparer.OrdinalIgnoreCase);

    public List<string> Removed { get; } = [];

    public IReadOnlySet<string> InstalledPackages() => new HashSet<string>(Installed, StringComparer.OrdinalIgnoreCase);

    public void Remove(string packageName)
    {
        Removed.Add(packageName);
        Installed.Remove(packageName);
    }
}

internal sealed class FakeRestorePoint : IRestorePointService
{
    public string? FailWith { get; set; }

    public int Created { get; private set; }

    public void Create(string description)
    {
        if (FailWith is not null)
        {
            throw new InvalidOperationException(FailWith);
        }

        Created++;
    }
}

internal sealed class MemoryHistory : ITweakHistory
{
    public List<HistoryBatch> Batches { get; private set; } = [];

    public IReadOnlyList<HistoryBatch> Load() => [.. Batches];

    public void Save(IReadOnlyList<HistoryBatch> batches) => Batches = [.. batches];
}

internal sealed class RecordingRunner : ICommandRunner
{
    public List<string> Calls { get; } = [];

    public int Run(string command, string? args)
    {
        Calls.Add($"{command} {args}".Trim());
        return 0;
    }
}

[TestClass]
public static class EngineTests
{
    private static TweakDefinition TwoValues() => CatalogTests.Parse("""
        { "id": "start.x", "title": {"en":"X","es":"X"}, "description": {"en":"X","es":"X"}, "module": "start", "risk": 1,
          "source": "https://example.com",
          "detect": [ {"hive":"HKCU","path":"P","name":"A","equals":0}, {"hive":"HKCU","path":"P","name":"B","equals":0} ],
          "apply":  [ {"type":"registry.set","hive":"HKCU","path":"P","name":"A","kind":"dword","value":0},
                      {"type":"registry.set","hive":"HKCU","path":"P","name":"B","kind":"dword","value":0} ],
          "defaults": [ {"type":"registry.set","hive":"HKCU","path":"P","name":"A","kind":"dword","value":1},
                        {"type":"registry.delete","hive":"HKCU","path":"P","name":"B"} ] }
        """);

    public static void DetectReportsNotAppliedPartialAndApplied()
    {
        var reg = new InMemoryRegistry();
        var engine = new TweakEngine(reg);
        var tweak = TwoValues();
        Assert.Equal(TweakState.NotApplied, engine.Detect(tweak));
        reg.SetValue("HKCU", "P", "A", "dword", 0);
        Assert.Equal(TweakState.Partial, engine.Detect(tweak));
        reg.SetValue("HKCU", "P", "B", "dword", 0);
        Assert.Equal(TweakState.Applied, engine.Detect(tweak));
    }

    public static void PlanListsOnlyValuesThatWouldChange()
    {
        var reg = new InMemoryRegistry();
        reg.SetValue("HKCU", "P", "A", "dword", 0);
        reg.SetValue("HKCU", "P", "B", "dword", 1);
        var plan = new TweakEngine(reg).Plan(TwoValues());
        var change = Assert.Single(plan, _ => true, "one change");
        Assert.Equal(@"HKCU\P\B", change.Description);
        Assert.Equal("1", change.CurrentValue);
        Assert.Equal("0", change.NewValue);
        Assert.Equal(2, reg.Values.Count, "plan must not modify anything");
    }

    public static void UndoAllPutsBackTheValuesFromBeforeWinMedic()
    {
        var reg = new InMemoryRegistry();
        reg.SetValue("HKCU", "P", "A", "dword", 7);
        var tweak = TwoValues();
        var catalog = new Dictionary<string, TweakDefinition> { [tweak.Id] = tweak };
        var history = new MemoryHistory();
        var batch = new TweakBatch(new TweakEngine(reg), history, null);
        batch.Run([tweak], [], createRestorePoint: false);
        reg.SetValue("HKCU", "P", "A", "dword", 1); // a Windows update undoes half of it, and it is applied again
        batch.Run([tweak], [], createRestorePoint: false);

        Assert.Equal(1, TweakBatch.Pending(history.Load(), catalog).Count, "pending");
        var result = batch.UndoAll(catalog);
        Assert.Equal(1, result.Succeeded);
        Assert.Equal<object?>(7, reg.GetValue("HKCU", "P", "A"), "the value before the first change, not the last one");
        Assert.Equal<object?>(null, reg.GetValue("HKCU", "P", "B"), "a value WinMedic created");
        Assert.Equal(0, TweakBatch.Pending(history.Load(), catalog).Count, "nothing left");
    }

    public static void AnEditedHistoryCannotWriteOtherValues()
    {
        var reg = new InMemoryRegistry();
        var tweak = TwoValues();
        new TweakEngine(reg).Revert(tweak, [
            new RegistrySnapshot("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "evil", true, "string", "evil.exe"),
            new RegistrySnapshot("HKCU", "P", "A", true, "dword", "5"),
        ]);
        Assert.Equal<object?>(5, reg.GetValue("HKCU", "P", "A"), "its own value");
        Assert.Equal(1, reg.Values.Count, "nothing else is written");
    }

    public static void UndoRestoresPreviousValuesAndRemovesCreatedOnes()
    {
        var reg = new InMemoryRegistry();
        reg.SetValue("HKCU", "P", "A", "dword", 1); // existed before
        var engine = new TweakEngine(reg);
        var tweak = TwoValues();

        var applied = engine.Apply(tweak);
        Assert.Equal(TweakState.Applied, engine.Detect(tweak));

        engine.Undo(tweak, applied);
        Assert.Equal<object?>(1, reg.GetValue("HKCU", "P", "A"), "A restored");
        Assert.Equal<object?>(null, reg.GetValue("HKCU", "P", "B"), "B removed again");
        Assert.Equal(TweakState.NotApplied, engine.Detect(tweak));
    }

    public static void RunActionsUseTheRunnerAndExplicitUndo()
    {
        var tweak = CatalogLoader.LoadDirectory(Path.Combine(Repo.Catalog, "tweaks")).Tweaks.Single(t => t.Id == "power.hibernation-off");
        var runner = new RecordingRunner();
        var engine = new TweakEngine(new InMemoryRegistry(), runner);
        var applied = engine.Apply(tweak);
        engine.Undo(tweak, applied);
        Assert.Equal("powercfg /hibernate off", runner.Calls[0]);
        Assert.Equal("powercfg /hibernate on", runner.Calls[1]);
    }

    public static void RunActionsFailWithoutARunner()
    {
        var tweak = CatalogLoader.LoadDirectory(Path.Combine(Repo.Catalog, "tweaks")).Tweaks.Single(t => t.Id == "power.hibernation-off");
        var threw = false;
        try
        {
            new TweakEngine(new InMemoryRegistry()).Apply(tweak);
        }
        catch (TweakFailedException ex)
        {
            threw = ex.InnerException is InvalidOperationException;
        }

        Assert.True(threw, "expected TweakFailedException wrapping InvalidOperationException");
    }

    public static void EveryCatalogTweakCanBeAppliedAndUndoneInMemory()
    {
        foreach (var tweak in CatalogLoader.LoadDirectory(Path.Combine(Repo.Catalog, "tweaks")).Tweaks.Where(t => t.Undo == "snapshot"))
        {
            var reg = new InMemoryRegistry();
            var engine = new TweakEngine(reg);
            var applied = engine.Apply(tweak);
            Assert.Equal(TweakState.Applied, engine.Detect(tweak), $"{tweak.Id} detect after apply");
            engine.Undo(tweak, applied);
            Assert.Equal(0, reg.Values.Count, $"{tweak.Id} leaves nothing behind after undo");
        }
    }

    private static List<TweakDefinition> Catalog() => [.. CatalogLoader.LoadDirectory(Path.Combine(Repo.Catalog, "tweaks")).Tweaks];

    public static void ServiceTweaksNeverCreateKeysAndRestoreTheStartType()
    {
        var tweak = Catalog().Single(t => t.Id == "performance.service-fax");
        var reg = new InMemoryRegistry();
        var engine = new TweakEngine(reg);

        // No Fax service on this PC: hidden, and applying it must not invent a service key.
        Assert.False(engine.IsAvailable(tweak), "missing service is not available");
        engine.Apply(tweak);
        Assert.Equal(0, reg.Values.Count, "no key created for a missing service");

        reg.SetValue("HKLM", @"SYSTEM\CurrentControlSet\Services\Fax", "Start", "dword", 3);
        Assert.True(engine.IsAvailable(tweak), "existing service is available");
        Assert.Equal(TweakState.NotApplied, engine.Detect(tweak));
        var applied = engine.Apply(tweak);
        Assert.Equal<object?>(4, reg.GetValue("HKLM", @"SYSTEM\CurrentControlSet\Services\Fax", "Start"));
        Assert.Equal(TweakState.Applied, engine.Detect(tweak));
        engine.Undo(tweak, applied);
        Assert.Equal<object?>(3, reg.GetValue("HKLM", @"SYSTEM\CurrentControlSet\Services\Fax", "Start"), "start type restored");
    }

    public static void AppRemovalUsesTheAppManagerAndIsUndoneFromTheStore()
    {
        var tweak = Catalog().Single(t => t.Id == "debloat.teams-personal");
        var appx = new FakeAppx("MSTeams", "Microsoft.WindowsCalculator");
        var engine = new TweakEngine(new InMemoryRegistry(), null, appx);
        Assert.True(engine.IsAvailable(tweak), "available while installed");
        Assert.Equal(TweakState.NotApplied, engine.Detect(tweak)); // one package left: still installed
        Assert.Equal(1, engine.Plan(tweak).Count, "only the installed package is listed");

        engine.Apply(tweak);
        Assert.Equal("MSTeams", Assert.Single(appx.Removed, _ => true, "one removal"));
        Assert.Equal(TweakState.Applied, engine.Detect(tweak));
        Assert.False(TweakEngine.CanRevert(tweak, hasSnapshot: true), "apps come back from the Store");

        var nothing = new TweakEngine(new InMemoryRegistry(), null, new FakeAppx());
        Assert.False(nothing.IsAvailable(tweak), "hidden when the app is not installed");
    }

    public static void AppTweaksAreHiddenWhenTheAppListCannotBeRead()
    {
        var tweak = Catalog().Single(t => t.Id == "debloat.news");
        var engine = new TweakEngine(new InMemoryRegistry(), null, new BrokenAppx());
        Assert.False(engine.IsAvailable(tweak), "unknown app list hides app tweaks");
        Assert.Equal(TweakState.NotApplied, engine.Detect(tweak));
    }

    private sealed class BrokenAppx : IAppxManager
    {
        public IReadOnlySet<string> InstalledPackages() => throw new InvalidOperationException("PowerShell is blocked");

        public void Remove(string packageName) => throw new InvalidOperationException("PowerShell is blocked");
    }

    public static void RevertWithoutSnapshotRestoresTheWindowsDefault()
    {
        var tweak = Catalog().Single(t => t.Id == "explorer.show-file-extensions");
        var reg = new InMemoryRegistry();
        reg.SetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", "dword", 0); // set by hand
        var engine = new TweakEngine(reg);
        Assert.Equal(TweakState.Applied, engine.Detect(tweak));
        engine.Revert(tweak, null);
        Assert.Equal<object?>(1, reg.GetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt"));
    }

    public static void ClassicContextMenuKeyIsRemovedOnUndo()
    {
        var tweak = Catalog().Single(t => t.Id == "explorer.classic-context-menu");
        var reg = new InMemoryRegistry();
        var engine = new TweakEngine(reg);
        var applied = engine.Apply(tweak);
        Assert.Equal(TweakState.Applied, engine.Detect(tweak));
        Assert.Equal<object?>("", reg.GetValue("HKCU", @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "(default)"));
        engine.Undo(tweak, applied);
        Assert.Equal(0, reg.Values.Count, "whole CLSID key removed");
    }

    public static void SnapshotsKeepBinaryAndMultiStringValues()
    {
        var tweak = TwoValues();
        var reg = new InMemoryRegistry();
        reg.SetValue("HKCU", "P", "A", "binary", new byte[] { 1, 2, 255 });
        reg.SetValue("HKCU", "P", "B", "multistring", new[] { "x", "y" });
        var engine = new TweakEngine(reg);
        var applied = engine.Apply(tweak);
        engine.Undo(tweak, applied);
        Assert.True(reg.GetValue("HKCU", "P", "A") is byte[] { Length: 3 } b && b[2] == 255, "binary restored");
        Assert.True(reg.GetValue("HKCU", "P", "B") is string[] { Length: 2 } m && m[1] == "y", "multi-string restored");
    }

    public static void EveryCatalogTweakDetectsItsOwnChangeAndRevertsToDefaults()
    {
        foreach (var tweak in Catalog().Where(t => t.Undo == "snapshot"))
        {
            var reg = new InMemoryRegistry();
            foreach (var c in tweak.Detect.Where(c => c.Type == "service"))
            {
                reg.Keys.Add($@"HKLM\{TweakEngine.ServicePath(c.Name)}");
            }

            var engine = new TweakEngine(reg);
            Assert.True(engine.IsAvailable(tweak), $"{tweak.Id} available");
            engine.Apply(tweak);
            Assert.Equal(TweakState.Applied, engine.Detect(tweak), $"{tweak.Id} detect after apply");
            engine.Revert(tweak, null);
            Assert.True(engine.Detect(tweak) != TweakState.Applied, $"{tweak.Id} defaults undo the change");
        }
    }

    public static void BatchStopsBeforeChangingAnythingWhenTheRestorePointFails()
    {
        var reg = new InMemoryRegistry();
        var history = new MemoryHistory();
        var batch = new TweakBatch(new TweakEngine(reg), history, new FakeRestorePoint { FailWith = "System Restore is off" });
        var result = batch.Run([TwoValues()], [], createRestorePoint: true);
        Assert.True(result.Aborted, "aborted");
        Assert.Equal("System Restore is off", result.RestorePointError);
        Assert.Equal(0, reg.Values.Count, "nothing changed");
        Assert.Empty(history.Batches, "nothing recorded");
    }

    public static void BatchAppliesRecordsAndUndoesTheLastChanges()
    {
        var catalog = Catalog().ToDictionary(t => t.Id);
        var reg = new InMemoryRegistry();
        reg.SetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", "dword", 1);
        var history = new MemoryHistory();
        var restore = new FakeRestorePoint();
        var engine = new TweakEngine(reg);
        var batch = new TweakBatch(engine, history, restore);

        var result = batch.Run([catalog["explorer.show-file-extensions"], catalog["privacy.advertising-id"]], [], createRestorePoint: true);
        Assert.False(result.Aborted, "not aborted");
        Assert.Equal(1, restore.Created, "one restore point for the whole batch");
        Assert.Equal(2, result.Succeeded);
        Assert.Equal("explorer", result.Restart);
        Assert.Equal(1, history.Batches.Count, "one history batch");
        Assert.True(TweakBatch.LastSnapshot(history.Batches, "explorer.show-file-extensions") is { Count: 1 }, "snapshot kept");

        var undo = batch.UndoLast(catalog);
        Assert.Equal(2, undo.Succeeded);
        Assert.Equal<object?>(1, reg.GetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt"), "previous value back");
        Assert.Equal<object?>(null, reg.GetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled"), "created value removed");
        Assert.Empty(history.Batches, "undone batch leaves the history");
    }

    public static void OneFailingTweakDoesNotStopTheRest()
    {
        var catalog = Catalog().ToDictionary(t => t.Id);
        var history = new MemoryHistory();
        // No command runner: the hibernation tweak fails, the registry one still applies.
        var batch = new TweakBatch(new TweakEngine(new InMemoryRegistry()), history, null);
        var result = batch.Run([catalog["power.hibernation-off"], catalog["privacy.advertising-id"]], [], createRestorePoint: false);
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(1, result.Failed);
        Assert.False(result.Outcomes.Single(o => o.TweakId == "power.hibernation-off").Success, "hibernation failed");
        Assert.Equal(2, history.Batches[0].Entries.Count, "failed tweak recorded too, for its snapshot");
    }

    public static void RevertingUsesTheSnapshotWinMedicTook()
    {
        var catalog = Catalog().ToDictionary(t => t.Id);
        var tweak = catalog["privacy.advertising-id"];
        var reg = new InMemoryRegistry();
        reg.SetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", "dword", 5); // unusual previous value
        var history = new MemoryHistory();
        var batch = new TweakBatch(new TweakEngine(reg), history, null);
        batch.Run([tweak], [], createRestorePoint: false);
        batch.Run([], [tweak], createRestorePoint: false);
        Assert.Equal<object?>(5, reg.GetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled"), "snapshot, not the default 1");
    }

    public static void HistoryFileRoundTripsAndSurvivesDamage()
    {
        var dir = Path.Combine(Path.GetTempPath(), "winmedic-history-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(dir, "history.json");
            var history = new JsonTweakHistory(path);
            Assert.Empty(history.Load(), "no file yet");
            var batch = new HistoryBatch(DateTimeOffset.Now,
                [new HistoryEntry("privacy.x", HistoryEntry.Applied, [new RegistrySnapshot("HKCU", "P", "A", true, "dword", "1")])]);
            history.Save([batch]);
            var loaded = Assert.Single(history.Load(), _ => true, "one batch");
            Assert.Equal("1", loaded.Entries[0].Snapshots[0].Value);

            File.WriteAllText(path, "{ not json");
            Assert.Empty(history.Load(), "damaged file starts again");
            Assert.True(File.Exists(path + ".bad"), "damaged copy kept");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    public static void UndoSkipsValuesThatNeverChanged()
    {
        // A protected key: reading works, writing throws. Undoing a tweak that never changed it must not touch it.
        var reg = new ReadOnlyRegistry();
        var engine = new TweakEngine(reg);
        var tweak = TwoValues();
        engine.Revert(tweak, [new RegistrySnapshot("HKCU", "P", "A", false, null, null), new RegistrySnapshot("HKCU", "P", "B", false, null, null)]);
    }

    public static void AccessDeniedBecomesAnActionableMessage()
    {
        WinMedic.Core.Localization.Text.SetLanguage("en");
        Assert.Contains("Windows Settings", TweakBatch.Describe(new UnauthorizedAccessException("Attempted to perform an unauthorized operation.")));
        Assert.Equal("boom", TweakBatch.Describe(new InvalidOperationException("boom")));
    }

    public static void CatalogDoesNotWriteKeysWindowsProtects()
    {
        Assert.None(Catalog().SelectMany(t => t.Apply), a => a.Path?.EndsWith(@"Microsoft\Dsh", StringComparison.OrdinalIgnoreCase) == true || a.Name == "TaskbarDa",
            "UCPD-protected values always fail");
    }

    private sealed class ReadOnlyRegistry : IRegistryAccess
    {
        public object? GetValue(string hive, string path, string name) => null;

        public void SetValue(string hive, string path, string name, string kind, object value) => throw new UnauthorizedAccessException();

        public void DeleteValue(string hive, string path, string name) => throw new UnauthorizedAccessException();

        public bool KeyExists(string hive, string path) => false;

        public void DeleteKey(string hive, string path) => throw new UnauthorizedAccessException();
    }
}
