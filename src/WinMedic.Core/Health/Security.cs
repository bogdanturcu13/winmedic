namespace WinMedic.Core.Health;

/// <summary>Raw security facts read from Windows. Null means "could not be read".</summary>
public sealed record SecurityFacts
{
    /// <summary>Antivirus products registered in Windows Security Center, with whether each is on.</summary>
    public IReadOnlyList<(string Name, bool Enabled)> Antivirus { get; init; } = [];

    public bool? DefenderRealTime { get; init; }
    public bool? FirewallDomain { get; init; }
    public bool? FirewallPrivate { get; init; }
    public bool? FirewallPublic { get; init; }
    public bool? SecureBoot { get; init; }
    public bool? MemoryIntegrity { get; init; }

    /// <summary>0 off, 1 on, 2 evaluation.</summary>
    public int? SmartAppControl { get; init; }

    /// <summary>Protection of the system drive: true encrypted and protected, false not, null unknown.</summary>
    public bool? SystemDriveEncrypted { get; init; }

    public bool? ControlledFolderAccess { get; init; }
    public bool? Uac { get; init; }

    /// <summary>Days since Windows last installed an update.</summary>
    public int? DaysSinceLastUpdate { get; init; }
}

public enum SecurityStatus
{
    Ok,
    Warning,
    Critical,
    Info,
}

/// <summary>One check of the security page. Text comes from "security.{Key}.*" strings.</summary>
public sealed record SecurityCheck(string Key, SecurityStatus Status, string State, string SettingsUri);

public interface ISecuritySource
{
    SecurityFacts Read();
}

public static class SecurityEvaluator
{
    public static IReadOnlyList<SecurityCheck> Evaluate(SecurityFacts f)
    {
        var checks = new List<SecurityCheck>();

        // Antivirus: one active product is enough, Defender or another.
        var active = f.Antivirus.Where(a => a.Enabled).Select(a => a.Name).ToList();
        if (active.Count > 0)
        {
            checks.Add(new("antivirus", SecurityStatus.Ok, string.Join(", ", active), "windowsdefender://threat"));
        }
        else if (f.DefenderRealTime == true)
        {
            checks.Add(new("antivirus", SecurityStatus.Ok, "Microsoft Defender", "windowsdefender://threat"));
        }
        else if (f.Antivirus.Count > 0 || f.DefenderRealTime == false)
        {
            checks.Add(new("antivirus", SecurityStatus.Critical, "off", "windowsdefender://threat"));
        }
        else
        {
            checks.Add(new("antivirus", SecurityStatus.Info, "unknown", "windowsdefender://threat"));
        }

        var firewall = new[] { f.FirewallDomain, f.FirewallPrivate, f.FirewallPublic };
        checks.Add(firewall.All(v => v is null)
            ? new("firewall", SecurityStatus.Info, "unknown", "windowsdefender://network")
            : f.FirewallPublic == false || f.FirewallPrivate == false
                ? new("firewall", SecurityStatus.Critical, "off", "windowsdefender://network")
                : new("firewall", SecurityStatus.Ok, "on", "windowsdefender://network"));

        checks.Add(Flag("secure-boot", f.SecureBoot, SecurityStatus.Warning, "ms-settings:recovery"));
        checks.Add(Flag("memory-integrity", f.MemoryIntegrity, SecurityStatus.Warning, "windowsdefender://coreisolation"));

        checks.Add(f.SmartAppControl switch
        {
            1 => new("smart-app-control", SecurityStatus.Ok, "on", "windowsdefender://appbrowser"),
            2 => new("smart-app-control", SecurityStatus.Info, "evaluation", "windowsdefender://appbrowser"),
            0 => new("smart-app-control", SecurityStatus.Info, "off", "windowsdefender://appbrowser"),
            _ => new("smart-app-control", SecurityStatus.Info, "unknown", "windowsdefender://appbrowser"),
        });

        checks.Add(f.SystemDriveEncrypted switch
        {
            true => new("encryption", SecurityStatus.Ok, "on", "ms-settings:deviceencryption"),
            false => new("encryption", SecurityStatus.Warning, "off", "ms-settings:deviceencryption"),
            null => new("encryption", SecurityStatus.Info, "unknown", "ms-settings:deviceencryption"),
        });

        checks.Add(f.ControlledFolderAccess switch
        {
            true => new("folder-access", SecurityStatus.Ok, "on", "windowsdefender://ransomwareprotection"),
            false => new("folder-access", SecurityStatus.Info, "off", "windowsdefender://ransomwareprotection"),
            null => new("folder-access", SecurityStatus.Info, "unknown", "windowsdefender://ransomwareprotection"),
        });

        checks.Add(Flag("uac", f.Uac, SecurityStatus.Critical, "ms-settings:privacy"));

        checks.Add(f.DaysSinceLastUpdate switch
        {
            null => new("updates", SecurityStatus.Info, "unknown", "ms-settings:windowsupdate"),
            > 45 => new("updates", SecurityStatus.Critical, f.DaysSinceLastUpdate.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "ms-settings:windowsupdate"),
            > 31 => new("updates", SecurityStatus.Warning, f.DaysSinceLastUpdate.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "ms-settings:windowsupdate"),
            _ => new("updates", SecurityStatus.Ok, f.DaysSinceLastUpdate.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "ms-settings:windowsupdate"),
        });

        return checks;
    }

    private static SecurityCheck Flag(string key, bool? value, SecurityStatus whenOff, string uri) => value switch
    {
        true => new(key, SecurityStatus.Ok, "on", uri),
        false => new(key, whenOff, "off", uri),
        null => new(key, SecurityStatus.Info, "unknown", uri),
    };
}
