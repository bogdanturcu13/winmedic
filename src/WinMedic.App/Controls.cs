using System.Collections;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using WinMedic.Core.Storage;
using WinMedic.Presentation;

namespace WinMedic.App;

/// <summary>
/// Folders drawn as blocks whose area is their size (squarified treemap). Clicking a block opens that folder, like
/// the list below it, which stays the keyboard and screen reader way to do the same.
/// </summary>
public sealed class TreemapView : FrameworkElement
{
    public static readonly DependencyProperty FoldersProperty = DependencyProperty.Register(
        nameof(Folders), typeof(IEnumerable), typeof(TreemapView), new FrameworkPropertyMetadata(null, OnFoldersChanged));

    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(
        nameof(OpenCommand), typeof(ICommand), typeof(TreemapView));

    private const int MaxBlocks = 60;
    private readonly List<(Rect Rect, FolderItem Folder)> _blocks = [];

    public TreemapView()
    {
        ClipToBounds = true;
        ToolTipService.SetInitialShowDelay(this, 200);
        ToolTip = string.Empty;
    }

    public IEnumerable? Folders
    {
        get => (IEnumerable?)GetValue(FoldersProperty);
        set => SetValue(FoldersProperty, value);
    }

    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    private static void OnFoldersChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (TreemapView)d;
        if (e.OldValue is INotifyCollectionChanged oldList)
        {
            oldList.CollectionChanged -= view.OnCollectionChanged;
        }

        if (e.NewValue is INotifyCollectionChanged newList)
        {
            newList.CollectionChanged += view.OnCollectionChanged;
        }

        view.InvalidateVisual();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext drawingContext)
    {
        _blocks.Clear();
        var folders = Folders?.OfType<FolderItem>().Where(f => f.Bytes > 0).Take(MaxBlocks).ToList() ?? [];
        var width = ActualWidth;
        var height = ActualHeight;
        if (folders.Count == 0 || width < 10 || height < 10)
        {
            return;
        }

        var accent = (Application.Current.TryFindResource("AccentFillColorDefaultBrush") as SolidColorBrush)?.Color ?? Color.FromRgb(0, 95, 183);
        var text = Application.Current.TryFindResource("TextOnAccentFillColorPrimaryBrush") as Brush ?? Brushes.White;
        var gap = Application.Current.TryFindResource("SolidBackgroundFillColorBaseBrush") as Brush ?? Brushes.White;
        var pen = new Pen(gap, 2);
        var rects = Treemap.Layout([.. folders.Select(f => f.Bytes)], width, height);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        for (var i = 0; i < folders.Count; i++)
        {
            var r = rects[i];
            var rect = new Rect(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height));
            if (rect.Width < 1 || rect.Height < 1)
            {
                continue;
            }

            // Larger folders get a stronger tint, so the order reads without a legend.
            var strength = 1.0 - (0.55 * i / Math.Max(1, folders.Count - 1));
            var fill = new SolidColorBrush(Color.FromArgb((byte)(255 * strength), accent.R, accent.G, accent.B));
            fill.Freeze();
            drawingContext.DrawRoundedRectangle(fill, pen, rect, 3, 3);
            _blocks.Add((rect, folders[i]));

            if (rect.Width > 70 && rect.Height > 34)
            {
                var label = new FormattedText(folders[i].Name + "\n" + folders[i].SizeText, CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, typeface, 12, text, dpi)
                {
                    MaxTextWidth = rect.Width - 12,
                    MaxTextHeight = rect.Height - 8,
                    Trimming = TextTrimming.CharacterEllipsis,
                };
                drawingContext.DrawText(label, new Point(rect.X + 6, rect.Y + 5));
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var block = Hit(e.GetPosition(this));
        ToolTip = block is null ? null : $"{block.FullPath}\n{block.SizeText}";
        Cursor = block is not null && OpenCommand?.CanExecute(block) == true ? Cursors.Hand : null;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        var block = Hit(e.GetPosition(this));
        if (block is not null && OpenCommand?.CanExecute(block) == true)
        {
            OpenCommand.Execute(block);
        }
    }

    private FolderItem? Hit(Point p) => _blocks.FirstOrDefault(b => b.Rect.Contains(p)).Folder;
}

/// <summary>Keeps a ScrollViewer at the bottom while new lines arrive (repair output).</summary>
public static class AutoScroll
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(AutoScroll), new PropertyMetadata(false, OnChanged));

    public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);

    public static void SetEnabled(DependencyObject d, bool value) => d.SetValue(EnabledProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer viewer && e.NewValue is true)
        {
            viewer.ScrollChanged += (_, args) =>
            {
                if (args.ExtentHeightChange > 0)
                {
                    viewer.ScrollToEnd();
                }
            };
        }
    }
}

/// <summary>true → false.</summary>
public sealed class NotConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}
