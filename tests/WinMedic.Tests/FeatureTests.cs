using System.Text.Json;
using WinMedic.Core.Catalog;
using WinMedic.Core.Health;
using WinMedic.Core.Localization;
using WinMedic.Core.Maintenance;
using WinMedic.Core.Network;
using WinMedic.Core.Programs;
using WinMedic.Core.Settings;
using WinMedic.Core.Startup;
using WinMedic.Core.Storage;

namespace WinMedic.Tests;

/// <summary>Guardian, change log, profiles, startup, cleanup, repairs, Windows Update, programs, health, DNS, treemap.</summary>
[TestClass]
internal static class FeatureTests
{
    private const string AdPath = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo";

    private static IReadOnlyDictionary<string, TweakDefinition> Catalog() =>
        CatalogLoader.LoadDirectory(Path.Combine(Repo.Catalog, "tweaks")).Tweaks.ToDictionary(t => t.Id);

    private static (TweakEngine Engine, TweakBatch Batch, InMemoryRegistry Registry, MemoryHistory History) Batch()
    {
        var registry = new InMemoryRegistry();
        var history = new MemoryHistory();
        var engine = new TweakEngine(registry, new RecordingRunner(), new FakeAppx("Microsoft.BingNews"));
        return (engine, new TweakBatch(engine, history, new FakeRestorePoint()), registry, history);
    }

    public static void GuardFindsSettingsWindowsUndid()
    {
        var catalog = Catalog();
        var (engine, batch, registry, history) = Batch();
        registry.SetValue("HKCU", AdPath, "Enabled", "dword", 1);
        batch.Run([catalog["privacy.advertising-id"]], [], createRestorePoint: false);
        Assert.Empty(TweakGuard.FindDrift(history.Load(), catalog, engine), "nothing undone yet");

        registry.SetValue("HKCU", AdPath, "Enabled", "dword", 1); // a feature update puts the default back
        var drift = TweakGuard.FindDrift(history.Load(), catalog, engine);
        Assert.Equal("privacy.advertising-id", Assert.Single(drift, _ => true, "one drifted").Tweak.Id);

        // Leaving it as it is hides it; applying it again later makes it count again.
        Assert.Empty(TweakGuard.FindDrift(history.Load(), catalog, engine, [drift[0].DismissKey]), "dismissed");
        batch.Run([catalog["privacy.advertising-id"]], [], createRestorePoint: false);
        registry.SetValue("HKCU", AdPath, "Enabled", "dword", 1);
        Assert.Equal(1, TweakGuard.FindDrift(history.Load(), catalog, engine, [drift[0].DismissKey]).Count, "new apply, new key");
    }

    public static void GuardIgnoresRevertedAndFailedSettings()
    {
        var catalog = Catalog();
        var (engine, batch, registry, history) = Batch();
        batch.Run([catalog["privacy.advertising-id"]], [], createRestorePoint: false);
        batch.Run([], [catalog["privacy.advertising-id"]], createRestorePoint: false);
        Assert.Empty(TweakGuard.FindDrift(history.Load(), catalog, engine), "user undid it on purpose");

        history.Save([new HistoryBatch(DateTimeOffset.Now, [new HistoryEntry("privacy.advertising-id", HistoryEntry.Applied, [], Failed: true)])]);
        Assert.Empty(TweakGuard.FindDrift(history.Load(), catalog, engine), "a failed apply is not drift");
    }

    public static void OldHistoryFilesStillLoad()
    {
        var json = """[{"At":"2026-10-01T10:00:00+02:00","Entries":[{"TweakId":"a","Action":"apply","Snapshots":[]}]}]""";
        var batches = JsonSerializer.Deserialize<List<HistoryBatch>>(json)!;
        Assert.False(batches[0].Entries[0].Failed, "missing Failed reads as false");
    }

    public static void ChangeLogShowsValuesBeforeAndAfter()
    {
        Text.SetLanguage("en");
        var catalog = Catalog();
        var (_, batch, registry, history) = Batch();
        registry.SetValue("HKCU", AdPath, "Enabled", "dword", 1);
        batch.Run([catalog["privacy.advertising-id"]], [], createRestorePoint: false);
        batch.Run([], [catalog["privacy.advertising-id"]], createRestorePoint: false);

        var records = ChangeLog.Build(history.Load(), catalog);
        Assert.Equal(2, records.Count);
        Assert.Equal(HistoryEntry.Reverted, records[0].Action);
        Assert.True(records[0].IsLatest && !records[1].IsLatest, "only the newest entry of a setting can be undone");
        var detail = records[1].Details.Single();
        Assert.Contains("AdvertisingInfo\\Enabled", detail.What);
        Assert.Equal("1", detail.Before);
        Assert.Equal("0", detail.After);
    }

    public static void BuiltInProfilesOnlyNameExistingSafeSettings()
    {
        var catalog = Catalog();
        var (profiles, errors) = ProfileCatalog.LoadDirectory(Path.Combine(Repo.Catalog, "profiles"), catalog.Keys.ToHashSet());
        Assert.Empty(errors, "profile errors");
        Assert.True(profiles.Count >= 6, "six profiles");
        Assert.Equal("essentials", profiles[0].Id);
        foreach (var p in profiles)
        {
            Assert.None(p.Tweaks, id => catalog[id].Risk >= 3, $"{p.Id} has no expert-only setting");
        }

        var essentials = profiles[0].Tweaks.ToHashSet();
        Assert.True(catalog.Values.Where(t => t.Recommended).All(t => essentials.Contains(t.Id)), "essentials = every recommended setting");
        Assert.False(profiles.Single(p => p.Id == "laptop").Tweaks.Contains("power.hibernation-off"), "laptops keep hibernation");
    }

    public static void ProfilesRoundTripThroughAFile()
    {
        var known = new HashSet<string> { "a.one", "b.two" };
        var json = ProfileCatalog.Export(["b.two", "a.one", "a.one"], "PC");
        var import = ProfileCatalog.Import(json, known);
        Assert.Equal("a.one,b.two", string.Join(",", import.Known));

        var foreign = ProfileCatalog.Import("""{"format":"winmedic-profile","version":1,"tweaks":["a.one","gone.away"]}""", known);
        Assert.Equal("gone.away", Assert.Single(foreign.Unknown, _ => true, "unknown"));

        foreach (var bad in new[] { "not json", """{"format":"other","tweaks":[]}""", """{"format":"winmedic-profile","version":9,"tweaks":[]}""" })
        {
            var threw = false;
            try
            {
                ProfileCatalog.Import(bad, known);
            }
            catch (InvalidDataException)
            {
                threw = true;
            }

            Assert.True(threw, "rejects " + bad);
        }
    }

    public static void StartupApprovedValuesMatchTaskManager()
    {
        Assert.True(StartupRules.IsEnabled(null), "no value: enabled");
        Assert.True(StartupRules.IsEnabled([2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]), "02 enabled");
        Assert.False(StartupRules.IsEnabled([3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8]), "03 disabled");
        Assert.True(StartupRules.IsEnabled([6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]), "06 enabled");
        Assert.False(StartupRules.IsEnabled([7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]), "07 disabled");
        var off = StartupRules.ApprovedValue(false, new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));
        Assert.Equal(12, off.Length);
        Assert.Equal((byte)3, off[0]);
        Assert.True(BitConverter.ToInt64(off, 4) > 0, "disabled time stamp");
        Assert.True(StartupRules.ApprovedValue(true, DateTimeOffset.Now).Skip(1).All(b => b == 0), "enabled has no time");
        Assert.Equal(("HKLM", StartupRules.ApprovedRoot + @"\Run32"), StartupRules.ApprovedKey(StartupLocation.MachineRun32));
    }

    public static void StartupCommandsAndAdvice()
    {
        static string? Exe(string c) => StartupRules.ExecutableOf(c, s => s.Replace("%windir%", @"C:\Windows", StringComparison.Ordinal));
        Assert.Equal(@"C:\Program Files\App\app.exe", Exe("\"C:\\Program Files\\App\\app.exe\" --tray"));
        Assert.Equal(@"C:\Windows\system32\SecurityHealthSystray.exe", Exe(@"%windir%\system32\SecurityHealthSystray.exe"));
        Assert.Equal(@"C:\Tools\x.exe", Exe(@"C:\Tools\x.exe /silent"));

        StartupEntry Entry(string name, string command) => new(name, command, StartupLocation.UserRun, true, null, null);
        Assert.Equal(StartupAdvice.Keep, Entry("SecurityHealth", "x.exe").Advice);
        Assert.Equal(StartupAdvice.Keep, Entry("RtkAudUService", @"C:\Windows\RtkAudUService64.exe").Advice);
        Assert.Equal(StartupAdvice.SafeToDisable, Entry("Spotify", @"C:\Spotify\Spotify.exe /minimized").Advice);
        Assert.Equal(StartupAdvice.None, Entry("ResetTool", @"C:\Tools\reset.exe").Advice);
    }

    public static void CleanupDeletesOnlyWhatItShould()
    {
        var root = Path.Combine(Path.GetTempPath(), "wm-clean-" + Guid.NewGuid().ToString("N"));
        var outside = Path.Combine(Path.GetTempPath(), "wm-outside-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "cache", "sub", "deeper"));
            Directory.CreateDirectory(Path.Combine(root, "temp"));
            Directory.CreateDirectory(Path.Combine(root, "keep"));
            Directory.CreateDirectory(outside);
            File.WriteAllBytes(Path.Combine(root, "cache", "a.bin"), new byte[1000]);
            File.WriteAllBytes(Path.Combine(root, "cache", "sub", "deeper", "b.bin"), new byte[500]);
            File.WriteAllBytes(Path.Combine(root, "temp", "old.tmp"), new byte[300]);
            File.WriteAllBytes(Path.Combine(root, "temp", "new.tmp"), new byte[200]);
            File.WriteAllBytes(Path.Combine(root, "keep", "mine.doc"), new byte[100]);
            File.WriteAllBytes(Path.Combine(outside, "precious.txt"), new byte[50]);
            File.SetLastWriteTimeUtc(Path.Combine(root, "temp", "old.tmp"), DateTime.UtcNow.AddDays(-3));
            Directory.CreateSymbolicLink(Path.Combine(root, "cache", "link"), outside);

            Func<string, string?> env = v => v == "ROOT" ? root : null;
            CleanerDefinition Def(string id, CleanerCategory cat, string sub, bool deletable) => new()
            {
                Id = id, Name = new() { En = id, Es = id }, Category = cat, Paths = [$"%ROOT%/{sub}"], Regenerates = cat == CleanerCategory.Cache, Deletable = deletable,
            };
            var cleaners = new[]
            {
                Def("cache", CleanerCategory.Cache, "cache", true),
                Def("temp", CleanerCategory.Temp, "temp", true),
                Def("keep", CleanerCategory.UserData, "keep", false),
            };

            var preview = CleanerRunner.Preview(cleaners, env);
            Assert.Equal(2, preview.Count);
            Assert.Equal(1500L, preview.Single(p => p.Cleaner.Id == "cache").Bytes);
            Assert.Equal(300L, preview.Single(p => p.Cleaner.Id == "temp").Bytes);

            var result = CleanerRunner.Clean(cleaners, env);
            Assert.Equal(3L, result.DeletedFiles);
            Assert.Equal(1800L, result.FreedBytes);
            Assert.True(Directory.Exists(Path.Combine(root, "cache")), "the location folder stays");
            Assert.False(Directory.Exists(Path.Combine(root, "cache", "sub")), "empty sub folders go");
            Assert.True(File.Exists(Path.Combine(root, "temp", "new.tmp")), "recent temp file kept");
            Assert.True(File.Exists(Path.Combine(root, "keep", "mine.doc")), "non-deletable untouched");
            Assert.True(File.Exists(Path.Combine(outside, "precious.txt")), "links are never followed");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            Directory.Delete(outside, recursive: true);
        }
    }

    public static void CleanerPathsExpandWildcards()
    {
        var root = Path.Combine(Path.GetTempPath(), "wm-glob-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "User Data", "Default", "Cache"));
            Directory.CreateDirectory(Path.Combine(root, "User Data", "Profile 1", "Cache"));
            Directory.CreateDirectory(Path.Combine(root, "User Data", "Profile 2"));
            var cleaner = new CleanerDefinition { Id = "x", Paths = ["%R%/User Data/*/Cache"] };
            var paths = CleanerCatalog.ResolvePaths(cleaner, v => v == "R" ? root : null);
            Assert.Equal(2, paths.Count);
            Assert.Empty(CleanerCatalog.ResolvePaths(cleaner, _ => null), "unknown variable");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    public static void CleanerCatalogIsValid()
    {
        var (cleaners, errors) = CleanerCatalog.LoadDirectory(Path.Combine(Repo.Catalog, "cleaners"));
        Assert.Empty(errors, "cleaner errors");
        Assert.True(cleaners.Count >= 35, "cleaners");
        Assert.False(cleaners.Single(c => c.Id == "windows-old").Deletable, "Windows.old is removed from Settings only");
    }

    public static void RepairsOnlyUseAllowedProgramsAndHaveText()
    {
        Assert.Empty(RepairCatalog.Validate(), "repair programs");
        foreach (var lang in new[] { "en", "es" })
        {
            Text.SetLanguage(lang);
            foreach (var r in RepairCatalog.All)
            {
                foreach (var part in new[] { "title", "description", "when" })
                {
                    var key = $"repair.{r.Id}.{part}";
                    Assert.True(Text.Get(key) != key, $"{lang}: {key}");
                }
            }
        }

        Assert.True(RepairCatalog.All.Single(r => r.Id == "windows-update-reset").Steps.OfType<RenameFolderStep>().Count() == 2, "renames, never deletes");
        Text.SetLanguage("en");
    }

    public static void WindowsUpdatePolicyRoundTrip()
    {
        var registry = new InMemoryRegistry();
        var policy = new UpdatePolicy(registry);
        Assert.Equal(new UpdateSettings(0, 0, null, null), policy.Read());

        policy.SetFeatureDeferral(90);
        policy.SetQualityDeferral(400); // clamped to 30
        policy.SetTargetRelease("25h2");
        var now = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        policy.Pause(14, now);
        var read = policy.Read(now);
        Assert.Equal(90, read.FeatureDeferDays);
        Assert.Equal(30, read.QualityDeferDays);
        Assert.Equal("25H2", read.TargetRelease);
        Assert.Equal(now.AddDays(14), read.PausedUntil);
        Assert.Equal("2026-12-26T12:00:00Z", registry.GetValue("HKLM", UpdatePolicy.UxPath, "PauseUpdatesExpiryTime"));
        Assert.Equal(null, policy.Read(now.AddDays(20)).PausedUntil);

        policy.RestoreDefaults();
        Assert.Equal(0, registry.Values.Count);

        var threw = false;
        try
        {
            policy.SetTargetRelease("latest; rm");
        }
        catch (ArgumentException)
        {
            threw = true;
        }

        Assert.True(threw, "only release names like 25H2");
    }

    public static void WinGetUpgradeTableIsParsedInAnyLanguage()
    {
        var english = "   - \r   \\ \r" + """
            Name                      Id                     Version   Available Source
            -------------------------------------------------------------------------------
            Git                       Git.Git                2.40.0    2.47.1    winget
            Microsoft Visual Studio … Microsoft.VisualStud…  17.8.0    17.12.3   winget
            7-Zip 23.01 (x64)         7zip.7zip              23.01     24.09     winget
            3 upgrades available.

            The following packages have an upgrade available, but require explicit targeting for upgrade:
            Name   Id          Version Available Source
            ----------------------------------------------
            Disc   Discord.Discord 1.0  2.0      winget
            """;
        var parsed = WinGetOutput.ParseUpgrades(english);
        Assert.Equal("Git.Git,7zip.7zip", string.Join(",", parsed.Select(u => u.Id)));
        Assert.Equal("24.09", parsed[1].Available);
        Assert.Equal("7-Zip 23.01 (x64)", parsed[1].Name);

        var spanish = """
            Nombre    Id            Versión  Disponible Origen
            --------------------------------------------------
            VLC       VideoLAN.VLC  3.0.20   3.0.21     winget
            1 actualizaciones disponibles.
            """;
        Assert.Equal("VideoLAN.VLC", WinGetOutput.ParseUpgrades(spanish).Single().Id);
        Assert.Empty(WinGetOutput.ParseUpgrades("No installed package found matching input criteria."), "no table");

        var export = """{"Sources":[{"Packages":[{"PackageIdentifier":"Git.Git"},{"PackageIdentifier":"VideoLAN.VLC"}]}]}""";
        Assert.True(WinGetOutput.ParseExport(export).SetEquals(["git.git", "videolan.vlc"]), "export ids, any case");
    }

    public static void AppCatalogIsValid()
    {
        var (apps, errors) = AppCatalog.LoadDirectory(Path.Combine(Repo.Catalog, "apps"));
        Assert.Empty(errors, "app errors");
        Assert.True(apps.Count >= 60, "apps");
        Assert.True(AppCatalog.Categories.All(c => apps.Any(a => a.Category == c)), "every category has apps");
        foreach (var lang in new[] { "en", "es" })
        {
            Text.SetLanguage(lang);
            Assert.True(AppCatalog.Categories.All(c => Text.Get("apps.category." + c) != "apps.category." + c), "category names " + lang);
        }

        Text.SetLanguage("en");
    }

    public static void MeasurementsCompareInTheRightDirection()
    {
        const long gb = 1L << 30;
        var before = new SystemMeasurement(DateTimeOffset.Now, "before-changes", 200, 100, 8 * gb, 16 * gb, 50 * gb, 12, 40);
        var after = new SystemMeasurement(DateTimeOffset.Now, "manual", 170, 99, 6 * gb, 16 * gb, 52 * gb, 7, 31);
        var rows = MeasurementComparer.Compare(before, after, b => (b / gb).ToString(System.Globalization.CultureInfo.InvariantCulture) + " GB")
            .ToDictionary(r => r.Key);
        Assert.Equal(1, rows["processes"].Direction);
        Assert.Equal(0, rows["services"].Direction);
        Assert.Equal(1, rows["memory"].Direction);
        Assert.Equal(1, rows["free"].Direction);
        Assert.Equal(1, rows["startup"].Direction);
        Assert.Equal(1, rows["boot"].Direction);
        Assert.Equal("-5", rows["startup"].Difference);
        Assert.False(MeasurementComparer.Compare(before, after with { LastBootSeconds = null }, _ => "").Any(r => r.Key == "boot"), "no boot time, no row");
    }

    public static void SecurityChecksAreJudgedSensibly()
    {
        var ok = SecurityEvaluator.Evaluate(new SecurityFacts
        {
            Antivirus = [("Bitdefender", true), ("Windows Defender", false)], FirewallPublic = true, FirewallPrivate = true,
            SecureBoot = true, MemoryIntegrity = true, SmartAppControl = 1, SystemDriveEncrypted = true, ControlledFolderAccess = false,
            Uac = true, DaysSinceLastUpdate = 10,
        });
        Assert.None(ok, c => c.Status is SecurityStatus.Critical or SecurityStatus.Warning, "all fine with a third-party antivirus");
        Assert.Equal("Bitdefender", ok.Single(c => c.Key == "antivirus").State);

        var bad = SecurityEvaluator.Evaluate(new SecurityFacts { DefenderRealTime = false, FirewallPublic = false, Uac = false, DaysSinceLastUpdate = 60 });
        foreach (var key in new[] { "antivirus", "firewall", "uac", "updates" })
        {
            Assert.Equal(SecurityStatus.Critical, bad.Single(c => c.Key == key).Status, key);
        }

        Assert.Equal(SecurityStatus.Info, bad.Single(c => c.Key == "encryption").Status, "unknown is not an alarm");
        foreach (var lang in new[] { "en", "es" })
        {
            Text.SetLanguage(lang);
            foreach (var c in bad)
            {
                foreach (var part in new[] { "title", "description", "advice" })
                {
                    Assert.True(Text.Get($"security.{c.Key}.{part}") != $"security.{c.Key}.{part}", $"{lang} security.{c.Key}.{part}");
                }
            }
        }

        Text.SetLanguage("en");
    }

    public static void DnsProvidersAreLiteralAddresses()
    {
        Assert.True(DnsProviders.All.All(DnsProviders.IsValid), "valid providers");
        Assert.Equal("quad9", DnsProviders.Match(["9.9.9.9"])?.Id);
        Assert.Equal(null, DnsProviders.Match(["192.168.1.1"]));
        Assert.False(DnsProviders.IsValid(new DnsProvider("x", "x", ["1.1.1.1; calc"], [], "https://x", "privacy")), "no injection");
    }

    public static void TreemapAreasMatchSizes()
    {
        long[] sizes = [500, 250, 0, 125, 100, 25];
        var rects = Treemap.Layout(sizes, 400, 200);
        var total = sizes.Sum();
        for (var i = 0; i < sizes.Length; i++)
        {
            var r = rects[i];
            Assert.True(Math.Abs((r.Width * r.Height) - (sizes[i] * 400.0 * 200 / total)) < 0.01, $"area {i}");
            Assert.True(r.X >= -0.001 && r.Y >= -0.001 && r.X + r.Width <= 400.001 && r.Y + r.Height <= 200.001, $"inside {i}");
        }

        for (var i = 0; i < sizes.Length; i++)
        {
            for (var j = i + 1; j < sizes.Length; j++)
            {
                var a = rects[i];
                var b = rects[j];
                var overlap = Math.Max(0, Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X)) *
                              Math.Max(0, Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y));
                Assert.True(overlap < 0.01, $"{i} and {j} do not overlap");
            }
        }

        Assert.Equal(0, Treemap.Layout([], 10, 10).Count);
    }

    public static void EveryDynamicTextExists()
    {
        var keys = new List<string>();
        keys.AddRange(Enum.GetNames<StartupLocation>().Select(l => "startup.location." + l.ToLowerInvariant()));
        keys.AddRange(new[] { "processes", "services", "startup", "memory", "free", "boot" }.Select(m => "metric." + m));
        keys.AddRange(DnsProviders.All.Select(p => "dns.note." + p.Notes));
        keys.AddRange(new[] { "on", "off", "unknown", "evaluation" }.Select(s => "security.state." + s));
        foreach (var lang in new[] { "en", "es" })
        {
            Text.SetLanguage(lang);
            Assert.Empty(keys.Where(k => Text.Get(k) == k), lang + " missing");
        }

        Text.SetLanguage("en");
    }

    public static void SettingsSurviveDamage()
    {
        var path = Path.Combine(Path.GetTempPath(), "wm-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new JsonSettingsStore(path);
            Assert.Equal(1.0, store.Load().Zoom);
            store.Save(new AppSettings { Zoom = 1.3, GuardDismissed = ["a@1"] });
            Assert.Equal(1.3, store.Load().Zoom);
            File.WriteAllText(path, "{ broken");
            Assert.False(store.Load().FirstRunDone, "defaults after damage");
            Assert.True(File.Exists(path + ".bad"), "damaged copy kept");
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bad");
        }
    }
}
