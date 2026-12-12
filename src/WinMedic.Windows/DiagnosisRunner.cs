using System.Runtime.Versioning;
using WinMedic.Core.Findings;
using WinMedic.Core.Models;
using WinMedic.Core.Network;
using WinMedic.Core.Reporting;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Windows;

public sealed record DiagnosisOptions(bool IncludeNetwork = true, bool IncludeSpeedTest = true, double? PlanMbps = null);

/// <summary>Runs the full read-only diagnosis. Shared by the CLI and the desktop app.</summary>
[SupportedOSPlatform("windows")]
public static class DiagnosisRunner
{
    public static async Task<DiagnosisResult> RunAsync(DiagnosisOptions options, IProgress<string>? step = null, CancellationToken ct = default)
    {
        // Hardware collection (WMI) runs in the background while the network is measured.
        step?.Report(Get("cli.step.hardware"));
        var hardware = InventoryCollector.CollectAsync(ct);

        NetworkReport? network = null;
        if (options.IncludeNetwork)
        {
            network = await CollectNetworkAsync(options, step, ct).ConfigureAwait(false);
        }

        var inventory = (await hardware.ConfigureAwait(false)) with { Network = network };
        return new DiagnosisResult(inventory, RuleEngine.Evaluate(inventory));
    }

    private static async Task<NetworkReport> CollectNetworkAsync(DiagnosisOptions options, IProgress<string>? step, CancellationToken ct)
    {
        step?.Report(Get("cli.step.network"));
        var adapters = AdapterCollector.Collect();
        WifiInfo? wifi = null;
        try
        {
            wifi = Wlan.GetCurrentConnection();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // No WLAN API (e.g. Windows Server without the wireless feature).
        }

        var primary = adapters.FirstOrDefault(n => n.IsUp && !n.IsVirtual && n.Gateways.Count > 0);
        var targets = new List<string>();
        if (primary?.Gateways.FirstOrDefault(g => g.Contains('.', StringComparison.Ordinal)) is { } gateway)
        {
            targets.Add(gateway);
        }

        targets.AddRange(["1.1.1.1", "8.8.8.8"]);
        step?.Report(Get("cli.step.latency"));
        var pingTask = Task.WhenAll(targets.Select(t => PingProbe.RunAsync(t, 30, 200, ct)));

        var current = primary?.DnsServers.FirstOrDefault(d => d.Contains('.', StringComparison.Ordinal));
        var servers = new List<(string Server, bool IsCurrent)>();
        if (current is not null)
        {
            servers.Add((current, true));
        }

        servers.AddRange(new[] { "1.1.1.1", "8.8.8.8", "9.9.9.9" }.Where(s => s != current).Select(s => (s, false)));
        // DNS servers are timed in parallel with each other and with the pings (each query is tiny).
        step?.Report(Get("cli.step.dns"));
        var dnsTask = Task.WhenAll(servers.Select(s => DnsProbe.TimeServerAsync(s.Server, s.IsCurrent, ct: ct)));
        await Task.WhenAll(pingTask, dnsTask).ConfigureAwait(false);
        var pings = pingTask.Result;
        var dns = dnsTask.Result;

        ThroughputResult? throughput = null;
        if (options.IncludeSpeedTest)
        {
            step?.Report(Get("cli.step.throughput"));
            var idle = pings.FirstOrDefault(p => p.Target == "1.1.1.1");
            throughput = await ThroughputProbe.RunAsync(idle, ct: ct).ConfigureAwait(false);
        }

        return new NetworkReport
        {
            Adapters = adapters,
            Wifi = wifi,
            IdlePings = pings,
            Dns = dns,
            Throughput = throughput,
            PlanMbps = options.PlanMbps,
        };
    }
}
