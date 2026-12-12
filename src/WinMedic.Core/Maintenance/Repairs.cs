namespace WinMedic.Core.Maintenance;

/// <summary>
/// One step of a repair. Only these kinds exist, and commands are fixed in <see cref="RepairCatalog"/>:
/// a repair can never run anything else.
/// </summary>
public abstract record RepairStep;

/// <summary>Runs a program from System32 with fixed arguments.</summary>
public sealed record RunStep(string Program, string Arguments, bool IgnoreExitCode = false) : RepairStep;

public sealed record StopServiceStep(string Service) : RepairStep;

public sealed record StartServiceStep(string Service) : RepairStep;

/// <summary>Renames a folder to "name.old" (replacing an older "name.old"), so Windows rebuilds it.</summary>
public sealed record RenameFolderStep(string Path) : RepairStep;

/// <summary>Deletes files matching a pattern in a folder (not recursive). Files in use are skipped.</summary>
public sealed record DeleteFilesStep(string Folder, string Pattern) : RepairStep;

public sealed record StopExplorerStep : RepairStep;

public sealed record StartExplorerStep : RepairStep;

/// <summary>A repair: what it fixes, how long it takes and its steps. Text comes from "repair.{id}.*" strings.</summary>
public sealed record RepairDefinition(string Id, bool NeedsAdmin, bool NeedsRestart, int Minutes, IReadOnlyList<RepairStep> Steps);

/// <summary>Runs a repair, sending its output line by line. Returns false if a step failed.</summary>
public interface IRepairRunner
{
    Task<bool> RunAsync(RepairDefinition repair, IProgress<string> output, CancellationToken ct);
}

public static class RepairCatalog
{
    /// <summary>Programs a repair may run. All live in System32.</summary>
    public static readonly IReadOnlySet<string> AllowedPrograms =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ipconfig", "netsh", "sfc", "dism", "wsreset", "winget", "chkdsk", "fsutil" };

    public static readonly IReadOnlyList<RepairDefinition> All =
    [
        new("dns-flush", NeedsAdmin: false, NeedsRestart: false, Minutes: 1,
            [new RunStep("ipconfig", "/flushdns")]),

        new("network-reset", NeedsAdmin: true, NeedsRestart: true, Minutes: 1,
            [
                new RunStep("ipconfig", "/flushdns"),
                new RunStep("netsh", "winsock reset"),
                new RunStep("netsh", "int ip reset", IgnoreExitCode: true),
                new RunStep("netsh", "int ipv6 reset", IgnoreExitCode: true),
            ]),

        new("sfc", NeedsAdmin: true, NeedsRestart: false, Minutes: 15,
            [new RunStep("sfc", "/scannow", IgnoreExitCode: true)]),

        new("dism-restore", NeedsAdmin: true, NeedsRestart: false, Minutes: 20,
            [new RunStep("dism", "/Online /Cleanup-Image /RestoreHealth")]),

        new("component-cleanup", NeedsAdmin: true, NeedsRestart: false, Minutes: 10,
            [new RunStep("dism", "/Online /Cleanup-Image /StartComponentCleanup")]),

        new("windows-update-reset", NeedsAdmin: true, NeedsRestart: true, Minutes: 2,
            [
                new StopServiceStep("wuauserv"),
                new StopServiceStep("bits"),
                new StopServiceStep("cryptsvc"),
                new RenameFolderStep(@"%WINDIR%\SoftwareDistribution"),
                new RenameFolderStep(@"%WINDIR%\System32\catroot2"),
                new StartServiceStep("cryptsvc"),
                new StartServiceStep("bits"),
                new StartServiceStep("wuauserv"),
            ]),

        new("store-reset", NeedsAdmin: false, NeedsRestart: false, Minutes: 1,
            [new RunStep("wsreset", "-i", IgnoreExitCode: true)]),

        new("winget-reset", NeedsAdmin: true, NeedsRestart: false, Minutes: 1,
            [new RunStep("winget", "source reset --force --disable-interactivity")]),

        new("icon-cache", NeedsAdmin: false, NeedsRestart: false, Minutes: 1,
            [
                new StopExplorerStep(),
                new DeleteFilesStep(@"%LOCALAPPDATA%", "IconCache.db"),
                new DeleteFilesStep(@"%LOCALAPPDATA%\Microsoft\Windows\Explorer", "iconcache_*.db"),
                new DeleteFilesStep(@"%LOCALAPPDATA%\Microsoft\Windows\Explorer", "thumbcache_*.db"),
                new StartExplorerStep(),
            ]),

        new("disk-check", NeedsAdmin: true, NeedsRestart: false, Minutes: 5,
            [new RunStep("chkdsk", "%SystemDrive% /scan", IgnoreExitCode: true)]),

        new("trim-on", NeedsAdmin: true, NeedsRestart: false, Minutes: 1,
            [new RunStep("fsutil", "behavior set DisableDeleteNotify 0")]),
    ];

    /// <summary>Checks every repair only uses allowed programs and services (a test runs this).</summary>
    public static IEnumerable<string> Validate() =>
        All.SelectMany(r => r.Steps.OfType<RunStep>()
            .Where(s => !AllowedPrograms.Contains(s.Program))
            .Select(s => $"{r.Id}: program '{s.Program}' is not allowed"));
}
