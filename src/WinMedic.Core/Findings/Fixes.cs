namespace WinMedic.Core.Findings;

public enum FixKind
{
    /// <summary>Opens a page of WinMedic ("cleaners", "programs:2").</summary>
    Page,

    /// <summary>Marks a change of the catalog on the Windows optimization page, ready to apply with a restore point.</summary>
    Tweak,

    /// <summary>Runs a repair of the maintenance page.</summary>
    Repair,

    /// <summary>Opens a page of Windows Settings.</summary>
    Settings,

    /// <summary>Restarts WinMedic as administrator.</summary>
    Admin,
}

/// <summary>The button that carries out a recommendation, and the text it shows ("fix.{Label}").</summary>
public sealed record FixAction(FixKind Kind, string Target, string Label);

/// <summary>Which finding has a fix WinMedic can start. Hardware advice (a second RAM module, a cable) has none.</summary>
public static class Fixes
{
    public static FixAction? For(Finding finding) => finding.Severity == Severity.Ok ? null : finding.Id switch
    {
        "storage.low-space" => new(FixKind.Page, "cleaners", "clean"),
        "storage.disk-unhealthy" or "storage.ssd-wear" => new(FixKind.Settings, "ms-settings:backup", "backup"),
        "storage.trim-off" => new(FixKind.Repair, "trim-on", "trim"),
        "storage.hibernation" => new(FixKind.Tweak, "power.hibernation-off", "hibernation"),
        "power.saver-plan" => new(FixKind.Settings, "ms-settings:powersleep", "power"),
        "startup.too-many" => new(FixKind.Page, "programs:2", "startup"),
        "devices.errors" or "devices.old-drivers" => new(FixKind.Settings, "ms-settings:windowsupdate-optionalupdates", "drivers"),
        "network.slow-dns" => new(FixKind.Page, "maintenance:1", "dns"),
        "network.many-vpns" => new(FixKind.Page, "programs:0", "vpn"),
        "meta.not-admin" => new(FixKind.Admin, "diagnosis", "admin"),
        _ => null,
    };
}
