using System.Collections.Concurrent;
using System.IO.Enumeration;

namespace WinMedic.Core.Storage;

/// <summary>
/// Portable scan engine: walks the tree level by level, enumerating the folders of each level in
/// parallel. Files are accounted for inside the enumerator itself, so no FileInfo object or name
/// string is created per file (only per folder, and per large file).
/// </summary>
internal static class ParallelWalker
{
    // FILE_ATTRIBUTE_OFFLINE | FILE_ATTRIBUTE_RECALL_ON_OPEN | FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS
    internal const int CloudOnlyMask = 0x1000 | 0x40000 | 0x400000;

    private static readonly EnumerationOptions Options = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    public static ScanTree Walk(string root, long largeFileThreshold, IProgress<long>? progress, CancellationToken ct)
    {
        var tree = new ScanTree(root);
        var level = new List<(int Index, string Path)> { (0, tree.Root) };
        long directories = 0, files = 0, denied = 0, cloud = 0;
        var nextReport = 5000L;
        var large = new ConcurrentBag<LargeFile>();
        var parallel = new ParallelOptions
        {
            CancellationToken = ct,
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount * 2, 4, 32),
        };

        while (level.Count > 0)
        {
            var results = new FolderResult[level.Count];
            Parallel.For(0, level.Count, parallel, i =>
            {
                var (_, path) = level[i];
                FolderEnumerator? enumerator = null;
                try
                {
                    // The constructor already opens the folder, so it can throw too.
                    enumerator = new FolderEnumerator(path, largeFileThreshold);
                    while (enumerator.MoveNext())
                    {
                        // Only subfolders are yielded; files were accounted inside the enumerator.
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    Interlocked.Increment(ref denied);
                }
                catch (IOException)
                {
                    Interlocked.Increment(ref denied);
                }
                finally
                {
                    enumerator?.Dispose();
                }

                if (enumerator is null)
                {
                    results[i] = new FolderResult(0, []);
                    Interlocked.Increment(ref directories);
                    return;
                }

                foreach (var f in enumerator.Large)
                {
                    large.Add(f);
                }

                results[i] = new FolderResult(enumerator.Bytes, enumerator.Subfolders);
                Interlocked.Add(ref files, enumerator.Files);
                Interlocked.Add(ref cloud, enumerator.CloudBytes);
                var done = Interlocked.Increment(ref directories);
                if (progress is not null && done >= Interlocked.Read(ref nextReport))
                {
                    Interlocked.Add(ref nextReport, 5000);
                    progress.Report(done);
                }
            });

            // Single-threaded: register the subfolders found at this level, in order.
            var next = new List<(int, string)>();
            for (var i = 0; i < level.Count; i++)
            {
                var (index, path) = level[i];
                tree.SetOwnBytes(index, results[i].Bytes);
                foreach (var name in results[i].Subfolders)
                {
                    next.Add((tree.Add(index, name), Path.Join(path, name)));
                }
            }

            level = next;
        }

        tree.Files = files;
        tree.DeniedDirectories = denied;
        tree.CloudOnlyBytes = cloud;
        tree.LargeFiles.AddRange(large);
        return tree;
    }

    private readonly record struct FolderResult(long Bytes, List<string> Subfolders);

    /// <summary>Accounts for files as they are enumerated and yields only subfolder names.</summary>
    private sealed class FolderEnumerator(string directory, long largeFileThreshold)
        : FileSystemEnumerator<string>(directory, Options)
    {
        public long Bytes { get; private set; }

        public long Files { get; private set; }

        public long CloudBytes { get; private set; }

        public List<string> Subfolders { get; } = [];

        public List<LargeFile> Large { get; } = [];

        protected override bool ShouldIncludeEntry(ref FileSystemEntry entry)
        {
            if (entry.IsDirectory)
            {
                // Junctions and symbolic links are skipped so nothing is counted twice.
                if ((entry.Attributes & FileAttributes.ReparsePoint) == 0)
                {
                    Subfolders.Add(entry.FileName.ToString());
                }

                return false;
            }

            Files++;
            var length = entry.Length;
            if (((int)entry.Attributes & CloudOnlyMask) != 0)
            {
                CloudBytes += length;
                return false;
            }

            Bytes += length;
            if (length >= largeFileThreshold)
            {
                Large.Add(new LargeFile(entry.ToFullPath(), length, entry.LastWriteTimeUtc.LocalDateTime));
            }

            return false;
        }

        protected override string TransformEntry(ref FileSystemEntry entry) => string.Empty;
    }
}
