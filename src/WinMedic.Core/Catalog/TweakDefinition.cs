using System.Text.Json;
using System.Text.Json.Serialization;
using WinMedic.Core.Localization;

namespace WinMedic.Core.Catalog;

/// <summary>Text in English and Spanish. English is required.</summary>
public sealed record LocalizedText
{
    public string En { get; init; } = string.Empty;
    public string? Es { get; init; }

    public override string ToString() => Text.Language == "es" && !string.IsNullOrWhiteSpace(Es) ? Es! : En;
}

/// <summary>
/// One tweak of the catalog, loaded from catalog/tweaks/*.json. A tweak declares how to detect
/// its current state, how to apply it and how to undo it, so the engine never runs free-form commands.
/// </summary>
public sealed record TweakDefinition
{
    public string Id { get; init; } = string.Empty;
    public LocalizedText Title { get; init; } = new();
    public LocalizedText Description { get; init; } = new();
    public string Module { get; init; } = string.Empty;

    /// <summary>0 read-only, 1 reversible without side effects, 2 reversible but may change behaviour, 3 hard to undo (expert only).</summary>
    public int Risk { get; init; }

    /// <summary>Where the setting is documented (Microsoft docs when possible).</summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>False when the value is not officially documented and comes from community knowledge.</summary>
    public bool Documented { get; init; } = true;

    /// <summary>Part of the "Recommended" preset: safe for almost everyone and with a clear benefit.</summary>
    public bool Recommended { get; init; }

    /// <summary>What has to restart before the change is visible: "none", "explorer", "signout" or "reboot".</summary>
    public string Restart { get; init; } = "none";

    public TweakRequirements Requires { get; init; } = new();
    public IReadOnlyList<RegistryCondition> Detect { get; init; } = [];
    public IReadOnlyList<TweakAction> Apply { get; init; } = [];

    /// <summary>
    /// "snapshot": the engine saves previous registry values and restores them; <see cref="Defaults"/> restore the
    /// Windows defaults when there is no snapshot (the setting was changed outside WinMedic).
    /// "actions": run <see cref="UndoActions"/>. "store": an app removal, reinstalled from the Microsoft Store.
    /// </summary>
    public string Undo { get; init; } = "snapshot";

    public IReadOnlyList<TweakAction> UndoActions { get; init; } = [];

    /// <summary>Actions that put the Windows default back, used to revert a tweak that has no snapshot.</summary>
    public IReadOnlyList<TweakAction> Defaults { get; init; } = [];

    /// <summary>For undo = "store": what to search for in the Microsoft Store to reinstall the app.</summary>
    public string? StoreQuery { get; init; }

    /// <summary>Risk 2 and 3 are shown under "Advanced".</summary>
    [JsonIgnore]
    public bool IsAdvanced => Risk >= 2;
    public string? Notes { get; init; }

    /// <summary>The file it was loaded from, for error messages.</summary>
    [JsonIgnore]
    public string? SourceFile { get; init; }
}

public sealed record TweakRequirements
{
    /// <summary>Minimum Windows build number (e.g. 19041 for Windows 10 2004, 22000 for Windows 11).</summary>
    public int? MinBuild { get; init; }

    public bool Admin { get; init; }
}

/// <summary>
/// A detect condition. Type "registry" (default): the value equals <see cref="Expected"/>.
/// "service": the start type of service <see cref="Name"/> equals <see cref="Expected"/> (a missing service matches).
/// "appx": the app package <see cref="Name"/> is not installed for the current user (<see cref="Expected"/> = "absent").
/// </summary>
public sealed record RegistryCondition
{
    public string Type { get; init; } = "registry";

    public string Hive { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    /// <summary>The value that means "applied". Serialized as "equals".</summary>
    [JsonPropertyName("equals")]
    public JsonElement Expected { get; init; }
}

public sealed record TweakAction
{
    /// <summary>
    /// "registry.set", "registry.delete", "registry.deletekey" (HKCU only), "service.start" (start type of an existing
    /// service; <see cref="Name"/> is the service, <see cref="Value"/> 2 automatic, 3 manual, 4 disabled),
    /// "appx.remove" (<see cref="Name"/> is the package, current user only) or "run".
    /// A registry name of "(default)" means the key's default value.
    /// </summary>
    public string Type { get; init; } = string.Empty;

    public string? Hive { get; init; }
    public string? Path { get; init; }
    public string? Name { get; init; }

    /// <summary>"dword", "qword" or "string".</summary>
    public string? Kind { get; init; }

    public JsonElement Value { get; init; }

    /// <summary>For "run": an executable from System32 only (validated), e.g. "powercfg".</summary>
    public string? Command { get; init; }

    public string? Args { get; init; }
}
