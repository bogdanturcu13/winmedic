using System.Text.Json;
using WinMedic.Core.Diagnostics;
using WinMedic.Core.Localization;

namespace WinMedic.Core.Catalog;

/// <summary>Creates a Windows restore point. Throws with a readable message when it cannot.</summary>
public interface IRestorePointService
{
    void Create(string description);
}

/// <summary>One tweak inside a batch: applied or reverted, with the snapshot needed to undo it.</summary>
public sealed record HistoryEntry(string TweakId, string Action, IReadOnlyList<RegistrySnapshot> Snapshots, bool Failed = false)
{
    public const string Applied = "apply";
    public const string Reverted = "revert";
}

/// <summary>Everything changed by one press of "Apply", so it can be undone together.</summary>
public sealed record HistoryBatch(DateTimeOffset At, IReadOnlyList<HistoryEntry> Entries);

/// <summary>The change history, newest batch last.</summary>
public interface ITweakHistory
{
    IReadOnlyList<HistoryBatch> Load();

    void Save(IReadOnlyList<HistoryBatch> batches);
}

/// <summary>History in a JSON file (by default %LocalAppData%\WinMedic\history.json). Keeps the last 50 batches.</summary>
public sealed class JsonTweakHistory(string path) : ITweakHistory
{
    public const int MaxBatches = 50;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinMedic", "history.json");

    public IReadOnlyList<HistoryBatch> Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<HistoryBatch>>(File.ReadAllText(path), Options) ?? [] : [];
        }
        catch (JsonException)
        {
            // A damaged history must not block the app; keep a copy for inspection and start again.
            File.Copy(path, path + ".bad", overwrite: true);
            return [];
        }
    }

    public void Save(IReadOnlyList<HistoryBatch> batches)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(batches.TakeLast(MaxBatches).ToList(), Options));
        File.Move(temp, path, overwrite: true);
    }
}

public sealed record TweakOutcome(string TweakId, string Action, bool Success, string? Error);

/// <summary>What a batch did. When the restore point failed nothing was changed (<see cref="Aborted"/>).</summary>
public sealed record BatchResult(
    bool Aborted,
    bool RestorePointCreated,
    string? RestorePointError,
    IReadOnlyList<TweakOutcome> Outcomes,
    string Restart)
{
    public int Succeeded => Outcomes.Count(o => o.Success);

    public int Failed => Outcomes.Count(o => !o.Success);
}

/// <summary>
/// Applies and reverts several tweaks as one step: restore point first, then reverts, then applies, then the history.
/// A failing tweak does not stop the others; each outcome is reported.
/// </summary>
public sealed class TweakBatch(TweakEngine engine, ITweakHistory history, IRestorePointService? restorePoint)
{
    private static readonly string[] RestartOrder = ["none", "explorer", "signout", "reboot"];

    /// <summary>The snapshot WinMedic took the last time it applied this tweak, if any.</summary>
    public static IReadOnlyList<RegistrySnapshot>? LastSnapshot(IReadOnlyList<HistoryBatch> batches, string tweakId) =>
        batches.Reverse()
            .SelectMany(b => b.Entries.Reverse())
            .FirstOrDefault(e => e.TweakId == tweakId && e.Action == HistoryEntry.Applied && e.Snapshots.Count > 0)
            ?.Snapshots;

    public BatchResult Run(
        IReadOnlyList<TweakDefinition> apply,
        IReadOnlyList<TweakDefinition> revert,
        bool createRestorePoint,
        IProgress<string>? progress = null)
    {
        if (apply.Count + revert.Count == 0)
        {
            return new BatchResult(false, false, null, [], "none");
        }

        var restoreCreated = false;
        if (createRestorePoint)
        {
            if (restorePoint is null)
            {
                return new BatchResult(true, false, Text.Get("tweak.error.no-restore"), [], "none");
            }

            progress?.Report(Text.Get("ui.tweaks.step.restore"));
            try
            {
                restorePoint.Create(Text.Get("tweak.restore.description", apply.Count + revert.Count));
                restoreCreated = true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return new BatchResult(true, false, ex.Message, [], "none");
            }
        }

        var batches = history.Load().ToList();
        var entries = new List<HistoryEntry>();
        var outcomes = new List<TweakOutcome>();
        var restart = 0;

        foreach (var tweak in revert)
        {
            progress?.Report(Text.Get("ui.tweaks.step.revert", tweak.Title));
            try
            {
                engine.Revert(tweak, LastSnapshot(batches, tweak.Id));
                entries.Add(new HistoryEntry(tweak.Id, HistoryEntry.Reverted, []));
                outcomes.Add(new TweakOutcome(tweak.Id, HistoryEntry.Reverted, true, null));
                restart = Math.Max(restart, RestartLevel(tweak));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                ErrorLog.Write("Revert " + tweak.Id, ex);
                outcomes.Add(new TweakOutcome(tweak.Id, HistoryEntry.Reverted, false, Describe(ex)));
            }
        }

        foreach (var tweak in apply)
        {
            progress?.Report(Text.Get("ui.tweaks.step.apply", tweak.Title));
            var applied = engine.TryApply(tweak, out var error);
            if (error is not null)
            {
                ErrorLog.Write("Apply " + tweak.Id, error);
            }

            // Recorded even on failure: the snapshot is what undoes whatever did change.
            entries.Add(new HistoryEntry(tweak.Id, HistoryEntry.Applied, applied.Snapshots, error is not null));
            outcomes.Add(new TweakOutcome(tweak.Id, HistoryEntry.Applied, error is null, error is null ? null : Describe(error)));
            if (error is null)
            {
                restart = Math.Max(restart, RestartLevel(tweak));
            }
        }

        if (entries.Count > 0)
        {
            batches.Add(new HistoryBatch(DateTimeOffset.Now, entries));
            history.Save(batches);
        }

        return new BatchResult(false, restoreCreated, null, outcomes, RestartOrder[restart]);
    }

    /// <summary>
    /// Undoes the last batch: applied tweaks are reverted from their snapshots, reverted tweaks are applied again.
    /// The batch leaves the history only when every step worked.
    /// </summary>
    public BatchResult UndoLast(IReadOnlyDictionary<string, TweakDefinition> catalog, IProgress<string>? progress = null)
    {
        var batches = history.Load().ToList();
        if (batches.Count == 0)
        {
            return new BatchResult(false, false, null, [], "none");
        }

        var last = batches[^1];
        var outcomes = new List<TweakOutcome>();
        var restart = 0;
        var blocking = false;
        foreach (var entry in last.Entries.Reverse())
        {
            if (!catalog.TryGetValue(entry.TweakId, out var tweak))
            {
                outcomes.Add(new TweakOutcome(entry.TweakId, entry.Action, false, Text.Get("tweak.error.unknown")));
                continue;
            }

            if (entry.Action == HistoryEntry.Applied && tweak.Undo == "store")
            {
                // A removed app cannot be put back from here; it does not keep the rest of the batch in the history.
                outcomes.Add(new TweakOutcome(tweak.Id, HistoryEntry.Reverted, false, Text.Get("tweak.error.store")));
                continue;
            }

            progress?.Report(Text.Get("ui.tweaks.step.revert", tweak.Title));
            try
            {
                if (entry.Action == HistoryEntry.Applied)
                {
                    engine.Revert(tweak, entry.Snapshots);
                }
                else
                {
                    engine.Apply(tweak);
                }

                outcomes.Add(new TweakOutcome(tweak.Id, entry.Action == HistoryEntry.Applied ? HistoryEntry.Reverted : HistoryEntry.Applied, true, null));
                restart = Math.Max(restart, RestartLevel(tweak));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                ErrorLog.Write("Undo " + tweak.Id, ex);
                outcomes.Add(new TweakOutcome(tweak.Id, entry.Action, false, Describe(ex)));
                blocking = true;
            }
        }

        if (!blocking)
        {
            batches.RemoveAt(batches.Count - 1);
            history.Save(batches);
        }

        return new BatchResult(false, false, null, outcomes, RestartOrder[restart]);
    }

    /// <summary>
    /// The settings WinMedic applied and has not put back, newest first, each with the values from before its first change.
    /// Removed apps are left out: only the Microsoft Store brings them back.
    /// </summary>
    public static IReadOnlyList<(TweakDefinition Tweak, IReadOnlyList<RegistrySnapshot> Before)> Pending(
        IReadOnlyList<HistoryBatch> batches, IReadOnlyDictionary<string, TweakDefinition> catalog)
    {
        var result = new List<(TweakDefinition, IReadOnlyList<RegistrySnapshot>)>();
        foreach (var (latest, _) in TweakGuard.LatestEntries(batches))
        {
            if (latest.Action != HistoryEntry.Applied || !catalog.TryGetValue(latest.TweakId, out var tweak) || tweak.Undo == "store")
            {
                continue;
            }

            // Applied again after a Windows update: the oldest snapshot since the last revert is the PC before WinMedic.
            var before = batches.SelectMany(b => b.Entries).Where(e => e.TweakId == tweak.Id).Reverse()
                .TakeWhile(e => e.Action == HistoryEntry.Applied).Last().Snapshots;
            result.Add((tweak, before));
        }

        return result;
    }

    /// <summary>Puts back every setting WinMedic changed. Used when it is uninstalled.</summary>
    public BatchResult UndoAll(IReadOnlyDictionary<string, TweakDefinition> catalog, IProgress<string>? progress = null)
    {
        var batches = history.Load().ToList();
        var entries = new List<HistoryEntry>();
        var outcomes = new List<TweakOutcome>();
        var restart = 0;
        foreach (var (tweak, before) in Pending(batches, catalog))
        {
            progress?.Report(Text.Get("ui.tweaks.step.revert", tweak.Title));
            try
            {
                engine.Revert(tweak, before);
                entries.Add(new HistoryEntry(tweak.Id, HistoryEntry.Reverted, []));
                outcomes.Add(new TweakOutcome(tweak.Id, HistoryEntry.Reverted, true, null));
                restart = Math.Max(restart, RestartLevel(tweak));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                ErrorLog.Write("Undo all: " + tweak.Id, ex);
                outcomes.Add(new TweakOutcome(tweak.Id, HistoryEntry.Reverted, false, Describe(ex)));
            }
        }

        if (entries.Count > 0)
        {
            batches.Add(new HistoryBatch(DateTimeOffset.Now, entries));
            history.Save(batches);
        }

        return new BatchResult(false, false, null, outcomes, RestartOrder[restart]);
    }

    /// <summary>A message people can act on; access-denied errors mean Windows protects that setting.</summary>
    internal static string Describe(Exception ex) =>
        ex is UnauthorizedAccessException || ex.InnerException is UnauthorizedAccessException ||
        ex is System.Security.SecurityException || ex.InnerException is System.Security.SecurityException
            ? Text.Get("tweak.error.protected")
            : ex.Message;

    private static int RestartLevel(TweakDefinition t) => Math.Max(0, Array.IndexOf(RestartOrder, t.Restart));
}
