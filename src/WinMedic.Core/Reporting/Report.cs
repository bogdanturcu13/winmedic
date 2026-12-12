using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinMedic.Core.Findings;
using WinMedic.Core.Models;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Core.Reporting;

public sealed record DiagnosisResult(Inventory Inventory, IReadOnlyList<Finding> Findings)
{
    public IReadOnlyList<Finding> Top => RuleEngine.TopRecommendations(Findings);
}

public static class Report
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(DiagnosisResult result) => JsonSerializer.Serialize(result, Json);

    public static string ToMarkdown(DiagnosisResult result)
    {
        var inv = result.Inventory;
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"# {Get("report.title")}");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"{inv.CollectedAt:yyyy-MM-dd HH:mm} · {inv.System?.Manufacturer} {inv.System?.Model} · {inv.System?.OsCaption} {inv.System?.OsBuild}");
        sb.AppendLine();

        var top = result.Top;
        if (top.Count > 0)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"## {Get("report.top")}");
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"| # | {Get("report.col.action")} | {Get("report.col.impact")} | {Get("report.col.risk")} | {Get("report.col.reversible")} | {Get("report.col.measure")} |");
            sb.AppendLine("| --- | --- | --- | --- | --- | --- |");
            var i = 1;
            foreach (var f in top)
            {
                var r = f.Recommendation!;
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"| {i++} | {Escape(r.Action)} | {Get("impact." + r.Impact.ToString().ToLowerInvariant())} | {RiskText(r.Risk)} | {(r.Reversible ? Get("yes") : Get("no"))} | {Escape(r.HowToMeasure)} |");
            }

            sb.AppendLine();
        }

        Section(sb, Get("report.confirmed"), result.Findings.Where(f => f.Severity > Severity.Ok && f.Certainty == Certainty.Confirmed));
        Section(sb, Get("report.suspected"), result.Findings.Where(f => f.Severity > Severity.Ok && f.Certainty == Certainty.Suspected));
        Section(sb, Get("report.ok"), result.Findings.Where(f => f.Severity == Severity.Ok));

        sb.AppendLine(CultureInfo.InvariantCulture, $"## {Get("report.inventory")}");
        sb.AppendLine();
        if (inv.Cpu is { } cpu)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- CPU: {cpu.Name} ({cpu.Cores}C/{cpu.LogicalProcessors}T)");
        }

        if (inv.MemoryModules.Count > 0)
        {
            var total = inv.MemoryModules.Sum(m => m.CapacityBytes) / (double)RuleEngine.GiB;
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"- RAM: {total:0} GB · {inv.MemoryModules.Count} × {string.Join(", ", inv.MemoryModules.Select(m => $"{m.ConfiguredMhz ?? m.RatedMhz} MHz {m.PartNumber}".Trim()).Distinct())}");
        }

        foreach (var g in inv.Gpus)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- GPU: {g.Name} (driver {g.DriverVersion}, {g.DriverDate:yyyy-MM-dd})");
        }

        foreach (var d in inv.PhysicalDisks)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- {Get("report.disk")}: {d.Name} · {d.MediaType} {d.BusType} · {d.SizeBytes / (double)RuleEngine.GiB:0} GB · {d.Health}");
        }

        foreach (var v in inv.Volumes)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- {v.Name} {v.FreeBytes / (double)RuleEngine.GiB:0.0} / {v.TotalBytes / (double)RuleEngine.GiB:0.0} GB ({v.FreePercent:0.0} %)");
        }

        if (inv.Network is { } net)
        {
            if (net.Wifi is { } w)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"- Wi-Fi: {w.Ssid} · {w.Band} ch {w.Channel} · {w.RssiDbm} dBm · {w.ReceiveRateMbps:0}/{w.TransmitRateMbps:0} Mbps");
            }

            foreach (var p in net.IdlePings)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"- Ping {p.Target}: {p.AvgMs:0.#} ms · jitter {p.JitterMs:0.#} ms · {p.LossPercent:0.#} %");
            }

            if (net.Throughput is { } t)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"- {Get("report.download")}: {t.DownloadMbps:0.#} Mbps · bufferbloat +{t.BufferbloatMs:0.#} ms");
            }
        }

        return sb.ToString();
    }

    private static void Section(StringBuilder sb, string title, IEnumerable<Finding> findings)
    {
        var list = findings.ToList();
        if (list.Count == 0)
        {
            return;
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"## {title}");
        sb.AppendLine();
        foreach (var f in list)
        {
            sb.Append(CultureInfo.InvariantCulture, $"- **{f.Title}**");
            if (!string.IsNullOrWhiteSpace(f.Detail))
            {
                sb.Append(CultureInfo.InvariantCulture, $" — {f.Detail}");
            }

            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static string Escape(string s) => s.Replace("|", "\\|", StringComparison.Ordinal);
}
