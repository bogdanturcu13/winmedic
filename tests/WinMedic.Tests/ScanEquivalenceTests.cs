using System.IO.Compression;
using System.Text.Json;
using WinMedic.Core.Storage;
using WinMedic.Core.Storage.Ntfs;

namespace WinMedic.Tests;

/// <summary>A scan result reduced to comparable, root-relative facts.</summary>
internal sealed record CanonicalScan(long Total, long Files, long Dirs, long Denied, long Cloud, List<string> Folders, List<string> Large)
{
    public static CanonicalScan From(ScanResult r)
    {
        var prefix = r.Root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string Rel(string p) => (p.StartsWith(prefix, StringComparison.Ordinal) ? p[prefix.Length..] : p).Replace('\\', '/');
        return new CanonicalScan(
            r.TotalBytes, r.Files, r.Directories, r.DeniedDirectories, r.CloudOnlyBytes,
            [.. r.Folders.Select(f => $"{Rel(f.Path)}|{f.Depth}|{f.Bytes}").Order(StringComparer.Ordinal)],
            [.. r.LargeFiles.Select(l => $"{Rel(l.Path)}|{l.Bytes}|{l.LastWrite.ToUniversalTime():yyyy-MM-ddTHH:mm:ss}").Order(StringComparer.Ordinal)]);
    }

    public void AssertSameAs(CanonicalScan expected, string context)
    {
        Assert.Equal(expected.Total, Total, $"{context} total bytes");
        Assert.Equal(expected.Files, Files, $"{context} files");
        Assert.Equal(expected.Dirs, Dirs, $"{context} directories");
        Assert.Equal(expected.Denied, Denied, $"{context} denied");
        Assert.Equal(expected.Cloud, Cloud, $"{context} cloud bytes");
        Assert.Equal(string.Join("\n", expected.Folders), string.Join("\n", Folders), $"{context} folders");
        Assert.Equal(string.Join("\n", expected.Large), string.Join("\n", Large), $"{context} large files");
    }
}

[TestClass]
public static class ScanEquivalenceTests
{
    /// <summary>The new parallel walker must report exactly what the original scanner reported.</summary>
    public static void WalkerMatchesTheOriginalScannerOnRandomTrees()
    {
        for (var seed = 1; seed <= 3; seed++)
        {
            var root = Directory.CreateTempSubdirectory("winmedic-eq-").FullName;
            try
            {
                BuildRandomTree(root, seed);
                foreach (var depth in new[] { 1, 2, 4, 8 })
                {
                    var legacy = CanonicalScan.From(LegacyFolderScanner.Scan(root, depth, 50_000));
                    var walker = CanonicalScan.From(FolderScanner.Scan(root, depth, 50_000, engine: ScanEngine.Walk));
                    walker.AssertSameAs(legacy, $"seed {seed}, depth {depth}");
                }
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }
    }

    public static void WalkerHandlesMissingAndEmptyRootsLikeTheOriginal()
    {
        var missing = Path.Combine(Path.GetTempPath(), "winmedic-does-not-exist-" + Guid.NewGuid());
        CanonicalScan.From(FolderScanner.Scan(missing, 3, engine: ScanEngine.Walk))
            .AssertSameAs(CanonicalScan.From(LegacyFolderScanner.Scan(missing, 3)), "missing root");

        var empty = Directory.CreateTempSubdirectory("winmedic-eq-").FullName;
        try
        {
            CanonicalScan.From(FolderScanner.Scan(empty, 3, engine: ScanEngine.Walk))
                .AssertSameAs(CanonicalScan.From(LegacyFolderScanner.Scan(empty, 3)), "empty root");
        }
        finally
        {
            Directory.Delete(empty);
        }
    }

    public static void WalkerSkipsSymbolicLinkFoldersLikeTheOriginal()
    {
        var root = Directory.CreateTempSubdirectory("winmedic-eq-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "real")).FullName, "a.bin"), new byte[1234]);
            try
            {
                Directory.CreateSymbolicLink(Path.Combine(root, "link"), Path.Combine(root, "real"));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                return; // symbolic links need extra rights on some Windows setups
            }

            var walker = CanonicalScan.From(FolderScanner.Scan(root, 3, engine: ScanEngine.Walk));
            walker.AssertSameAs(CanonicalScan.From(LegacyFolderScanner.Scan(root, 3)), "symlink");
            Assert.Equal(1234L, walker.Total, "the linked folder is not counted twice");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>
    /// The MFT engine, run on a real NTFS image, must match what folder enumeration found on the
    /// same volume (recorded in ntfs-sample.expected.json by make-ntfs-fixture.sh).
    /// </summary>
    public static void MftEngineMatchesFolderEnumerationOnARealNtfsVolume()
    {
        var image = ExtractFixture();
        try
        {
            var expected = JsonSerializer.Deserialize<Dictionary<string, CanonicalScan>>(
                File.ReadAllText(Path.Combine(Repo.Root, "tests", "fixtures", "ntfs-sample.expected.json")))!;
            foreach (var (key, want) in expected)
            {
                var parts = key.Split('|'); // "<subfolder>|<depth>"
                var components = parts[0].Length == 0 ? Array.Empty<string>() : parts[0].Split('/');
                var depth = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                var displayRoot = Path.Combine([Path.GetTempPath(), "vol", .. components]);
                using var volume = new VolumeReader(File.OpenHandle(image));
                var tree = MftScanner.Scan(volume, displayRoot, components, FixtureLargeFile, null, CancellationToken.None);
                CanonicalScan.From(tree.ToResult(depth, TimeSpan.Zero, "mft")).AssertSameAs(want, $"MFT '{key}'");
            }
        }
        finally
        {
            File.Delete(image);
        }
    }

    public static void MftRejectsNonNtfsData()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, new byte[64 * 1024]);
            using var volume = new VolumeReader(File.OpenHandle(path));
            var threw = false;
            try
            {
                MftScanner.Scan(volume, "/x", [], 1, null, CancellationToken.None);
            }
            catch (InvalidDataException)
            {
                threw = true;
            }

            Assert.True(threw, "expected InvalidDataException");
        }
        finally
        {
            File.Delete(path);
        }
    }

    public static void DataRunsDecodeWithNegativeOffsetsAndSparseRuns()
    {
        // 0x21: 1-byte length, 2-byte offset · 0x01: sparse · 0x11 with negative offset
        byte[] runs = [0x21, 0x10, 0x00, 0x01, 0x01, 0x05, 0x11, 0x08, 0xF0, 0x00];
        var decoded = MftScanner.DecodeRuns(runs, 0);
        Assert.Equal(3, decoded.Count);
        Assert.Equal((256L, 16L), decoded[0], "first run at LCN 256");
        Assert.Equal((-1L, 5L), decoded[1], "sparse run");
        Assert.Equal((256L - 16, 8L), decoded[2], "relative negative offset");
    }

    internal const long FixtureLargeFile = 100_000;

    private static string ExtractFixture()
    {
        var target = Path.Combine(Path.GetTempPath(), $"winmedic-ntfs-{Guid.NewGuid():N}.img");
        using var input = new GZipStream(File.OpenRead(Path.Combine(Repo.Root, "tests", "fixtures", "ntfs-sample.img.gz")), CompressionMode.Decompress);
        using var output = File.Create(target);
        input.CopyTo(output);
        return target;
    }

    private static void BuildRandomTree(string root, int seed)
    {
        var random = new Random(seed);
        void Make(string path, int depth)
        {
            Directory.CreateDirectory(path);
            for (var i = random.Next(0, 12); i > 0; i--)
            {
                using var f = File.Create(Path.Combine(path, $"f{i}.bin"));
                f.SetLength(random.Next(0, 10) == 0 ? random.Next(50_000, 200_000) : random.Next(0, 4000));
            }

            if (depth < 7)
            {
                for (var d = random.Next(0, depth < 3 ? 5 : 3); d > 0; d--)
                {
                    Make(Path.Combine(path, $"d{d}"), depth + 1);
                }
            }
        }

        Make(root, 0);
        Directory.CreateDirectory(Path.Combine(root, "empty", "still-empty"));
    }
}
