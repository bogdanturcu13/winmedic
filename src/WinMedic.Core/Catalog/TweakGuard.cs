using System.Globalization;
using System.Text.Json;
using WinMedic.Core.Localization;

namespace WinMedic.Core.Catalog;

/// <summary>A setting WinMedic applied that is no longer in place, usually because a Windows update undid it.</summary>
public sealed record DriftItem(TweakDefinition Tweak, DateTimeOffset AppliedAt)
{
    /// <summary>Key used to remember that the user chose to leave it as it is.</summary>
    public string DismissKey => Key(Tweak.Id, AppliedAt);

    public static string Key(string tweakId, DateTimeOffset appliedAt) =>
        tweakId + "@" + appliedAt.UtcTicks.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// Finds settings that WinMedic applied and Windows later undid. Only the last action WinMedic took on each
/// setting counts: a setting the user reverted, or whose apply failed, is never reported.
/// </summary>
public static class TweakGuard
{
    public static IReadOnlyList<DriftItem> FindDrift(
        IReadOnlyList<HistoryBatch> history,
        IReadOnlyDictionary<string, TweakDefinition> catalog,
        TweakEngine engine,
        IReadOnlyCollection<string>? dismissed = null)
    {
        var result = new List<DriftItem>();
        foreach (var (entry, at) in LatestEntries(history))
        {
            if (entry.Action != HistoryEntry.Applied || entry.Failed || !catalog.TryGetValue(entry.TweakId, out var tweak))
            {
                continue;
            }

            var key = DriftItem.Key(tweak.Id, at);
            if (dismissed?.Contains(key) == true)
            {
                continue;
            }

            // A tweak whose service or apps are gone from this PC has nothing to put back.
            if (tweak.Undo != "store" && !engine.IsAvailable(tweak))
            {
                continue;
            }

            if (engine.Detect(tweak) != TweakState.Applied)
            {
                result.Add(new DriftItem(tweak, at));
            }
        }

        return [.. result.OrderBy(d => d.Tweak.Title.ToString(), StringComparer.CurrentCulture)];
    }

    /// <summary>The newest history entry of each setting, with the time of its batch.</summary>
    public static IEnumerable<(HistoryEntry Entry, DateTimeOffset At)> LatestEntries(IReadOnlyList<HistoryBatch> history)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var b = history.Count - 1; b >= 0; b--)
        {
            var batch = history[b];
            for (var e = batch.Entries.Count - 1; e >= 0; e--)
            {
                var entry = batch.Entries[e];
                if (seen.Add(entry.TweakId))
                {
                    yield return (entry, batch.At);
                }
            }
        }
    }
}

/// <summary>One line of a change: a registry value, a service or an app, with its value before and after.</summary>
public sealed record ChangeDetail(string What, string? Before, string? After);

/// <summary>One entry of the change history, ready to show.</summary>
public sealed record ChangeRecord(
    int BatchIndex,
    int EntryIndex,
    DateTimeOffset At,
    string TweakId,
    TweakDefinition? Tweak,
    string Action,
    bool Failed,
    bool IsLatest,
    IReadOnlyList<ChangeDetail> Details);

/// <summary>Turns the history into records with the before and after value of every change.</summary>
public static class ChangeLog
{
    public static IReadOnlyList<ChangeRecord> Build(IReadOnlyList<HistoryBatch> history, IReadOnlyDictionary<string, TweakDefinition> catalog)
    {
        var latest = new HashSet<(int, int)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var b = history.Count - 1; b >= 0; b--)
        {
            for (var e = history[b].Entries.Count - 1; e >= 0; e--)
            {
                if (seen.Add(history[b].Entries[e].TweakId))
                {
                    latest.Add((b, e));
                }
            }
        }

        var records = new List<ChangeRecord>();
        for (var b = history.Count - 1; b >= 0; b--)
        {
            var batch = history[b];
            for (var e = 0; e < batch.Entries.Count; e++)
            {
                var entry = batch.Entries[e];
                catalog.TryGetValue(entry.TweakId, out var tweak);
                records.Add(new ChangeRecord(b, e, batch.At, entry.TweakId, tweak, entry.Action, entry.Failed,
                    latest.Contains((b, e)), Details(entry, tweak)));
            }
        }

        return records;
    }

    public static IReadOnlyList<ChangeDetail> Details(HistoryEntry entry, TweakDefinition? tweak)
    {
        var details = new List<ChangeDetail>();
        if (tweak is null)
        {
            return details;
        }

        if (entry.Action == HistoryEntry.Reverted)
        {
            var actions = tweak.Undo == "actions" ? tweak.UndoActions : tweak.Defaults;
            details.AddRange(actions.Select(a => Describe(a, before: null)));
            if (details.Count == 0)
            {
                details.Add(new ChangeDetail(Text.Get("ui.changes.restored"), null, null));
            }

            return details;
        }

        foreach (var a in tweak.Apply)
        {
            var snapshot = a.Type switch
            {
                "registry.set" or "registry.delete" => entry.Snapshots.FirstOrDefault(s =>
                    s.Hive == a.Hive && string.Equals(s.Path, a.Path, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(s.Name, a.Name, StringComparison.OrdinalIgnoreCase)),
                "service.start" => entry.Snapshots.FirstOrDefault(s =>
                    s.Path.EndsWith(@"\" + a.Name, StringComparison.OrdinalIgnoreCase) && s.Name == "Start"),
                _ => null,
            };
            details.Add(Describe(a, snapshot));
        }

        return details;
    }

    private static ChangeDetail Describe(TweakAction a, RegistrySnapshot? before)
    {
        var old = before is null ? null : before.Existed ? before.Value : Text.Get("ui.changes.missing");
        return a.Type switch
        {
            "registry.set" => new ChangeDetail($@"{a.Hive}\{a.Path}\{a.Name}", old, Format(a.Value)),
            "registry.delete" => new ChangeDetail($@"{a.Hive}\{a.Path}\{a.Name}", old, Text.Get("ui.changes.deleted")),
            "registry.deletekey" => new ChangeDetail($@"{a.Hive}\{a.Path}", null, Text.Get("ui.changes.deleted")),
            "service.start" => new ChangeDetail(Text.Get("tweak.plan.service", a.Name!),
                before is { Existed: true, Value: not null } ? TweakEngine.StartName(before.Value) : old, TweakEngine.StartName(Format(a.Value))),
            "appx.remove" => new ChangeDetail(Text.Get("tweak.plan.appx", a.Name!), null, null),
            "run" => new ChangeDetail(Text.Get("tweak.plan.run", $"{a.Command} {a.Args}".Trim()), null, null),
            _ => new ChangeDetail(a.Type, null, null),
        };
    }

    private static string? Format(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.Undefined or JsonValueKind.Null => null,
        _ => value.GetRawText(),
    };
}
