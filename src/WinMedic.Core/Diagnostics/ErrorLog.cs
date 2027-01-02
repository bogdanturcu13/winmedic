using System.Globalization;
using System.Runtime.InteropServices;

namespace WinMedic.Core.Diagnostics;

/// <summary>
/// Errors, written to a text file on this PC (%LocalAppData%\WinMedic\errors.log) so a problem can be looked at later.
/// It is never sent anywhere. Writing never fails: a log must not cause a second error.
/// </summary>
public static class ErrorLog
{
    public const long MaxBytes = 256 * 1024;

    private static readonly Lock Gate = new();
    private static string? _path;
    private static string _version = string.Empty;

    /// <summary>The log file, or null while it is off (tests).</summary>
    public static string? FilePath => _path;

    /// <summary>Turns the log on. Null turns it off.</summary>
    public static void Start(string? path, string version)
    {
        _path = path;
        _version = version;
    }

    /// <summary>Adds an error. <paramref name="what"/> says what WinMedic was doing.</summary>
    public static void Write(string what, Exception ex) => Write(what, ex.ToString());

    public static void Write(string what, string detail)
    {
        if (_path is not { } path)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                {
                    File.Move(path, path + ".old", overwrite: true);
                }

                var time = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
                File.AppendAllText(path,
                    $"{time} · WinMedic {_version} · {RuntimeInformation.OSDescription}{Environment.NewLine}{what}{Environment.NewLine}{WithoutUser(detail)}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Disk full, no rights, file in use: the log is given up, not the app.
        }
    }

    /// <summary>The profile folder carries the user's name; the log may end up in a public report.</summary>
    internal static string WithoutUser(string text)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return profile.Length > 3 ? text.Replace(profile, "%UserProfile%", StringComparison.OrdinalIgnoreCase) : text;
    }
}
