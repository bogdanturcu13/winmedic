using System.Security.Cryptography;

namespace WinMedic.Core.Updates;

public static class UpdateFiles
{
    /// <summary>The installer a release carries, and the file with its SHA-256.</summary>
    public const string Setup = "WinMedic-Setup-x64.exe";

    public const string Sums = "SHA256SUMS.txt";

    /// <summary>The hash listed for a file in a SHA256SUMS.txt ("hash  name" or "hash *name"), or null.</summary>
    public static string? ExpectedHash(string sums, string fileName) =>
        sums.Split('\n')
            .Select(l => l.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries))
            .Where(p => p.Length == 2 && p[1].TrimStart('*').Trim().Equals(fileName, StringComparison.OrdinalIgnoreCase))
            .Select(p => p[0].ToLowerInvariant())
            .FirstOrDefault(h => h.Length == 64);

    public static bool Matches(string path, string expectedHash)
    {
        using var stream = File.OpenRead(path);
        return string.Equals(Convert.ToHexStringLower(SHA256.HashData(stream)), expectedHash, StringComparison.OrdinalIgnoreCase);
    }
}
