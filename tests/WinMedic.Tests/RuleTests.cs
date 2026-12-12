using WinMedic.Core.Findings;
using WinMedic.Core.Models;

namespace WinMedic.Tests;

[TestClass]
public static class RuleTests
{
    private const long GiB = RuleEngine.GiB;

    private static IReadOnlyList<Finding> Run(Inventory inv) => RuleEngine.Evaluate(inv);

    public static void LowSpaceUnderTenPercentIsCritical()
    {
        var inv = new Inventory { Volumes = [new VolumeInfo("C:", null, "NTFS", 476 * GiB, 27 * GiB)] };
        var f = Assert.Single(Run(inv), x => x.Id == "storage.low-space", "low space");
        Assert.Equal(Severity.Critical, f.Severity);
        Assert.Equal(Certainty.Confirmed, f.Certainty);
        Assert.True(f.Recommendation is { Impact: Impact.High });
    }

    public static void LowSpaceBetweenTenAndFifteenIsWarning()
    {
        var inv = new Inventory { Volumes = [new VolumeInfo("C:", null, "NTFS", 100 * GiB, 12 * GiB)] };
        Assert.Equal(Severity.Warning, Assert.Single(Run(inv), x => x.Id == "storage.low-space", "low space").Severity);
    }

    public static void EnoughSpaceIsReportedAsOk()
    {
        var inv = new Inventory { Volumes = [new VolumeInfo("C:", null, "NTFS", 100 * GiB, 40 * GiB), new VolumeInfo("E:", null, "NTFS", 735 * GiB, 483 * GiB)] };
        Assert.Single(Run(inv), x => x.Id == "storage.space-ok", "space ok");
        Assert.None(Run(inv), x => x.Id == "storage.low-space", "low space");
    }

    public static void SmallVolumesAreIgnored()
    {
        var inv = new Inventory { Volumes = [new VolumeInfo("R:", null, "FAT32", 1 * GiB, 0)] };
        Assert.None(Run(inv), x => x.Area == "storage", "recovery partition");
    }

    public static void OneModuleIsSingleChannel()
    {
        var inv = new Inventory { MemoryModules = [new MemoryModule("DIMM0", 16 * GiB, 3200, 3200, null, null, null)] };
        Assert.Single(Run(inv), x => x.Id == "memory.single-channel", "single channel");
    }

    public static void TwoModulesAtRatedSpeedAreOk()
    {
        var inv = new Inventory
        {
            MemoryModules = [new MemoryModule("A", 16 * GiB, 3200, 3200, "Micron", "CT16G4SFRA32A", null), new MemoryModule("B", 16 * GiB, 3200, 3200, "Micron", "CT16G4SFRA32A", null)],
        };
        var findings = Run(inv);
        Assert.None(findings, x => x.Id is "memory.single-channel" or "memory.below-rated", "memory problems");
        Assert.Contains("3200", Assert.Single(findings, x => x.Id == "memory.speed-ok", "speed ok").Title);
    }

    public static void SlowRamOnLaptopIsOnlySuspected()
    {
        var inv = new Inventory
        {
            System = new SystemInfo("ASUS", "TUF", "Windows 11", "26100", null, null, 32 * GiB, 16 * GiB, IsLaptop: true),
            MemoryModules = [new MemoryModule("A", 8 * GiB, 3200, 2666, null, null, null), new MemoryModule("B", 8 * GiB, 3200, 2666, null, null, null)],
        };
        Assert.Equal(Certainty.Suspected, Assert.Single(Run(inv), x => x.Id == "memory.below-rated", "below rated").Certainty);
    }

    public static void DisabledDevicesAreNotErrors()
    {
        var inv = new Inventory { DeviceProblems = [new DeviceProblem("Fortinet Virtual Ethernet Adapter", 22, "Net")] };
        Assert.None(Run(inv), x => x.Id == "devices.errors", "disabled device");

        var broken = inv with { DeviceProblems = [new DeviceProblem("Unknown device", 28, null)] };
        Assert.Single(Run(broken), x => x.Id == "devices.errors", "missing driver");
    }

    public static void ManyStartupProgramsWarn()
    {
        var items = Enumerable.Range(0, 16).Select(i => new StartupItem($"App{i}", "x.exe", "HKCU")).ToList();
        var f = Assert.Single(Run(new Inventory { StartupItems = items, ProcessCount = 332 }), x => x.Id == "startup.too-many", "startup");
        Assert.Equal(Severity.Warning, f.Severity);
        Assert.Contains("332", f.Detail);
    }

    public static void DuplicateStartupNamesCountOnce()
    {
        var items = Enumerable.Range(0, 12).Select(_ => new StartupItem("GoogleDriveFS", "x.exe", "HKU")).ToList();
        Assert.None(Run(new Inventory { StartupItems = items }), x => x.Id == "startup.too-many", "duplicates");
    }

    public static void VpnCountMatchesTheListAndIgnoresFilterBindings()
    {
        static NetworkAdapterInfo Tunnel(string description) => new("x", description, "Other", true, null, true, [], []);
        var inv = new Inventory
        {
            Network = new NetworkReport
            {
                Adapters = [Tunnel("Tailscale Tunnel"), Tunnel("Tailscale Tunnel-Npcap Packet Driver (NPCAP)-0000"), Tunnel("WireGuard Tunnel")],
            },
            StartupItems = [new StartupItem("Cloudflare WARP", "warp.exe", "HKU")],
        };

        var finding = Assert.Single(Run(inv), x => x.Id == "network.many-vpns", "three distinct VPNs");
        Assert.True(finding.Title.Contains('3', StringComparison.Ordinal), "title counts 3: " + finding.Title);
        Assert.Equal("Tailscale Tunnel, WireGuard Tunnel, Cloudflare WARP", finding.Detail);
    }

    public static void RankedActionsAreNotRepeated()
    {
        var advice = new Recommendation("Same action", Impact.Medium, 0, true, "m");
        var findings = new[]
        {
            new Finding("a", "network", Severity.Warning, Certainty.Confirmed, "A", "", advice),
            new Finding("b", "network", Severity.Info, Certainty.Suspected, "B", "", advice),
        };
        Assert.Equal(1, RuleEngine.TopRecommendations(findings).Count);
    }

    public static void BufferbloatThresholds()
    {
        static Inventory With(double idle, double loaded) => new()
        {
            Network = new NetworkReport
            {
                Throughput = new ThroughputResult(410, 1, 12,
                    new PingStats("1.1.1.1", 30, 0, idle, idle, idle, 1),
                    new PingStats("1.1.1.1 (loaded)", 47, 0, loaded, loaded, loaded, 10)),
            },
        };

        Assert.Single(Run(With(13.5, 33.1)), x => x.Id == "network.bufferbloat-ok", "+19.6 ms is fine");
        Assert.Equal(Severity.Info, Assert.Single(Run(With(13, 60)), x => x.Id == "network.bufferbloat", "+47 ms").Severity);
        Assert.Equal(Severity.Warning, Assert.Single(Run(With(13, 200)), x => x.Id == "network.bufferbloat", "+187 ms").Severity);
    }

    public static void WifiLinkBelowPlanIsConfirmedCeiling()
    {
        var inv = new Inventory
        {
            Network = new NetworkReport
            {
                PlanMbps = 1000,
                Adapters =
                [
                    new NetworkAdapterInfo("Wi-Fi", "MediaTek Wi-Fi 6 MT7921", "Wireless", true, 432_000_000, false, ["192.168.1.1"], ["100.100.1.1"]),
                    new NetworkAdapterInfo("Ethernet", "Realtek PCIe GbE", "Ethernet", false, null, false, [], []),
                ],
                Wifi = new WifiInfo("DIGIFIBRA", null, "802.11ax", 69, -67, 52, 576.5, 432),
            },
        };
        var f = Assert.Single(Run(inv), x => x.Id == "network.wifi-ceiling", "wifi ceiling");
        Assert.Equal(Severity.Warning, f.Severity);
        Assert.Equal(Impact.High, f.Recommendation!.Impact);
    }

    public static void WifiFastEnoughForPlanIsNotFlagged()
    {
        var inv = new Inventory
        {
            Network = new NetworkReport
            {
                PlanMbps = 300,
                Adapters = [new NetworkAdapterInfo("Wi-Fi", "Intel AX211", "Wireless", true, null, false, ["192.168.1.1"], [])],
                Wifi = new WifiInfo("x", null, null, 90, -50, 36, 1201, 1201),
            },
        };
        Assert.None(Run(inv), x => x.Id == "network.wifi-ceiling", "fast wifi");
    }

    public static void SlowDnsSuggestsFasterServer()
    {
        var inv = new Inventory
        {
            Network = new NetworkReport
            {
                Dns = [new DnsTiming("192.168.1.1", true, 60, 120, 0), new DnsTiming("1.1.1.1", false, 14, 16, 0), new DnsTiming("8.8.8.8", false, 18, 32, 0)],
            },
        };
        Assert.Contains("1.1.1.1", Assert.Single(Run(inv), x => x.Id == "network.slow-dns", "slow dns").Recommendation!.Action);
    }

    public static void FastDnsIsOk()
    {
        var inv = new Inventory
        {
            Network = new NetworkReport { Dns = [new DnsTiming("100.100.1.1", true, 11.6, 41.7, 0), new DnsTiming("1.1.1.1", false, 14.6, 15.8, 0)] },
        };
        Assert.Single(Run(inv), x => x.Id == "network.dns-ok", "dns ok");
    }

    public static void TopRecommendationsAreRankedAndCapped()
    {
        var inv = new Inventory
        {
            Volumes = [new VolumeInfo("C:", null, "NTFS", 476 * GiB, 27 * GiB)],
            HibernationFileBytes = 13 * GiB,
            MemoryModules = [new MemoryModule("A", 16 * GiB, 3200, 3200, null, null, null)],
            StartupItems = [.. Enumerable.Range(0, 20).Select(i => new StartupItem($"A{i}", "x", "HKCU"))],
            DeviceProblems = [new DeviceProblem("x", 28, null)],
            Power = new PowerInfo("Power saver", false, 100),
        };
        var top = RuleEngine.TopRecommendations(Run(inv));
        Assert.Equal(5, top.Count);
        Assert.Equal("storage.low-space", top[0].Id, "highest impact and severity first");
        Assert.True(top.All(f => f.Recommendation is not null));
    }

    public static void HibernationOnlyFlaggedWhenSystemDriveIsShort()
    {
        var roomy = new Inventory { HibernationFileBytes = 13 * GiB, Volumes = [new VolumeInfo("C:", null, "NTFS", 476 * GiB, 200 * GiB)] };
        Assert.None(Run(roomy), x => x.Id == "storage.hibernation", "roomy drive");
        var tight = roomy with { Volumes = [new VolumeInfo("C:", null, "NTFS", 476 * GiB, 27 * GiB)] };
        Assert.Equal("power.hibernation-off", Assert.Single(Run(tight), x => x.Id == "storage.hibernation", "tight drive").Recommendation!.TweakIds![0]);
    }

    public static void NonAdminRunIsExplained()
    {
        Assert.Single(Run(new Inventory { CollectedAsAdmin = false }), x => x.Id == "meta.not-admin", "not admin");
        Assert.None(Run(new Inventory { CollectedAsAdmin = true }), x => x.Id == "meta.not-admin", "admin");
    }

    public static void AFailingRuleDoesNotStopTheOthers()
    {
        Rule broken = _ => throw new InvalidOperationException("boom");
        var findings = RuleEngine.Evaluate(new Inventory(), [broken, RuleEngine.Meta.Collection]);
        Assert.Single(findings, x => x.Id == "engine.rule-failed", "failure recorded");
        Assert.Single(findings, x => x.Id == "meta.not-admin", "other rule still ran");
    }
}
