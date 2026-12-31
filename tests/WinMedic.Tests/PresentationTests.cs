using WinMedic.Core.Catalog;
using WinMedic.Core.Findings;
using WinMedic.Core.Health;
using WinMedic.Core.Maintenance;
using WinMedic.Core.Network;
using WinMedic.Core.Programs;
using WinMedic.Core.Settings;
using WinMedic.Core.Startup;
using WinMedic.Core.Localization;
using WinMedic.Core.Models;
using WinMedic.Core.Reporting;
using WinMedic.Core.Storage;
using WinMedic.Presentation;
using WinMedic.Windows;

namespace WinMedic.Tests;

internal sealed class FakeShell : IShell
{
    public List<string> Opened { get; } = [];

    public string? SavePath { get; set; }

    public bool IsAdministrator { get; set; }

    public string? AskSavePath(string suggestedName, string filter) => SavePath;

    public void OpenFolder(string path) => Opened.Add(path);

    public void OpenUrl(string url) => Opened.Add(url);

    public string? RestartArguments { get; private set; }

    public int ExplorerRestarts { get; private set; }

    public string? Installer { get; private set; }

    public void RunInstallerAndExit(string installer) => Installer = installer;

    public string? Theme { get; private set; }

    public string? Mode { get; private set; }

    public void ApplyTheme(string theme, string mode) => (Theme, Mode) = (theme, mode);

    public string? Language { get; private set; } = "unset";

    public void ApplyLanguage(string? code) => Language = code;

    public bool RestartAsAdministrator(string? arguments = null)
    {
        RestartArguments = arguments;
        return false;
    }

    public void RestartExplorer() => ExplorerRestarts++;

    public void OpenStoreSearch(string query) => Opened.Add("store:" + query);

    public string? OpenPath { get; set; }

    public string? AskOpenPath(string filter) => OpenPath;

    public void OpenSettings(string uri) => Opened.Add(uri);

    /// <summary>What the user answers to confirmations.</summary>
    public bool ConfirmAnswer { get; set; } = true;

    public List<string> Confirmations { get; } = [];

    public bool Confirm(string title, string message, string confirm)
    {
        Confirmations.Add(message);
        return ConfirmAnswer;
    }
}

internal sealed class FakeGames : Core.Games.IGameManager
{
    public List<Core.Games.GameEntry> Found { get; } = [];

    public Dictionary<string, bool> Gpu { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<Core.Games.GameEntry> Find() => Found;

    public bool UsesDedicatedGpu(string exe) => Gpu.GetValueOrDefault(exe);

    public void SetDedicatedGpu(string exe, bool on) => Gpu[exe] = on;

    public IReadOnlyList<string> DedicatedGpuPrograms() => [.. Gpu.Where(g => g.Value).Select(g => g.Key)];
}

internal sealed class FakeRecycleBin : Core.Games.IRecycleBin
{
    public long Bytes { get; set; } = 5_000_000;

    public (long Bytes, long Items) Measure() => (Bytes, Bytes > 0 ? 3 : 0);

    public void Empty() => Bytes = 0;
}

internal sealed class FakeStartup : IStartupManager
{
    public List<StartupEntry> Entries { get; } =
    [
        new("Spotify", @"C:\Users\x\AppData\Roaming\Spotify\Spotify.exe /minimized", StartupLocation.UserRun, true, null, "Spotify AB"),
        new("SecurityHealth", @"%windir%\system32\SecurityHealthSystray.exe", StartupLocation.MachineRun, true, null, "Microsoft"),
        new("OldTool", @"C:\Tools\old.exe", StartupLocation.UserRun, false, null, null),
    ];

    public IReadOnlyList<StartupEntry> List() => Entries;

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
        var i = Entries.FindIndex(e => e.Name == entry.Name);
        Entries[i] = Entries[i] with { Enabled = enabled };
    }
}

internal sealed class FakePrograms : IProgramManager
{
    public bool WinGetAvailable { get; set; } = true;

    public HashSet<string> InstalledIds { get; } = new(StringComparer.OrdinalIgnoreCase) { "VideoLAN.VLC" };

    public List<AvailableUpgrade> Available { get; } = [new("Git", "Git.Git", "2.40.0", "2.47.1"), new("7-Zip", "7zip.7zip", "23.01", "24.09")];

    public List<string> Installs { get; } = [];

    public List<InstalledProgram> Programs { get; } =
    [
        new(@"HKCU\Foo", "Foo Editor", "Foo Inc.", "1.0", 50 * 1024 * 1024, null, @"C:\Foo\uninst.exe", null, @"C:\Foo", false),
    ];

    public Task<IReadOnlySet<string>> InstalledIdsAsync(CancellationToken ct) => Task.FromResult<IReadOnlySet<string>>(InstalledIds);

    public Task<IReadOnlyList<AvailableUpgrade>> UpgradesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<AvailableUpgrade>>(Available);

    public Task<int> InstallAsync(string id, bool upgrade, IProgress<string> output, CancellationToken ct)
    {
        Installs.Add((upgrade ? "upgrade " : "install ") + id);
        return Task.FromResult(id == "Fail.Me" ? 1 : 0);
    }

    public IReadOnlyList<InstalledProgram> ListInstalled() => Programs;

    public Task<int> UninstallAsync(InstalledProgram program, CancellationToken ct)
    {
        Programs.RemoveAll(p => p.Key == program.Key);
        return Task.FromResult(0);
    }

    public IReadOnlyList<string> FindLeftovers(InstalledProgram program) => [@"C:\Foo"];

    public List<string> Recycled { get; } = [];

    public void RecycleFolder(string path) => Recycled.Add(path);
}

internal sealed class FakeMeasurements : IMeasurementSource
{
    public int Processes { get; set; } = 180;

    public SystemMeasurement Measure(string label) =>
        new(DateTimeOffset.Now, label, Processes, 90, 6L << 30, 16L << 30, 100L << 30, 8, null);
}

internal sealed class FakeSecurity : ISecuritySource
{
    public SecurityFacts Facts { get; set; } = new()
    {
        DefenderRealTime = true, FirewallPrivate = true, FirewallPublic = true, FirewallDomain = true, SecureBoot = true,
        MemoryIntegrity = false, SmartAppControl = 0, SystemDriveEncrypted = true, ControlledFolderAccess = false, Uac = true,
        DaysSinceLastUpdate = 5,
    };

    public SecurityFacts Read() => Facts;
}

internal sealed class FakeDns : IDnsManager
{
    public List<string> Calls { get; } = [];

    public IReadOnlyList<DnsAdapter> Adapters() => [new(12, "Wi-Fi", "{00000000-0000-0000-0000-000000000001}", ["192.168.1.1"])];

    public void Use(DnsAdapter adapter, DnsProvider provider, bool encrypted) => Calls.Add($"use {adapter.Name} {provider.Id} {encrypted}");

    public void Reset(DnsAdapter adapter) => Calls.Add("reset " + adapter.Name);
}

internal sealed class FakeRepairs : IRepairRunner
{
    public List<string> Ran { get; } = [];

    public Task<bool> RunAsync(RepairDefinition repair, IProgress<string> output, CancellationToken ct)
    {
        Ran.Add(repair.Id);
        output.Report("ok");
        return Task.FromResult(true);
    }
}

internal sealed class FakeEngine : IWinMedicEngine
{
    public DiagnosisResult? Diagnosis { get; set; }

    /// <summary>For an analysis that has not ended yet.</summary>
    public Task<DiagnosisResult>? Pending { get; set; }

    public int TweakLoads { get; private set; }

    public Task<DiagnosisResult> DiagnoseAsync(DiagnosisOptions options, IProgress<string> step, IProgress<DiagnosisResult>? hardware, CancellationToken ct)
    {
        step.Report("working");
        return Pending ?? Task.FromResult(Diagnosis!);
    }

    public ScanResult ScanFolder(string root, int depth, IProgress<long> progress, CancellationToken ct) =>
        FolderScanner.Scan(root, depth, largeFileThreshold: 1000, cancellationToken: ct);

    public IReadOnlyList<string> FixedDrives() => ["C:\\", "E:\\"];

    public (IReadOnlyList<CleanerDefinition> Cleaners, IReadOnlyList<string> Errors) LoadCleaners() => (Cleaners, []);

    public StorageSummary MeasureCleaners(IEnumerable<CleanerDefinition> cleaners) => StorageAnalyzer.Measure(cleaners, Environment);

    public CatalogLoadResult LoadTweaks()
    {
        TweakLoads++;
        return CatalogLoader.LoadDirectory(Path.Combine(Repo.Catalog, "tweaks"));
    }

    public InMemoryRegistry Registry { get; } = new();

    public FakeAppx Appx { get; } = new("Microsoft.BingNews");

    public FakeRestorePoint RestorePoint { get; } = new();

    public MemoryHistory History { get; } = new();

    public int OsBuild { get; set; } = 26100;

    public ITweakHistory TweakHistory => History;

    public TweakEngine CreateTweakEngine() => new(Registry, new RecordingRunner(), Appx);

    public TweakBatch CreateTweakBatch(TweakEngine engine) => new(engine, History, RestorePoint);

    public (IReadOnlyList<TweakProfile> Profiles, IReadOnlyList<string> Errors) LoadProfiles(IReadOnlyCollection<string> knownTweaks) =>
        ProfileCatalog.LoadDirectory(Path.Combine(Repo.Catalog, "profiles"), knownTweaks);

    public (IReadOnlyList<AppDefinition> Apps, IReadOnlyList<string> Errors) LoadApps() =>
        AppCatalog.LoadDirectory(Path.Combine(Repo.Catalog, "apps"));

    public IReadOnlyList<CleanerDefinition> Cleaners { get; set; } = [];

    public Func<string, string?>? Environment { get; set; }

    public IReadOnlyList<CleanPreview> PreviewCleanup(IEnumerable<CleanerDefinition> cleaners, CancellationToken ct) =>
        CleanerRunner.Preview(cleaners, Environment, ct: ct);

    public CleanResult Clean(IEnumerable<CleanerDefinition> cleaners, IProgress<string>? progress, CancellationToken ct) =>
        CleanerRunner.Clean(cleaners, Environment, progress: progress, ct: ct);

    public ISettingsStore Settings { get; } = new MemorySettingsStore();

    public FakeStartup StartupFake { get; } = new();

    public IStartupManager Startup => StartupFake;

    public FakeGames GamesFake { get; } = new();

    public Core.Games.IGameManager Games => GamesFake;

    public FakeRecycleBin RecycleBinFake { get; } = new();

    public Core.Games.IRecycleBin RecycleBin => RecycleBinFake;

    public FakeRepairs RepairsFake { get; } = new();

    public IRepairRunner Repairs => RepairsFake;

    public FakePrograms ProgramsFake { get; } = new();

    public IProgramManager Programs => ProgramsFake;

    public FakeMeasurements MeasurementsFake { get; } = new();

    public IMeasurementSource Measurements => MeasurementsFake;

    public IMeasurementStore MeasurementHistory { get; } = new MemoryMeasurementStore();

    public FakeSecurity SecurityFake { get; } = new();

    public ISecuritySource Security => SecurityFake;

    public FakeDns DnsFake { get; } = new();

    public IDnsManager Dns => DnsFake;

    IRegistryAccess IWinMedicEngine.Registry => Registry;

    public Task<double?> TimeDnsAsync(string server, CancellationToken ct) => Task.FromResult<double?>(server == "1.1.1.1" ? 12 : 20);

    public string? WindowsRelease { get; set; } = "25H2";

    public ReleaseInfo? Latest { get; set; }

    public Task<ReleaseInfo?> LatestReleaseAsync(string repository, CancellationToken ct) => Task.FromResult(Latest);

    public bool CanSelfUpdate { get; set; } = true;

    public Task<string> DownloadUpdateAsync(ReleaseInfo release, CancellationToken ct) => Task.FromResult(@"C:\Temp\setup.exe");
}

[TestClass]
public static class PresentationTests
{
    private const long GiB = RuleEngine.GiB;

    private static DiagnosisResult Sample()
    {
        var inv = new Inventory
        {
            CollectedAsAdmin = true,
            System = new SystemInfo("ASUSTeK", "TUF Gaming F15", "Windows 11 Pro", "26300", null, null, 32 * GiB, 16 * GiB, true),
            Volumes = [new VolumeInfo("C:", null, "NTFS", 476 * GiB, 27 * GiB)],
            MemoryModules = [new MemoryModule("A", 16 * GiB, 3200, 3200, null, null, null), new MemoryModule("B", 16 * GiB, 3200, 3200, null, null, null)],
            StartupItems = [.. Enumerable.Range(0, 20).Select(i => new StartupItem($"App{i}", "x", "HKCU"))],
        };
        return new DiagnosisResult(inv, RuleEngine.Evaluate(inv));
    }

    public static void DiagnosisShowsVerdictRecommendationsAndSummary()
    {
        Text.SetLanguage("es");
        try
        {
            var engine = new FakeEngine { Diagnosis = Sample() };
            var vm = new DiagnosisViewModel(engine, new FakeShell());
            vm.AnalyzeCommand.ExecuteAsync().GetAwaiter().GetResult();

            Assert.True(vm.HasResult, "result shown");
            Assert.Equal("Hay 2 cosas que conviene arreglar", vm.Verdict);
            Assert.Equal("Critical", vm.VerdictLevel);
            Assert.True(vm.Recommendations.Count is > 0 and <= 5, "1 to 5 recommendations");
            Assert.Equal(1, vm.Recommendations[0].Number);
            Assert.True(vm.Passed.Count > 0, "passed checks");
            Assert.Contains("(", vm.PassedHeader);
            Assert.True(vm.Summary.Any(r => r.Value.Contains("TUF", StringComparison.Ordinal)), "model in summary");
            Assert.False(vm.IsRunning, "not running after completion");
        }
        finally
        {
            Text.SetLanguage("en");
        }
    }

    public static void DiagnosisFailureIsShownNotThrown()
    {
        var vm = new DiagnosisViewModel(new FakeEngine { Diagnosis = null }, new FakeShell());
        vm.AnalyzeCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.True(vm.HasFailed, "failed state");
        Assert.True(vm.Error.Length > 0, "error message");
    }

    public static void HardwareShowsBeforeTheNetworkEnds()
    {
        Text.SetLanguage("en");
        var end = new TaskCompletionSource<DiagnosisResult>();
        var vm = new DiagnosisViewModel(new FakeEngine { Pending = end.Task }, new FakeShell());
        var run = vm.AnalyzeCommand.ExecuteAsync();
        vm.ShowHardware(Sample());
        Assert.True(vm.IsRunning && vm.HasResult, "readable while it still runs");
        Assert.True(vm.Recommendations.Count > 0, "with its recommendations");
        Assert.False(vm.SaveReportCommand.CanExecute(null), "half a report cannot be saved");
        Assert.False(vm.FixCommand.CanExecute(new Core.Findings.FixAction(Core.Findings.FixKind.Page, "cleaners", "clean")), "no fixes while it runs");

        end.SetResult(Sample());
        run.GetAwaiter().GetResult();
        Assert.Equal(ScreenState.Done, vm.State);
        var verdict = vm.Verdict;
        vm.ShowHardware(new DiagnosisResult(new Inventory(), []));
        Assert.Equal(verdict, vm.Verdict);
    }

    public static void VerdictIsNotGoodWhenPartsCouldNotBeRead()
    {
        Text.SetLanguage("en");
        var inv = new Inventory { CollectedAsAdmin = true, CollectorErrors = ["network: failed"] };
        var vm = new DiagnosisViewModel(new FakeEngine(), new FakeShell());
        vm.Show(new DiagnosisResult(inv, RuleEngine.Evaluate(inv)));
        Assert.Equal(Text.Get("ui.verdict.incomplete"), vm.Verdict);
        Assert.Equal("Attention", vm.VerdictLevel);
    }

    public static void SaveReportWritesMarkdownOrJson()
    {
        var dir = Directory.CreateTempSubdirectory("winmedic-test-").FullName;
        try
        {
            var shell = new FakeShell { SavePath = Path.Combine(dir, "r.json") };
            var vm = new DiagnosisViewModel(new FakeEngine(), shell);
            Assert.False(vm.SaveReportCommand.CanExecute(null), "nothing to save yet");
            vm.Show(Sample());
            vm.SaveReportCommand.Execute(null);
            Assert.Contains("\"Findings\"", File.ReadAllText(shell.SavePath));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    public static void PlanSpeedAcceptsCommaAndIgnoresGarbage()
    {
        Assert.Equal<double?>(600, DiagnosisViewModel.ParsePlan(" 600 "));
        Assert.Equal<double?>(300.5, DiagnosisViewModel.ParsePlan("300,5"));
        Assert.Equal<double?>(null, DiagnosisViewModel.ParsePlan("rápido"));
        Assert.Equal<double?>(null, DiagnosisViewModel.ParsePlan(""));
    }

    public static void DiskDrillsDownAndUp()
    {
        var root = Directory.CreateTempSubdirectory("winmedic-test-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "games", "lol"));
            File.WriteAllBytes(Path.Combine(root, "games", "lol", "big.bin"), new byte[5000]);
            Directory.CreateDirectory(Path.Combine(root, "docs"));
            File.WriteAllBytes(Path.Combine(root, "docs", "a.txt"), new byte[100]);

            var vm = new DiskViewModel(new FakeEngine(), new FakeShell());
            vm.Load(FolderScanner.Scan(root, 3, largeFileThreshold: 1000));

            Assert.Equal("games", vm.Folders[0].Name, "largest first");
            Assert.Equal(1.0, vm.Folders[0].Fraction);
            Assert.True(vm.Folders[0].CanOpen, "games has subfolders");
            Assert.False(vm.Folders[1].CanOpen, "docs has none");
            Assert.False(vm.CanGoUp, "at root");
            Assert.Equal(1, vm.LargeFiles.Count);

            vm.OpenCommand.Execute(vm.Folders[0]);
            Assert.Equal("lol", vm.Folders.Single().Name);
            Assert.True(vm.CanGoUp, "inside a folder");

            vm.UpCommand.Execute(null);
            Assert.Equal(2, vm.Folders.Count, "back at root");
            Assert.False(vm.CanGoUp, "at root again");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    public static void DiskPreselectsADrive()
    {
        var vm = new DiskViewModel(new FakeEngine(), new FakeShell());
        Assert.True(vm.SelectedDrive is not null, "a drive is selected");
        Assert.True(vm.ScanCommand.CanExecute(null), "can scan");
    }

    public static void CleanersGroupByCategoryWithSafeTotal()
    {
        Text.SetLanguage("en");
        var cache = new CleanerDefinition { Id = "c", Name = new() { En = "Shader cache", Es = "Caché" }, Category = CleanerCategory.Cache, Regenerates = true, Deletable = true, Paths = ["x"] };
        var vdisk = new CleanerDefinition { Id = "d", Name = new() { En = "Docker disk", Es = "Docker" }, Category = CleanerCategory.VirtualDisk, Paths = ["y"] };
        var summary = new StorageSummary([new CleanerMeasurement(cache, ["C:\\cache"], 17 * GiB), new CleanerMeasurement(vdisk, ["C:\\docker"], 12 * GiB)]);

        var vm = new CleanersViewModel(new FakeEngine(), new FakeShell());
        vm.Load(summary);
        Assert.Equal(2, vm.Groups.Count);
        Assert.Contains("17.0 GB", vm.Total);
        var item = vm.Groups[0].Items[0];
        Assert.Equal("Safe to delete", item.SafetyText);
        Assert.False(vm.Groups[1].Items[0].Deletable, "virtual disk not deletable");
    }

    private static (TweaksViewModel Vm, FakeEngine Engine, FakeShell Shell) Tweaks(bool admin = true)
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        // Already set by hand before WinMedic: shows as active.
        engine.Registry.SetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", "dword", 0);
        var shell = new FakeShell { IsAdministrator = admin };
        var vm = new TweaksViewModel(engine, shell);
        vm.EnsureLoadedAsync().GetAwaiter().GetResult();
        return (vm, engine, shell);
    }

    private static TweakItem Item(TweaksViewModel vm, string id) => vm.Items.Single(i => i.Id == id);

    public static void TweaksLoadOnceWhenThePageOpens()
    {
        var engine = new FakeEngine();
        var main = new MainViewModel(engine, new FakeShell { IsAdministrator = false });
        Assert.True(main.ShowAdminNotice, "admin notice when not elevated");
        var before = engine.TweakLoads; // the home page reads the catalog once for its profiles

        main.Selected = main.Pages.Single(p => p.Key == "tweaks");
        main.Tweaks.EnsureLoadedAsync().GetAwaiter().GetResult();
        main.Selected = main.Pages[0];
        main.Selected = main.Pages.Single(p => p.Key == "tweaks");

        Assert.Equal(1, engine.TweakLoads - before, "catalog loaded once");
        Assert.True(main.Tweaks.Groups.Count >= 5, "grouped by topic");
        Assert.Equal("Privacy", main.Tweaks.Groups[0].Title);
    }

    public static void TweaksShowStateHideWhatDoesNotApplyAndSplitAdvanced()
    {
        var (vm, engine, _) = Tweaks();
        var extensions = Item(vm, "explorer.show-file-extensions");
        Assert.True(extensions.IsApplied && extensions.IsChecked, "set by hand shows as active and checked");
        Assert.Equal("Active", extensions.StatusText);

        Assert.True(vm.Items.Any(i => i.Id == "debloat.news"), "installed app is listed");
        Assert.None(vm.Items, i => i.Id == "debloat.clipchamp", "app that is not installed is hidden");
        Assert.None(vm.Items, i => i.Id.StartsWith("performance.service-", StringComparison.Ordinal), "missing services are hidden");

        Assert.None(vm.Groups.SelectMany(g => g.Items), i => i.IsAdvanced, "Essentials has no advanced settings");
        vm.ShowAdvanced = true;
        Assert.True(vm.Groups.SelectMany(g => g.Items).All(i => i.IsAdvanced) && vm.Groups.Count > 0, "Advanced has only advanced ones");
        Assert.True(vm.ShowAdvancedNote, "warning on the Advanced tab");

        engine.OsBuild = 19045;
        var (old, _, _) = (new TweaksViewModel(engine, new FakeShell()), 0, 0);
        old.EnsureLoadedAsync().GetAwaiter().GetResult();
        Assert.None(old.Items, i => i.Id == "ai.recall-snapshots-off", "Windows 11 24H2 setting hidden on Windows 10");
    }

    public static void CheckingBoxesMakesPendingChangesAndDiscardResetsThem()
    {
        var (vm, _, _) = Tweaks();
        Assert.False(vm.HasPending, "nothing pending at first");
        Item(vm, "privacy.advertising-id").IsChecked = true;
        Item(vm, "explorer.show-file-extensions").IsChecked = false;
        Assert.Equal(2, vm.PendingCount);
        Assert.Equal("2 changes pending", vm.PendingText);
        Assert.Equal("Will be undone", Item(vm, "explorer.show-file-extensions").StatusText);
        Assert.True(vm.ApplyCommand.CanExecute(null), "apply enabled");

        vm.DiscardCommand.Execute(null);
        Assert.False(vm.HasPending, "discarded");
    }

    public static void RecommendedPresetOnlyAddsSafeSettings()
    {
        var (vm, _, _) = Tweaks();
        vm.SelectRecommendedCommand.Execute(null);
        Assert.True(vm.PendingCount > 15, "many recommended settings");
        Assert.None(vm.Items.Where(i => i.WillApply), i => i.IsAdvanced || !i.IsRecommended, "only recommended essentials");
    }

    public static void SearchFindsAcrossTabsIgnoringAccents()
    {
        var (vm, _, _) = Tweaks();
        Text.SetLanguage("es");
        vm.SearchText = "diagnostico obligatorios";
        var found = vm.Groups.SelectMany(g => g.Items).ToList();
        Assert.True(found.Count > 0, "accent-insensitive match");
        Text.SetLanguage("en");
        vm.SearchText = "zzzz-nothing";
        Assert.Empty(vm.Groups, "no groups");
        Assert.Contains("zzzz-nothing", vm.NoResultsText);
    }

    public static void ApplyCreatesARestorePointAppliesAndRefreshes()
    {
        var (vm, engine, shell) = Tweaks();
        Item(vm, "privacy.advertising-id").IsChecked = true;
        Item(vm, "start.explorer-ads").IsChecked = true;
        vm.ApplyCommand.ExecuteAsync().GetAwaiter().GetResult();

        Assert.Equal(1, engine.RestorePoint.Created, "restore point first");
        Assert.Equal<object?>(0, engine.Registry.GetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled"));
        Assert.True(Item(vm, "privacy.advertising-id").IsApplied, "state refreshed after applying");
        Assert.False(vm.HasPending, "nothing pending after applying");
        Assert.Contains("2 changes done", vm.ResultText);
        Assert.True(vm.ShowRestartExplorer, "offers to restart File Explorer");
        vm.RestartExplorerCommand.Execute(null);
        Assert.Equal(1, shell.ExplorerRestarts);

        Assert.True(vm.UndoLastCommand.CanExecute(null), "undo available");
        vm.UndoLastCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal<object?>(null, engine.Registry.GetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled"), "undone");
        Assert.False(Item(vm, "privacy.advertising-id").IsApplied, "state refreshed after undo");
    }

    public static void RestorePointFailureChangesNothingAndOffersToContinue()
    {
        var (vm, engine, _) = Tweaks();
        engine.RestorePoint.FailWith = "System Restore is turned off";
        Item(vm, "privacy.advertising-id").IsChecked = true;
        vm.ApplyCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Contains("System Restore is turned off", vm.ResultText);
        Assert.True(vm.ShowApplyWithoutRestore, "offers to apply without a restore point");
        Assert.True(vm.HasPending, "the selection is kept");
        Assert.Equal<object?>(null, engine.Registry.GetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled"), "nothing changed");

        vm.ApplyWithoutRestoreCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal<object?>(0, engine.Registry.GetValue("HKCU", @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled"), "applied");
    }

    public static void RemovedAppsCannotBeUncheckedAndOfferTheStore()
    {
        var (vm, engine, shell) = Tweaks();
        Item(vm, "debloat.news").IsChecked = true;
        vm.ApplyCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal("Microsoft.BingNews", engine.Appx.Removed.Single());

        var news = Item(vm, "debloat.news");
        Assert.True(news.IsApplied && !news.CanToggle && news.ShowReinstall, "removed app: no uncheck, reinstall link");
        news.IsChecked = false;
        Assert.True(news.IsChecked, "cannot be unchecked");
        vm.ReinstallCommand.Execute(news);
        Assert.Equal("store:Microsoft News", shell.Opened.Last());
    }

    public static void WithoutAdminTheSelectionTravelsToTheElevatedApp()
    {
        var (vm, _, shell) = Tweaks(admin: false);
        Item(vm, "privacy.advertising-id").IsChecked = true;
        Item(vm, "explorer.show-file-extensions").IsChecked = false;
        Assert.True(vm.NeedsAdmin, "needs admin");
        Assert.False(vm.ApplyCommand.CanExecute(null), "cannot apply without admin");
        vm.RestartAsAdminCommand.Execute(null);
        Assert.Equal("--tweaks=+explorer.show-file-extensions,+privacy.advertising-id".Length, shell.RestartArguments!.Length);
        Assert.Contains("+privacy.advertising-id", shell.RestartArguments);
        Assert.Contains("-explorer.show-file-extensions", shell.RestartArguments);

        var (elevated, _, _) = Tweaks();
        elevated.Preselect(shell.RestartArguments["--tweaks=".Length..]);
        Assert.True(Item(elevated, "privacy.advertising-id").WillApply, "checked again");
        Assert.True(Item(elevated, "explorer.show-file-extensions").WillRevert, "unchecked again");
    }

    public static void NavigationIgnoresNullSelection()
    {
        var main = new MainViewModel(new FakeEngine(), new FakeShell());
        main.Selected = null!;
        Assert.Equal("diagnosis", main.Selected.Key);
    }

    public static void SizesAreHumanReadable()
    {
        Text.SetLanguage("en");
        Assert.Equal("850 MB", Loc.Size(850L * 1024 * 1024));
        Assert.Equal("12.5 GB", Loc.Size(12L * GiB + GiB / 2));
        Assert.Equal("476 GB", Loc.Size(476 * GiB));
    }
}
