using System.Globalization;
using WinMedic.Core.Catalog;
using WinMedic.Core.Findings;
using WinMedic.Core.Maintenance;
using WinMedic.Core.Programs;
using WinMedic.Core.Reporting;
using WinMedic.Core.Storage;
using WinMedic.Windows;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Cli;

internal static class Commands
{
    private const double GiB = 1024d * 1024 * 1024;

    // ------------------------------------------------------------------ diagnose
    public static async Task<int> DiagnoseAsync(Args a)
    {
        if (!OperatingSystem.IsWindows())
        {
            Out.Line(Get("cli.windows-only"), ConsoleColor.Red);
            return 2;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        var progress = new Progress<string>(Out.Step);
        var result = await DiagnosisRunner.RunAsync(
            new DiagnosisOptions(!a.Has("no-network"), !a.Has("quick"), a.Double("plan-mbps")), progress, null, cts.Token);

        Print(result);

        if (a.Options.TryGetValue("md", out var md))
        {
            File.WriteAllText(md, Report.ToMarkdown(result));
            Out.Line(Get("cli.saved", Path.GetFullPath(md)), ConsoleColor.DarkGray);
        }

        if (a.Options.TryGetValue("json", out var json))
        {
            File.WriteAllText(json, Report.ToJson(result));
            Out.Line(Get("cli.saved", Path.GetFullPath(json)), ConsoleColor.DarkGray);
        }

        return 0;
    }

    private static void Print(DiagnosisResult result)
    {
        var inv = result.Inventory;
        Console.WriteLine();
        Out.Line($"WinMedic, {inv.System?.Manufacturer} {inv.System?.Model}, {inv.System?.OsCaption} ({inv.System?.OsBuild})", ConsoleColor.White);

        var top = result.Top;
        if (top.Count > 0)
        {
            Out.Header(Get("report.top"));
            var i = 1;
            foreach (var f in top)
            {
                var r = f.Recommendation!;
                Out.Line($" {i++}. {r.Action}", ConsoleColor.White);
                Out.Line($"    {Get("report.col.impact")}: {Get("impact." + r.Impact.ToString().ToLowerInvariant())}, {Get("report.col.risk")}: {RiskText(r.Risk)}, " +
                         $"{Get("report.col.reversible")}: {(r.Reversible ? Get("yes") : Get("no"))}", ConsoleColor.DarkGray);
                Out.Line($"    {Get("report.col.measure")}: {r.HowToMeasure}", ConsoleColor.DarkGray);
            }
        }

        PrintGroup(Get("report.confirmed"), result.Findings.Where(f => f.Severity > Severity.Ok && f.Certainty == Certainty.Confirmed));
        PrintGroup(Get("report.suspected"), result.Findings.Where(f => f.Severity > Severity.Ok && f.Certainty == Certainty.Suspected));
        PrintGroup(Get("report.ok"), result.Findings.Where(f => f.Severity == Severity.Ok));
        Console.WriteLine();
        Out.Line(Get("cli.diagnose.hint"), ConsoleColor.DarkGray);
    }

    private static void PrintGroup(string title, IEnumerable<Finding> findings)
    {
        var list = findings.ToList();
        if (list.Count == 0)
        {
            return;
        }

        Out.Header(title);
        foreach (var f in list)
        {
            var (mark, color) = f.Severity switch
            {
                Severity.Critical => ("✖", ConsoleColor.Red),
                Severity.Warning => ("▲", ConsoleColor.Yellow),
                Severity.Info => ("●", ConsoleColor.Cyan),
                _ => ("✔", ConsoleColor.Green),
            };
            Out.Line($" {mark} {f.Title}", color);
            if (!string.IsNullOrWhiteSpace(f.Detail))
            {
                Out.Line($"   {f.Detail}", ConsoleColor.DarkGray);
            }
        }
    }

    // ------------------------------------------------------------------ disk
    public static int Disk(Args a)
    {
        var root = a.Positional.FirstOrDefault()
                   ?? (OperatingSystem.IsWindows() ? Path.GetPathRoot(Environment.SystemDirectory)! : "/");
        var depth = Math.Clamp(a.Int("depth", 3), 1, 8);
        var top = Math.Clamp(a.Int("top", 20), 1, 200);

        Out.Step(Get("cli.disk.scanning", root));
        var progress = new Progress<long>(n => Console.Error.Write($"\r  {n:N0} …"));
        var engine = (a.Options.TryGetValue("engine", out var e) ? e : "auto").ToLowerInvariant() switch
        {
            "walk" => ScanEngine.Walk,
            "mft" => ScanEngine.Mft,
            _ => ScanEngine.Auto,
        };
        var scan = FolderScanner.Scan(root, depth, progress: progress, engine: engine);
        Console.Error.Write("\r" + new string(' ', 30) + "\r");

        Out.Line(Get("cli.disk.summary", Gb(scan.TotalBytes), scan.Files.ToString("N0", CultureInfo.CurrentCulture),
            scan.Directories.ToString("N0", CultureInfo.CurrentCulture), scan.DeniedDirectories, scan.Elapsed.TotalSeconds.ToString("0", CultureInfo.CurrentCulture)), ConsoleColor.DarkGray);
        Out.Line(Get(scan.Engine == "mft" ? "cli.disk.engine-mft" : "cli.disk.engine-walk"), ConsoleColor.DarkGray);
        if (scan.CloudOnlyBytes > 0)
        {
            Out.Line(Get("cli.disk.cloud", Gb(scan.CloudOnlyBytes)), ConsoleColor.DarkGray);
        }

        for (var level = 1; level <= depth; level++)
        {
            Out.Header(Get("cli.disk.level", level));
            foreach (var f in scan.Level(level, top))
            {
                Out.Line($" {Gb(f.Bytes),9} GB  {f.Path}");
            }
        }

        if (scan.LargeFiles.Count > 0)
        {
            Out.Header(Get("cli.disk.large"));
            foreach (var f in scan.LargeFiles.Take(top))
            {
                Out.Line($" {Gb(f.Bytes),9} GB  {f.LastWrite:yyyy-MM-dd}  {f.Path}");
            }
        }

        Console.WriteLine();
        if (CatalogPaths.Find(a) is { } catalog)
        {
            PrintCleaners(catalog);
        }

        return 0;
    }

    // ------------------------------------------------------------------ cleaners
    public static int Cleaners(Args a)
    {
        var catalog = CatalogPaths.Find(a);
        if (catalog is null)
        {
            Out.Line(Get("cli.catalog.not-found"), ConsoleColor.Red);
            return 1;
        }

        PrintCleaners(catalog);
        return 0;
    }

    private static void PrintCleaners(string catalogRoot)
    {
        var (cleaners, errors) = CleanerCatalog.LoadDirectory(Path.Combine(catalogRoot, "cleaners"));
        foreach (var e in errors)
        {
            Out.Line(e, ConsoleColor.Red);
        }

        Out.Step(Get("cli.cleaners.measuring"));
        var summary = StorageAnalyzer.Measure(cleaners);
        foreach (var group in summary.ByCategory.OrderBy(g => g.Key))
        {
            Out.Header(Get("category." + group.Key.ToString().ToLowerInvariant()));
            foreach (var item in group.OrderByDescending(i => i.Bytes))
            {
                var color = item.Cleaner.Deletable ? ConsoleColor.Green : ConsoleColor.Gray;
                Out.Line($" {Gb(item.Bytes),9} GB  {item.Cleaner.Name}", color);
                if (item.Cleaner.Notes is { } notes)
                {
                    Out.Line($"            {notes}", ConsoleColor.DarkGray);
                }
            }
        }

        Console.WriteLine();
        Out.Line(Get("cli.cleaners.total", Gb(summary.DeletableBytes)), ConsoleColor.Green);
        Out.Line(Get("cli.cleaners.readonly"), ConsoleColor.DarkGray);
    }

    // ------------------------------------------------------------------ tweaks
    public static int Tweaks(Args a)
    {
        var catalog = CatalogPaths.Find(a);
        if (catalog is null)
        {
            Out.Line(Get("cli.catalog.not-found"), ConsoleColor.Red);
            return 1;
        }

        var load = CatalogLoader.LoadDirectory(Path.Combine(catalog, "tweaks"));
        foreach (var e in load.Errors)
        {
            Out.Line(e, ConsoleColor.Red);
        }

        var sub = a.Positional.FirstOrDefault()?.ToLowerInvariant() ?? "list";
        var ids = a.Positional.Skip(1).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var recommended = ids.Remove("recommended");
        var selected = load.Tweaks.Where(t => (ids.Count == 0 && !recommended) || ids.Contains(t.Id) || (recommended && t.Recommended)).ToList();

        switch (sub)
        {
            case "list":
                foreach (var t in selected)
                {
                    Out.Line($" {t.Id,-38} {Get("report.col.risk")} {RiskText(t.Risk),-9} {t.Title}");
                }

                return 0;

            case "status" or "plan" or "apply" or "revert" or "undo" or "undo-all" when !OperatingSystem.IsWindows():
                Out.Line(Get("cli.windows-only"), ConsoleColor.Red);
                return 2;

            case "status":
            {
                var engine = new TweakEngine(new WindowsRegistry(), new System32CommandRunner(), new PowerShellAppxManager());
                foreach (var t in selected)
                {
                    var state = engine.Detect(t);
                    var color = state switch { TweakState.Applied => ConsoleColor.Green, TweakState.Partial => ConsoleColor.Yellow, _ => ConsoleColor.Gray };
                    Out.Line($" {Get("state." + state.ToString().ToLowerInvariant()),-14} {t.Id,-38} {t.Title}", color);
                }

                return 0;
            }

            case "plan":
            {
                var engine = new TweakEngine(new WindowsRegistry(), new System32CommandRunner(), new PowerShellAppxManager());
                Out.Line(Get("cli.plan.dry-run"), ConsoleColor.DarkGray);
                foreach (var t in selected)
                {
                    var changes = engine.Plan(t);
                    Out.Header($"{t.Id} — {t.Title} ({Get("report.col.risk")} {RiskText(t.Risk)}{(t.Requires.Admin ? ", admin" : string.Empty)})");
                    if (changes.Count == 0)
                    {
                        Out.Line($"  {Get("cli.plan.nothing")}", ConsoleColor.Green);
                    }

                    foreach (var c in changes)
                    {
                        Out.Line(c.NewValue is null && c.CurrentValue is null
                            ? $"  {c.Description}"
                            : $"  {c.Description}: {c.CurrentValue ?? Get("cli.plan.missing")} → {c.NewValue}");
                    }
                }

                return 0;
            }

            // For the uninstaller: 10 when there are settings to put back, 0 when there are none. Changes nothing.
            case "undo-all" when a.Has("check"):
            {
                var pending = TweakBatch.Pending(new JsonTweakHistory(JsonTweakHistory.DefaultPath).Load(), load.Tweaks.ToDictionary(t => t.Id));
                foreach (var (t, _) in pending)
                {
                    Out.Line($" {t.Id,-38} {t.Title}");
                }

                return pending.Count > 0 ? 10 : 0;
            }

            case "apply" or "revert" or "undo" or "undo-all":
                return ApplyTweaks(a, sub, selected, ids.Count > 0 || recommended, load.Tweaks);

            default:
                Out.Line(Get("cli.help"));
                return 1;
        }
    }

    /// <summary>tweaks apply|revert ids... and tweaks undo: the same batch the app uses, restore point included.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static int ApplyTweaks(Args a, string sub, IReadOnlyList<TweakDefinition> selected, bool named, IReadOnlyList<TweakDefinition> all)
    {
        if (!InventoryCollector.IsAdministrator())
        {
            Out.Line(Get("cli.apply.admin"), ConsoleColor.Red);
            return 4;
        }

        var engine = new TweakEngine(new WindowsRegistry(), new System32CommandRunner(), new PowerShellAppxManager());
        var batch = new TweakBatch(engine, new JsonTweakHistory(JsonTweakHistory.DefaultPath), new WindowsRestorePoint());
        var progress = new ConsoleProgress();
        BatchResult result;
        if (sub is "undo" or "undo-all")
        {
            var byId = all.ToDictionary(t => t.Id);
            result = sub == "undo" ? batch.UndoLast(byId, progress) : batch.UndoAll(byId, progress);
            if (result.Outcomes.Count == 0)
            {
                Out.Line(Get("ui.tweaks.nothing-to-undo"));
                return 0;
            }
        }
        else
        {
            if (!named)
            {
                Out.Line(Get("cli.apply.which"), ConsoleColor.Yellow);
                return 1;
            }

            var build = Environment.OSVersion.Version.Build;
            var todo = selected.Where(t => (t.Requires.MinBuild ?? 0) <= build && engine.IsAvailable(t))
                .Where(t => sub == "apply" ? engine.Detect(t) != TweakState.Applied : engine.Detect(t) != TweakState.NotApplied)
                .ToList();
            if (todo.Count == 0)
            {
                Out.Line(Get("cli.apply.not-yet"), ConsoleColor.Green);
                return 0;
            }

            result = sub == "apply"
                ? batch.Run(todo, [], !a.Has("no-restore-point"), progress)
                : batch.Run([], todo, !a.Has("no-restore-point"), progress);
        }

        if (result.Aborted)
        {
            Out.Line(Get("ui.tweaks.restore-failed", result.RestorePointError ?? string.Empty), ConsoleColor.Red);
            Out.Line(Get("cli.apply.no-restore-hint"), ConsoleColor.DarkGray);
            return 5;
        }

        foreach (var o in result.Outcomes)
        {
            Out.Line(o.Success ? $" ✓ {o.TweakId}" : $" ✗ {o.TweakId}: {o.Error}", o.Success ? ConsoleColor.Green : ConsoleColor.Red);
        }

        if (result.Restart != "none")
        {
            Out.Line(Get("ui.tweaks.result." + result.Restart), ConsoleColor.Yellow);
        }

        return result.Failed == 0 ? 0 : 6;
    }

    // ------------------------------------------------------------------ catalog
    public static int Catalog(Args a)
    {
        var sub = a.Positional.FirstOrDefault()?.ToLowerInvariant() ?? "validate";
        if (sub is not ("validate" or "docs"))
        {
            Out.Line(Get("cli.help"));
            return 1;
        }

        var root = (sub == "validate" ? a.Positional.Skip(1).FirstOrDefault() : null) ?? CatalogPaths.Find(a);
        if (root is null)
        {
            Out.Line(Get("cli.catalog.not-found"), ConsoleColor.Red);
            return 1;
        }

        var tweaks = CatalogLoader.LoadDirectory(Path.Combine(root, "tweaks"));
        if (sub == "docs")
        {
            var output = a.Positional.Skip(1).FirstOrDefault() ?? "docs/tweaks";
            CatalogDocs.Write(tweaks.Tweaks, output);
            Out.Line(Get("cli.saved", Path.GetFullPath(output)), ConsoleColor.Green);
            return tweaks.Errors.Count == 0 ? 0 : 1;
        }

        var (cleaners, cleanerErrors) = CleanerCatalog.LoadDirectory(Path.Combine(root, "cleaners"));
        var (profiles, profileErrors) = ProfileCatalog.LoadDirectory(Path.Combine(root, "profiles"), tweaks.Tweaks.Select(t => t.Id).ToHashSet());
        var (apps, appErrors) = AppCatalog.LoadDirectory(Path.Combine(root, "apps"));
        var errors = tweaks.Errors.Concat(cleanerErrors).Concat(profileErrors).Concat(appErrors).Concat(RepairCatalog.Validate()).ToList();
        foreach (var e in errors)
        {
            Out.Line($" ✖ {e}", ConsoleColor.Red);
        }

        Out.Line(Get("cli.catalog.result", tweaks.Tweaks.Count, cleaners.Count, errors.Count),
            errors.Count == 0 ? ConsoleColor.Green : ConsoleColor.Red);
        Out.Line(Get("cli.catalog.more", profiles.Count, apps.Count, RepairCatalog.All.Count), ConsoleColor.DarkGray);
        return errors.Count == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ clean
    /// <summary>Preview by default; deletes only with --yes.</summary>
    public static int Clean(Args a)
    {
        var catalog = CatalogPaths.Find(a);
        if (catalog is null)
        {
            Out.Line(Get("cli.catalog.not-found"), ConsoleColor.Red);
            return 1;
        }

        var (cleaners, _) = CleanerCatalog.LoadDirectory(Path.Combine(catalog, "cleaners"));
        var preview = CleanerRunner.Preview(cleaners);
        foreach (var p in preview.Where(p => p.Bytes > 0))
        {
            Out.Line($" {Gb(p.Bytes),9} GB  {p.Cleaner.Name}  ({p.Files.ToString("N0", CultureInfo.CurrentCulture)})");
        }

        var total = preview.Sum(p => p.Bytes);
        Out.Line(Get("cli.clean.total", Gb(total)), ConsoleColor.Green);
        if (!a.Has("yes"))
        {
            Out.Line(Get("cli.clean.dry-run"), ConsoleColor.DarkGray);
            return 0;
        }

        var result = CleanerRunner.Clean(cleaners, progress: new ConsoleProgress());
        Out.Line(Get("cli.clean.done", Gb(result.FreedBytes), result.DeletedFiles, result.SkippedFiles), ConsoleColor.Green);
        return 0;
    }

    // ------------------------------------------------------------------ selftest
    /// <summary>
    /// For a disposable Windows machine (CI): applies, detects and reverts every registry-only tweak, and checks each one
    /// ends exactly as it started. Refuses to run without --ci.
    /// </summary>
    public static int SelfTest(Args a)
    {
        if (!OperatingSystem.IsWindows())
        {
            Out.Line(Get("cli.windows-only"), ConsoleColor.Red);
            return 2;
        }

        if (!a.Has("ci"))
        {
            Out.Line(Get("cli.selftest.refuse"), ConsoleColor.Red);
            return 2;
        }

        var catalog = CatalogPaths.Find(a);
        if (catalog is null)
        {
            Out.Line(Get("cli.catalog.not-found"), ConsoleColor.Red);
            return 1;
        }

        return RunSelfTest(catalog);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static int RunSelfTest(string catalog)
    {
        var registry = new WindowsRegistry();
        var engine = new TweakEngine(registry, new System32CommandRunner());
        var failures = 0;
        var tested = 0;
        foreach (var t in CatalogLoader.LoadDirectory(Path.Combine(catalog, "tweaks")).Tweaks.OrderBy(t => t.Id, StringComparer.Ordinal))
        {
            if (t.Apply.Any(x => x.Type is not ("registry.set" or "registry.delete")) || !engine.IsAvailable(t))
            {
                continue;
            }

            tested++;
            var before = engine.Detect(t);
            var values = t.Apply.Select(x => registry.GetValue(x.Hive!, x.Path!, x.Name!)?.ToString()).ToList();
            try
            {
                var applied = engine.Apply(t);
                var during = engine.Detect(t);
                engine.Revert(t, applied.Snapshots);
                var after = engine.Detect(t);
                var restored = t.Apply.Select(x => registry.GetValue(x.Hive!, x.Path!, x.Name!)?.ToString()).ToList();
                var ok = during == TweakState.Applied && after == before && values.SequenceEqual(restored);
                failures += ok ? 0 : 1;
                Out.Line($" {(ok ? "PASS" : "FAIL")} {t.Id}  {before} → {during} → {after}", ok ? ConsoleColor.Green : ConsoleColor.Red);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failures++;
                Out.Line($" FAIL {t.Id}: {ex.Message}", ConsoleColor.Red);
            }
        }

        Out.Line(Get("cli.selftest.result", tested - failures, tested), failures == 0 ? ConsoleColor.Green : ConsoleColor.Red);
        return failures;
    }

    private static string Gb(long bytes) => (bytes / GiB).ToString("0.00", CultureInfo.CurrentCulture);
}

internal static class CatalogPaths
{
    public static string? Find(Args a) =>
        CatalogLocator.Find(a.Options.TryGetValue("catalog", out var explicitPath) ? explicitPath : null);
}

internal static class Out
{
    public static void Line(string text, ConsoleColor? color = null)
    {
        if (color is { } c)
        {
            Console.ForegroundColor = c;
        }

        Console.WriteLine(text);
        Console.ResetColor();
    }

    public static void Header(string text)
    {
        Console.WriteLine();
        Line(text, ConsoleColor.Cyan);
        Line(new string('─', Math.Min(text.Length, 78)), ConsoleColor.DarkCyan);
    }

    public static void Step(string text) => Line($"» {text}", ConsoleColor.DarkGray);
}

/// <summary>Prints each step as it happens, in order (Progress&lt;T&gt; would post them to the thread pool).</summary>
internal sealed class ConsoleProgress : IProgress<string>
{
    public void Report(string value) => Out.Step(value);
}
