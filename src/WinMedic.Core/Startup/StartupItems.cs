using System.Text.RegularExpressions;

namespace WinMedic.Core.Startup;

/// <summary>Where a program that starts with Windows is registered.</summary>
public enum StartupLocation
{
    /// <summary>HKCU\Software\Microsoft\Windows\CurrentVersion\Run.</summary>
    UserRun,

    /// <summary>HKLM\Software\Microsoft\Windows\CurrentVersion\Run (64-bit programs, every user).</summary>
    MachineRun,

    /// <summary>HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run (32-bit programs, every user).</summary>
    MachineRun32,

    /// <summary>The Startup folder of the current user.</summary>
    UserFolder,

    /// <summary>The Startup folder of every user.</summary>
    CommonFolder,
}

/// <summary>Advice shown next to an entry.</summary>
public enum StartupAdvice
{
    None,

    /// <summary>Security, audio or touchpad software: disabling it can break something.</summary>
    Keep,

    /// <summary>An app that only opens itself at sign-in (chat, games launcher, music).</summary>
    SafeToDisable,
}

/// <summary>A program that starts when the user signs in.</summary>
public sealed record StartupEntry(
    string Name,
    string Command,
    StartupLocation Location,
    bool Enabled,
    string? FilePath,
    string? Publisher)
{
    /// <summary>Entries of every user need administrator rights to change.</summary>
    public bool NeedsAdmin => Location is StartupLocation.MachineRun or StartupLocation.MachineRun32 or StartupLocation.CommonFolder;

    public StartupAdvice Advice => StartupRules.Classify(this);
}

/// <summary>Lists and switches startup programs. Implemented for Windows; faked in tests.</summary>
public interface IStartupManager
{
    IReadOnlyList<StartupEntry> List();

    /// <summary>
    /// Turns an entry on or off the way Task Manager does (the StartupApproved values), so it can be turned back on
    /// from Task Manager or Settings too. The program itself is not touched.
    /// </summary>
    void SetEnabled(StartupEntry entry, bool enabled);
}

/// <summary>Rules shared by the Windows implementation and the tests.</summary>
public static class StartupRules
{
    public const string ApprovedRoot = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    /// <summary>The StartupApproved sub key and hive that Windows uses for each location.</summary>
    public static (string Hive, string Path) ApprovedKey(StartupLocation location) => location switch
    {
        StartupLocation.UserRun => ("HKCU", ApprovedRoot + @"\Run"),
        StartupLocation.MachineRun => ("HKLM", ApprovedRoot + @"\Run"),
        StartupLocation.MachineRun32 => ("HKLM", ApprovedRoot + @"\Run32"),
        StartupLocation.UserFolder => ("HKCU", ApprovedRoot + @"\StartupFolder"),
        StartupLocation.CommonFolder => ("HKLM", ApprovedRoot + @"\StartupFolder"),
        _ => throw new ArgumentOutOfRangeException(nameof(location)),
    };

    /// <summary>
    /// Reads a StartupApproved value: no value means enabled; otherwise an odd first byte (0x03, 0x07) means disabled.
    /// </summary>
    public static bool IsEnabled(byte[]? approved) => approved is null || approved.Length == 0 || (approved[0] & 1) == 0;

    /// <summary>The 12-byte value Task Manager writes: 0x02 enabled or 0x03 disabled, then the time it was disabled.</summary>
    public static byte[] ApprovedValue(bool enabled, DateTimeOffset now)
    {
        var value = new byte[12];
        value[0] = enabled ? (byte)2 : (byte)3;
        if (!enabled)
        {
            BitConverter.TryWriteBytes(value.AsSpan(4), now.ToFileTime());
        }

        return value;
    }

    /// <summary>
    /// Pulls the executable out of a Run command: "C:\x\a.exe" --flag → C:\x\a.exe; C:\x\a.exe /m → C:\x\a.exe.
    /// Environment variables are expanded with <paramref name="expand"/>.
    /// </summary>
    public static string? ExecutableOf(string command, Func<string, string>? expand = null)
    {
        var c = (expand ?? Environment.ExpandEnvironmentVariables)(command).Trim();
        if (c.Length == 0)
        {
            return null;
        }

        if (c[0] == '"')
        {
            var end = c.IndexOf('"', 1);
            return end > 1 ? c[1..end] : null;
        }

        var exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe > 0)
        {
            return c[..(exe + 4)];
        }

        var space = c.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 ? c[..space] : c;
    }

    private static readonly string[] KeepPatterns =
    [
        // Windows security and antivirus
        "SecurityHealth", "Windows Defender", "MsMpEng", "Bitdefender", "Kaspersky", "ESET", "egui", "Norton", "Avast",
        "AVG", "Malwarebytes", "McAfee", "Sophos", "Trend Micro",
        // Audio and input drivers
        "RtkAud", "Realtek", "Waves", "MaxxAudio", "Dolby", "Nahimic", "Synaptics", "ETDCtrl", "ELAN", "SynTP",
        "ctfmon", "igfxEM", "Intel(R) Graphics", "RAVBg", "RAVCpl",
        // Password managers and backup, where losing them at sign-in is surprising
        "Bitwarden", "1Password", "KeePass",
    ];

    private static readonly string[] SafePatterns =
    [
        "Spotify", "Discord", "Steam", "EpicGamesLauncher", "EADesktop", "Origin", "Battle.net", "GalaxyClient",
        "Ubisoft", "Skype", "Teams", "MicrosoftEdgeAutoLaunch", "Zoom", "Slack", "WhatsApp", "Telegram", "Opera",
        "uTorrent", "qBittorrent", "CCleaner", "iTunesHelper", "AdobeAAMUpdater", "Adobe Creative Cloud", "Cortana",
        "Messenger", "Lghub", "OverwolfLauncher", "Wallpaper Engine",
    ];

    // A pattern must start a word, so "ESET" does not match "Reset".
    private static readonly Regex Keep = Build(KeepPatterns);
    private static readonly Regex Safe = Build(SafePatterns);

    public static StartupAdvice Classify(StartupEntry entry)
    {
        var text = $"{entry.Name} {entry.Command} {entry.Publisher}";
        return Keep.IsMatch(text) ? StartupAdvice.Keep : Safe.IsMatch(text) ? StartupAdvice.SafeToDisable : StartupAdvice.None;
    }

    private static Regex Build(IEnumerable<string> patterns) =>
        new("(?<![A-Za-z0-9])(?:" + string.Join('|', patterns.Select(Regex.Escape)) + ")",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
}
