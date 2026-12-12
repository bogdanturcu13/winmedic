using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;
using WinMedic.Core.Health;
using WinMedic.Core.Network;
using WinMedic.Core.Startup;

namespace WinMedic.Windows;

/// <summary>Measures processes, services, memory, free space, startup programs and the last boot time.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsMeasurementSource(IStartupManager startup) : IMeasurementSource
{
    public SystemMeasurement Measure(string label)
    {
        int? processes = Try(() => Process.GetProcesses().Length);
        int? services = Try(() => Wmi.Query("SELECT Name FROM Win32_Service WHERE State = 'Running'").Count);
        long? used = null, total = null;
        Try(() =>
        {
            var os = Wmi.Query("SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem").FirstOrDefault();
            if (os?.Long("TotalVisibleMemorySize") is long t && os.Long("FreePhysicalMemory") is long f)
            {
                total = t * 1024;
                used = (t - f) * 1024;
            }

            return 0;
        });
        long? free = Try(() => new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace);
        int? enabled = Try(() => startup.List().Count(e => e.Enabled));
        return new SystemMeasurement(DateTimeOffset.Now, label, processes, services, used, total, free, enabled, LastBootSeconds());
    }

    /// <summary>
    /// Boot duration from the Diagnostics-Performance log (event 100), which Windows writes after each start.
    /// Reading it needs administrator rights; null otherwise.
    /// </summary>
    private static double? LastBootSeconds()
    {
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wevtutil.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            foreach (var a in new[] { "qe", "Microsoft-Windows-Diagnostics-Performance/Operational", "/q:*[System[(EventID=100)]]", "/c:1", "/rd:true", "/f:xml" })
            {
                psi.ArgumentList.Add(a);
            }

            using var p = Process.Start(psi)!;
            var xml = p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit(10_000);
            if (p.ExitCode != 0 || string.IsNullOrWhiteSpace(xml))
            {
                return null;
            }

            var doc = XDocument.Parse(xml);
            var boot = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Data" && (string?)e.Attribute("Name") == "BootTime");
            return boot is not null && double.TryParse(boot.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) ? ms / 1000 : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.Xml.XmlException or InvalidOperationException)
        {
            return null;
        }
    }

    private static T? Try<T>(Func<T> read) where T : struct
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }
}

/// <summary>Reads the security state from Windows Security Center, Defender, the registry and BitLocker.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsSecuritySource : ISecuritySource
{
    public SecurityFacts Read()
    {
        var antivirus = Try(() => Wmi.Query("SELECT displayName, productState FROM AntiVirusProduct", @"root\SecurityCenter2")
            .Select(r => (r.Str("displayName") ?? "?", (r.Long("productState") ?? 0) is var s && (s & 0xF000) == 0x1000))
            .ToList()) ?? [];
        var defender = Try(() => Wmi.Query("SELECT RealTimeProtectionEnabled FROM MSFT_MpComputerStatus", @"root\Microsoft\Windows\Defender").FirstOrDefault());
        var preference = Try(() => Wmi.Query("SELECT EnableControlledFolderAccess FROM MSFT_MpPreference", @"root\Microsoft\Windows\Defender").FirstOrDefault());
        var bitlocker = Try(() => Wmi.Query("SELECT DriveLetter, ProtectionStatus FROM Win32_EncryptableVolume", @"root\CIMV2\Security\MicrosoftVolumeEncryption")
            .FirstOrDefault(v => string.Equals(v.Str("DriveLetter"), Environment.GetEnvironmentVariable("SystemDrive"), StringComparison.OrdinalIgnoreCase)));

        return new SecurityFacts
        {
            Antivirus = antivirus,
            DefenderRealTime = defender?.Bool("RealTimeProtectionEnabled"),
            ControlledFolderAccess = preference?.Int("EnableControlledFolderAccess") is int cfa ? cfa == 1 : null,
            FirewallDomain = Firewall("DomainProfile"),
            FirewallPrivate = Firewall("StandardProfile"),
            FirewallPublic = Firewall("PublicProfile"),
            SecureBoot = Dword(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") is int sb ? sb == 1 : null,
            MemoryIntegrity = (Dword(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") ?? 0) == 1,
            SmartAppControl = Dword(@"SYSTEM\CurrentControlSet\Control\CI\Policy", "VerifiedAndReputablePolicyState"),
            SystemDriveEncrypted = bitlocker?.Int("ProtectionStatus") is int ps ? ps == 1 : null,
            Uac = (Dword(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA") ?? 1) == 1,
            DaysSinceLastUpdate = DaysSinceLastUpdate(),
        };
    }

    private static bool? Firewall(string profile) =>
        Dword($@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\{profile}", "EnableFirewall") is int v ? v == 1 : null;

    private static int? Dword(string path, string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey(path, writable: false);
        return key?.GetValue(name) is int v ? v : null;
    }

    /// <summary>The newest installed update ("InstalledOn" is M/d/yyyy in every language).</summary>
    private static int? DaysSinceLastUpdate()
    {
        var dates = Try(() => Wmi.Query("SELECT InstalledOn FROM Win32_QuickFixEngineering")
            .Select(r => r.Str("InstalledOn"))
            .Select(s => DateTime.TryParseExact(s, ["M/d/yyyy", "MM/dd/yyyy", "yyyyMMdd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null)
            .Where(d => d is not null)
            .Select(d => d!.Value)
            .ToList());
        return dates is { Count: > 0 } ? Math.Max(0, (int)(DateTime.Today - dates.Max()).TotalDays) : null;
    }

    private static T? Try<T>(Func<T?> read) where T : class
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }
}

/// <summary>Switches the DNS servers of a connection with PowerShell's DnsClient module (administrator rights needed).</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsDnsManager : IDnsManager
{
    private const string DohRoot = @"SYSTEM\CurrentControlSet\Services\Dnscache\InterfaceSpecificParameters";

    public IReadOnlyList<DnsAdapter> Adapters() =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel &&
                        n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
            .Select(n =>
            {
                var props = n.GetIPProperties();
                return new DnsAdapter(props.GetIPv4Properties()?.Index ?? -1, n.Name, n.Id,
                    [.. props.DnsAddresses.Select(a => a.ToString())]);
            })
            .Where(a => a.InterfaceIndex >= 0)];

    public void Use(DnsAdapter adapter, DnsProvider provider, bool encrypted)
    {
        if (!DnsProviders.IsValid(provider))
        {
            throw new ArgumentException("Invalid provider", nameof(provider));
        }

        var addresses = string.Join(",", provider.IPv4.Concat(provider.IPv6).Select(a => $"'{a}'"));
        var script = new StringBuilder();
        script.Append(CultureInfo.InvariantCulture, $"Set-DnsClientServerAddress -InterfaceIndex {adapter.InterfaceIndex} -ServerAddresses @({addresses}) -ErrorAction Stop; ");
        if (encrypted && Environment.OSVersion.Version.Build >= 22000)
        {
            foreach (var ip in provider.IPv4.Concat(provider.IPv6))
            {
                // Windows 11 already knows the big providers; register the template only when it is missing.
                script.Append(CultureInfo.InvariantCulture,
                    $"if (-not (Get-DnsClientDohServerAddress -ServerAddress '{ip}' -ErrorAction SilentlyContinue)) {{ Add-DnsClientDohServerAddress -ServerAddress '{ip}' -DohTemplate '{provider.DohTemplate}' -AllowFallbackToUdp $False -AutoUpgrade $True -ErrorAction Stop }}; ");
            }
        }

        script.Append("Clear-DnsClientCache");
        Run(script.ToString());
        SetDohFlags(adapter, provider, encrypted);
    }

    public void Reset(DnsAdapter adapter)
    {
        Run(string.Create(CultureInfo.InvariantCulture, $"Set-DnsClientServerAddress -InterfaceIndex {adapter.InterfaceIndex} -ResetServerAddresses -ErrorAction Stop; Clear-DnsClientCache"));
        if (IsGuid(adapter.Guid))
        {
            Registry.LocalMachine.DeleteSubKeyTree($@"{DohRoot}\{adapter.Guid}\DohInterfaceSettings", throwOnMissingSubKey: false);
        }
    }

    /// <summary>
    /// "DNS over HTTPS: On (automatic template)" for each server on this connection, as Settings writes it.
    /// </summary>
    private static void SetDohFlags(DnsAdapter adapter, DnsProvider provider, bool encrypted)
    {
        if (!IsGuid(adapter.Guid) || Environment.OSVersion.Version.Build < 22000)
        {
            return;
        }

        var settings = $@"{DohRoot}\{adapter.Guid}\DohInterfaceSettings";
        Registry.LocalMachine.DeleteSubKeyTree(settings, throwOnMissingSubKey: false);
        if (!encrypted)
        {
            return;
        }

        foreach (var ip in provider.IPv4)
        {
            using var key = Registry.LocalMachine.CreateSubKey($@"{settings}\Doh\{ip}", writable: true);
            key.SetValue("DohFlags", 1L, RegistryValueKind.QWord);
        }

        foreach (var ip in provider.IPv6)
        {
            using var key = Registry.LocalMachine.CreateSubKey($@"{settings}\Doh6\{ip}", writable: true);
            key.SetValue("DohFlags", 1L, RegistryValueKind.QWord);
        }
    }

    private static bool IsGuid(string value) => Guid.TryParse(value, out _) && value.StartsWith('{');

    private static void Run(string script)
    {
        var (code, _, error) = PowerShell.Run(script);
        if (code != 0)
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? "PowerShell failed" : error.Trim().Split('\n')[0]);
        }
    }
}
