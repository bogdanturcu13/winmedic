using System.Reflection;
using System.Text.Json;
using WinMedic.Core.Findings;
using WinMedic.Core.Localization;
using WinMedic.Core.Models;
using WinMedic.Core.Network;
using WinMedic.Core.Reporting;
using WinMedic.Core.Storage;

namespace WinMedic.Tests;

[TestClass]
public static class ErrorLogTests
{
    public static void KeepsErrorsWithoutTheUserNameAndNeverGrowsForever()
    {
        var path = Path.Combine(Path.GetTempPath(), "winmedic-log-" + Guid.NewGuid().ToString("N"), "errors.log");
        try
        {
            WinMedic.Core.Diagnostics.ErrorLog.Start(path, "1.0.0");
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            WinMedic.Core.Diagnostics.ErrorLog.Write("Doing X", new InvalidOperationException(Path.Combine(profile, "file.txt")));
            var text = File.ReadAllText(path);
            Assert.True(text.Contains("WinMedic 1.0.0") && text.Contains("Doing X") && text.Contains("InvalidOperationException"), "what, where and version");
            Assert.True(profile.Length <= 3 || !text.Contains(profile), "no profile folder");

            WinMedic.Core.Diagnostics.ErrorLog.Write("Big", new string('x', (int)WinMedic.Core.Diagnostics.ErrorLog.MaxBytes));
            WinMedic.Core.Diagnostics.ErrorLog.Write("After", "y");
            Assert.True(new FileInfo(path).Length < 1000 && File.Exists(path + ".old"), "starts again when it is full");
        }
        finally
        {
            WinMedic.Core.Diagnostics.ErrorLog.Start(null, string.Empty);
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }
}

[TestClass]
public static class LocalizationTests
{
    public static void EnglishAndSpanishHaveTheSameKeys()
    {
        var type = typeof(Text).Assembly.GetType("WinMedic.Core.Localization.Strings")!;
        var en = (IReadOnlyDictionary<string, string>)type.GetField("En", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var es = (IReadOnlyDictionary<string, string>)type.GetField("Es", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        Assert.Empty(en.Keys.Except(es.Keys), "missing in Spanish");
        Assert.Empty(es.Keys.Except(en.Keys), "missing in English");
    }

    public static void EveryKeyUsedInTheCodeExists()
    {
        var type = typeof(Text).Assembly.GetType("WinMedic.Core.Localization.Strings")!;
        var en = (IReadOnlyDictionary<string, string>)type.GetField("En", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var src = Path.Combine(Repo.Root, "src");
        var used = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "Get\\(\"([a-z0-9-]+(?:\\.[a-z0-9-]+)+)\"").Select(m => m.Groups[1].Value))
            .Distinct();
        Assert.Empty(used.Where(k => !en.ContainsKey(k)), "keys used but not defined");

        // Keys used in XAML through the {l:T key} markup extension.
        var xamlKeys = Directory.EnumerateFiles(src, "*.xaml", SearchOption.AllDirectories)
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "\\{l:T ([a-z0-9.-]+)\\}").Select(m => m.Groups[1].Value))
            .Distinct()
            .ToList();
        Assert.True(xamlKeys.Count > 20, "XAML keys found");
        Assert.Empty(xamlKeys.Where(k => !en.ContainsKey(k)), "XAML keys not defined");

        // Keys built from enum names at runtime.
        var dynamicKeys = Enum.GetNames<Impact>().Select(n => "impact." + n.ToLowerInvariant())
            .Concat(Enum.GetNames<WinMedic.Core.Catalog.TweakState>().Select(n => "state." + n.ToLowerInvariant()))
            .Concat(Enum.GetNames<CleanerCategory>().Select(n => "category." + n.ToLowerInvariant()));
        Assert.Empty(dynamicKeys.Where(k => !en.ContainsKey(k)), "dynamic keys not defined");
    }

    public static void SpanishIsUsedWhenForced()
    {
        Text.SetLanguage("es");
        try
        {
            Assert.Equal("sí", Text.Get("yes"));
        }
        finally
        {
            Text.SetLanguage("en");
        }

        Assert.Equal("yes", Text.Get("yes"));
    }
}

[TestClass]
public static class NetworkTests
{
    public static void PingStatsComputesJitterAndLoss()
    {
        var s = PingMath.Stats("x", [10, 14, 12, 16], lost: 1, sent: 5);
        Assert.Equal(10d, s.MinMs);
        Assert.Equal(16d, s.MaxMs);
        Assert.Equal(13d, s.AvgMs);
        Assert.Equal(3.3, s.JitterMs, "(4+2+4)/3");
        Assert.Equal(20d, s.LossPercent);
    }

    public static void PingStatsWithNoRepliesHasNoTimes()
    {
        var s = PingMath.Stats("x", [], lost: 3, sent: 3);
        Assert.Equal<double?>(null, s.AvgMs);
        Assert.Equal(100d, s.LossPercent);
    }

    public static void DnsQueryIsWellFormed()
    {
        var q = DnsProbe.BuildQuery(0xBEEF, "github.com");
        Assert.Equal(12 + 1 + 6 + 1 + 3 + 1 + 4, q.Length);
        Assert.Equal((byte)0xBE, q[0]);
        Assert.Equal((byte)0xEF, q[1]);
        Assert.Equal((byte)6, q[12]);
        Assert.Equal((byte)'g', q[13]);
        Assert.Equal((byte)0, q[^5], "root label");
    }

    public static void DnsResponseIsMatchedById()
    {
        var response = DnsProbe.BuildQuery(42, "a.b");
        response[2] |= 0x80; // QR bit: response
        Assert.True(DnsProbe.IsResponseTo(response, 42), "matching id");
        Assert.False(DnsProbe.IsResponseTo(response, 43), "other id");
        Assert.False(DnsProbe.IsResponseTo(DnsProbe.BuildQuery(42, "a.b"), 42), "a query is not a response");
        response[3] = (byte)((response[3] & 0xF0) | 2); // SERVFAIL
        Assert.False(DnsProbe.IsResponseTo(response, 42), "server failure");
    }

    public static void WifiBandFromChannel()
    {
        Assert.Equal("5 GHz", new WifiInfo(null, null, null, null, null, 52, null, null).Band);
        Assert.Equal("2.4 GHz", new WifiInfo(null, null, null, null, null, 6, null, null).Band);
    }
}

[TestClass]
public static class StorageTests
{
    public static void ScannerSumsPerFolderAndDepth()
    {
        var root = Directory.CreateTempSubdirectory("winmedic-test-").FullName;
        try
        {
            Write(Path.Combine(root, "a", "x.bin"), 1000);
            Write(Path.Combine(root, "a", "b", "y.bin"), 500);
            Write(Path.Combine(root, "a", "b", "c", "z.bin"), 250);
            Write(Path.Combine(root, "d", "w.bin"), 100);
            Write(Path.Combine(root, "top.bin"), 10);

            var scan = FolderScanner.Scan(root, maxDepth: 2, largeFileThreshold: 400);
            long Size(params string[] parts) => scan.Folders.Single(f => f.Path == Path.Combine([root, .. parts])).Bytes;

            Assert.Equal(1860L, scan.TotalBytes, "total includes root files");
            Assert.Equal(1750L, Size("a"), "a includes everything below it");
            Assert.Equal(750L, Size("a", "b"), "b includes c");
            Assert.Equal(100L, Size("d"));
            Assert.None(scan.Folders, f => f.Depth > 2, "depth limit");
            Assert.Equal(2, scan.LargeFiles.Count, "files >= 400 bytes");
            Assert.Equal("a", Path.GetFileName(scan.Level(1, 1).Single().Path), "largest first");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    public static void AnalyzerMeasuresOnlyExistingPaths()
    {
        var root = Directory.CreateTempSubdirectory("winmedic-test-").FullName;
        try
        {
            Write(Path.Combine(root, "cache", "f.bin"), 2048);
            var cleaners = new[]
            {
                new CleanerDefinition { Id = "c", Name = new() { En = "C", Es = "C" }, Category = CleanerCategory.Cache, Paths = [@"%ROOT%/cache", "%ROOT%/missing"], Regenerates = true, Deletable = true },
                new CleanerDefinition { Id = "u", Name = new() { En = "U", Es = "U" }, Category = CleanerCategory.UserData, Paths = ["%NOPE%/x"] },
            };
            var summary = StorageAnalyzer.Measure(cleaners, n => n == "ROOT" ? root : null);
            Assert.Equal(2048L, summary.DeletableBytes);
            Assert.Equal(1, summary.Items.Single(i => i.Cleaner.Id == "c").ExistingPaths.Count, "missing path skipped");
            Assert.Equal(0L, summary.Items.Single(i => i.Cleaner.Id == "u").Bytes, "unexpanded variable skipped");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Write(string path, int bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }
}

[TestClass]
public static class ReportTests
{
    private static DiagnosisResult Sample()
    {
        var inv = new Inventory
        {
            System = new SystemInfo("ASUSTeK", "TUF Gaming F15", "Windows 11 Pro", "26300", null, null, 32 * RuleEngine.GiB, 16 * RuleEngine.GiB, true),
            Volumes = [new VolumeInfo("C:", null, "NTFS", 476 * RuleEngine.GiB, 27 * RuleEngine.GiB)],
            CollectedAsAdmin = true,
        };
        return new DiagnosisResult(inv, RuleEngine.Evaluate(inv));
    }

    public static void MarkdownHasRecommendationsAndSections()
    {
        Text.SetLanguage("en");
        var md = Report.ToMarkdown(Sample());
        Assert.Contains("# WinMedic diagnosis", md);
        Assert.Contains("## Top recommendations", md);
        Assert.Contains("## Confirmed problems", md);
        Assert.Contains("TUF Gaming F15", md);
    }

    public static void JsonRoundTripsAsValidJson()
    {
        using var doc = JsonDocument.Parse(Report.ToJson(Sample()));
        Assert.True(doc.RootElement.GetProperty("Findings").GetArrayLength() > 0, "findings serialized");
        Assert.Equal("Critical", doc.RootElement.GetProperty("Findings")[0].GetProperty("Severity").GetString());
    }
}
