using System.IO;
using System.Windows;
using System.Windows.Threading;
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

        var engine = new WinMedicEngine();
        try
        {
            Text.SetLanguage(engine.Settings.Load().Language);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Defaults: the language of Windows.
        }

        // Weekly cleanup from the scheduled task: no window at all.
        if (e.Args.Contains("--clean"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            RunScheduledCleanup(engine);
            Shutdown();
            return;
        }

        // Sign-in check: open only when Windows undid something.
        var guard = e.Args.Contains("--guard");
        if (guard && !HasDrift(engine))
        {
            Shutdown();
            return;
        }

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
        else if (guard)
        {
            main.Navigate("tweaks");
        }
        else if (page is not null)
        {
            main.Navigate(page["--page=".Length..]);
        }
    }

    private static bool HasDrift(WinMedicEngine engine)
    {
        try
        {
            var catalog = engine.LoadTweaks().Tweaks.ToDictionary(t => t.Id);
            return TweakGuard.FindDrift(engine.TweakHistory.Load(), catalog, engine.CreateTweakEngine(), engine.Settings.Load().GuardDismissed).Count > 0;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>Caches that rebuild themselves and temporary files older than a day; never anything else.</summary>
    private static void RunScheduledCleanup(WinMedicEngine engine)
    {
        try
        {
            var (cleaners, _) = engine.LoadCleaners();
            engine.Clean(cleaners.Where(c => c.Deletable), progress: null, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A scheduled run has nobody to tell; the next one tries again.
        }
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "WinMedic", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
