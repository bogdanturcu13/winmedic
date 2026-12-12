namespace WinMedic.Tests;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class TestClassAttribute : Attribute;

internal sealed class AssertionException(string message) : Exception(message);

internal static class Assert
{
    public static void True(bool condition, string message = "expected true")
    {
        if (!condition)
        {
            throw new AssertionException(message);
        }
    }

    public static void False(bool condition, string message = "expected false") => True(!condition, message);

    public static void Equal<T>(T expected, T actual, string? context = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new AssertionException($"{context}{(context is null ? string.Empty : ": ")}expected <{expected}> but was <{actual}>");
        }
    }

    public static void Contains(string expected, string actual) =>
        True(actual.Contains(expected, StringComparison.Ordinal), $"expected to contain \"{expected}\" in \"{Truncate(actual)}\"");

    public static void Empty<T>(IEnumerable<T> items, string? context = null)
    {
        var list = items.ToList();
        True(list.Count == 0, $"{context} expected empty but had {list.Count}: {string.Join(" | ", list.Take(5))}");
    }

    public static T Single<T>(IEnumerable<T> items, Func<T, bool> predicate, string context)
    {
        var matches = items.Where(predicate).ToList();
        True(matches.Count == 1, $"{context}: expected exactly one match but found {matches.Count}");
        return matches[0];
    }

    public static void None<T>(IEnumerable<T> items, Func<T, bool> predicate, string context) =>
        True(!items.Any(predicate), $"{context}: expected no match");

    private static string Truncate(string s) => s.Length > 200 ? s[..200] + "…" : s;
}

internal static class Repo
{
    /// <summary>The repository root (folder that contains catalog/tweaks), found by walking up.</summary>
    public static string Root { get; } = FindRoot();

    public static string Catalog => Path.Combine(Root, "catalog");

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "catalog", "tweaks")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found");
    }
}
