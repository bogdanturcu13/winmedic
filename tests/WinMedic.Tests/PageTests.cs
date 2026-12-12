using WinMedic.Core.Catalog;
using WinMedic.Core.Localization;
using WinMedic.Core.Maintenance;
using WinMedic.Core.Storage;
using WinMedic.Presentation;

namespace WinMedic.Tests;

/// <summary>The new pages: home, changes, programs, cleanup, maintenance, security, settings, guard and profiles.</summary>
[TestClass]
internal static class PageTests
{
    private const string AdPath = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo";

    private static (TweaksViewModel Vm, FakeEngine Engine, FakeShell Shell) Tweaks(bool admin = true)
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var shell = new FakeShell { IsAdministrator = admin };
        var vm = new TweaksViewModel(engine, shell);
        vm.EnsureLoadedAsync().GetAwaiter().GetResult();
        return (vm, engine, shell);
    }

    private static void Apply(TweaksViewModel vm, params string[] ids)
    {
        foreach (var id in ids)
        {
            vm.Items.Single(i => i.Id == id).IsChecked = true;
        }

        vm.ApplyCommand.ExecuteAsync().GetAwaiter().GetResult();
    }

    public static void GuardBannerOffersToApplyAgain()
    {
        var (vm, engine, _) = Tweaks();
        Apply(vm, "privacy.advertising-id");
        Assert.False(vm.HasDrift, "nothing undone");

        engine.Registry.SetValue("HKCU", AdPath, "Enabled", "dword", 1);
        vm.RefreshCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.True(vm.HasDrift, "drift found");
        Assert.Equal("Windows undid 1 setting you applied", vm.DriftText);

        vm.ReapplyDriftCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal(0, engine.Registry.GetValue("HKCU", AdPath, "Enabled"));
        Assert.False(vm.HasDrift, "applied again");
        Assert.Equal(2, engine.RestorePoint.Created);
    }

    public static void GuardCanBeDismissedForGood()
    {
        var (vm, engine, _) = Tweaks();
        Apply(vm, "privacy.advertising-id");
        engine.Registry.SetValue("HKCU", AdPath, "Enabled", "dword", 1);
        vm.RefreshCommand.ExecuteAsync().GetAwaiter().GetResult();
        vm.DismissDriftCommand.Execute(null);
        Assert.False(vm.HasDrift, "hidden");
        Assert.Equal(1, engine.Settings.Load().GuardDismissed.Count);
        vm.RefreshCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.False(vm.HasDrift, "still hidden after reload");
    }

    public static void ProfilesCheckSettingsWithoutApplying()
    {
        var (vm, engine, _) = Tweaks();
        vm.UseProfileAsync("gaming").GetAwaiter().GetResult();
        Assert.True(vm.Items.Single(i => i.Id == "gaming.game-mode").IsChecked, "checked");
        Assert.True(vm.HasPending, "pending, not applied");
        Assert.Equal(0, engine.RestorePoint.Created);
        Assert.Contains("of «Gaming» are now checked", vm.ProfileText);

        vm.DiscardCommand.Execute(null);
        engine.Registry.Keys.Add(@"HKLM\SYSTEM\CurrentControlSet\Services\DiagTrack"); // a service that exists on this PC
        vm.RefreshCommand.ExecuteAsync().GetAwaiter().GetResult();
        vm.UseProfileAsync("privacy").GetAwaiter().GetResult();
        Assert.Contains("in Advanced", vm.ProfileText);
    }

    public static void ProfilesExportAndImport()
    {
        var file = Path.Combine(Path.GetTempPath(), "wm-profile-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var (vm, _, shell) = Tweaks();
            vm.Items.Single(i => i.Id == "privacy.advertising-id").IsChecked = true;
            shell.SavePath = file;
            vm.ExportCommand.Execute(null);
            Assert.Contains("privacy.advertising-id", File.ReadAllText(file));

            var (other, _, otherShell) = Tweaks();
            otherShell.OpenPath = file;
            other.ImportCommand.Execute(null);
            Assert.True(other.Items.Single(i => i.Id == "privacy.advertising-id").IsChecked, "imported");

            File.WriteAllText(file, "garbage");
            other.ImportCommand.Execute(null);
            Assert.Contains("could not be loaded", other.ProfileText);
        }
        finally
        {
            File.Delete(file);
        }
    }

    public static void ChangesPageListsAndUndoesEachChange()
    {
        var (tweaks, engine, shell) = Tweaks();
        engine.Registry.SetValue("HKCU", AdPath, "Enabled", "dword", 1);
        Apply(tweaks, "privacy.advertising-id");

        var changes = new ChangesViewModel(engine, shell);
        changes.RefreshCommand.ExecuteAsync().GetAwaiter().GetResult();
        var item = changes.Groups.Single().Items.Single(i => i.Record.TweakId == "privacy.advertising-id");
        Assert.True(item.CanUndo, "latest change can be undone");
        Assert.Equal("1 → 0", item.Details.Single().Values);

        changes.UndoCommand.ExecuteAsync(item).GetAwaiter().GetResult();
        Assert.Equal(1, engine.Registry.GetValue("HKCU", AdPath, "Enabled"));
        Assert.Equal(2, changes.Groups.Count);
        Assert.Equal("Undone", changes.Groups[0].Items.Single().ActionText);
        Assert.False(changes.Groups[1].Items.Single().CanUndo, "older entry is history only");
        Assert.Contains("is undone", changes.ResultText);
    }

    public static void ChangesNeedAdministratorToUndo()
    {
        var (tweaks, engine, _) = Tweaks();
        Apply(tweaks, "privacy.advertising-id");
        var changes = new ChangesViewModel(engine, new FakeShell { IsAdministrator = false });
        changes.RefreshCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.False(changes.UndoCommand.CanExecute(changes.Groups[0].Items[0]), "no undo without admin");
        Assert.True(changes.NeedsAdmin, "admin notice");
    }

    public static void ProgramsInstallUpdateAndUninstall()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var shell = new FakeShell { IsAdministrator = true };
        var vm = new ProgramsViewModel(engine, shell);
        vm.EnsureLoadedAsync().GetAwaiter().GetResult();

        var vlc = vm.AppGroups.SelectMany(g => g.Items).Single(a => a.App.Id == "VideoLAN.VLC");
        Assert.True(vlc.IsInstalled && !vlc.CanCheck, "installed apps are marked");
        var git = vm.AppGroups.SelectMany(g => g.Items).Single(a => a.App.Id == "Git.Git");
        git.IsChecked = true;
        Assert.Equal("Install 1", vm.InstallText);
        vm.InstallCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal("install Git.Git", engine.ProgramsFake.Installs.Single());
        Assert.True(git.IsInstalled, "now installed");

        vm.AppSearch = "zip";
        Assert.Equal("7-Zip", vm.AppGroups.SelectMany(g => g.Items).Single().Name);

        vm.CheckUpgradesCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal("2 programs have an update", vm.UpgradesText);
        vm.Upgrades[1].IsChecked = false;
        vm.UpgradeSelectedCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal("upgrade Git.Git", engine.ProgramsFake.Installs[^1]);
        Assert.Equal(1, vm.Upgrades.Count);

        var foo = vm.Installed.Single();
        vm.UninstallCommand.ExecuteAsync(foo).GetAwaiter().GetResult();
        Assert.Contains("Foo Editor", shell.Confirmations.Single());
        Assert.True(vm.ShowFindLeftovers, "offers to look for leftovers");
        vm.FindLeftoversCommand.Execute(null);
        Assert.Equal(@"C:\Foo", vm.Leftovers.Single());
        vm.RecycleLeftoverCommand.Execute(@"C:\Foo");
        Assert.Equal(@"C:\Foo", engine.ProgramsFake.Recycled.Single());
        Assert.False(vm.HasLeftovers, "gone");
    }

    public static void UninstallAsksFirst()
    {
        var engine = new FakeEngine();
        var shell = new FakeShell { IsAdministrator = true, ConfirmAnswer = false };
        var vm = new ProgramsViewModel(engine, shell);
        vm.EnsureLoadedAsync().GetAwaiter().GetResult();
        vm.UninstallCommand.ExecuteAsync(vm.Installed.Single()).GetAwaiter().GetResult();
        Assert.Equal(1, engine.ProgramsFake.Programs.Count);
        Assert.False(vm.ShowFindLeftovers, "nothing happened");
    }

    public static void StartupProgramsSwitchOnAndOff()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var vm = new ProgramsViewModel(engine, new FakeShell { IsAdministrator = false });
        vm.EnsureLoadedAsync().GetAwaiter().GetResult();
        Assert.Equal("2 of 3 programs start with Windows", vm.StartupText);

        var spotify = vm.Startup.Single(s => s.Name == "Spotify");
        Assert.Contains("only opens the app", spotify.Advice.ToLowerInvariant());
        spotify.IsEnabled = false;
        Assert.False(engine.StartupFake.Entries.Single(e => e.Name == "Spotify").Enabled, "written");
        Assert.Equal("1 of 3 programs start with Windows", vm.StartupText);

        var security = vm.Startup.Single(s => s.Name == "SecurityHealth");
        Assert.Equal("Warning", security.AdviceKind);
        security.IsEnabled = false;
        Assert.True(security.IsEnabled, "every-user entries need admin: switch goes back");
        Assert.Contains("administrator", vm.StartupText);
    }

    public static void CleanupPreviewsAndDeletes()
    {
        Text.SetLanguage("en");
        var root = Path.Combine(Path.GetTempPath(), "wm-cleanvm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "cache"));
        Directory.CreateDirectory(Path.Combine(root, "data"));
        File.WriteAllBytes(Path.Combine(root, "cache", "big.bin"), new byte[3 * 1024 * 1024]);
        File.WriteAllBytes(Path.Combine(root, "data", "mine.bin"), new byte[2 * 1024 * 1024]);
        try
        {
            var engine = new FakeEngine
            {
                Environment = v => v == "R" ? root : null,
                Cleaners =
                [
                    new CleanerDefinition { Id = "c", Name = new() { En = "Cache", Es = "Caché" }, Category = CleanerCategory.Cache, Paths = ["%R%/cache"], Regenerates = true, Deletable = true },
                    new CleanerDefinition { Id = "d", Name = new() { En = "Data", Es = "Datos" }, Category = CleanerCategory.UserData, Paths = ["%R%/data"] },
                ],
            };
            var shell = new FakeShell();
            var vm = new CleanersViewModel(engine, shell);
            vm.MeasureCommand.ExecuteAsync().GetAwaiter().GetResult();
            Assert.Equal(3L * 1024 * 1024, vm.SelectedBytes);
            var cache = vm.Groups.SelectMany(g => g.Items).Single(i => i.Cleaner.Id == "c");
            var data = vm.Groups.SelectMany(g => g.Items).Single(i => i.Cleaner.Id == "d");
            Assert.False(data.CanCheck || data.IsChecked, "user data can never be checked");

            vm.ToggleCommand.ExecuteAsync(cache).GetAwaiter().GetResult();
            Assert.Equal("big.bin", cache.PreviewFiles.Single().Name);

            shell.ConfirmAnswer = false;
            vm.CleanCommand.ExecuteAsync().GetAwaiter().GetResult();
            Assert.True(File.Exists(Path.Combine(root, "cache", "big.bin")), "declined: nothing deleted");

            shell.ConfirmAnswer = true;
            vm.CleanCommand.ExecuteAsync().GetAwaiter().GetResult();
            Assert.False(File.Exists(Path.Combine(root, "cache", "big.bin")), "deleted");
            Assert.True(File.Exists(Path.Combine(root, "data", "mine.bin")), "kept");
            Assert.Contains("Freed 3 MB", vm.ResultText);

            vm.ScheduledCleanup = true;
            Assert.True(engine.Scheduler.CleanupEnabled, "weekly task");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    public static void MaintenanceRunsRepairsUpdateAndDns()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var vm = new MaintenanceViewModel(engine, new FakeShell { IsAdministrator = true });
        vm.EnsureLoaded();
        Assert.Equal("Windows Update works as Windows sets it up.", vm.UpdateState);

        vm.RunRepairCommand.ExecuteAsync(vm.Repairs.Single(r => r.Repair.Id == "dns-flush")).GetAwaiter().GetResult();
        Assert.Equal("dns-flush", engine.RepairsFake.Ran.Single());
        Assert.Equal("Clear the DNS cache: finished.", vm.RepairResult);

        vm.FeatureDelay = vm.FeatureOptions.Single(o => o.Days == 180);
        vm.StayOnRelease = true;
        vm.ApplyUpdateCommand.Execute(null);
        Assert.Equal(180, engine.Registry.GetValue("HKLM", UpdatePolicy.PolicyPath, "DeferFeatureUpdatesPeriodInDays"));
        Assert.Equal("25H2", engine.Registry.GetValue("HKLM", UpdatePolicy.PolicyPath, "TargetReleaseVersionInfo"));
        Assert.Contains("Staying on version 25H2", vm.UpdateState);
        vm.RestoreUpdateCommand.Execute(null);
        Assert.Equal(0, engine.Registry.Values.Count);

        Assert.Equal("Now: the router's (192.168.1.1)", vm.CurrentDns);
        vm.MeasureDnsCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal("12 ms", vm.DnsChoices[0].Latency);
        vm.DnsChoice = vm.DnsChoices.Single(c => c.Provider.Id == "quad9");
        vm.ApplyDnsCommand.Execute(null);
        Assert.Equal("use Wi-Fi quad9 True", engine.DnsFake.Calls.Single());
    }

    public static void MaintenanceWithoutAdminCannotChangeAnything()
    {
        var vm = new MaintenanceViewModel(new FakeEngine(), new FakeShell { IsAdministrator = false });
        vm.EnsureLoaded();
        Assert.False(vm.RunRepairCommand.CanExecute(vm.Repairs.Single(r => r.Repair.Id == "sfc")), "sfc needs admin");
        Assert.True(vm.RunRepairCommand.CanExecute(vm.Repairs.Single(r => r.Repair.Id == "dns-flush")), "DNS cache does not");
        Assert.False(vm.ApplyUpdateCommand.CanExecute(null), "update needs admin");
        Assert.False(vm.ApplyDnsCommand.CanExecute(null), "dns needs admin");
    }

    public static void SecurityPageSummarises()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var shell = new FakeShell();
        var vm = new SecurityViewModel(engine, shell);
        vm.EnsureLoadedAsync().GetAwaiter().GetResult();
        Assert.Equal("1 thing to look at", vm.Summary);
        Assert.Equal("memory-integrity", vm.Items[0].Check.Key);
        vm.OpenCommand.Execute(vm.Items[0]);
        Assert.Equal("windowsdefender://coreisolation", shell.Opened.Single());
    }

    public static void HomeShowsStateAndFirstSteps()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var navigated = new List<string>();
        string? profile = null;
        var vm = new HomeViewModel(engine, new FakeShell(), navigated.Add, p =>
        {
            profile = p;
            return Task.CompletedTask;
        });
        vm.EnsureLoadedAsync().GetAwaiter().GetResult();
        Assert.True(vm.ShowFirstSteps, "first run");
        Assert.Equal("essentials", vm.SelectedProfile?.Profile.Id);
        Assert.Equal("2 open when you sign in", vm.Startup.Detail);
        Assert.Equal("Press Check to ask WinGet which programs have a new version", vm.Updates.Detail);
        Assert.Equal(0, engine.ProgramsFake.Installs.Count);
        Assert.Equal("1 thing to look at", vm.Security.Detail);
        Assert.Equal("You have not applied any setting with WinMedic yet", vm.Guard.Detail);

        vm.SelectedProfile = vm.Profiles.Single(p => p.Profile.Id == "laptop");
        vm.StartProfileCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal("laptop", profile);
        Assert.Equal("tweaks", navigated.Single());
        Assert.False(vm.ShowFirstSteps, "done");
        Assert.True(engine.Settings.Load().FirstRunDone, "remembered");

        ((AsyncRelayCommand)vm.Updates.Command).ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal("2 programs have an update", vm.Updates.Detail);
        Assert.Equal("Update", vm.Updates.ActionText);
        ((AsyncRelayCommand)vm.Updates.Command).ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal("programs:1", navigated[^1]);
    }

    public static void HomeComparesBeforeAndAfter()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var vm = new HomeViewModel(engine, new FakeShell(), _ => { }, _ => Task.CompletedTask);
        vm.LoadComparison();
        Assert.Contains("no measurements", vm.MeasureHint);

        engine.MeasurementHistory.Save([engine.Measurements.Measure(SystemLabels.BeforeChanges)]);
        vm.LoadComparison();
        Assert.Contains("Restart the PC", vm.MeasureHint);

        engine.MeasurementsFake.Processes = 150;
        vm.MeasureCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.True(vm.HasMetrics, "comparison shown");
        var processes = vm.Metrics.Single(m => m.Name == "Running processes");
        Assert.Equal("-30", processes.Difference);
        Assert.Equal("Ok", processes.Kind);
    }

    public static void ApplyingMeasuresBeforeWhenAsked()
    {
        var (vm, engine, _) = Tweaks();
        Apply(vm, "privacy.advertising-id");
        Assert.Equal(SystemLabels.BeforeChanges, engine.MeasurementHistory.Load().Single().Label);

        var settings = engine.Settings.Load();
        settings.MeasureBeforeApply = false;
        engine.Settings.Save(settings);
        Apply(vm, "privacy.feedback-requests");
        Assert.Equal(1, engine.MeasurementHistory.Load().Count);
    }

    public static void SettingsKeepOtherPagesChanges()
    {
        var engine = new FakeEngine();
        var vm = new SettingsViewModel(engine, new FakeShell());
        var saved = engine.Settings.Load();
        saved.GuardDismissed = ["x@1"];
        engine.Settings.Save(saved);

        vm.Zoom = 5;
        Assert.Equal(SettingsViewModel.MaxZoom, vm.Zoom);
        vm.ZoomOutCommand.Execute(null);
        Assert.Equal(1.5, vm.Zoom);
        Assert.Equal("x@1", engine.Settings.Load().GuardDismissed.Single());
        Assert.Equal(1.5, engine.Settings.Load().Zoom);

        vm.GuardAtSignIn = true;
        Assert.True(engine.Scheduler.GuardEnabled, "sign-in check registered");
        vm.Language = vm.Languages.Single(l => l.Code == "es");
        Assert.Equal("es", engine.Settings.Load().Language);
    }

    public static void NavigationReachesEveryPageAndTab()
    {
        var main = new MainViewModel(new FakeEngine(), new FakeShell());
        foreach (var key in new[] { "home", "diagnosis", "tweaks", "programs", "cleaners", "disk", "maintenance", "security", "changes", "settings", "about" })
        {
            main.Navigate(key);
            Assert.Equal(key, main.Selected.Key);
        }

        main.Navigate("maintenance:2");
        Assert.Equal(2, main.Maintenance.Tab);
        main.Navigate("programs:3");
        main.Programs.EnsureLoadedAsync().GetAwaiter().GetResult();
        Assert.Equal(3, main.Programs.Tab);
        main.Navigate("nowhere");
        Assert.Equal("programs", main.Selected.Key);
    }

    public static void AboutChecksForUpdatesOnlyWhenAsked()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine { Latest = new ReleaseInfo("99.0.0", "https://github.com/x/y/releases/tag/v99.0.0") };
        var shell = new FakeShell();
        var vm = new AboutViewModel(engine, shell);
        Assert.Equal(string.Empty, vm.UpdateText);
        vm.CheckUpdatesCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Contains("Version 99.0.0 is available", vm.UpdateText);
        vm.DownloadCommand.Execute(null);
        Assert.Equal("https://github.com/x/y/releases/tag/v99.0.0", shell.Opened.Single());

        engine.Latest = null;
        vm.CheckUpdatesCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Contains("could not be checked", vm.UpdateText);
        Assert.True(AboutViewModel.IsNewer("1.10.0", "1.9.2") && !AboutViewModel.IsNewer("1.0.0", "1.0.0") && !AboutViewModel.IsNewer("garbage", "1.0"), "versions");
    }

    public static void DiskFindsDuplicatesAndExportsCsv()
    {
        Text.SetLanguage("en");
        var file = Path.Combine(Path.GetTempPath(), "wm-disk-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            var shell = new FakeShell { SavePath = file };
            var vm = new DiskViewModel(new FakeEngine(), shell);
            var when = new DateTime(2026, 1, 2, 3, 4, 0);
            vm.Load(new ScanResult(@"C:\",
                [new FolderSize(@"C:\Users", 1, 5000)],
                [new LargeFile("C:/a/setup.iso", 4096, when), new LargeFile("C:/b/SETUP.iso", 4096, when), new LargeFile("C:/c/other.zip", 9000, when)],
                20000, 3, 2, 0, 0, TimeSpan.FromSeconds(1)));
            var dup = vm.Duplicates.Single();
            Assert.Equal("2 copies", dup.CopiesText);
            Assert.Equal(4096L, dup.Wasted);

            vm.ExportCommand.Execute(null);
            var lines = File.ReadAllLines(file);
            Assert.Equal("type,path,bytes,modified", lines[0]);
            Assert.Equal("folder,\"C:\\Users\",5000,", lines[1]);
            Assert.Equal(5, lines.Length);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
