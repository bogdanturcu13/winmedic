namespace WinMedic.Core.Storage;

/// <summary>What one location would free, before anything is deleted.</summary>
public sealed record CleanPreview(CleanerDefinition Cleaner, IReadOnlyList<string> Roots, long Files, long Bytes, IReadOnlyList<PreviewFile> Largest);

public sealed record PreviewFile(string Path, long Bytes, DateTime Modified);

public sealed record CleanResult(long DeletedFiles, long FreedBytes, long SkippedFiles, IReadOnlyList<string> Errors);

/// <summary>
/// Deletes the contents of deletable cleaner locations. Safety rules:
/// only locations marked deletable in the catalog; the location folder itself is kept; links and junctions are never
/// followed or deleted through; files in use are skipped; temporary files changed in the last
/// <see cref="TempMinimumAge"/> are kept, because an installer may still need them.
/// </summary>
public static class CleanerRunner
{
    public static readonly TimeSpan TempMinimumAge = TimeSpan.FromHours(24);

    public const int LargestShown = 20;

    public static IReadOnlyList<CleanPreview> Preview(
        IEnumerable<CleanerDefinition> cleaners,
        Func<string, string?>? environment = null,
        DateTime? now = null,
        CancellationToken ct = default)
    {
        var list = cleaners.Where(c => c.Deletable).ToList();
        var result = new CleanPreview[list.Count];
        var clock = now ?? DateTime.UtcNow;
        Parallel.For(0, list.Count, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, i =>
        {
            var cleaner = list[i];
            var roots = CleanerCatalog.ResolvePaths(cleaner, environment);
            long files = 0, bytes = 0;
            var largest = new List<PreviewFile>();
            foreach (var root in roots)
            {
                foreach (var file in Candidates(root, cleaner, clock))
                {
                    files++;
                    bytes += file.Length;
                    if (largest.Count < LargestShown || file.Length > largest[^1].Bytes)
                    {
                        largest.Add(new PreviewFile(file.FullName, file.Length, file.LastWriteTimeUtc));
                        largest.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
                        if (largest.Count > LargestShown)
                        {
                            largest.RemoveAt(largest.Count - 1);
                        }
                    }
                }
            }

            result[i] = new CleanPreview(cleaner, roots, files, bytes, largest);
        });

        return [.. result.OrderByDescending(p => p.Bytes)];
    }

    public static CleanResult Clean(
        IEnumerable<CleanerDefinition> cleaners,
        Func<string, string?>? environment = null,
        DateTime? now = null,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        long deleted = 0, freed = 0, skipped = 0;
        var errors = new List<string>();
        var clock = now ?? DateTime.UtcNow;
        foreach (var cleaner in cleaners.Where(c => c.Deletable))
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(cleaner.Name.ToString());
            foreach (var root in CleanerCatalog.ResolvePaths(cleaner, environment))
            {
                foreach (var file in Candidates(root, cleaner, clock).ToList())
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var length = file.Length;
                        if (file.IsReadOnly)
                        {
                            file.IsReadOnly = false;
                        }

                        file.Delete();
                        deleted++;
                        freed += length;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // In use or protected: left in place, as the preview says.
                        skipped++;
                    }
                }

                RemoveEmptyFolders(root, errors);
            }
        }

        return new CleanResult(deleted, freed, skipped, errors);
    }

    /// <summary>Files that would be deleted under <paramref name="root"/>, without following links.</summary>
    internal static IEnumerable<FileInfo> Candidates(string root, CleanerDefinition cleaner, DateTime nowUtc)
    {
        var dir = new DirectoryInfo(root);
        if (!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            yield break;
        }

        var minimumAge = cleaner.Category == CleanerCategory.Temp ? TempMinimumAge : TimeSpan.Zero;
        var pending = new Stack<DirectoryInfo>();
        pending.Push(dir);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            IEnumerable<FileSystemInfo> children;
            try
            {
                children = current.EnumerateFileSystemInfos("*", new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    AttributesToSkip = 0,
                    RecurseSubdirectories = false,
                }).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var child in children)
            {
                if (child.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue; // a link: neither followed nor deleted
                }

                if (child is DirectoryInfo sub)
                {
                    pending.Push(sub);
                }
                else if (child is FileInfo file && nowUtc - file.LastWriteTimeUtc >= minimumAge)
                {
                    yield return file;
                }
            }
        }
    }

    /// <summary>Removes empty sub folders, deepest first. The root is always kept.</summary>
    private static void RemoveEmptyFolders(string root, List<string> errors)
    {
        var dir = new DirectoryInfo(root);
        if (!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return;
        }

        var folders = new List<DirectoryInfo>();
        var pending = new Stack<DirectoryInfo>();
        pending.Push(dir);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            try
            {
                foreach (var sub in current.EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }))
                {
                    if (!sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        folders.Add(sub);
                        pending.Push(sub);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Unreadable folder: left as it is.
            }
        }

        foreach (var folder in folders.OrderByDescending(f => f.FullName.Length))
        {
            try
            {
                if (!folder.EnumerateFileSystemInfos().Any())
                {
                    folder.Delete();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (errors.Count < 5)
                {
                    errors.Add(ex.Message);
                }
            }
        }
    }
}
