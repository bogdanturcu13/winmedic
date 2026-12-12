namespace WinMedic.Core.Storage;

public sealed record CleanerMeasurement(CleanerDefinition Cleaner, IReadOnlyList<string> ExistingPaths, long Bytes);

public sealed record StorageSummary(IReadOnlyList<CleanerMeasurement> Items)
{
    public long DeletableBytes => Items.Where(i => i.Cleaner.Deletable).Sum(i => i.Bytes);

    public IEnumerable<IGrouping<CleanerCategory, CleanerMeasurement>> ByCategory =>
        Items.Where(i => i.Bytes > 0).GroupBy(i => i.Cleaner.Category);
}

/// <summary>Measures every known location of the cleaner catalog. Read-only.</summary>
public static class StorageAnalyzer
{
    public static StorageSummary Measure(
        IEnumerable<CleanerDefinition> cleaners,
        Func<string, string?>? environment = null,
        Func<string, long>? sizeOf = null)
    {
        sizeOf ??= FolderScanner.SizeOf;
        var list = cleaners.ToList();
        var items = new CleanerMeasurement[list.Count];

        // Every location is independent: measure them all at once (I/O bound, so more threads than cores).
        Parallel.For(0, list.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount * 2, 4, 32) }, i =>
        {
            var cleaner = list[i];
            var existing = CleanerCatalog.ResolvePaths(cleaner, environment);
            items[i] = new CleanerMeasurement(cleaner, existing, existing.Sum(sizeOf));
        });

        return new StorageSummary([.. items.OrderByDescending(i => i.Bytes)]);
    }
}
