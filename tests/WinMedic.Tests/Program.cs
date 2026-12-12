using System.Reflection;
using System.Text.Json;
using WinMedic.Core.Storage;
using WinMedic.Tests;

// Fixture helper: `--dump-expected <mounted NTFS folder> <subfolder|depth>...` prints what folder
// enumeration finds, as the JSON that MftEngineMatchesFolderEnumerationOnARealNtfsVolume expects.
if (args.Length > 2 && args[0] == "--dump-expected")
{
    var expected = new SortedDictionary<string, CanonicalScan>(StringComparer.Ordinal);
    foreach (var key in args.Skip(2))
    {
        var parts = key.Split('|');
        var root = Path.Combine([args[1], .. parts[0].Split('/', StringSplitOptions.RemoveEmptyEntries)]);
        expected[key] = CanonicalScan.From(LegacyFolderScanner.Scan(root, int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), ScanEquivalenceTests.FixtureLargeFile));
    }

#pragma warning disable CA1869 // runs once
    Console.WriteLine(JsonSerializer.Serialize(expected, new JsonSerializerOptions { WriteIndented = true }));
#pragma warning restore CA1869
    return 0;
}

// Dependency-free test runner: every public static void method of a class marked [TestClass]
// is a test. Exit code = number of failures (0 = success).
var tests = typeof(TestClassAttribute).Assembly.GetTypes()
    .Where(t => t.GetCustomAttribute<TestClassAttribute>() is not null)
    .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.ReturnType == typeof(void) && m.GetParameters().Length == 0))
    .OrderBy(m => m.DeclaringType!.Name, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.Ordinal)
    .ToList();

var filter = args.FirstOrDefault();
var failures = 0;
var run = 0;
foreach (var test in tests)
{
    var name = $"{test.DeclaringType!.Name}.{test.Name}";
    if (filter is not null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase))
    {
        continue;
    }

    run++;
    try
    {
        test.Invoke(null, null);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"  PASS {name}");
    }
    catch (TargetInvocationException ex)
    {
        failures++;
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  FAIL {name}: {ex.InnerException?.Message}");
    }

    Console.ResetColor();
}

Console.WriteLine();
Console.WriteLine($"{run - failures}/{run} tests passed");
return failures;
