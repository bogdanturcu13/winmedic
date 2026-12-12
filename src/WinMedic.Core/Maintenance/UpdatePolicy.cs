using System.Globalization;
using WinMedic.Core.Catalog;

namespace WinMedic.Core.Maintenance;

/// <summary>How Windows Update is set up, as far as WinMedic manages it.</summary>
public sealed record UpdateSettings(
    int FeatureDeferDays,
    int QualityDeferDays,
    string? TargetRelease,
    DateTimeOffset? PausedUntil);

/// <summary>
/// Windows Update options through the documented policy values (Update for Business) and the pause values that
/// Settings itself writes. Turning updates off completely is deliberately not offered.
/// </summary>
public sealed class UpdatePolicy(IRegistryAccess registry)
{
    public const string PolicyPath = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
    public const string UxPath = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";

    public const int MaxFeatureDeferDays = 365;
    public const int MaxQualityDeferDays = 30;
    public const int MaxPauseDays = 35;

    private static readonly string[] PauseNames =
    [
        "PauseUpdatesStartTime", "PauseUpdatesExpiryTime",
        "PauseFeatureUpdatesStartTime", "PauseFeatureUpdatesEndTime",
        "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime",
    ];

    public UpdateSettings Read(DateTimeOffset? now = null)
    {
        var feature = Flag("DeferFeatureUpdates") ? Int("DeferFeatureUpdatesPeriodInDays") : 0;
        var quality = Flag("DeferQualityUpdates") ? Int("DeferQualityUpdatesPeriodInDays") : 0;
        var target = Flag("TargetReleaseVersion") ? registry.GetValue("HKLM", PolicyPath, "TargetReleaseVersionInfo") as string : null;
        DateTimeOffset? paused = null;
        if (registry.GetValue("HKLM", UxPath, "PauseUpdatesExpiryTime") is string expiry &&
            DateTimeOffset.TryParse(expiry, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var until) &&
            until > (now ?? DateTimeOffset.UtcNow))
        {
            paused = until;
        }

        return new UpdateSettings(feature, quality, string.IsNullOrWhiteSpace(target) ? null : target, paused);
    }

    /// <summary>Delays feature updates (new Windows versions). 0 removes the delay.</summary>
    public void SetFeatureDeferral(int days)
    {
        days = Math.Clamp(days, 0, MaxFeatureDeferDays);
        if (days == 0)
        {
            registry.DeleteValue("HKLM", PolicyPath, "DeferFeatureUpdates");
            registry.DeleteValue("HKLM", PolicyPath, "DeferFeatureUpdatesPeriodInDays");
            return;
        }

        registry.SetValue("HKLM", PolicyPath, "DeferFeatureUpdates", "dword", 1);
        registry.SetValue("HKLM", PolicyPath, "DeferFeatureUpdatesPeriodInDays", "dword", days);
    }

    /// <summary>Delays monthly quality updates. 0 removes the delay.</summary>
    public void SetQualityDeferral(int days)
    {
        days = Math.Clamp(days, 0, MaxQualityDeferDays);
        if (days == 0)
        {
            registry.DeleteValue("HKLM", PolicyPath, "DeferQualityUpdates");
            registry.DeleteValue("HKLM", PolicyPath, "DeferQualityUpdatesPeriodInDays");
            return;
        }

        registry.SetValue("HKLM", PolicyPath, "DeferQualityUpdates", "dword", 1);
        registry.SetValue("HKLM", PolicyPath, "DeferQualityUpdatesPeriodInDays", "dword", days);
    }

    /// <summary>
    /// Stays on a Windows 11 version (e.g. "25H2"): security updates keep coming, the next version waits. Null removes it.
    /// </summary>
    public void SetTargetRelease(string? release)
    {
        if (string.IsNullOrWhiteSpace(release))
        {
            registry.DeleteValue("HKLM", PolicyPath, "TargetReleaseVersion");
            registry.DeleteValue("HKLM", PolicyPath, "TargetReleaseVersionInfo");
            registry.DeleteValue("HKLM", PolicyPath, "ProductVersion");
            return;
        }

        if (!IsRelease(release))
        {
            throw new ArgumentException("Release must look like 25H2", nameof(release));
        }

        registry.SetValue("HKLM", PolicyPath, "TargetReleaseVersion", "dword", 1);
        registry.SetValue("HKLM", PolicyPath, "TargetReleaseVersionInfo", "string", release.ToUpperInvariant());
        registry.SetValue("HKLM", PolicyPath, "ProductVersion", "string", "Windows 11");
    }

    /// <summary>Pauses every update for up to 35 days, as Settings does. 0 resumes.</summary>
    public void Pause(int days, DateTimeOffset? now = null)
    {
        days = Math.Clamp(days, 0, MaxPauseDays);
        if (days == 0)
        {
            foreach (var name in PauseNames)
            {
                registry.DeleteValue("HKLM", UxPath, name);
            }

            return;
        }

        var start = (now ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var end = start.AddDays(days);
        var s = start.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var e = end.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        registry.SetValue("HKLM", UxPath, "PauseUpdatesStartTime", "string", s);
        registry.SetValue("HKLM", UxPath, "PauseUpdatesExpiryTime", "string", e);
        registry.SetValue("HKLM", UxPath, "PauseFeatureUpdatesStartTime", "string", s);
        registry.SetValue("HKLM", UxPath, "PauseFeatureUpdatesEndTime", "string", e);
        registry.SetValue("HKLM", UxPath, "PauseQualityUpdatesStartTime", "string", s);
        registry.SetValue("HKLM", UxPath, "PauseQualityUpdatesEndTime", "string", e);
    }

    /// <summary>Removes every value WinMedic manages, so Windows Update works as Windows sets it up.</summary>
    public void RestoreDefaults()
    {
        SetFeatureDeferral(0);
        SetQualityDeferral(0);
        SetTargetRelease(null);
        Pause(0);
    }

    /// <summary>"23H2", "24H2", "25H2"...</summary>
    public static bool IsRelease(string value) =>
        value.Length == 4 && char.IsAsciiDigit(value[0]) && char.IsAsciiDigit(value[1]) &&
        (value[2] is 'H' or 'h') && value[3] is '1' or '2';

    private bool Flag(string name) => Int(name) == 1;

    private int Int(string name) => registry.GetValue("HKLM", PolicyPath, name) switch
    {
        int i => i,
        long l => (int)l,
        string s when int.TryParse(s, CultureInfo.InvariantCulture, out var v) => v,
        _ => 0,
    };
}
