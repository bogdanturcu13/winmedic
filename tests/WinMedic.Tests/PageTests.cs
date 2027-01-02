using WinMedic.Core.Catalog;
using WinMedic.Core.Localization;
using WinMedic.Core.Maintenance;
using WinMedic.Core.Programs;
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
        Assert.Contains("settings checked", vm.ProfileText);

        vm.DiscardCommand.Execute(null);
        engine.Registry.Keys.Add(@"HKLM\SYSTEM\CurrentControlSet\Services\DiagTrack"); // a service that exists on this PC
        vm.RefreshCommand.ExecuteAsync().GetAwaiter().GetResult();
        vm.UseProfileAsync("privacy").GetAwaiter().GetResult();
        Assert.Contains("advanced", vm.ProfileText);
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
        Assert.Equal("Can be turned off", spotify.Advice);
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
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    public static void MaintenanceRunsRepairsAndDns()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var vm = new MaintenanceViewModel(engine, new FakeShell { IsAdministrator = true });
        vm.EnsureLoaded();

        vm.RunRepairCommand.ExecuteAsync(vm.Repairs.Single(r => r.Repair.Id == "dns-flush")).GetAwaiter().GetResult();
        Assert.Equal("dns-flush", engine.RepairsFake.Ran.Single());
        Assert.Equal("Clear the DNS cache: finished.", vm.RepairResult);

        Assert.Equal("Now: the router's (192.168.1.1)", vm.CurrentDns);
        vm.MeasureDnsCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal("12 ms", vm.DnsChoices[0].Latency);
        vm.DnsChoice = vm.DnsChoices.Single(c => c.Provider.Id == "quad9");
        vm.ApplyDnsCommand.Execute(null);
        Assert.Equal("use Wi-Fi quad9 True", engine.DnsFake.Calls.Single());
    }

    public static void RepairsAskBeforeTheyRun()
    {
        var engine = new FakeEngine();
        var shell = new FakeShell { IsAdministrator = true, ConfirmAnswer = false };
        var vm = new MaintenanceViewModel(engine, shell);
        vm.RunRepairCommand.ExecuteAsync(vm.Repairs[0]).GetAwaiter().GetResult();
        Assert.Contains(vm.Repairs[0].Description, shell.Confirmations.Single());
        Assert.Equal(0, engine.RepairsFake.Ran.Count);
    }

    public static void TweakCategoriesStayFoldedUntilNeeded()
    {
        var vm = new TweaksViewModel(new FakeEngine(), new FakeShell { IsAdministrator = true });
        vm.EnsureLoadedAsync().GetAwaiter().GetResult();
        Assert.True(vm.Groups.All(g => !g.IsOpen), "folded at first");
        Assert.False(vm.HasHistory, "nothing to undo yet");

        vm.SelectRecommendedCommand.Execute(null);
        Assert.True(vm.Groups.Where(g => g.Items.Any(i => i.IsPending)).All(g => g.IsOpen), "changes about to be applied are visible");

        vm.DiscardCommand.Execute(null);
        vm.SearchText = "edge";
        Assert.True(vm.Groups.Count > 0 && vm.Groups.All(g => g.IsOpen), "search results are visible");
    }

    public static void MaintenanceWithoutAdminCannotChangeAnything()
    {
        var vm = new MaintenanceViewModel(new FakeEngine(), new FakeShell { IsAdministrator = false });
        vm.EnsureLoaded();
        Assert.False(vm.RunRepairCommand.CanExecute(vm.Repairs.Single(r => r.Repair.Id == "sfc")), "sfc needs admin");
        Assert.True(vm.RunRepairCommand.CanExecute(vm.Repairs.Single(r => r.Repair.Id == "dns-flush")), "DNS cache does not");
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

    public static void ChangesComparesBeforeAndAfter()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var vm = new MeasurementsViewModel(engine);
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

    public static void ApplyingMeasuresBefore()
    {
        var (vm, engine, _) = Tweaks();
        Apply(vm, "privacy.advertising-id");
        Assert.Equal(SystemLabels.BeforeChanges, engine.MeasurementHistory.Load().Single().Label);
    }

    public static void SettingsKeepOtherPagesChanges()
    {
        var engine = new FakeEngine();
        var shell = new FakeShell();
        var vm = new SettingsViewModel(engine, shell);
        var saved = engine.Settings.Load();
        saved.GuardDismissed = ["x@1"];
        engine.Settings.Save(saved);

        vm.Zoom = 5;
        Assert.Equal(SettingsViewModel.MaxZoom, vm.Zoom);
        vm.ZoomOutCommand.Execute(null);
        Assert.Equal(1.5, vm.Zoom);
        Assert.Equal("x@1", engine.Settings.Load().GuardDismissed.Single());
        Assert.Equal(1.5, engine.Settings.Load().Zoom);

        vm.Language = vm.Languages.Single(l => l.Code == "es");
        Assert.Equal("es", engine.Settings.Load().Language);
        Assert.Equal("es", shell.Language);
    }

    public static void NavigationReachesEveryPageAndTab()
    {
        var main = new MainViewModel(new FakeEngine(), new FakeShell());
        foreach (var key in new[] { "diagnosis", "games", "tweaks", "programs", "space", "maintenance", "changes", "settings" })
        {
            main.Navigate(key);
            Assert.Equal(key, main.Selected.Key);
        }

        main.Navigate("cleaners");
        Assert.Equal(1, main.Space.Tab);
        main.Navigate("disk");
        Assert.Equal(0, main.Space.Tab);

        // Coming back from the menu always opens the disk analysis.
        main.Navigate("cleaners");
        main.Navigate("games");
        main.Navigate("space");
        Assert.Equal(0, main.Space.Tab);
        main.Navigate("about");
        Assert.Equal("settings", main.Selected.Key);
        main.Navigate("maintenance:1");
        Assert.Equal(1, main.Maintenance.Tab);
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
        Assert.Contains("Update to 99.0.0", vm.UpdateText);
        vm.DownloadCommand.Execute(null);
        Assert.Equal("https://github.com/x/y/releases/tag/v99.0.0", shell.Opened.Single());

        engine.Latest = null;
        vm.CheckUpdatesCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Contains("Could not check", vm.UpdateText);
        Assert.True(AboutViewModel.IsNewer("1.10.0", "1.9.2") && !AboutViewModel.IsNewer("1.0.0", "1.0.0") && !AboutViewModel.IsNewer("garbage", "1.0"), "versions");
    }

    public static void UninstallQueueRunsEachUninstallerInTurn()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        engine.ProgramsFake.Programs.Add(new InstalledProgram(@"HKLM\Bar", "Bar Player", "Bar Ltd", "2.1", 0, null, @"C:\Bar\u.exe", null, null, true,
            "\"C:\\Bar\\bar.exe\",0"));
        var shell = new FakeShell { IsAdministrator = true };
        var vm = new ProgramsViewModel(engine, shell);
        vm.EnsureLoadedAsync().GetAwaiter().GetResult();

        Assert.Equal("Uninstall", vm.UninstallSelectedText);
        Assert.False(vm.UninstallSelectedCommand.CanExecute(null), "nothing checked");
        foreach (var item in vm.Installed)
        {
            item.IsChecked = true;
        }

        Assert.Equal("Uninstall 2", vm.UninstallSelectedText);
        Assert.Equal(@"C:\Bar\bar.exe", vm.Installed.Single(i => i.Name == "Bar Player").Icon!.Path);
        vm.UninstallSelectedAsync().GetAwaiter().GetResult();

        var asked = shell.Confirmations.Single();
        Assert.Contains("Foo Editor", asked);
        Assert.Contains("Bar Player", asked);
        Assert.Equal(0, engine.ProgramsFake.Programs.Count);
        Assert.True(vm.Installed.All(i => i.State == UninstallState.Done && !i.CanCheck), "both done, no longer checkable");
        Assert.Equal("Done: 2 uninstalled.", vm.ResultText);
        Assert.True(vm.ShowFindLeftovers, "offers to look for leftovers");
        vm.FindLeftoversCommand.Execute(null);
        Assert.Equal(@"C:\Foo", vm.Leftovers.Single());
        Assert.Equal(0, vm.Installed.Count);
    }

    public static void IconLocationsAreReadFromDisplayIcon()
    {
        Assert.Equal(new IconLocation(@"C:\a\app.exe", 0), AppIcons.Parse("\"C:\\a\\app.exe\",0", s => s));
        Assert.Equal(new IconLocation(@"C:\a\app.exe", -101), AppIcons.Parse(@"C:\a\app.exe,-101", s => s));
        Assert.Equal(new IconLocation(@"C:\a\app.ico", 0), AppIcons.Parse(@"C:\a\app.ico", s => s));
        Assert.True(AppIcons.Parse("  ", s => s) is null, "empty");
        var programs = new[]
        {
            new InstalledProgram("k1", "VLC media player", null, null, 0, null, null, null, null, false, "vlc.exe"),
            new InstalledProgram("k2", "Git", null, null, 0, null, null, null, null, false, "git.ico"),
        };
        Assert.Equal("k1", AppIcons.MatchByName(programs, "VLC media…")!.Key);
        Assert.Equal("k2", AppIcons.MatchByName(programs, "git")!.Key);
        Assert.True(AppIcons.MatchByName(programs, "Zed") is null, "no match");
    }

    public static void CatalogAppsHaveTheirLogo()
    {
        // No source for this one yet: the view shows the icon Windows gives to programs.
        string[] pending = ["TechPowerUp.GPU-Z"];
        var folder = Path.Combine(Repo.Catalog, "..", "src", "WinMedic.App", "Assets", "apps");
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo.Catalog, "apps", "apps.json")));
        var root = json.RootElement;
        var list = root.ValueKind == System.Text.Json.JsonValueKind.Array ? root : root.EnumerateObject().First(p => p.Value.ValueKind == System.Text.Json.JsonValueKind.Array).Value;
        var ids = list.EnumerateArray().Select(a => a.GetProperty("id").GetString()!).ToList();
        var missing = ids.Where(id => !File.Exists(Path.Combine(folder, AppIcons.LogoName(id) + ".png"))).ToArray();
        Assert.Equal(string.Join(", ", pending), string.Join(", ", missing));
        Assert.Equal(ids.Count - pending.Length, Directory.GetFiles(folder, "*.png").Length);
    }

    public static void ProgramsWithoutADeclaredIconUseTheirOwnExe()
    {
        var folder = Path.Combine(Path.GetTempPath(), "wm-icon-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "unins000.exe"), "");
            File.WriteAllText(Path.Combine(folder, "Steam.exe"), "");
            InstalledProgram Program(string? icon, string? location) => new("k", "Steam", null, null, 0, null, null, null, location, false, icon);
            Assert.Equal(Path.Combine(folder, "Steam.exe"), AppIcons.For(Program(null, folder))!.Path);
            Assert.Equal("a.ico", AppIcons.For(Program("a.ico", folder))!.Path);
            Assert.True(AppIcons.For(Program(null, null)) is null, "no folder");
            Assert.True(AppIcons.For(Program(null, Path.Combine(folder, "gone"))) is null, "missing folder");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    public static void DiskOffersQuickAndFullAnalysis()
    {
        var root = Path.Combine(Path.GetTempPath(), "wm-depth-" + Guid.NewGuid().ToString("N"));
        var deep = Path.Combine(root, "a", "b", "c", "d", "e", "f", "g");
        Directory.CreateDirectory(deep);
        File.WriteAllBytes(Path.Combine(deep, "x.bin"), new byte[2000]);
        try
        {
            var vm = new DiskViewModel(new FakeEngine(), new FakeShell()) { SelectedDrive = root };
            vm.QuickScanCommand.Execute(null);
            Wait(vm);
            Assert.Equal(DiskViewModel.QuickDepth, vm.Depth);
            vm.FullScanCommand.Execute(null);
            Wait(vm);
            Assert.Equal(DiskViewModel.FullDepth, vm.Depth);
            Assert.True(vm.HasResult, "measured");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        static void Wait(DiskViewModel vm)
        {
            for (var i = 0; i < 500 && vm.IsRunning; i++)
            {
                Thread.Sleep(10);
            }
        }
    }

    public static void DiagnosisRecommendationsCarryOutTheirFix()
    {
        Text.SetLanguage("en");
        var shell = new FakeShell { IsAdministrator = true };
        var main = new MainViewModel(new FakeEngine(), shell);

        main.Diagnosis.FixAsync(new Core.Findings.FixAction(Core.Findings.FixKind.Page, "programs:2", "startup")).GetAwaiter().GetResult();
        Assert.Equal("programs", main.Selected.Key);
        Assert.Equal(2, main.Programs.Tab);

        main.Diagnosis.FixAsync(new Core.Findings.FixAction(Core.Findings.FixKind.Tweak, "power.hibernation-off", "hibernation")).GetAwaiter().GetResult();
        Assert.Equal("programs", main.Selected.Key);
        Assert.Contains("restore point", shell.Confirmations[^1]);

        main.Diagnosis.FixAsync(new Core.Findings.FixAction(Core.Findings.FixKind.Repair, "trim-on", "trim")).GetAwaiter().GetResult();
        Assert.Equal("maintenance", main.Selected.Key);
        Assert.Contains("fsutil", shell.Confirmations[^1]);

        main.Diagnosis.FixAsync(new Core.Findings.FixAction(Core.Findings.FixKind.Settings, "ms-settings:backup", "backup")).GetAwaiter().GetResult();
        Assert.Equal("ms-settings:backup", shell.Opened[^1]);
    }

    public static void EveryFindingWithAFixHasALabel()
    {
        foreach (var lang in new[] { "en", "es" })
        {
            Text.SetLanguage(lang);
            foreach (var id in new[]
                     {
                         "storage.low-space", "storage.disk-unhealthy", "storage.ssd-wear", "storage.trim-off", "storage.hibernation",
                         "power.saver-plan", "startup.too-many", "devices.errors", "devices.old-drivers", "network.slow-dns",
                         "network.many-vpns", "meta.not-admin",
                     })
            {
                var fix = Core.Findings.Fixes.For(new Core.Findings.Finding(id, "x", Core.Findings.Severity.Warning,
                    Core.Findings.Certainty.Confirmed, "t", "d"));
                Assert.True(fix is not null, id);
                Assert.True(Text.Get("fix." + fix!.Label) != "fix." + fix.Label, $"{lang}: label of {id}");
                if (fix.Kind == Core.Findings.FixKind.Repair)
                {
                    Assert.True(RepairCatalog.All.Any(r => r.Id == fix.Target), "repair exists: " + fix.Target);
                }
            }
        }

        Assert.True(Core.Findings.Fixes.For(new Core.Findings.Finding("memory.single-channel", "m", Core.Findings.Severity.Warning,
            Core.Findings.Certainty.Confirmed, "t", "d")) is null, "hardware advice has no button");
        Text.SetLanguage("en");
    }

    public static void GamesListAndGraphicsCard()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        engine.GamesFake.Found.Add(new Core.Games.GameEntry("Hollow Knight", @"C:\G\hk.exe", "Steam"));
        var shell = new FakeShell { OpenPath = @"C:\G\mine.exe" };
        var vm = new GamesViewModel(engine, shell, _ => Task.FromResult<string?>(null));
        vm.EnsureLoadedAsync().GetAwaiter().GetResult();
        Assert.Equal("Hollow Knight", vm.Games.Single().Name);
        vm.Games[0].DedicatedGpu = true;
        Assert.True(engine.GamesFake.Gpu[@"C:\G\hk.exe"], "written");
        vm.AddGameCommand.Execute(null);
        Assert.Equal(2, vm.Games.Count);
        Assert.True(engine.GamesFake.Gpu[@"C:\G\mine.exe"], "added game goes to dedicated GPU");
    }

    public static void SteamAndEpicManifestsAreRead()
    {
        var libs = Core.Games.GameLibrary.SteamLibraries("\"libraryfolders\"\n{\n \"0\" { \"path\" \"D:\\\\SteamLibrary\" } }");
        Assert.Equal(@"D:\SteamLibrary", libs.Single());
        var m = Core.Games.GameLibrary.SteamManifest("\"AppState\" { \"name\" \"Celeste\" \"installdir\" \"Celeste\" }");
        Assert.Equal("Celeste", m!.Value.Name);
        Assert.True(Core.Games.GameLibrary.SteamManifest("\"name\" \"Steamworks Common Redistributables\" \"installdir\" \"x\"") is null, "tools skipped");
        var epic = Core.Games.GameLibrary.EpicManifest("{\"DisplayName\":\"Fortnite\",\"InstallLocation\":\"C:\\\\F\",\"LaunchExecutable\":\"bin/f.exe\"}");
        Assert.Equal("Fortnite", epic!.Name);
        Assert.Equal("game.exe", Path.GetFileName(Core.Games.GameLibrary.PickExe(
            [("UnityCrashHandler64.exe", 900L), ("game.exe", 500L), ("unins000.exe", 2000L)])!));
    }

    public static void RecycleBinCanBeEmptied()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var shell = new FakeShell();
        var bin = new RecycleBinViewModel(engine, shell);
        bin.RefreshAsync().GetAwaiter().GetResult();
        Assert.True(bin.HasItems, "has items");
        bin.EmptyCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.False(bin.HasItems, "emptied");
        Assert.Equal("The Recycle Bin is empty", bin.Text);
    }

    public static void UpdatesInstallThemselves()
    {
        Text.SetLanguage("en");
        var hash = new string('a', 64);
        Assert.Equal(hash, Core.Updates.UpdateFiles.ExpectedHash($"{new string('b', 64)}  WinMedic-portable-x64.exe\n{hash} *WinMedic-Setup-x64.exe\n", "WinMedic-Setup-x64.exe"));
        Assert.True(Core.Updates.UpdateFiles.ExpectedHash("nothing", "WinMedic-Setup-x64.exe") is null, "missing");

        var engine = new FakeEngine { Latest = new ReleaseInfo("99.0.0", "https://github.com/x/y/releases/tag/v99.0.0", "https://github.com/s.exe", "https://github.com/sums") };
        var shell = new FakeShell();
        var about = new AboutViewModel(engine, shell);
        about.CheckAtStartAsync().GetAwaiter().GetResult();
        Assert.True(about.HasDownload, "newer version found at start");
        about.UpdateCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.Equal(@"C:\Temp\setup.exe", shell.Installer);

        engine.CanSelfUpdate = false;
        var portable = new FakeShell();
        var about2 = new AboutViewModel(engine, portable);
        about2.CheckAtStartAsync().GetAwaiter().GetResult();
        about2.UpdateCommand.ExecuteAsync().GetAwaiter().GetResult();
        Assert.True(portable.Installer is null, "portable copy opens the page instead");
        Assert.Contains("releases", portable.Opened[^1]);
    }

    public static void ThemeChangesAtOnce()
    {
        Text.SetLanguage("en");
        var engine = new FakeEngine();
        var shell = new FakeShell();
        var vm = new SettingsViewModel(engine, shell);
        Assert.Equal("fluent", vm.Theme.Code);
        vm.Theme = vm.Themes.Single(t => t.Code == "clinic");
        Assert.Equal("clinic", engine.Settings.Load().Theme);
        Assert.Equal("clinic", shell.Theme);
        vm.Mode = vm.Modes.Single(m => m.Code == "dark");
        Assert.Equal("dark", engine.Settings.Load().Mode);
        Assert.Equal("dark", shell.Mode);
    }
}
