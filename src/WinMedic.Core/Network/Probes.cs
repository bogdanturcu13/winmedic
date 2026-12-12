using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using WinMedic.Core.Models;

namespace WinMedic.Core.Network;

/// <summary>Pure statistics over round-trip times, kept separate so it can be unit tested.</summary>
public static class PingMath
{
    /// <summary>Jitter = mean absolute difference between consecutive samples (RFC 3550 style, unsmoothed).</summary>
    public static PingStats Stats(string target, IReadOnlyList<double> times, int lost, int sent)
    {
        if (times.Count == 0)
        {
            return new PingStats(target, sent, lost, null, null, null, null);
        }

        double jitter = 0;
        if (times.Count > 1)
        {
            double sum = 0;
            for (var i = 1; i < times.Count; i++)
            {
                sum += Math.Abs(times[i] - times[i - 1]);
            }

            jitter = sum / (times.Count - 1);
        }

        return new PingStats(target, sent, lost,
            times.Min(), Math.Round(times.Average(), 1), times.Max(), Math.Round(jitter, 1));
    }
}

public static class PingProbe
{
    public static async Task<PingStats> RunAsync(string target, int count = 30, int intervalMs = 200, CancellationToken ct = default)
    {
        using var ping = new Ping();
        var times = new List<double>();
        var lost = 0;
        for (var i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var reply = await ping.SendPingAsync(target, TimeSpan.FromSeconds(2), cancellationToken: ct).ConfigureAwait(false);
                if (reply.Status == IPStatus.Success)
                {
                    times.Add(reply.RoundtripTime);
                }
                else
                {
                    lost++;
                }
            }
            catch (PingException)
            {
                lost++;
            }

            await Task.Delay(intervalMs, ct).ConfigureAwait(false);
        }

        return PingMath.Stats(target, times, lost, count);
    }
}

/// <summary>
/// Times DNS lookups against a specific server with a minimal hand-written query
/// (the OS resolver cannot be pointed at a given server and caches answers).
/// </summary>
public static class DnsProbe
{
    public static readonly IReadOnlyList<string> DefaultDomains =
        ["google.com", "wikipedia.org", "amazon.com", "github.com", "cloudflare.com", "microsoft.com"];

    public static async Task<DnsTiming> TimeServerAsync(string server, bool isCurrent, IEnumerable<string>? domains = null, CancellationToken ct = default)
    {
        var times = new List<double>();
        var failures = 0;
        foreach (var domain in domains ?? DefaultDomains)
        {
            var ms = await QueryAsync(server, domain, ct).ConfigureAwait(false);
            if (ms is double v)
            {
                times.Add(v);
            }
            else
            {
                failures++;
            }
        }

        return new DnsTiming(server, isCurrent,
            times.Count > 0 ? Math.Round(times.Average(), 1) : null,
            times.Count > 0 ? Math.Round(times.Max(), 1) : null,
            failures);
    }

    /// <summary>Returns the response time in ms, or null on timeout/error.</summary>
    public static async Task<double?> QueryAsync(string server, string domain, CancellationToken ct = default)
    {
        if (!IPAddress.TryParse(server, out var address))
        {
            return null;
        }

        var id = (ushort)Random.Shared.Next(0, ushort.MaxValue);
        var query = BuildQuery(id, domain);
        using var udp = new UdpClient(address.AddressFamily);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        var sw = Stopwatch.StartNew();
        try
        {
            await udp.SendAsync(query, new IPEndPoint(address, 53), timeout.Token).ConfigureAwait(false);
            while (true)
            {
                var result = await udp.ReceiveAsync(timeout.Token).ConfigureAwait(false);
                if (IsResponseTo(result.Buffer, id))
                {
                    sw.Stop();
                    return sw.Elapsed.TotalMilliseconds;
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
        catch (SocketException)
        {
            return null;
        }
    }

    internal static byte[] BuildQuery(ushort id, string domain)
    {
        var labels = domain.TrimEnd('.').Split('.');
        var length = 12 + labels.Sum(l => l.Length + 1) + 1 + 4;
        var buffer = new byte[length];
        BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(0), id);
        BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(2), 0x0100); // standard query, recursion desired
        BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(4), 1);      // one question
        var offset = 12;
        foreach (var label in labels)
        {
            if (label.Length is 0 or > 63)
            {
                throw new ArgumentException($"Invalid domain: {domain}", nameof(domain));
            }

            buffer[offset++] = (byte)label.Length;
            foreach (var ch in label)
            {
                buffer[offset++] = (byte)ch;
            }
        }

        buffer[offset++] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(offset), 1);     // type A
        BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(offset + 2), 1); // class IN
        return buffer;
    }

    /// <summary>True when the packet is a response with our id and no server error (RCODE 0 or 3/NXDOMAIN).</summary>
    internal static bool IsResponseTo(byte[] packet, ushort id)
    {
        if (packet.Length < 12 || BinaryPrimitives.ReadUInt16BigEndian(packet) != id)
        {
            return false;
        }

        var flags = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(2));
        var isResponse = (flags & 0x8000) != 0;
        var rcode = flags & 0x000F;
        return isResponse && rcode is 0 or 3;
    }
}

/// <summary>
/// Download throughput plus latency under load (bufferbloat). Downloads are read and discarded in memory.
/// Uses Cloudflare's public speed-test endpoint.
/// </summary>
public static class ThroughputProbe
{
    public const string DefaultUrl = "https://speed.cloudflare.com/__down?bytes=25000000";

    public static async Task<ThroughputResult> RunAsync(
        PingStats? idleLatency,
        string pingTarget = "1.1.1.1",
        int streams = 4,
        int seconds = 12,
        string url = DefaultUrl,
        CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(seconds + 10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WinMedic/0.1 (+https://github.com/)");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));

        long totalBytes = 0;
        var sw = Stopwatch.StartNew();
        var downloads = Enumerable.Range(0, streams).Select(async _ =>
        {
            var buffer = new byte[64 * 1024];
            while (!deadline.IsCancellationRequested)
            {
                try
                {
                    using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
                    await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
                    int read;
                    while ((read = await stream.ReadAsync(buffer, deadline.Token).ConfigureAwait(false)) > 0)
                    {
                        Interlocked.Add(ref totalBytes, read);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (HttpRequestException)
                {
                    await Task.Delay(300, ct).ConfigureAwait(false);
                }
            }
        }).ToList();

        // Let the downloads ramp up, then sample latency while the line is loaded.
        var loadedTimes = new List<double>();
        var lost = 0;
        var sent = 0;
        using (var ping = new Ping())
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), deadline.Token).ConfigureAwait(false);
                while (!deadline.IsCancellationRequested)
                {
                    sent++;
                    try
                    {
                        var reply = await ping.SendPingAsync(pingTarget, TimeSpan.FromSeconds(2), cancellationToken: deadline.Token).ConfigureAwait(false);
                        if (reply.Status == IPStatus.Success)
                        {
                            loadedTimes.Add(reply.RoundtripTime);
                        }
                        else
                        {
                            lost++;
                        }
                    }
                    catch (PingException)
                    {
                        lost++;
                    }

                    await Task.Delay(150, deadline.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // deadline reached
            }
        }

        await Task.WhenAll(downloads).ConfigureAwait(false);
        sw.Stop();
        var secs = sw.Elapsed.TotalSeconds;
        var mbps = secs > 0 ? Math.Round(totalBytes * 8 / secs / 1e6, 1) : 0;
        var loaded = sent > 0 ? PingMath.Stats($"{pingTarget} (loaded)", loadedTimes, lost, sent) : null;
        return new ThroughputResult(mbps, totalBytes, Math.Round(secs, 1), idleLatency, loaded);
    }
}

/// <summary>Network adapters through the cross-platform .NET API.</summary>
public static class AdapterCollector
{
    public static IReadOnlyList<NetworkAdapterInfo> Collect() =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(n =>
            {
                var props = SafeProperties(n);
                var kind = n.NetworkInterfaceType switch
                {
                    NetworkInterfaceType.Wireless80211 => "Wireless",
                    NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT => "Ethernet",
                    NetworkInterfaceType.Tunnel => "Tunnel",
                    _ => n.NetworkInterfaceType.ToString(),
                };
                var isVirtual = Findings.RuleEngine.LooksVirtual(n.Description + " " + n.Name) || kind == "Tunnel";
                return new NetworkAdapterInfo(
                    n.Name,
                    n.Description,
                    kind,
                    n.OperationalStatus == OperationalStatus.Up,
                    n.Speed > 0 ? n.Speed : null,
                    isVirtual,
                    props?.GatewayAddresses.Select(g => g.Address.ToString()).Where(a => a != "0.0.0.0").ToList() ?? [],
                    props?.DnsAddresses.Select(d => d.ToString()).ToList() ?? []);
            })];

    private static IPInterfaceProperties? SafeProperties(NetworkInterface n)
    {
        try
        {
            return n.GetIPProperties();
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }
}
