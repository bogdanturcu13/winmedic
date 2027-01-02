using System.Globalization;
using System.Text.Json;
using WinMedic.Core.Localization;

namespace WinMedic.Core.Catalog;

/// <summary>Registry access, abstracted so the engine can be tested without Windows.</summary>
public interface IRegistryAccess
{
    /// <summary>Returns the value, or null if the key or value does not exist. A name of "(default)" is the key's default value.</summary>
    object? GetValue(string hive, string path, string name);

    void SetValue(string hive, string path, string name, string kind, object value);

    void DeleteValue(string hive, string path, string name);

    bool KeyExists(string hive, string path);

    /// <summary>Deletes the key and everything under it. Does nothing if it does not exist.</summary>
    void DeleteKey(string hive, string path);
}

/// <summary>Runs one of <see cref="CatalogLoader.AllowedCommands"/>. Returns the exit code.</summary>
public interface ICommandRunner
{
    int Run(string command, string? args);
}

/// <summary>Store apps (Appx/MSIX packages) of the current user.</summary>
public interface IAppxManager
{
    /// <summary>Names of the packages installed for the current user (e.g. "Microsoft.BingNews").</summary>
    IReadOnlySet<string> InstalledPackages();

    /// <summary>Uninstalls the package for the current user only.</summary>
    void Remove(string packageName);
}

public enum TweakState
{
    NotApplied,
    Applied,
    Partial,
}

public sealed record PlannedChange(string Description, string? CurrentValue, string? NewValue);

public sealed record RegistrySnapshot(string Hive, string Path, string Name, bool Existed, string? Kind, string? Value);

/// <summary>A tweak that was applied, with what is needed to undo it. Saved to the change history.</summary>
public sealed record AppliedTweak(string TweakId, DateTimeOffset AppliedAt, IReadOnlyList<RegistrySnapshot> Snapshots);

/// <summary>
/// Detects, plans, applies and undoes catalog tweaks. Only actions declared in the catalog can run:
/// registry values, service start types, removal of named Store apps and a short allow-list of system commands.
/// </summary>
public sealed class TweakEngine(IRegistryAccess registry, ICommandRunner? runner = null, IAppxManager? appx = null)
{
    internal const string ServicesPath = @"SYSTEM\CurrentControlSet\Services";

    private IReadOnlySet<string>? _installed;
    private bool _appsUnknown;

    private IReadOnlySet<string> Installed
    {
        get
        {
            if (_installed is null)
            {
                try
                {
                    _installed = appx?.InstalledPackages() ?? new HashSet<string>();
                    _appsUnknown = appx is null;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // The app list could not be read (PowerShell blocked, for example): app tweaks are hidden.
                    _installed = new HashSet<string>();
                    _appsUnknown = true;
                }
            }

            return _installed;
        }
    }

    /// <summary>Forget the cached list of installed apps (after removing one).</summary>
    public void Refresh() => _installed = null;

    public TweakState Detect(TweakDefinition tweak)
    {
        var matches = tweak.Detect.Count(Matches);
        return matches == 0 ? TweakState.NotApplied
            : matches == tweak.Detect.Count ? TweakState.Applied
            // An app with two packages where one is left is still installed, not "partly removed".
            : tweak.Undo == "store" ? TweakState.NotApplied
            : TweakState.Partial;
    }

    /// <summary>
    /// False when the tweak has nothing to act on here: a service that does not exist, or none of its apps installed.
    /// Unavailable tweaks are not shown.
    /// </summary>
    public bool IsAvailable(TweakDefinition tweak)
    {
        foreach (var c in tweak.Detect)
        {
            if (c.Type == "service" && !registry.KeyExists("HKLM", ServicePath(c.Name)))
            {
                return false;
            }
        }

        var apps = tweak.Apply.Where(a => a.Type == "appx.remove").Select(a => a.Name!).ToList();
        return apps.Count == 0 || (apps.Any(Installed.Contains) && !_appsUnknown);
    }

    /// <summary>Dry run: what would change, without touching anything.</summary>
    public IReadOnlyList<PlannedChange> Plan(TweakDefinition tweak) => Describe(tweak.Apply);

    /// <summary>Dry run of a revert (Windows defaults or the undo actions).</summary>
    public IReadOnlyList<PlannedChange> PlanRevert(TweakDefinition tweak) =>
        Describe(tweak.Undo == "actions" ? tweak.UndoActions : tweak.Defaults);

    private List<PlannedChange> Describe(IEnumerable<TweakAction> actions)
    {
        var changes = new List<PlannedChange>();
        foreach (var a in actions)
        {
            switch (a.Type)
            {
                case "registry.set":
                {
                    var current = registry.GetValue(a.Hive!, a.Path!, a.Name!);
                    if (!ValueEquals(current, a.Value))
                    {
                        changes.Add(new PlannedChange($@"{a.Hive}\{a.Path}\{a.Name}", Format(current), Format(a.Value)));
                    }

                    break;
                }

                case "registry.delete":
                {
                    var current = registry.GetValue(a.Hive!, a.Path!, a.Name!);
                    if (current is not null)
                    {
                        changes.Add(new PlannedChange($@"{a.Hive}\{a.Path}\{a.Name}", Format(current), Text.Get("tweak.plan.deleted")));
                    }

                    break;
                }

                case "registry.deletekey":
                    if (registry.KeyExists(a.Hive!, a.Path!))
                    {
                        changes.Add(new PlannedChange($@"{a.Hive}\{a.Path}", Text.Get("tweak.plan.key"), Text.Get("tweak.plan.deleted")));
                    }

                    break;

                case "service.start":
                {
                    var path = ServicePath(a.Name!);
                    if (registry.KeyExists("HKLM", path))
                    {
                        var current = registry.GetValue("HKLM", path, "Start");
                        if (!ValueEquals(current, a.Value))
                        {
                            changes.Add(new PlannedChange(Text.Get("tweak.plan.service", a.Name!),
                                StartName(current), StartName(a.Value.GetInt32())));
                        }
                    }

                    break;
                }

                case "appx.remove":
                    if (appx is null || Installed.Contains(a.Name!))
                    {
                        changes.Add(new PlannedChange(Text.Get("tweak.plan.appx", a.Name!), null, null));
                    }

                    break;

                case "run":
                    changes.Add(new PlannedChange(Text.Get("tweak.plan.run", $"{a.Command} {a.Args}".Trim()), null, null));
                    break;
            }
        }

        return changes;
    }

    /// <summary>
    /// Applies the tweak. The snapshot of the previous values is taken first and returned even when an action fails
    /// part-way, so whatever did change can still be undone.
    /// </summary>
    public AppliedTweak Apply(TweakDefinition tweak) => TryApply(tweak, out var error) is var applied && error is null
        ? applied
        : throw new TweakFailedException(applied, error!);

    public AppliedTweak TryApply(TweakDefinition tweak, out Exception? error)
    {
        var snapshots = new List<RegistrySnapshot>();
        foreach (var a in tweak.Apply)
        {
            switch (a.Type)
            {
                case "registry.set" or "registry.delete":
                    snapshots.Add(Snapshot(a.Hive!, a.Path!, a.Name!));
                    break;
                case "service.start" when registry.KeyExists("HKLM", ServicePath(a.Name!)):
                    snapshots.Add(Snapshot("HKLM", ServicePath(a.Name!), "Start"));
                    break;
            }
        }

        error = null;
        try
        {
            foreach (var a in tweak.Apply)
            {
                Execute(a);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            error = ex;
        }

        return new AppliedTweak(tweak.Id, DateTimeOffset.Now, snapshots);
    }

    /// <summary>Undoes a change WinMedic made, from its snapshot (or the undo actions).</summary>
    public void Undo(TweakDefinition tweak, AppliedTweak applied) => Revert(tweak, applied.Snapshots);

    /// <summary>
    /// Puts the setting back: the undo actions, or the saved snapshot, or — when the setting was changed outside
    /// WinMedic and there is no snapshot — the Windows defaults.
    /// </summary>
    public void Revert(TweakDefinition tweak, IReadOnlyList<RegistrySnapshot>? snapshots)
    {
        switch (tweak.Undo)
        {
            case "actions":
                foreach (var a in tweak.UndoActions)
                {
                    Execute(a);
                }

                return;
            case "store":
                throw new InvalidOperationException(Text.Get("tweak.error.store"));
        }

        // The history is a file any program of this user can edit, and WinMedic may be running as administrator: only the
        // values this setting changes are ever written, whatever the file says.
        snapshots = snapshots?.Where(s => Touches(tweak, s)).ToList();
        if (snapshots is { Count: > 0 })
        {
            foreach (var s in snapshots.Reverse())
            {
                var current = registry.GetValue(s.Hive, s.Path, s.Name);
                if (s.Existed ? current is not null && KindOf(current) == s.Kind && Format(current) == s.Value : current is null)
                {
                    continue; // already as it was: nothing to write
                }

                if (!s.Existed)
                {
                    registry.DeleteValue(s.Hive, s.Path, s.Name);
                }
                else
                {
                    registry.SetValue(s.Hive, s.Path, s.Name, s.Kind ?? "string", ParseStored(s.Kind, s.Value));
                }
            }

            return;
        }

        if (tweak.Defaults.Count == 0)
        {
            throw new InvalidOperationException(Text.Get("tweak.error.no-defaults"));
        }

        foreach (var a in tweak.Defaults)
        {
            Execute(a);
        }
    }

    /// <summary>True when the snapshot is of a value this setting changes.</summary>
    internal static bool Touches(TweakDefinition tweak, RegistrySnapshot s) => tweak.Apply.Any(a => a.Type switch
    {
        "registry.set" or "registry.delete" => a.Hive == s.Hive && Same(a.Path, s.Path) && Same(a.Name, s.Name),
        "service.start" => s.Hive == "HKLM" && Same(ServicePath(a.Name!), s.Path) && Same("Start", s.Name),
        _ => false,
    });

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the tweak can be reverted now (it has undo actions, defaults or a snapshot).</summary>
    public static bool CanRevert(TweakDefinition tweak, bool hasSnapshot) => tweak.Undo switch
    {
        "actions" => tweak.UndoActions.Count > 0,
        "store" => false,
        _ => hasSnapshot || tweak.Defaults.Count > 0,
    };

    private RegistrySnapshot Snapshot(string hive, string path, string name)
    {
        var current = registry.GetValue(hive, path, name);
        return new RegistrySnapshot(hive, path, name, current is not null, KindOf(current), Format(current));
    }

    private bool Matches(RegistryCondition c)
    {
        switch (c.Type)
        {
            case "service":
            {
                var path = ServicePath(c.Name);
                return !registry.KeyExists("HKLM", path) || ValueEquals(registry.GetValue("HKLM", path, "Start"), c.Expected);
            }

            case "appx":
                return !Installed.Contains(c.Name) && !_appsUnknown;
            default:
                return ValueEquals(registry.GetValue(c.Hive, c.Path, c.Name), c.Expected);
        }
    }

    private void Execute(TweakAction a)
    {
        switch (a.Type)
        {
            case "registry.set":
                registry.SetValue(a.Hive!, a.Path!, a.Name!, a.Kind!, ToClr(a.Kind!, a.Value));
                break;
            case "registry.delete":
                registry.DeleteValue(a.Hive!, a.Path!, a.Name!);
                break;
            case "registry.deletekey":
                if (a.Hive != "HKCU")
                {
                    throw new InvalidOperationException("registry.deletekey is limited to HKCU");
                }

                registry.DeleteKey(a.Hive, a.Path!);
                break;
            case "service.start":
            {
                // Never create a service key: only change services that exist.
                var path = ServicePath(a.Name!);
                if (registry.KeyExists("HKLM", path))
                {
                    registry.SetValue("HKLM", path, "Start", "dword", ToClr("dword", a.Value));
                }

                break;
            }

            case "appx.remove":
                if (appx is null)
                {
                    throw new InvalidOperationException("No app manager available");
                }

                if (Installed.Contains(a.Name!))
                {
                    appx.Remove(a.Name!);
                    Refresh();
                }

                break;
            case "run":
                if (runner is null || !CatalogLoader.AllowedCommands.Contains(a.Command!))
                {
                    throw new InvalidOperationException($"Command not allowed: {a.Command}");
                }

                var code = runner.Run(a.Command!, a.Args);
                if (code != 0)
                {
                    throw new InvalidOperationException($"{a.Command} {a.Args} exited with code {code}");
                }

                break;
            default:
                throw new InvalidOperationException($"Unknown action type {a.Type}");
        }
    }

    internal static string ServicePath(string service) => ServicesPath + "\\" + service;

    internal static string? StartName(object? value) => value switch
    {
        null => null,
        _ when long.TryParse(Format(value), CultureInfo.InvariantCulture, out var v) => v switch
        {
            0 or 1 => Text.Get("tweak.start.boot"),
            2 => Text.Get("tweak.start.auto"),
            3 => Text.Get("tweak.start.manual"),
            4 => Text.Get("tweak.start.disabled"),
            _ => v.ToString(CultureInfo.InvariantCulture),
        },
        _ => Format(value),
    };

    internal static bool ValueEquals(object? current, JsonElement expected)
    {
        if (current is null)
        {
            return false;
        }

        return expected.ValueKind switch
        {
            JsonValueKind.Number => current switch
            {
                int i => expected.TryGetInt64(out var e) && i == e,
                long l => expected.TryGetInt64(out var e) && l == e,
                uint u => expected.TryGetInt64(out var e) && u == e,
                string s => long.TryParse(s, CultureInfo.InvariantCulture, out var v) && expected.TryGetInt64(out var e) && v == e,
                _ => false,
            },
            JsonValueKind.String => string.Equals(current.ToString(), expected.GetString(), StringComparison.Ordinal),
            _ => false,
        };
    }

    internal static object ToClr(string kind, JsonElement value) => kind switch
    {
        "dword" => value.ValueKind == JsonValueKind.Number ? value.GetInt32() : int.Parse(value.GetString()!, CultureInfo.InvariantCulture),
        "qword" => value.ValueKind == JsonValueKind.Number ? value.GetInt64() : long.Parse(value.GetString()!, CultureInfo.InvariantCulture),
        _ => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText(),
    };

    // Snapshots keep the exact registry type, so a value that was binary or multi-string comes back as it was.
    private static string? KindOf(object? value) => value switch
    {
        null => null,
        int => "dword",
        long => "qword",
        byte[] => "binary",
        string[] => "multistring",
        _ => "string",
    };

    private static object ParseStored(string? kind, string? value) => kind switch
    {
        "dword" => int.Parse(value!, CultureInfo.InvariantCulture),
        "qword" => long.Parse(value!, CultureInfo.InvariantCulture),
        "binary" => Convert.FromHexString(value ?? string.Empty),
        "multistring" => JsonSerializer.Deserialize<string[]>(value ?? "[]") ?? [],
        _ => value ?? string.Empty,
    };

    private static string? Format(object? value) => value switch
    {
        null => null,
        byte[] bytes => Convert.ToHexString(bytes),
        string[] lines => JsonSerializer.Serialize(lines),
        JsonElement { ValueKind: JsonValueKind.String } e => e.GetString(),
        JsonElement e => e.GetRawText(),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}

/// <summary>An action of a tweak failed. <see cref="Partial"/> holds the snapshot taken before, to undo what did change.</summary>
public sealed class TweakFailedException(AppliedTweak partial, Exception inner)
    : Exception(inner.Message, inner)
{
    public AppliedTweak Partial { get; } = partial;
}
