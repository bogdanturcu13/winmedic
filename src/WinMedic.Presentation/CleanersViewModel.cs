using System.Collections.ObjectModel;
using System.Globalization;
using WinMedic.Core.Storage;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

public sealed record PreviewFileItem(string Name, string Folder, string SizeText, string FullPath);

/// <summary>One location: its size, whether it is safe to delete and, after the preview, what exactly would go.</summary>
public sealed class CleanerItem : ObservableObject
{
    private bool _isChecked;
    private bool _isOpen;
    private string _previewText = string.Empty;

    public CleanerItem(CleanerDefinition cleaner, long bytes, string? firstPath)
    {
        Cleaner = cleaner;
        Bytes = bytes;
        FirstPath = firstPath;
        _isChecked = cleaner.Deletable && bytes > 0;
    }

    public event EventHandler? CheckedChanged;

    public CleanerDefinition Cleaner { get; }

    public string Name => Cleaner.Name.ToString();

    public long Bytes { get; private set; }

    public string SizeText => Bytes == 0 ? Get("ui.cleaners.empty-size") : Loc.Size(Bytes);

    public string? Notes => Cleaner.Notes?.ToString();

    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    public bool Deletable => Cleaner.Deletable;

    public string SafetyText => Deletable ? Get("ui.cleaners.safe") : Get("ui.cleaners.keep");

    public string? FirstPath { get; }

    public bool CanCheck => Deletable && Bytes > 0;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value && CanCheck))
            {
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool IsOpen
    {
        get => _isOpen;
        set => SetProperty(ref _isOpen, value);
    }

    /// <summary>"1,204 files, 3.2 GB" once previewed.</summary>
    public string PreviewText
    {
        get => _previewText;
        private set => SetProperty(ref _previewText, value);
    }

    public ObservableCollection<PreviewFileItem> PreviewFiles { get; } = [];

    public bool HasPreview => PreviewFiles.Count > 0;

    internal void SetPreview(CleanPreview preview)
    {
        PreviewText = Get("ui.cleaners.preview-count", preview.Files.ToString("N0", CultureInfo.CurrentCulture), Loc.Size(preview.Bytes));
        DiagnosisViewModel.Replace(PreviewFiles, preview.Largest.Select(f => new PreviewFileItem(
            Path.GetFileName(f.Path), Path.GetDirectoryName(f.Path) ?? string.Empty, Loc.Size(f.Bytes), f.Path)));
        OnPropertyChanged(nameof(HasPreview));
    }
}

public sealed record CleanerGroup(string Title, string TotalText, IReadOnlyList<CleanerItem> Items);

/// <summary>Measures known caches and folders, shows exactly what would be deleted, and deletes what the user checks.</summary>
public sealed class CleanersViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private List<CleanerItem> _items = [];
    private ScreenState _state = ScreenState.Idle;
    private string _total = string.Empty;
    private string _resultText = string.Empty;
    private string _busyText = string.Empty;
    private bool _isCleaning;
    private bool _scheduled;
    private bool _scheduledLoaded;

    public CleanersViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        MeasureCommand = new AsyncRelayCommand(MeasureAsync);
        MeasureCommand.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsRunning));
        OpenCommand = new RelayCommand<CleanerItem>(i => _shell.OpenFolder(i.FirstPath!), i => i.FirstPath is not null);
        ShowFileCommand = new RelayCommand<PreviewFileItem>(f => _shell.OpenFolder(f.FullPath));
        ToggleCommand = new AsyncRelayCommand<CleanerItem>(TogglePreviewAsync);
        CleanCommand = new AsyncRelayCommand(_ => CleanAsync(), () => !_isCleaning && SelectedBytes > 0);
    }

    public AsyncRelayCommand MeasureCommand { get; }

    public AsyncRelayCommand CleanCommand { get; }

    public RelayCommand<CleanerItem> OpenCommand { get; }

    public RelayCommand<PreviewFileItem> ShowFileCommand { get; }

    public AsyncRelayCommand<CleanerItem> ToggleCommand { get; }

    public bool IsRunning => MeasureCommand.IsRunning || _isCleaning;

    public ScreenState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(HasResult));
                OnPropertyChanged(nameof(IsIdle));
            }
        }
    }

    public bool HasResult => State == ScreenState.Done;

    public bool IsIdle => State == ScreenState.Idle;

    public string Total
    {
        get => _total;
        private set => SetProperty(ref _total, value);
    }

    public string ResultText
    {
        get => _resultText;
        private set => SetProperty(ref _resultText, value);
    }

    public string BusyText
    {
        get => _busyText;
        private set => SetProperty(ref _busyText, value);
    }

    public long SelectedBytes => _items.Where(i => i.IsChecked).Sum(i => i.Bytes);

    public string CleanText => Get("ui.cleaners.clean", Loc.Size(SelectedBytes));

    /// <summary>Weekly cleanup through a scheduled task of the user.</summary>
    public bool ScheduledCleanup
    {
        get
        {
            if (!_scheduledLoaded)
            {
                _scheduledLoaded = true;
                try
                {
                    _scheduled = _engine.Scheduler.CleanupEnabled;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    _scheduled = false;
                }
            }

            return _scheduled;
        }

        set
        {
            try
            {
                _engine.Scheduler.SetCleanup(value);
                _scheduled = value;
                ResultText = value ? Get("ui.cleaners.scheduled-on") : Get("ui.cleaners.scheduled-off");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                ResultText = Get("ui.cleaners.scheduled-failed", ex.Message);
            }

            OnPropertyChanged();
        }
    }

    public ObservableCollection<CleanerGroup> Groups { get; } = [];

    private async Task MeasureAsync(CancellationToken ct)
    {
        State = ScreenState.Running;
        ResultText = string.Empty;
        var summary = await Task.Run(() =>
        {
            var (cleaners, _) = _engine.LoadCleaners();
            return _engine.MeasureCleaners(cleaners);
        }, ct).ConfigureAwait(true);
        Load(summary);
    }

    internal void Load(StorageSummary summary)
    {
        foreach (var old in _items)
        {
            old.CheckedChanged -= OnChecked;
        }

        _items = [.. summary.Items.Where(i => i.Bytes > 0).Select(i => new CleanerItem(i.Cleaner, i.Bytes, i.ExistingPaths.FirstOrDefault()))];
        foreach (var item in _items)
        {
            item.CheckedChanged += OnChecked;
        }

        Total = Get("ui.cleaners.total", Loc.Size(summary.DeletableBytes));
        DiagnosisViewModel.Replace(Groups, _items
            .GroupBy(i => i.Cleaner.Category)
            .OrderBy(g => g.Key)
            .Select(g => new CleanerGroup(
                Get("category." + g.Key.ToString().ToLowerInvariant()),
                Loc.Size(g.Sum(i => i.Bytes)),
                [.. g.OrderByDescending(i => i.Bytes)])));
        State = ScreenState.Done;
        OnChecked(null, EventArgs.Empty);
    }

    private void OnChecked(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(SelectedBytes));
        OnPropertyChanged(nameof(CleanText));
        CleanCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Opens a location and lists its largest files, exactly as the cleanup would see them.</summary>
    private async Task TogglePreviewAsync(CleanerItem item)
    {
        item.IsOpen = !item.IsOpen;
        if (item.IsOpen && item.Deletable && !item.HasPreview)
        {
            var preview = await Task.Run(() => _engine.PreviewCleanup([item.Cleaner], CancellationToken.None)).ConfigureAwait(true);
            if (preview.Count > 0)
            {
                item.SetPreview(preview[0]);
            }
        }
    }

    private async Task CleanAsync()
    {
        var selected = _items.Where(i => i.IsChecked).ToList();
        var size = Loc.Size(selected.Sum(i => i.Bytes));
        if (!_shell.Confirm(Get("ui.cleaners.confirm-title"), Get("ui.cleaners.confirm", selected.Count, size), Get("ui.cleaners.confirm-button")))
        {
            return;
        }

        _isCleaning = true;
        OnPropertyChanged(nameof(IsRunning));
        CleanCommand.RaiseCanExecuteChanged();
        var progress = new Progress<string>(name => BusyText = Get("ui.cleaners.cleaning", name));
        try
        {
            var result = await Task.Run(() => _engine.Clean(selected.Select(i => i.Cleaner), progress, CancellationToken.None)).ConfigureAwait(true);
            await MeasureCommand.ExecuteAsync().ConfigureAwait(true);
            ResultText = result.SkippedFiles == 0
                ? Get("ui.cleaners.cleaned", Loc.Size(result.FreedBytes), result.DeletedFiles.ToString("N0", CultureInfo.CurrentCulture))
                : Get("ui.cleaners.cleaned-skipped", Loc.Size(result.FreedBytes), result.DeletedFiles.ToString("N0", CultureInfo.CurrentCulture),
                    result.SkippedFiles.ToString("N0", CultureInfo.CurrentCulture));
        }
        finally
        {
            _isCleaning = false;
            BusyText = string.Empty;
            OnPropertyChanged(nameof(IsRunning));
            CleanCommand.RaiseCanExecuteChanged();
        }
    }
}
