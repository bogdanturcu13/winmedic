using System.Collections.ObjectModel;
using System.Globalization;
using WinMedic.Core.Storage;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

public sealed record FolderItem(string Name, string FullPath, long Bytes, double Fraction, bool CanOpen)
{
    public string SizeText => Loc.Size(Bytes);
}

public sealed record LargeFileItem(string Name, string Folder, string SizeText, string Date, string FullPath);

/// <summary>Large files with the same name and size in several folders: often a second copy of a download or a backup.</summary>
public sealed record DuplicateItem(string Name, string SizeText, string CopiesText, IReadOnlyList<string> Paths, long Wasted);

/// <summary>Folder map of a drive with drill-down. Read-only.</summary>
public sealed class DiskViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private readonly Dictionary<string, List<FolderSize>> _children = new(StringComparer.OrdinalIgnoreCase);
    private ScanResult? _scan;
    private string? _selectedDrive;
    private int _depth = QuickDepth;

    /// <summary>Folder levels measured by the quick analysis.</summary>
    public const int QuickDepth = 5;

    /// <summary>The full analysis keeps every folder level.</summary>
    public const int FullDepth = int.MaxValue;
    private string _progressText = string.Empty;
    private string _currentPath = string.Empty;
    private string _summary = string.Empty;
    private string _engineNote = string.Empty;
    private ScreenState _state = ScreenState.Idle;

    public DiskViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        Drives = [.. engine.FixedDrives()];
        _selectedDrive = Drives.FirstOrDefault(d => d.StartsWith(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:", StringComparison.OrdinalIgnoreCase))
                         ?? Drives.FirstOrDefault();
        ScanCommand = new AsyncRelayCommand(ScanAsync, () => SelectedDrive is not null);
        ScanCommand.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsRunning));
        CancelCommand = new RelayCommand(ScanCommand.Cancel);
        QuickScanCommand = new RelayCommand(() => Start(QuickDepth), () => ScanCommand.CanExecute(null));
        FullScanCommand = new RelayCommand(() => Start(FullDepth), () => ScanCommand.CanExecute(null));
        ScanCommand.CanExecuteChanged += (_, _) =>
        {
            QuickScanCommand.RaiseCanExecuteChanged();
            FullScanCommand.RaiseCanExecuteChanged();
        };
        UpCommand = new RelayCommand(GoUp, () => CanGoUp);
        OpenCommand = new RelayCommand<FolderItem>(Open, f => f.CanOpen);
        ShowInExplorerCommand = new RelayCommand<FolderItem>(f => _shell.OpenFolder(f.FullPath));
        ShowFileCommand = new RelayCommand<LargeFileItem>(f => _shell.OpenFolder(f.FullPath));
        ShowPathCommand = new RelayCommand<string>(_shell.OpenFolder);
        ExportCommand = new RelayCommand(Export, () => _scan is not null);
    }

    public RelayCommand<string> ShowPathCommand { get; }

    public RelayCommand ExportCommand { get; }

    public ObservableCollection<DuplicateItem> Duplicates { get; } = [];

    public bool HasDuplicates => Duplicates.Count > 0;

    public string DuplicatesText => Duplicates.Count == 0 ? string.Empty
        : Get("ui.disk.duplicates-total", Loc.Size(Duplicates.Sum(d => d.Wasted)));

    private string _exportText = string.Empty;

    public string ExportText
    {
        get => _exportText;
        private set => SetProperty(ref _exportText, value);
    }

    /// <summary>Saves every measured folder and large file as CSV (opens in Excel), sizes in bytes.</summary>
    private void Export()
    {
        if (_scan is null)
        {
            return;
        }

        var path = _shell.AskSavePath($"winmedic-disk-{DateTime.Now:yyyyMMdd-HHmm}.csv", Get("ui.disk.csv-filter"));
        if (path is null)
        {
            return;
        }

        try
        {
            var lines = new List<string> { "type,path,bytes,modified" };
            lines.AddRange(_scan.Folders.Select(f => $"folder,{Csv(f.Path)},{f.Bytes.ToString(CultureInfo.InvariantCulture)},"));
            lines.AddRange(_scan.LargeFiles.Select(f => $"file,{Csv(f.Path)},{f.Bytes.ToString(CultureInfo.InvariantCulture)},{f.LastWrite.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}"));
            File.WriteAllLines(path, lines, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            ExportText = Get("ui.disk.exported", Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ExportText = ex.Message;
        }
    }

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private void FindDuplicates(ScanResult scan)
    {
        DiagnosisViewModel.Replace(Duplicates, scan.LargeFiles
            .GroupBy(f => (Name: Path.GetFileName(f.Path).ToUpperInvariant(), f.Bytes))
            .Where(g => g.Count() > 1)
            .Select(g => new DuplicateItem(
                Path.GetFileName(g.First().Path), Loc.Size(g.Key.Bytes), Get("ui.disk.copies", g.Count()),
                [.. g.Select(f => f.Path)], g.Key.Bytes * (g.Count() - 1)))
            .OrderByDescending(d => d.Wasted)
            .Take(20));
        OnPropertyChanged(nameof(HasDuplicates));
        OnPropertyChanged(nameof(DuplicatesText));
    }

    public IReadOnlyList<string> Drives { get; }

    /// <summary>Measures the first five folder levels: fast, enough for most drives.</summary>
    public RelayCommand QuickScanCommand { get; }

    /// <summary>Measures every folder level, so any folder can be opened. Slower.</summary>
    public RelayCommand FullScanCommand { get; }

    private void Start(int depth)
    {
        Depth = depth;
        ScanCommand.Execute(null);
    }

    public AsyncRelayCommand ScanCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand UpCommand { get; }

    public RelayCommand<FolderItem> OpenCommand { get; }

    public RelayCommand<FolderItem> ShowInExplorerCommand { get; }

    public RelayCommand<LargeFileItem> ShowFileCommand { get; }

    public bool IsRunning => ScanCommand.IsRunning;

    public string? SelectedDrive
    {
        get => _selectedDrive;
        set
        {
            if (SetProperty(ref _selectedDrive, value))
            {
                ScanCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>How many folder levels the next analysis keeps (quick or full).</summary>
    public int Depth
    {
        get => _depth;
        set => SetProperty(ref _depth, value);
    }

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

    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    public string CurrentPath
    {
        get => _currentPath;
        private set
        {
            if (SetProperty(ref _currentPath, value))
            {
                OnPropertyChanged(nameof(CanGoUp));
                UpCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool CanGoUp => _scan is not null && !Same(CurrentPath, _scan.Root);

    public string Summary
    {
        get => _summary;
        private set => SetProperty(ref _summary, value);
    }

    /// <summary>Which scan engine was used, and how to get the fast one when it was not.</summary>
    public string EngineNote
    {
        get => _engineNote;
        private set => SetProperty(ref _engineNote, value);
    }

    public ObservableCollection<FolderItem> Folders { get; } = [];

    public ObservableCollection<LargeFileItem> LargeFiles { get; } = [];

    private async Task ScanAsync(CancellationToken ct)
    {
        var root = SelectedDrive!;
        var depth = Depth;
        State = ScreenState.Running;
        ProgressText = Get("ui.disk.scanning", root);
        var progress = new Progress<long>(n => ProgressText = Get("ui.disk.progress", n.ToString("N0", CultureInfo.CurrentCulture)));
        try
        {
            var scan = await Task.Run(() => _engine.ScanFolder(root, depth, progress, ct), ct).ConfigureAwait(true);
            Load(scan);
        }
        catch (OperationCanceledException)
        {
            State = _scan is null ? ScreenState.Idle : ScreenState.Done;
            throw;
        }
    }

    internal void Load(ScanResult scan)
    {
        _scan = scan;
        _children.Clear();
        foreach (var f in scan.Folders)
        {
            var parent = Normalize(Path.GetDirectoryName(f.Path) ?? scan.Root);
            if (!_children.TryGetValue(parent, out var list))
            {
                _children[parent] = list = [];
            }

            list.Add(f);
        }

        Summary = Get("ui.disk.summary", Loc.Size(scan.TotalBytes), scan.Files.ToString("N0", CultureInfo.CurrentCulture),
            scan.Elapsed.TotalSeconds.ToString("0", CultureInfo.CurrentCulture));
        if (scan.DeniedDirectories > 0)
        {
            Summary += Get("ui.disk.denied", scan.DeniedDirectories.ToString("N0", CultureInfo.CurrentCulture));
        }
        EngineNote = Get(scan.Engine == "mft" ? "cli.disk.engine-mft" : "cli.disk.engine-walk");
        DiagnosisViewModel.Replace(LargeFiles, scan.LargeFiles.Take(25).Select(l => new LargeFileItem(
            Path.GetFileName(l.Path), Path.GetDirectoryName(l.Path) ?? string.Empty, Loc.Size(l.Bytes), l.LastWrite.ToString("d", CultureInfo.CurrentCulture), l.Path)));
        FindDuplicates(scan);
        ExportCommand.RaiseCanExecuteChanged();
        Show(scan.Root);
        State = ScreenState.Done;
    }

    private void Show(string path)
    {
        CurrentPath = path;
        var items = _children.TryGetValue(Normalize(path), out var list) ? list : [];
        var largest = items.Count > 0 ? items.Max(i => i.Bytes) : 1;
        DiagnosisViewModel.Replace(Folders, items
            .OrderByDescending(i => i.Bytes)
            .Take(200)
            .Select(i => new FolderItem(
                Path.GetFileName(i.Path),
                i.Path,
                i.Bytes,
                largest > 0 ? (double)i.Bytes / largest : 0,
                _children.ContainsKey(Normalize(i.Path)))));
    }

    private void Open(FolderItem folder) => Show(folder.FullPath);

    private void GoUp()
    {
        if (_scan is null || !CanGoUp)
        {
            return;
        }

        var parent = Path.GetDirectoryName(Normalize(CurrentPath));
        Show(parent is null || parent.Length < Normalize(_scan.Root).Length ? _scan.Root : parent);
    }

    private static string Normalize(string path) =>
        path.Length > 3 ? path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : path;

    private static bool Same(string a, string b) => string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);
}
