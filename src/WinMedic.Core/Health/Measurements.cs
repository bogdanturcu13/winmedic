using System.Text.Json;

namespace WinMedic.Core.Health;

/// <summary>
/// A measurement of the PC at one moment, to compare before and after a change. Every value is something Windows
/// reports directly; null means it could not be read (for example, boot time needs administrator rights).
/// </summary>
public sealed record SystemMeasurement(
    DateTimeOffset At,
    string Label,
    int? Processes,
    int? RunningServices,
    long? MemoryInUseBytes,
    long? MemoryTotalBytes,
    long? SystemDriveFreeBytes,
    int? StartupEnabled,
    double? LastBootSeconds);

public interface IMeasurementSource
{
    SystemMeasurement Measure(string label);
}

public interface IMeasurementStore
{
    IReadOnlyList<SystemMeasurement> Load();

    void Save(IReadOnlyList<SystemMeasurement> measurements);
}

/// <summary>Measurements in %LocalAppData%\WinMedic\measurements.json. Keeps the last 30.</summary>
public sealed class JsonMeasurementStore(string path) : IMeasurementStore
{
    public const int Max = 30;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public IReadOnlyList<SystemMeasurement> Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<SystemMeasurement>>(File.ReadAllText(path), Options) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public void Save(IReadOnlyList<SystemMeasurement> measurements)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(measurements.TakeLast(Max).ToList(), Options));
        File.Move(temp, path, overwrite: true);
    }
}

public sealed class MemoryMeasurementStore : IMeasurementStore
{
    private List<SystemMeasurement> _items = [];

    public IReadOnlyList<SystemMeasurement> Load() => _items;

    public void Save(IReadOnlyList<SystemMeasurement> measurements) => _items = [.. measurements];
}

/// <summary>One row of a comparison: a metric, its two values and whether the change is an improvement.</summary>
public sealed record MetricChange(string Key, string Before, string After, string Difference, int Direction);

public static class MeasurementComparer
{
    /// <summary>
    /// Compares two measurements. <see cref="MetricChange.Direction"/> is 1 when the change is better, -1 when worse and
    /// 0 when equal or too small to matter.
    /// </summary>
    public static IReadOnlyList<MetricChange> Compare(SystemMeasurement before, SystemMeasurement after, Func<long, string> size)
    {
        var rows = new List<MetricChange>();
        AddCount(rows, "processes", before.Processes, after.Processes, lowerIsBetter: true, minimum: 3);
        AddCount(rows, "services", before.RunningServices, after.RunningServices, lowerIsBetter: true, minimum: 2);
        AddCount(rows, "startup", before.StartupEnabled, after.StartupEnabled, lowerIsBetter: true, minimum: 1);
        AddBytes(rows, "memory", before.MemoryInUseBytes, after.MemoryInUseBytes, lowerIsBetter: true, size);
        AddBytes(rows, "free", before.SystemDriveFreeBytes, after.SystemDriveFreeBytes, lowerIsBetter: false, size);
        if (before.LastBootSeconds is double b && after.LastBootSeconds is double a)
        {
            var diff = a - b;
            var direction = Math.Abs(diff) < 2 ? 0 : diff < 0 ? 1 : -1;
            rows.Add(new MetricChange("boot", $"{b:0} s", $"{a:0} s", $"{diff:+0;-0;0} s", direction));
        }

        return rows;
    }

    private static void AddCount(List<MetricChange> rows, string key, int? before, int? after, bool lowerIsBetter, int minimum)
    {
        if (before is not int b || after is not int a)
        {
            return;
        }

        var diff = a - b;
        var direction = Math.Abs(diff) < minimum ? 0 : (diff < 0) == lowerIsBetter ? 1 : -1;
        rows.Add(new MetricChange(key, b.ToString(System.Globalization.CultureInfo.CurrentCulture),
            a.ToString(System.Globalization.CultureInfo.CurrentCulture), diff.ToString("+0;-0;0", System.Globalization.CultureInfo.CurrentCulture), direction));
    }

    private static void AddBytes(List<MetricChange> rows, string key, long? before, long? after, bool lowerIsBetter, Func<long, string> size)
    {
        if (before is not long b || after is not long a)
        {
            return;
        }

        var diff = a - b;
        // Less than 100 MB either way is noise for memory and free space.
        var direction = Math.Abs(diff) < 100L * 1024 * 1024 ? 0 : (diff < 0) == lowerIsBetter ? 1 : -1;
        rows.Add(new MetricChange(key, size(b), size(a), (diff >= 0 ? "+" : "−") + size(Math.Abs(diff)), direction));
    }
}
