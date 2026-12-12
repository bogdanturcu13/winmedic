using System.Net;
using System.Net.Sockets;

namespace WinMedic.Core.Network;

/// <summary>A public DNS service WinMedic can switch to, with its encrypted (DoH) template.</summary>
public sealed record DnsProvider(string Id, string Name, IReadOnlyList<string> IPv4, IReadOnlyList<string> IPv6, string DohTemplate, string Notes);

/// <summary>An active network connection and the DNS servers it uses now.</summary>
public sealed record DnsAdapter(int InterfaceIndex, string Name, string Guid, IReadOnlyList<string> Servers);

public interface IDnsManager
{
    IReadOnlyList<DnsAdapter> Adapters();

    /// <summary>Sets the provider's servers on the adapter, with encryption (DNS over HTTPS) when Windows supports it.</summary>
    void Use(DnsAdapter adapter, DnsProvider provider, bool encrypted);

    /// <summary>Goes back to the DNS servers the router gives (DHCP), with no encryption setting.</summary>
    void Reset(DnsAdapter adapter);
}

public static class DnsProviders
{
    public static readonly IReadOnlyList<DnsProvider> All =
    [
        new("cloudflare", "Cloudflare", ["1.1.1.1", "1.0.0.1"], ["2606:4700:4700::1111", "2606:4700:4700::1001"],
            "https://cloudflare-dns.com/dns-query", "privacy"),
        new("google", "Google", ["8.8.8.8", "8.8.4.4"], ["2001:4860:4860::8888", "2001:4860:4860::8844"],
            "https://dns.google/dns-query", "speed"),
        new("quad9", "Quad9", ["9.9.9.9", "149.112.112.112"], ["2620:fe::fe", "2620:fe::9"],
            "https://dns.quad9.net/dns-query", "malware"),
        new("cloudflare-family", "Cloudflare for Families", ["1.1.1.3", "1.0.0.3"], ["2606:4700:4700::1113", "2606:4700:4700::1003"],
            "https://family.cloudflare-dns.com/dns-query", "family"),
    ];

    /// <summary>Every address of every provider must be a literal IP: they are passed to system commands.</summary>
    public static bool IsValid(DnsProvider p) =>
        p.IPv4.All(a => IPAddress.TryParse(a, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork) &&
        p.IPv6.All(a => IPAddress.TryParse(a, out var ip) && ip.AddressFamily == AddressFamily.InterNetworkV6) &&
        p.DohTemplate.StartsWith("https://", StringComparison.Ordinal);

    /// <summary>The provider whose addresses an adapter is using, if any.</summary>
    public static DnsProvider? Match(IReadOnlyList<string> servers) =>
        servers.Count == 0 ? null : All.FirstOrDefault(p => servers.Any(s => p.IPv4.Contains(s) || p.IPv6.Contains(s, StringComparer.OrdinalIgnoreCase)));
}
