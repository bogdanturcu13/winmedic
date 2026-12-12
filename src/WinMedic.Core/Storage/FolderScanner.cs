using System.Diagnostics;
using WinMedic.Core.Storage.Ntfs;

namespace WinMedic.Core.Storage;

public sealed record FolderSize(string Path, int Depth, long Bytes);

public sealed record LargeFile(string Path, long Bytes, DateTime LastWrite);

public sealed record ScanResult(
    string Root,
    IReadOnlyList<FolderSize> Folders,
    IReadOnlyList<LargeFile> LargeFiles,
    long TotalBytes,
    long Files,
    long Directories,
    long DeniedDirectories,
    long CloudOnlyBytes,
    TimeSpan Elapsed)
{
    /// <summary>"mft" (read straight from the NTFS master file table) or "walk" (folder enumeration).</summary>
    public string Engine { get; init; } = "walk";

    public IEnumerable<FolderSize> Level(int depth, int top) =>
        Folders.Where(f => f.Depth == depth).OrderByDescending(f => f.Bytes).Take(top);
}

public enum ScanEngine
{
    /// <summary>MFT when possible (NTFS + administrator), otherwise the parallel walker.</summary>
    Auto,

    /// <summary>Always enumerate folders.</summary>
    Walk,

    /// <summary>Read the NTFS master file table; fails if that is not possible.</summary>
    Mft,
}

/// <summary>
/// Sums file sizes per folder up to <c>maxDepth</c> levels below the root. Skips reparse points
/// (junctions, symlinks) so nothing is counted twice, and does not count cloud-only placeholder
/// files (OneDrive "files on demand"), which use no local space.
/// <para>
/// Two engines give the same result: on an NTFS drive with administrator rights the master file
/// table is read directly (one sequential read of the whole volume index, as WizTree does);
/// otherwise folders are enumerated in parallel.
/// </para>
/// </summary>
public static class FolderScanner
{
    public static ScanResult Scan(
        string root,
        int maxDepth = 4,
        long largeFileThreshold = 500L * 1024 * 1024,
        IProgress<long>? progress = null,
        ScanEngine engine = ScanEngine.Auto,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        if (engine != ScanEngine.Walk && OperatingSystem.IsWindows())
        {
            try
            {
                var tree = MftScanner.TryScanWindowsPath(root, largeFileThreshold, progress, cancellationToken);
                if (tree is not null)
                {
                    return tree.ToResult(maxDepth, sw.Elapsed, "mft");
                }
            }
            catch (Exception ex) when (engine == ScanEngine.Auto && ex is not OperationCanceledException)
            {
                // Not NTFS, no administrator rights, or an unexpected layout: fall back to the walker.
            }

            if (engine == ScanEngine.Mft)
            {
                throw new NotSupportedException("The MFT engine needs an NTFS drive and administrator rights.");
            }
        }
        else if (engine == ScanEngine.Mft)
        {
            throw new NotSupportedException("The MFT engine only works on Windows.");
        }

        return ParallelWalker.Walk(root, largeFileThreshold, progress, cancellationToken).ToResult(maxDepth, sw.Elapsed, "walk");
    }

    /// <summary>Total size of one folder tree (no depth breakdown). Missing folders return 0.</summary>
    public static long SizeOf(string path)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return File.Exists(path) ? new FileInfo(path).Length : 0;
            }

            return ParallelWalker.Walk(path, long.MaxValue, null, CancellationToken.None).ToResult(0, TimeSpan.Zero, "walk").TotalBytes;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return 0; // e.g. a locked system file without administrator rights
        }
    }
}
