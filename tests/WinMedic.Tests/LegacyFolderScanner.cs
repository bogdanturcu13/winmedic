using WinMedic.Core.Storage;

namespace WinMedic.Tests;

/// <summary>The original single-threaded scanner, kept as the reference for equivalence tests.</summary>
internal static class LegacyFolderScanner
{
    // FILE_ATTRIBUTE_OFFLINE | FILE_ATTRIBUTE_RECALL_ON_OPEN | FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS
    private const int CloudOnlyMask = 0x1000 | 0x40000 | 0x400000;

    public static ScanResult Scan(
        string root,
        int maxDepth = 4,
        long largeFileThreshold = 500L * 1024 * 1024,
        IProgress<long>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var started = DateTime.UtcNow;
        root = Path.GetFullPath(root);
        var rootTrimmed = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var sizes = new Dictionary<string, (int Depth, long Bytes)>(StringComparer.OrdinalIgnoreCase);
        var large = new List<LargeFile>();
        long total = 0, files = 0, dirs = 0, denied = 0, cloud = 0;

        var options = new EnumerationOptions
        {
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false,
        };

        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            dirs++;
            if (dirs % 5000 == 0)
            {
                progress?.Report(dirs);
            }

            long sum = 0;
            var info = new DirectoryInfo(dir);
            try
            {
                foreach (var entry in info.EnumerateFileSystemInfos("*", options))
                {
                    if (entry is FileInfo f)
                    {
                        files++;
                        if (((int)f.Attributes & CloudOnlyMask) != 0)
                        {
                            cloud += f.Length;
                            continue;
                        }

                        sum += f.Length;
                        if (f.Length >= largeFileThreshold)
                        {
                            large.Add(new LargeFile(f.FullName, f.Length, f.LastWriteTime));
                        }
                    }
                    else if (entry is DirectoryInfo d && (d.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        stack.Push(d.FullName);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                denied++;
            }
            catch (IOException)
            {
                denied++;
            }

            total += sum;
            if (sum == 0)
            {
                continue;
            }

            // Attribute this folder's own files to itself and every ancestor down to maxDepth.
            var relative = dir.Length > rootTrimmed.Length ? dir[(rootTrimmed.Length + 1)..] : string.Empty;
            if (relative.Length == 0)
            {
                continue;
            }

            var parts = relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            var depthLimit = Math.Min(maxDepth, parts.Length);
            var key = rootTrimmed;
            for (var depth = 1; depth <= depthLimit; depth++)
            {
                key = key + Path.DirectorySeparatorChar + parts[depth - 1];
                sizes[key] = sizes.TryGetValue(key, out var existing) ? (depth, existing.Bytes + sum) : (depth, sum);
            }
        }

        return new ScanResult(
            root,
            [.. sizes.Select(kv => new FolderSize(kv.Key, kv.Value.Depth, kv.Value.Bytes))],
            [.. large.OrderByDescending(l => l.Bytes)],
            total, files, dirs, denied, cloud,
            DateTime.UtcNow - started);
    }
}
