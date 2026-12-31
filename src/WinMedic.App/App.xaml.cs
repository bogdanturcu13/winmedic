using System.IO;
using System.Windows;
using System.Windows.Threading;
using WinMedic.Windows;
using WinMedic.Core.Catalog;
using WinMedic.Core.Localization;
using WinMedic.Presentation;

namespace WinMedic.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Built-in Fluent theme (.NET 9+): native Windows 11 controls that follow
        // the user's light/dark mode and accent colour.
        ThemeMode = ThemeMode.System;

        DispatcherUnhandledException += OnUnhandledException;

        // The portable .exe carries the catalog inside; it is unpacked once per version.
        if (CatalogLocator.Find() is null)
        {
            CatalogLocator.Fallback = ExtractCatalog();
        }

        var engine = new WinMedicEngine();
        try
        {
            var settings = engine.Settings.Load();
            Text.SetLanguage(settings.Language);
            ApplyTheme(settings.Theme, settings.Mode);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Defaults: the language of Windows.
        }

        // Earlier versions could add a weekly cleanup task and a sign-in check. Both are gone: remove what they left.
        if (e.Args.Contains("--clean") || e.Args.Contains("--guard"))
        {
            RemoveOldSchedules();
            Shutdown();
            return;
        }

        // It starts schtasks.exe, so the window does not wait for it.
        _ = Task.Run(RemoveOldSchedules);

        _engine = engine;
        var main = new MainViewModel(engine, new ShellService());
        var window = new MainWindow { DataContext = main };
        MainWindow = window;
        window.Show();

        // After "Restart as administrator", come back to the same page (and, on the settings page, the same boxes).
        var tweaks = e.Args.FirstOrDefault(a => a.StartsWith("--tweaks=", StringComparison.Ordinal));
        var page = e.Args.FirstOrDefault(a => a.StartsWith("--page=", StringComparison.Ordinal));
        if (tweaks is not null)
        {
            main.OpenTweaks(tweaks["--tweaks=".Length..]);
        }
        else if (page is not null)
        {
            main.Navigate(page["--page=".Length..]);
        }
    }

    /// <summary>Writes the embedded catalog to %LocalAppData%\WinMedic\catalog-VERSION and returns that folder.</summary>
    private static string? ExtractCatalog()
    {
        var assembly = typeof(App).Assembly;
        var version = assembly.GetName().Version?.ToString() ?? "0";
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinMedic", "catalog-" + version);
        try
        {
            foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("catalog/", StringComparison.Ordinal)))
            {
                // "catalog/tweaks\x.json" (RecursiveDir keeps Windows separators) → root\tweaks\x.json
                var relative = name["catalog/".Length..].Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                var target = Path.GetFullPath(Path.Combine(root, relative));
                if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = assembly.GetManifestResourceStream(name)!;
                using var output = File.Create(target);
                input.CopyTo(output);
            }

            return root;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "WinMedic", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void RemoveOldSchedules()
    {
        try
        {
            var scheduler = new WindowsScheduler();
            if (scheduler.GuardEnabled)
            {
                scheduler.SetGuard(false);
            }

            if (scheduler.CleanupEnabled)
            {
                scheduler.SetCleanup(false);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Nothing to remove, or no rights to: harmless either way.
        }
    }

    /// <summary>Themes with their own look. Any other value is the Windows 11 theme.</summary>
    private static readonly Dictionary<string, string> Themes = new(StringComparer.Ordinal)
    {
        ["clinic"] = "Clinic",
        ["anime"] = "Anime",
        ["cyberpunk"] = "Cyberpunk",
        ["minimal"] = "Minimal",
    };

    /// <summary>Switches the look of the app while it is open. Mode: "system", "light" or "dark".</summary>
    internal static void ApplyTheme(string? theme, string? mode)
    {
        var app = Current;
        var dark = mode switch
        {
            "dark" => true,
            "light" => false,
            _ => SystemUsesDark(),
        };
        app.ThemeMode = mode switch
        {
            "dark" => ThemeMode.Dark,
            "light" => ThemeMode.Light,
            _ => ThemeMode.System,
        };

        var dictionaries = app.Resources.MergedDictionaries;
        foreach (var old in dictionaries.Where(d => d.Source?.OriginalString is { } s &&
                     (s.StartsWith("Theme/Look.", StringComparison.Ordinal) || s.StartsWith("Theme/Palette.", StringComparison.Ordinal))).ToList())
        {
            dictionaries.Remove(old);
        }

        if (theme is not null && Themes.TryGetValue(theme, out var look))
        {
            dictionaries.Add(new ResourceDictionary { Source = new Uri($"Theme/Palette.{look}.{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative) });
            dictionaries.Add(new ResourceDictionary { Source = new Uri($"Theme/Look.{look}.xaml", UriKind.Relative) });
        }
    }

    private static bool SystemUsesDark()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }

    private static WinMedicEngine? _engine;

    /// <summary>Changes the language at once: the window is built again in place, on the settings page.</summary>
    internal static void ApplyLanguage(string? code)
    {
        Text.SetLanguage(code);
        if (_engine is null || Current.MainWindow is not { } old)
        {
            return;
        }

        var main = new MainViewModel(_engine, new ShellService());
        var window = new MainWindow
        {
            DataContext = main,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = old.Left,
            Top = old.Top,
            Width = old.Width,
            Height = old.Height,
        };
        main.Navigate("settings");
        Current.MainWindow = window;
        window.Show();
        window.WindowState = old.WindowState;
        old.Close();
    }
}
