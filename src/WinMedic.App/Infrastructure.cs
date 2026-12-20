using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using WinMedic.Core.Localization;
using WinMedic.Presentation;
using WinMedic.Windows;

namespace WinMedic.App;

/// <summary>Localized text in XAML: Text="{l:T ui.diagnosis.title}".</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class T(string key) : MarkupExtension
{
    public string Key { get; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) => Text.Get(Key);
}

/// <summary>Desktop implementation of the shell services used by the view models.</summary>
public sealed class ShellService : IShell
{
    public bool IsAdministrator { get; } = InventoryCollector.IsAdministrator();

    public string? AskSavePath(string suggestedName, string filter)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = suggestedName, Filter = filter, AddExtension = true };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public void OpenFolder(string path)
    {
        if (File.Exists(path))
        {
            Process.Start("explorer.exe", $"/select,\"{path}\"");
        }
        else if (Directory.Exists(path))
        {
            Process.Start("explorer.exe", $"\"{path}\"");
        }
    }

    public void OpenUrl(string url)
    {
        // Only web links from the catalog or the app itself; never arbitrary commands.
        if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
    }

    public void ApplyTheme(string theme, string mode) => App.ApplyTheme(theme, mode);

    public void ApplyLanguage(string? code) =>
        Application.Current.Dispatcher.BeginInvoke(() => App.ApplyLanguage(code));

    public void RunInstallerAndExit(string installer)
    {
        // Silent install over the running copy; the installer starts WinMedic again when it finishes.
        Process.Start(new ProcessStartInfo(installer, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS")
        {
            UseShellExecute = true,
        });
        Application.Current.Shutdown();
    }

    public bool RestartAsAdministrator(string? arguments = null)
    {
        var exe = Environment.ProcessPath;
        if (exe is null)
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe, arguments ?? string.Empty) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
            return true;
        }
        catch (Win32Exception)
        {
            return false; // the user declined the UAC prompt
        }
    }

    public void RestartExplorer()
    {
        foreach (var process in Process.GetProcessesByName("explorer"))
        {
            using (process)
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    // Already gone, or owned by another user.
                }
            }
        }

        // Windows normally restarts the shell by itself; start it if it did not come back.
        Thread.Sleep(1500);
        if (Process.GetProcessesByName("explorer").Length == 0)
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
            {
                UseShellExecute = true,
            });
        }
    }

    public void OpenStoreSearch(string query) =>
        Process.Start(new ProcessStartInfo("ms-windows-store://search/?query=" + Uri.EscapeDataString(query)) { UseShellExecute = true });

    public string? AskOpenPath(string filter)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter, CheckFileExists = true };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public void OpenSettings(string uri)
    {
        // Only Settings and Windows Security pages, never arbitrary protocols.
        if (uri.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) ||
            uri.StartsWith("windowsdefender://", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
    }

    public bool Confirm(string title, string message, string confirm)
    {
        // A themed dialog with a button that says what happens, instead of OK/Cancel.
        var window = new Window
        {
            Title = title,
            Owner = Application.Current.MainWindow,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            MaxWidth = 520,
        };
        window.SetResourceReference(FrameworkElement.StyleProperty, typeof(Window));
        var yes = new System.Windows.Controls.Button { Content = confirm, IsDefault = true, MinWidth = 120, Margin = new Thickness(0, 0, 8, 0) };
        yes.SetResourceReference(FrameworkElement.StyleProperty, "AccentButtonStyle");
        var no = new System.Windows.Controls.Button { Content = Text.Get("ui.common.cancel"), IsCancel = true, MinWidth = 100 };
        yes.Click += (_, _) => window.DialogResult = true;
        var text = new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 0, 0, 20) };
        text.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        var buttons = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(yes);
        buttons.Children.Add(no);
        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(text);
        panel.Children.Add(buttons);
        window.Content = panel;
        return window.ShowDialog() == true;
    }
}

/// <summary>Maps a status name to a colour from the Fluent theme ("Critical", "Warning", "Ok", "Applied"…).</summary>
public sealed class StatusBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        // A bool means "safe" (true, green) or "neutral" (false, grey).
        var status = value is bool b ? (b ? "Ok" : "Neutral") : value as string;
        var (key, fallback) = status switch
        {
            "Critical" => ("SystemFillColorCriticalBrush", "#C42B1C"),
            "Warning" or "Attention" or "Partial" => ("SystemFillColorCautionBrush", "#9D5D00"),
            "Info" => ("SystemFillColorAttentionBrush", "#005FB7"),
            "Pending" => ("AccentFillColorDefaultBrush", "#005FB7"),
            "Ok" or "Good" or "Applied" => ("SystemFillColorSuccessBrush", "#0F7B0F"),
            _ => ("TextFillColorTertiaryBrush", "#8A8A8A"),
        };
        return Application.Current.TryFindResource(key) as Brush
               ?? new SolidColorBrush((Color)ColorConverter.ConvertFromString(fallback));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>A 0–1 fraction as a star column width; ConverterParameter "rest" gives 1 − fraction.</summary>
public sealed class StarWidthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var f = value is double d ? Math.Clamp(d, 0, 1) : 0;
        if (parameter as string == "rest")
        {
            f = 1 - f;
        }

        return new GridLength(Math.Max(f, 0.0001), GridUnitType.Star);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visible when the value is true (or a non-empty string); ConverterParameter "invert" flips it.</summary>
public sealed class VisibleWhenConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var visible = value switch
        {
            bool b => b,
            string s => !string.IsNullOrWhiteSpace(s),
            int i => i > 0,
            null => false,
            _ => true,
        };
        if (parameter as string == "invert")
        {
            visible = !visible;
        }

        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
