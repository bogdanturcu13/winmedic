using System.Text.Json;

namespace WinMedic.Core.Settings;

/// <summary>Preferences of the app, saved in %LocalAppData%\WinMedic\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>The first-steps panel on the home page was finished or closed.</summary>
    public bool FirstRunDone { get; set; }

    /// <summary>Interface zoom, 0.8 to 1.6.</summary>
    public double Zoom { get; set; } = 1.0;

    /// <summary>"es", "en" or null to follow Windows.</summary>
    public string? Language { get; set; }

    /// <summary>Drift warnings the user chose to leave as they are ("tweakId@appliedAt ticks").</summary>
    public List<string> GuardDismissed { get; set; } = [];

    /// <summary>Check at sign-in whether Windows undid any setting, and open WinMedic only if it did.</summary>
    public bool GuardAtSignIn { get; set; }

    /// <summary>Ask GitHub for a newer version when WinMedic opens. Nothing about the PC is sent.</summary>
    public bool CheckUpdatesAtStart { get; set; } = true;

    /// <summary>Weekly cleanup of caches and old temporary files.</summary>
    public bool ScheduledCleanup { get; set; }

    /// <summary>Take a before measurement automatically each time changes are applied.</summary>
    public bool MeasureBeforeApply { get; set; } = true;
}

public interface ISettingsStore
{
    AppSettings Load();

    void Save(AppSettings settings);
}

/// <summary>Settings in a JSON file. A damaged file is set aside and the defaults are used.</summary>
public sealed class JsonSettingsStore(string path) : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DefaultPath => Path.Combine(DataFolder, "settings.json");

    /// <summary>%LocalAppData%\WinMedic, where WinMedic keeps all its files.</summary>
    public static string DataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinMedic");

    public AppSettings Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new() : new();
        }
        catch (JsonException)
        {
            File.Copy(path, path + ".bad", overwrite: true);
            return new();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
        File.Move(temp, path, overwrite: true);
    }
}

/// <summary>Settings kept in memory (tests, or when the file cannot be written).</summary>
public sealed class MemorySettingsStore : ISettingsStore
{
    private string _json = "{}";

    public AppSettings Load() => JsonSerializer.Deserialize<AppSettings>(_json) ?? new();

    public void Save(AppSettings settings) => _json = JsonSerializer.Serialize(settings);
}

/// <summary>Things WinMedic runs on its own: the sign-in check and the weekly cleanup.</summary>
public interface IScheduler
{
    bool GuardEnabled { get; }

    void SetGuard(bool enabled);

    bool CleanupEnabled { get; }

    void SetCleanup(bool enabled);
}

public sealed class MemoryScheduler : IScheduler
{
    public bool GuardEnabled { get; private set; }

    public bool CleanupEnabled { get; private set; }

    public void SetGuard(bool enabled) => GuardEnabled = enabled;

    public void SetCleanup(bool enabled) => CleanupEnabled = enabled;
}
