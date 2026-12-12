using WinMedic.Core.Models;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Core.Findings;

/// <summary>A diagnosis rule: looks at the inventory and returns zero or more findings.</summary>
public delegate IEnumerable<Finding> Rule(Inventory inventory);

/// <summary>
/// Turns an <see cref="Inventory"/> into findings and a ranked list of recommendations.
/// Rules are pure functions of the inventory, so they are easy to unit test.
/// </summary>
public static class RuleEngine
{
    public const long GiB = 1024L * 1024 * 1024;

    public static IReadOnlyList<Rule> BuiltInRules { get; } =
    [
        Storage.LowSpace,
        Storage.DiskHealth,
        Storage.SsdWearAndTemperature,
        Storage.Trim,
        Storage.Hibernation,
        Memory.SingleChannel,
        Memory.BelowRatedSpeed,
        Power.Battery,
        Power.Plan,
        Startup.TooMany,
        Devices.Errors,
        Devices.OldDrivers,
        Net.WifiCeiling,
        Net.WifiSignal,
        Net.PacketLoss,
        Net.Bufferbloat,
        Net.BelowPlan,
        Net.SlowDns,
        Net.ManyVpns,
        Meta.Collection,
    ];

    public static IReadOnlyList<Finding> Evaluate(Inventory inventory, IEnumerable<Rule>? rules = null)
    {
        var results = new List<Finding>();
        foreach (var rule in rules ?? BuiltInRules)
        {
            try
            {
                results.AddRange(rule(inventory));
            }
            catch (Exception ex)
            {
                results.Add(new Finding("engine.rule-failed", "meta", Severity.Info, Certainty.Confirmed,
                    Get("engine.rule-failed.title"), ex.Message));
            }
        }

        return [.. results
            .OrderByDescending(f => f.Severity)
            .ThenBy(f => f.Certainty)
            .ThenBy(f => f.Area, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Ranks findings that carry a recommendation: highest impact first, then lowest risk,
    /// then confirmed before suspected. Returns at most <paramref name="max"/> items.
    /// </summary>
    public static IReadOnlyList<Finding> TopRecommendations(IEnumerable<Finding> findings, int max = 5) =>
        [.. findings
            .Where(f => f.Recommendation is not null && f.Severity >= Severity.Info)
            .OrderByDescending(f => (int)f.Recommendation!.Impact * 10 + (int)f.Severity)
            .ThenBy(f => f.Recommendation!.Risk)
            .ThenBy(f => f.Certainty)
            .DistinctBy(f => f.Recommendation!.Action)
            .Take(max)];

    private static double ToGiB(long bytes) => Math.Round(bytes / (double)GiB, 1);

    internal static class Storage
    {
        public static IEnumerable<Finding> LowSpace(Inventory inv)
        {
            var relevant = inv.Volumes.Where(v => v.TotalBytes >= 10 * GiB).ToList();
            var low = relevant.Where(v => v.FreePercent < 15).ToList();
            foreach (var v in low)
            {
                var critical = v.FreePercent < 10;
                yield return new Finding("storage.low-space", "storage",
                    critical ? Severity.Critical : Severity.Warning, Certainty.Confirmed,
                    Get("storage.low-space.title", v.Name, v.FreePercent.ToString("0.0")),
                    Get("storage.low-space.detail", ToGiB(v.FreeBytes), ToGiB(v.TotalBytes)),
                    new Recommendation(Get("storage.low-space.action"), Impact.High, 1, false,
                        Get("storage.low-space.measure", v.Name)));
            }

            if (relevant.Count > 0 && low.Count == 0)
            {
                yield return new Finding("storage.space-ok", "storage", Severity.Ok, Certainty.Confirmed,
                    Get("storage.space-ok.title"), string.Join(", ", relevant.Select(v => $"{v.Name} {v.FreePercent:0}%")));
            }
        }

        public static IEnumerable<Finding> DiskHealth(Inventory inv)
        {
            foreach (var d in inv.PhysicalDisks.Where(d =>
                         !string.IsNullOrEmpty(d.Health) && !d.Health.Equals("Healthy", StringComparison.OrdinalIgnoreCase)))
            {
                yield return new Finding("storage.disk-unhealthy", "storage", Severity.Critical, Certainty.Confirmed,
                    Get("storage.disk-unhealthy.title", d.Name), Get("storage.disk-unhealthy.detail", d.Health),
                    new Recommendation(Get("storage.disk-unhealthy.action"), Impact.High, 0, true, Get("storage.disk-unhealthy.measure")));
            }
        }

        public static IEnumerable<Finding> SsdWearAndTemperature(Inventory inv)
        {
            foreach (var d in inv.PhysicalDisks)
            {
                if (d.WearPercent is int wear && wear >= 50)
                {
                    yield return new Finding("storage.ssd-wear", "storage",
                        wear >= 80 ? Severity.Critical : Severity.Warning, Certainty.Confirmed,
                        Get("storage.ssd-wear.title", d.Name, wear), Get("storage.ssd-wear.detail"),
                        new Recommendation(Get("storage.ssd-wear.action"), Impact.High, 0, true, Get("storage.ssd-wear.measure")));
                }

                if (d.TemperatureC is int t && t >= 70)
                {
                    yield return new Finding("storage.ssd-hot", "storage", Severity.Warning, Certainty.Suspected,
                        Get("storage.ssd-hot.title", d.Name, t), Get("storage.ssd-hot.detail"));
                }
            }
        }

        public static IEnumerable<Finding> Trim(Inventory inv)
        {
            if (inv.TrimEnabled == false && inv.PhysicalDisks.Any(d => d.MediaType.Contains("SSD", StringComparison.OrdinalIgnoreCase)))
            {
                yield return new Finding("storage.trim-off", "storage", Severity.Warning, Certainty.Confirmed,
                    Get("storage.trim-off.title"), Get("storage.trim-off.detail"),
                    new Recommendation(Get("storage.trim-off.action"), Impact.Medium, 1, true, Get("storage.trim-off.measure")));
            }
        }

        public static IEnumerable<Finding> Hibernation(Inventory inv)
        {
            if (inv.HibernationFileBytes is not long bytes || bytes < GiB)
            {
                yield break;
            }

            var system = inv.Volumes.FirstOrDefault(v => v.Name.StartsWith("C:", StringComparison.OrdinalIgnoreCase));
            if (system is { FreePercent: < 15 })
            {
                yield return new Finding("storage.hibernation", "storage", Severity.Info, Certainty.Confirmed,
                    Get("storage.hibernation.title", ToGiB(bytes)), Get("storage.hibernation.detail"),
                    new Recommendation(Get("storage.hibernation.action"), Impact.Medium, 1, true,
                        Get("storage.low-space.measure", "C:"), ["power.hibernation-off"]));
            }
        }
    }

    internal static class Memory
    {
        public static IEnumerable<Finding> SingleChannel(Inventory inv)
        {
            if (inv.MemoryModules.Count == 1)
            {
                var m = inv.MemoryModules[0];
                yield return new Finding("memory.single-channel", "memory", Severity.Warning, Certainty.Confirmed,
                    Get("memory.single-channel.title"), Get("memory.single-channel.detail", ToGiB(m.CapacityBytes)),
                    new Recommendation(Get("memory.single-channel.action"), Impact.High, 0, true, Get("memory.single-channel.measure")));
            }
        }

        public static IEnumerable<Finding> BelowRatedSpeed(Inventory inv)
        {
            var known = inv.MemoryModules.Where(m => m.RatedMhz > 0 && m.ConfiguredMhz > 0).ToList();
            if (known.Count == 0)
            {
                yield break;
            }

            var slow = known.Where(m => m.ConfiguredMhz < m.RatedMhz - 50).ToList();
            if (slow.Count > 0)
            {
                var m = slow[0];
                var laptop = inv.System?.IsLaptop == true;
                yield return new Finding("memory.below-rated", "memory", Severity.Warning,
                    laptop ? Certainty.Suspected : Certainty.Confirmed,
                    Get("memory.below-rated.title", m.ConfiguredMhz!, m.RatedMhz!),
                    Get(laptop ? "memory.below-rated.detail-laptop" : "memory.below-rated.detail"),
                    new Recommendation(Get("memory.below-rated.action"), Impact.Medium, 2, true, Get("memory.below-rated.measure")));
            }
            else
            {
                var channels = inv.MemoryModules.Count >= 2 ? Get("memory.dual") : string.Empty;
                yield return new Finding("memory.speed-ok", "memory", Severity.Ok, Certainty.Confirmed,
                    Get("memory.speed-ok.title", known[0].ConfiguredMhz!, channels), string.Empty);
            }
        }
    }

    internal static class Power
    {
        public static IEnumerable<Finding> Battery(Inventory inv)
        {
            if (inv.Power?.OnBattery == true)
            {
                yield return new Finding("power.on-battery", "power", Severity.Info, Certainty.Confirmed,
                    Get("power.on-battery.title"), Get("power.on-battery.detail"));
            }
        }

        public static IEnumerable<Finding> Plan(Inventory inv)
        {
            var name = inv.Power?.ActivePlanName;
            if (name is not null && (name.Contains("saver", StringComparison.OrdinalIgnoreCase) ||
                                     name.Contains("ahorro", StringComparison.OrdinalIgnoreCase)))
            {
                yield return new Finding("power.saver-plan", "power", Severity.Warning, Certainty.Confirmed,
                    Get("power.saver-plan.title", name), Get("power.saver-plan.detail"),
                    new Recommendation(Get("power.saver-plan.action"), Impact.Medium, 1, true, Get("power.saver-plan.measure")));
            }
        }
    }

    internal static class Startup
    {
        public static IEnumerable<Finding> TooMany(Inventory inv)
        {
            var count = inv.StartupItems.Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (count >= 10)
            {
                yield return new Finding("startup.too-many", "startup",
                    count >= 15 ? Severity.Warning : Severity.Info, Certainty.Confirmed,
                    Get("startup.too-many.title", count),
                    Get("startup.too-many.detail", inv.ProcessCount?.ToString() ?? "?"),
                    new Recommendation(Get("startup.too-many.action"), Impact.Medium, 1, true, Get("startup.too-many.measure")));
            }
        }
    }

    internal static class Devices
    {
        public static IEnumerable<Finding> Errors(Inventory inv)
        {
            var faults = inv.DeviceProblems.Where(d => !d.IsJustDisabled).ToList();
            if (faults.Count > 0)
            {
                yield return new Finding("devices.errors", "devices", Severity.Warning, Certainty.Confirmed,
                    Get("devices.errors.title", faults.Count),
                    string.Join(", ", faults.Select(f => $"{f.Name} ({f.ErrorCode})")),
                    new Recommendation(Get("devices.errors.action"), Impact.Medium, 1, true, Get("devices.errors.measure")));
            }
        }

        public static IEnumerable<Finding> OldDrivers(Inventory inv)
        {
            var cutoff = inv.CollectedAt.AddYears(-2);
            var old = inv.Drivers
                .Where(d => d.DeviceClass is "DISPLAY" or "NET" or "SCSIADAPTER" or "HDC")
                .Where(d => d.Date is { } date && date < cutoff)
                .Where(d => d.Manufacturer is null || !d.Manufacturer.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase))
                .Where(d => !LooksVirtual(d.DeviceName))
                .DistinctBy(d => (d.DeviceName, d.Date))
                .ToList();
            if (old.Count > 0)
            {
                yield return new Finding("devices.old-drivers", "devices", Severity.Info, Certainty.Suspected,
                    Get("devices.old-drivers.title", old.Count),
                    string.Join(", ", old.Select(d => $"{d.DeviceName} ({d.Date:yyyy-MM-dd})")),
                    new Recommendation(Get("devices.old-drivers.action"), Impact.Low, 1, true, Get("devices.old-drivers.measure")));
            }
        }
    }

    internal static class Net
    {
        public static IEnumerable<Finding> WifiCeiling(Inventory inv)
        {
            var net = inv.Network;
            if (net?.Wifi?.ReceiveRateMbps is not double link || !IsWifiActive(net))
            {
                yield break;
            }

            var ethernetAvailable = net.Adapters.Any(a => a.Kind == "Ethernet" && !a.IsVirtual);
            // Real TCP throughput over Wi-Fi is usually 60-75 % of the link rate.
            var practical = link * 0.7;
            var plan = net.PlanMbps;
            var measured = net.Throughput?.DownloadMbps;

            if (plan is double p && practical < p * 0.9)
            {
                yield return new Finding("network.wifi-ceiling", "network", Severity.Warning, Certainty.Confirmed,
                    Get("network.wifi-ceiling.title", link.ToString("0"), p.ToString("0")),
                    Get("network.wifi-ceiling.detail", practical.ToString("0")),
                    new Recommendation(Get(ethernetAvailable ? "network.use-cable.action" : "network.improve-wifi.action"),
                        Impact.High, 0, true, Get("network.speed.measure")));
            }
            else if (plan is null && measured is double m && m >= practical * 0.85)
            {
                yield return new Finding("network.wifi-ceiling", "network", Severity.Info, Certainty.Suspected,
                    Get("network.wifi-ceiling-measured.title", m.ToString("0"), link.ToString("0")),
                    Get("network.wifi-ceiling-measured.detail"),
                    new Recommendation(Get(ethernetAvailable ? "network.use-cable.action" : "network.improve-wifi.action"),
                        Impact.Medium, 0, true, Get("network.speed.measure")));
            }
        }

        public static IEnumerable<Finding> WifiSignal(Inventory inv)
        {
            var wifi = inv.Network?.Wifi;
            if (wifi?.RssiDbm is int rssi && rssi <= -67)
            {
                yield return new Finding("network.wifi-signal", "network",
                    rssi <= -72 ? Severity.Warning : Severity.Info, Certainty.Confirmed,
                    Get("network.wifi-signal.title", rssi), Get("network.wifi-signal.detail"),
                    new Recommendation(Get(inv.Network!.Adapters.Any(a => a.Kind == "Ethernet" && !a.IsVirtual)
                        ? "network.use-cable.action" : "network.improve-wifi.action"), Impact.Medium, 0, true, Get("network.speed.measure")));
            }
        }

        public static IEnumerable<Finding> PacketLoss(Inventory inv)
        {
            var pings = inv.Network?.IdlePings ?? [];
            var lossy = pings.Where(p => p.LossPercent >= 2).ToList();
            foreach (var p in lossy)
            {
                yield return new Finding("network.packet-loss", "network", Severity.Warning, Certainty.Confirmed,
                    Get("network.packet-loss.title", p.LossPercent.ToString("0.#"), p.Target), Get("network.packet-loss.detail"));
            }

            if (pings.Count > 0 && lossy.Count == 0 && pings.All(p => p.AvgMs is not null))
            {
                yield return new Finding("network.latency-ok", "network", Severity.Ok, Certainty.Confirmed,
                    Get("network.latency-ok.title"),
                    string.Join(", ", pings.Select(p => $"{p.Target} {p.AvgMs:0.#} ms")));
            }
        }

        public static IEnumerable<Finding> Bufferbloat(Inventory inv)
        {
            if (inv.Network?.Throughput?.BufferbloatMs is not double bloat)
            {
                yield break;
            }

            if (bloat >= 30)
            {
                yield return new Finding("network.bufferbloat", "network",
                    bloat >= 100 ? Severity.Warning : Severity.Info, Certainty.Confirmed,
                    Get("network.bufferbloat.title", bloat.ToString("0")), Get("network.bufferbloat.detail"),
                    new Recommendation(Get("network.bufferbloat.action"), bloat >= 100 ? Impact.High : Impact.Medium, 1, true,
                        Get("network.bufferbloat.measure")));
            }
            else
            {
                yield return new Finding("network.bufferbloat-ok", "network", Severity.Ok, Certainty.Confirmed,
                    Get("network.bufferbloat-ok.title", bloat.ToString("0")), string.Empty);
            }
        }

        public static IEnumerable<Finding> BelowPlan(Inventory inv)
        {
            var net = inv.Network;
            if (net?.PlanMbps is not double plan || net.Throughput is not { } t || IsWifiActive(net))
            {
                yield break;
            }

            if (t.DownloadMbps < plan * 0.8)
            {
                yield return new Finding("network.below-plan", "network", Severity.Warning, Certainty.Suspected,
                    Get("network.below-plan.title", t.DownloadMbps.ToString("0"), plan.ToString("0")),
                    Get("network.below-plan.detail"));
            }
        }

        public static IEnumerable<Finding> SlowDns(Inventory inv)
        {
            var dns = inv.Network?.Dns ?? [];
            var current = dns.FirstOrDefault(d => d.IsCurrent && d.AverageMs is not null);
            var best = dns.Where(d => !d.IsCurrent && d.AverageMs is not null).MinBy(d => d.AverageMs);
            if (current is null || best is null)
            {
                yield break;
            }

            if (current.AverageMs - best.AverageMs > 20)
            {
                yield return new Finding("network.slow-dns", "network", Severity.Info, Certainty.Confirmed,
                    Get("network.slow-dns.title", current.AverageMs!.Value.ToString("0"), best.Server, best.AverageMs!.Value.ToString("0")),
                    Get("network.slow-dns.detail"),
                    new Recommendation(Get("network.slow-dns.action", best.Server), Impact.Low, 1, true, Get("network.slow-dns.measure")));
            }
            else
            {
                yield return new Finding("network.dns-ok", "network", Severity.Ok, Certainty.Confirmed,
                    Get("network.dns-ok.title", current.AverageMs!.Value.ToString("0")), string.Empty);
            }
        }

        public static IEnumerable<Finding> ManyVpns(Inventory inv)
        {
            var adapters = (inv.Network?.Adapters ?? [])
                .Where(a => a.IsVirtual && LooksLikeVpn(a.Description + " " + a.Name))
                .Select(a => a.Description)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            // "Tailscale Tunnel-Npcap Packet Driver (NPCAP)-0000" is a filter bound to "Tailscale Tunnel", not another VPN.
            adapters.RemoveAll(a => adapters.Any(other => other.Length < a.Length &&
                a.StartsWith(other + "-", StringComparison.OrdinalIgnoreCase)));
            var vpns = adapters
                .Concat(inv.StartupItems.Where(s => LooksLikeVpn(s.Name)).Select(s => s.Name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (vpns.Count >= 3)
            {
                yield return new Finding("network.many-vpns", "network", Severity.Info, Certainty.Suspected,
                    Get("network.many-vpns.title", vpns.Count), string.Join(", ", vpns),
                    new Recommendation(Get("network.many-vpns.action"), Impact.Low, 1, true, Get("startup.too-many.measure")));
            }
        }

        private static bool IsWifiActive(NetworkReport net) =>
            net.Adapters.Any(a => a.IsUp && a.Kind == "Wireless" && !a.IsVirtual) &&
            !net.Adapters.Any(a => a.IsUp && a.Kind == "Ethernet" && !a.IsVirtual && a.Gateways.Count > 0);
    }

    internal static class Meta
    {
        public static IEnumerable<Finding> Collection(Inventory inv)
        {
            if (!inv.CollectedAsAdmin)
            {
                yield return new Finding("meta.not-admin", "meta", Severity.Info, Certainty.Confirmed,
                    Get("meta.not-admin.title"), Get("meta.not-admin.detail"));
            }

            if (inv.CollectorErrors.Count > 0)
            {
                yield return new Finding("meta.collector-errors", "meta", Severity.Info, Certainty.Confirmed,
                    Get(inv.CollectorErrors.Count == 1 ? "meta.collector-errors.title-one" : "meta.collector-errors.title", inv.CollectorErrors.Count), string.Join(" | ", inv.CollectorErrors));
            }
        }
    }

    private static readonly string[] VirtualKeywords =
        ["virtual", "vpn", "hyper-v", "wan miniport", "tunnel", "loopback", "tap-", "wintun", "wireguard", "vmware", "virtualbox", "kernel debug", "wi-fi direct"];

    private static readonly string[] VpnKeywords =
        ["vpn", "warp", "tailscale", "wireguard", "fortinet", "forticlient", "openvpn", "nordlynx", "proton", "zerotier", "tap-windows", "wintun"];

    internal static bool LooksVirtual(string name) =>
        VirtualKeywords.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase));

    internal static bool LooksLikeVpn(string name) =>
        VpnKeywords.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase));
}
