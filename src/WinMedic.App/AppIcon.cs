using System.Collections.Concurrent;
using System.IO;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinMedic.Core.Programs;
using WinMedic.Windows;

namespace WinMedic.App;

/// <summary>
/// A program's icon, read from its file in the background. Until it is ready, or when there is none, shows the first
/// letter of the name, so every row keeps the same shape.
/// </summary>
public sealed class AppIcon : Border
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(IconLocation), typeof(AppIcon), new PropertyMetadata(null, (d, _) => ((AppIcon)d).Refresh()));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(AppIcon), new PropertyMetadata(string.Empty, (d, _) => ((AppIcon)d).Refresh()));

    private const int Size = 32;
    private readonly Image _image = new() { Width = Size, Height = Size, Stretch = Stretch.Uniform };
    private readonly TextBlock _letter = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        FontSize = 15,
        FontWeight = FontWeights.SemiBold,
    };

    public AppIcon()
    {
        Width = Size;
        Height = Size;
        CornerRadius = new CornerRadius(6);
        Focusable = false;
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        _letter.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var grid = new Grid();
        grid.Children.Add(_letter);
        grid.Children.Add(_image);
        Child = grid;
    }

    public IconLocation? Icon
    {
        get => (IconLocation?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    private void Refresh()
    {
        var label = Label?.Trim() ?? string.Empty;
        _letter.Text = label.Length > 0 ? char.ToUpper(label[0], System.Globalization.CultureInfo.CurrentCulture).ToString() : "?";
        _image.Source = null;
        ShowLetter(true);

        var icon = Icon;
        if (icon is null || !OperatingSystem.IsWindows())
        {
            return;
        }

        IconLoader.Get(icon, Size, source =>
        {
            if (Equals(Icon, icon) && source is not null)
            {
                _image.Source = source;
                ShowLetter(false);
            }
        }, Dispatcher);
    }

    private void ShowLetter(bool show)
    {
        _letter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            SetResourceReference(BackgroundProperty, "SubtleFillColorSecondaryBrush");
        }
        else
        {
            Background = Brushes.Transparent;
        }
    }
}

/// <summary>Reads icons one at a time on a background STA thread and keeps them for the rest of the session.</summary>
[SupportedOSPlatform("windows")]
internal static class IconLoader
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly BlockingCollection<Action> Work = [];
    private static readonly Lazy<Thread> Worker = new(() =>
    {
        var thread = new Thread(() =>
        {
            foreach (var job in Work.GetConsumingEnumerable())
            {
                job();
            }
        })
        {
            IsBackground = true,
            Name = "WinMedic icons",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread;
    });

    public static void Get(IconLocation icon, int size, Action<ImageSource?> done, System.Windows.Threading.Dispatcher dispatcher)
    {
        var key = $"{icon.Path}|{icon.Index}|{size}";
        if (Cache.TryGetValue(key, out var cached))
        {
            done(cached);
            return;
        }

        _ = Worker.Value;
        Work.Add(() =>
        {
            var source = Cache.GetOrAdd(key, _ => Read(icon, size));
            _ = dispatcher.InvokeAsync(() => done(source));
        });
    }

    private static ImageSource? Read(IconLocation icon, int size)
    {
        nint handle = 0;
        try
        {
            handle = ShellIcons.Load(icon.Path, icon.Index, size);
            if (handle == 0)
            {
                return null;
            }

            var source = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException or IOException or UnauthorizedAccessException
                                       or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
        finally
        {
            ShellIcons.Destroy(handle);
        }
    }
}
