namespace WinMedic.Core.Models;

public sealed record NetworkReport
{
    public IReadOnlyList<NetworkAdapterInfo> Adapters { get; init; } = [];
    public WifiInfo? Wifi { get; init; }
    public IReadOnlyList<PingStats> IdlePings { get; init; } = [];
    public IReadOnlyList<DnsTiming> Dns { get; init; } = [];
    public ThroughputResult? Throughput { get; init; }

    /// <summary>The contracted download speed, if the user supplied it.</summary>
    public double? PlanMbps { get; init; }
}

public sealed record NetworkAdapterInfo(
    string Name,
    string Description,
    string Kind,
    bool IsUp,
    long? LinkSpeedBitsPerSecond,
    bool IsVirtual,
    IReadOnlyList<string> Gateways,
    IReadOnlyList<string> DnsServers);

public sealed record WifiInfo(
    string? Ssid,
    string? Bssid,
    string? PhyType,
    int? SignalQualityPercent,
    int? RssiDbm,
    int? Channel,
    double? ReceiveRateMbps,
    double? TransmitRateMbps)
{
    public string? Band => Channel switch
    {
        null => null,
        >= 1 and <= 14 => "2.4 GHz",
        >= 32 and <= 177 => "5 GHz",
        _ => null,
    };
}

public sealed record PingStats(
    string Target,
    int Sent,
    int Lost,
    double? MinMs,
    double? AvgMs,
    double? MaxMs,
    double? JitterMs)
{
    public double LossPercent => Sent > 0 ? 100.0 * Lost / Sent : 0;
}

public sealed record DnsTiming(
    string Server,
    bool IsCurrent,
    double? AverageMs,
    double? MaxMs,
    int Failures);

public sealed record ThroughputResult(
    double DownloadMbps,
    long Bytes,
    double Seconds,
    PingStats? IdleLatency,
    PingStats? LoadedLatency)
{
    /// <summary>How much average latency grows while the line is busy.</summary>
    public double? BufferbloatMs =>
        IdleLatency?.AvgMs is double idle && LoadedLatency?.AvgMs is double loaded
            ? Math.Round(loaded - idle, 1)
            : null;
}
