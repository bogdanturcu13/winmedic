namespace WinMedic.Core.Findings;

public enum Severity
{
    /// <summary>Checked and fine. Shown so the user knows it was looked at.</summary>
    Ok,
    Info,
    Warning,
    Critical,
}

public enum Certainty
{
    /// <summary>The data proves it.</summary>
    Confirmed,

    /// <summary>The data points to it, but something else could explain it.</summary>
    Suspected,
}

/// <summary>One conclusion of the diagnosis, with what to do about it.</summary>
public sealed record Finding(
    string Id,
    string Area,
    Severity Severity,
    Certainty Certainty,
    string Title,
    string Detail,
    Recommendation? Recommendation = null);

/// <summary>A suggested change, scored so recommendations can be ranked.</summary>
public sealed record Recommendation(
    string Action,
    Impact Impact,
    int Risk,
    bool Reversible,
    string HowToMeasure,
    IReadOnlyList<string>? TweakIds = null);

public enum Impact
{
    Low = 1,
    Medium = 2,
    High = 3,
}
