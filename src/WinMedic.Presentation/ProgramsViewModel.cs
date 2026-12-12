using System.Collections.ObjectModel;
using System.Globalization;
using WinMedic.Core.Programs;
using WinMedic.Core.Startup;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

/// <summary>An app of the install catalog with a check box.</summary>
public sealed class AppItem(AppDefinition app, bool installed) : ObservableObject
{
    private bool _isChecked;
    private bool _installed = installed;

    public event EventHandler? CheckedChanged;

    public AppDefinition App { get; } = app;

    public string Name => App.Name;

    /// <summary>The icon of the installed copy, when there is one; otherwise the view shows the first letter.</summary>
    public IconLocation? Icon { get; set; }

    public string Description => App.Description.ToString();

    public bool IsInstalled
    {
        get => _installed;
        set
        {
            if (SetProperty(ref _installed, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(CanCheck));
                if (value)
                {
                    IsChecked = false;
                }
            }
        }
    }

    public bool CanCheck => !IsInstalled;

    public string StatusText => IsInstalled ? Get("ui.programs.installed") : string.Empty;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value && !IsInstalled))
            {
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool Matches(string query) =>
        Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        Description.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        App.Id.Contains(query, StringComparison.OrdinalIgnoreCase);
}

public sealed record AppGroup(string Title, IReadOnlyList<AppItem> Items);

public sealed class UpgradeItem(AvailableUpgrade upgrade, IconLocation? icon = null) : ObservableObject
{
    private bool _isChecked = true;

    public AvailableUpgrade Upgrade { get; } = upgrade;

    public string Name => Upgrade.Name;

    public IconLocation? Icon { get; } = icon;

    public string Versions => $"{Upgrade.Version} → {Upgrade.Available}";

    public bool IsChecked
    {
        get => _isChecked;
        set => SetProperty(ref _isChecked, value);
    }
}

public enum UninstallState
{
    None,
    Queued,
    Running,
    Done,
    Failed,
}

/// <summary>An installed program with a check box for the uninstall queue.</summary>
public sealed class InstalledItem(InstalledProgram program) : ObservableObject
{
    private bool _isChecked;
    private UninstallState _state;

    public event EventHandler? CheckedChanged;

    public InstalledProgram Program { get; } = program;

    public string Name => Program.Name;

    public IconLocation? Icon { get; } = AppIcons.Parse(program.DisplayIcon);

    /// <summary>Version and size only: enough to tell two copies apart.</summary>
    public string Details => string.Join("  ·  ", new[]
    {
        Program.Version,
        Program.Bytes > 0 ? Loc.Size(Program.Bytes) : null,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public bool CanCheck => Program.CanUninstall && State is UninstallState.None or UninstallState.Failed;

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

    public UninstallState State
    {
        get => _state;
        internal set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusKind));
                OnPropertyChanged(nameof(CanCheck));
                if (!CanCheck)
                {
                    IsChecked = false;
                }
            }
        }
    }

    public string StatusText => State switch
    {
        UninstallState.Queued => Get("ui.programs.state-queued"),
        UninstallState.Running => Get("ui.programs.state-running"),
        UninstallState.Done => Get("ui.programs.state-done"),
        UninstallState.Failed => Get("ui.programs.state-failed"),
        _ => string.Empty,
    };

    public string StatusKind => State switch
    {
        UninstallState.Done => "Ok",
        UninstallState.Failed => "Warning",
        _ => "Info",
    };

    public bool Matches(string query) =>
        Program.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        (Program.Publisher?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false);
}

/// <summary>A program that starts with Windows, with an on/off switch.</summary>
public sealed class StartupRow : ObservableObject
{
    private readonly Action<StartupRow, bool> _toggle;
    private bool _enabled;

    public StartupRow(StartupEntry entry, Action<StartupRow, bool> toggle)
    {
        Entry = entry;
        _enabled = entry.Enabled;
        _toggle = toggle;
    }

    public StartupEntry Entry { get; private set; }

    public string Name => Entry.Name;

    /// <summary>The name without ".lnk" for shortcuts in a Startup folder.</summary>
    public string DisplayName => Entry.Location is StartupLocation.UserFolder or StartupLocation.CommonFolder
        ? Path.GetFileNameWithoutExtension(Entry.Name)
        : Entry.Name;

    public IconLocation? Icon => Entry.FilePath is { Length: > 0 } f ? new IconLocation(f, 0) : null;

    /// <summary>Only the publisher; the file path stays in the tooltip.</summary>
    public string Details => Entry.Publisher ?? string.Empty;

    public string Advice => Entry.Advice switch
    {
        StartupAdvice.Keep => Get("ui.startup.keep"),
        StartupAdvice.SafeToDisable => Get("ui.startup.safe"),
        _ => string.Empty,
    };

    public string AdviceKind => Entry.Advice == StartupAdvice.Keep ? "Warning" : "Ok";

    public string Command => Entry.Command;

    /// <summary>Where the entry is and what it runs, for the tooltip.</summary>
    public string Tooltip => Get("startup.location." + Entry.Location.ToString().ToLowerInvariant()) + "\n" + Entry.Command;

    public bool IsEnabled
    {
        get => _enabled;
        set
        {
            if (_enabled != value)
            {
                _toggle(this, value);
            }
        }
    }

    /// <summary>Called after the change was written, or to put the switch back when it failed.</summary>
    internal void Set(bool enabled)
    {
        _enabled = enabled;
        Entry = Entry with { Enabled = enabled };
        OnPropertyChanged(nameof(IsEnabled));
    }
}

/// <summary>Install, update and uninstall programs, and choose what starts with Windows.</summary>
public sealed class ProgramsViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private List<AppItem> _apps = [];
    private List<InstalledItem> _installed = [];
    private Task? _firstLoad;
    private string _appSearch = string.Empty;
    private string _installedSearch = string.Empty;
    private string _busyText = string.Empty;
    private string _resultText = string.Empty;
    private string _upgradesText = string.Empty;
    private string _startupText = string.Empty;
    private bool _isBusy;
    private bool _upgradesLoaded;
    private int _tab;
    private readonly Queue<InstalledItem> _queue = new();
    private readonly List<InstalledItem> _uninstalled = [];
    private Task? _queueTask;

    public ProgramsViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        LoadCommand = new AsyncRelayCommand(LoadAsync);
        InstallCommand = new AsyncRelayCommand(_ => InstallAsync(), () => !_isBusy && WinGetAvailable && _apps.Any(a => a.IsChecked));
        CheckUpgradesCommand = new AsyncRelayCommand(CheckUpgradesAsync, () => !_isBusy && WinGetAvailable);
        UpgradeSelectedCommand = new AsyncRelayCommand(_ => UpgradeAsync(Upgrades.Where(u => u.IsChecked).ToList()), () => !_isBusy && Upgrades.Any(u => u.IsChecked));
        UninstallCommand = new AsyncRelayCommand<InstalledItem>(i => EnqueueAsync([i]), i => i.CanCheck && (!_isBusy || QueueRunning));
        UninstallSelectedCommand = new RelayCommand(() => _ = UninstallSelectedAsync(), () => CheckedInstalled > 0 && (!_isBusy || QueueRunning));
        FindLeftoversCommand = new RelayCommand(FindLeftovers);
        RecycleLeftoverCommand = new RelayCommand<string>(RecycleLeftover);
        RefreshStartupCommand = new AsyncRelayCommand(LoadStartupAsync);
        RestartAsAdminCommand = new RelayCommand(() => _shell.RestartAsAdministrator("--page=programs"));
    }

    public AsyncRelayCommand LoadCommand { get; }

    public AsyncRelayCommand InstallCommand { get; }

    public AsyncRelayCommand CheckUpgradesCommand { get; }

    public AsyncRelayCommand UpgradeSelectedCommand { get; }

    /// <summary>Puts one program in the uninstall queue.</summary>
    public AsyncRelayCommand<InstalledItem> UninstallCommand { get; }

    /// <summary>Puts every checked program in the uninstall queue; works while the queue is running too.</summary>
    public RelayCommand UninstallSelectedCommand { get; }

    private bool QueueRunning => _queueTask is { IsCompleted: false };

    public int CheckedInstalled => _installed.Count(p => p.IsChecked);

    public string UninstallSelectedText => CheckedInstalled == 0
        ? Get("ui.programs.uninstall")
        : Get("ui.programs.uninstall-n", CheckedInstalled);

    public RelayCommand FindLeftoversCommand { get; }

    public RelayCommand<string> RecycleLeftoverCommand { get; }

    public AsyncRelayCommand RefreshStartupCommand { get; }

    public RelayCommand RestartAsAdminCommand { get; }

    /// <summary>0 uninstall, 1 updates, 2 startup, 3 install.</summary>
    public int Tab
    {
        get => _tab;
        set
        {
            if (SetProperty(ref _tab, value) && value == 1 && !_upgradesLoaded && _firstLoad?.IsCompleted == true)
            {
                _ = CheckUpgradesCommand.ExecuteAsync();
            }
        }
    }

    public bool WinGetAvailable { get; private set; }

    public bool IsAdmin => _shell.IsAdministrator;

    public ObservableCollection<AppGroup> AppGroups { get; } = [];

    public ObservableCollection<UpgradeItem> Upgrades { get; } = [];

    public ObservableCollection<InstalledItem> Installed { get; } = [];

    public ObservableCollection<StartupRow> Startup { get; } = [];

    public ObservableCollection<string> Leftovers { get; } = [];

    public ObservableCollection<string> Log { get; } = [];

    public string AppSearch
    {
        get => _appSearch;
        set
        {
            if (SetProperty(ref _appSearch, value))
            {
                RebuildApps();
            }
        }
    }

    public string InstalledSearch
    {
        get => _installedSearch;
        set
        {
            if (SetProperty(ref _installedSearch, value))
            {
                RebuildInstalled();
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                RaiseCommands();
            }
        }
    }

    public bool IsIdle => !_isBusy;

    public string BusyText
    {
        get => _busyText;
        private set => SetProperty(ref _busyText, value);
    }

    public string ResultText
    {
        get => _resultText;
        private set => SetProperty(ref _resultText, value);
    }

    public string UpgradesText
    {
        get => _upgradesText;
        private set => SetProperty(ref _upgradesText, value);
    }

    public string StartupText
    {
        get => _startupText;
        private set => SetProperty(ref _startupText, value);
    }

    public int CheckedApps => _apps.Count(a => a.IsChecked);

    public string InstallText => CheckedApps == 1 ? Get("ui.programs.install-one") : Get("ui.programs.install", CheckedApps);

    public bool HasLeftovers => Leftovers.Count > 0;

    public string LeftoversTitle => Get("ui.programs.leftovers-title");

    public bool ShowFindLeftovers => (_uninstalled.Count > 0 && !QueueRunning) || HasLeftovers;

    public int UpgradeCount => Upgrades.Count;

    /// <summary>Loads once, the first time the page is shown.</summary>
    public Task EnsureLoadedAsync() => _firstLoad ??= LoadCommand.ExecuteAsync();

    /// <summary>Shows a tab at once; the updates tab looks for updates as soon as the page has loaded.</summary>
    public async Task OpenTabAsync(int tab)
    {
        Tab = tab;
        await EnsureLoadedAsync().ConfigureAwait(true);
        if (Tab == 1 && !_upgradesLoaded)
        {
            await CheckUpgradesCommand.ExecuteAsync().ConfigureAwait(true);
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        IsBusy = true;
        BusyText = Get("ui.programs.loading");
        try
        {
            var programs = _engine.Programs;
            WinGetAvailable = programs.WinGetAvailable;
            OnPropertyChanged(nameof(WinGetAvailable));
            var (apps, _) = _engine.LoadApps();
            var installedIds = WinGetAvailable
                ? await programs.InstalledIdsAsync(ct).ConfigureAwait(true)
                : new HashSet<string>();
            foreach (var old in _apps)
            {
                old.CheckedChanged -= OnAppChecked;
            }

            var installedPrograms = await Task.Run(programs.ListInstalled, ct).ConfigureAwait(true);
            _apps = [.. apps.Select(a => new AppItem(a, installedIds.Contains(a.Id)))];
            foreach (var a in _apps)
            {
                a.CheckedChanged += OnAppChecked;
                if (a.IsInstalled)
                {
                    a.Icon = AppIcons.Parse(AppIcons.MatchByName(installedPrograms, a.Name)?.DisplayIcon);
                }
            }

            RebuildApps();
            SetInstalled(installedPrograms);
            await LoadStartupAsync(ct).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }

        // The updates tab was opened while the page was still loading.
        if (Tab == 1 && !_upgradesLoaded)
        {
            _ = CheckUpgradesCommand.ExecuteAsync();
        }
    }

    private void OnAppChecked(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CheckedApps));
        OnPropertyChanged(nameof(InstallText));
        InstallCommand.RaiseCanExecuteChanged();
    }

    private void RebuildApps()
    {
        var q = _appSearch.Trim();
        DiagnosisViewModel.Replace(AppGroups, _apps
            .Where(a => q.Length == 0 || a.Matches(q))
            .GroupBy(a => a.App.Category)
            .OrderBy(g => AppCatalog.Categories.ToList().IndexOf(g.Key))
            .Select(g => new AppGroup(Get("apps.category." + g.Key), [.. g.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)])));
    }

    private void RebuildInstalled()
    {
        var q = _installedSearch.Trim();
        DiagnosisViewModel.Replace(Installed, _installed.Where(p => q.Length == 0 || p.Matches(q)));
    }

    private async Task InstallAsync()
    {
        var selected = _apps.Where(a => a.IsChecked).ToList();
        ResultText = string.Empty;
        Log.Clear();
        IsBusy = true;
        var ok = 0;
        var failed = new List<string>();
        try
        {
            foreach (var app in selected)
            {
                BusyText = Get("ui.programs.installing", app.Name, selected.IndexOf(app) + 1, selected.Count);
                var code = await _engine.Programs.InstallAsync(app.App.Id, upgrade: false, new Progress<string>(AddLog), CancellationToken.None)
                    .ConfigureAwait(true);
                if (code == 0)
                {
                    ok++;
                    app.IsInstalled = true;
                }
                else
                {
                    failed.Add(app.Name);
                }
            }
        }
        finally
        {
            IsBusy = false;
        }

        ResultText = Summary(ok, failed);
    }

    private async Task CheckUpgradesAsync(CancellationToken ct)
    {
        IsBusy = true;
        BusyText = Get("ui.programs.checking");
        try
        {
            var upgrades = await _engine.Programs.UpgradesAsync(ct).ConfigureAwait(true);
            var installed = _installed.Select(i => i.Program).ToList();
            DiagnosisViewModel.Replace(Upgrades, upgrades.Select(u => new UpgradeItem(u, AppIcons.Parse(AppIcons.MatchByName(installed, u.Name)?.DisplayIcon))));
            foreach (var u in Upgrades)
            {
                u.PropertyChanged += (_, _) => UpgradeSelectedCommand.RaiseCanExecuteChanged();
            }

            _upgradesLoaded = true;
            UpgradesText = Upgrades.Count switch
            {
                0 => Get("ui.programs.up-to-date"),
                1 => Get("ui.programs.upgrades-one"),
                _ => Get("ui.programs.upgrades", Upgrades.Count),
            };
            OnPropertyChanged(nameof(UpgradeCount));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task UpgradeAsync(List<UpgradeItem> items)
    {
        ResultText = string.Empty;
        Log.Clear();
        IsBusy = true;
        var ok = 0;
        var failed = new List<string>();
        try
        {
            foreach (var item in items)
            {
                BusyText = Get("ui.programs.updating", item.Name, items.IndexOf(item) + 1, items.Count);
                var code = await _engine.Programs.InstallAsync(item.Upgrade.Id, upgrade: true, new Progress<string>(AddLog), CancellationToken.None)
                    .ConfigureAwait(true);
                if (code == 0)
                {
                    ok++;
                    Upgrades.Remove(item);
                }
                else
                {
                    failed.Add(item.Name);
                }
            }
        }
        finally
        {
            IsBusy = false;
        }

        OnPropertyChanged(nameof(UpgradeCount));
        UpgradesText = Upgrades.Count == 0 ? Get("ui.programs.up-to-date") : Get("ui.programs.upgrades", Upgrades.Count);
        ResultText = Summary(ok, failed);
    }

    /// <summary>Replaces the installed list, keeping the queue state of programs still listed.</summary>
    private void SetInstalled(IReadOnlyList<InstalledProgram> programs)
    {
        var old = _installed.GroupBy(i => i.Program.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var item in _installed)
        {
            item.CheckedChanged -= OnInstalledChecked;
        }

        _installed = [.. programs.Select(p => old.TryGetValue(p.Key, out var kept) && kept.State != UninstallState.Done ? kept : new InstalledItem(p))];
        foreach (var item in _installed)
        {
            item.CheckedChanged += OnInstalledChecked;
        }

        RebuildInstalled();
        OnInstalledChecked(null, EventArgs.Empty);
    }

    private void OnInstalledChecked(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CheckedInstalled));
        OnPropertyChanged(nameof(UninstallSelectedText));
        UninstallSelectedCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Queues the checked programs. Returns when the whole queue has finished.</summary>
    public Task UninstallSelectedAsync() => EnqueueAsync([.. _installed.Where(p => p.IsChecked)]);

    /// <summary>
    /// Asks once for the whole group, then runs each program's own uninstaller, one after another. Programs added while the
    /// queue runs wait their turn.
    /// </summary>
    private async Task EnqueueAsync(IReadOnlyList<InstalledItem> items)
    {
        items = [.. items.Where(i => i.CanCheck)];
        if (items.Count == 0)
        {
            return;
        }

        var names = items.Count <= 8
            ? string.Join("\n", items.Select(i => "•  " + i.Name))
            : string.Join("\n", items.Take(7).Select(i => "•  " + i.Name)) + "\n" + Get("ui.programs.and-more", items.Count - 7);
        if (!_shell.Confirm(Get("ui.programs.uninstall-title"), Get("ui.programs.uninstall-confirm", names), Get("ui.programs.uninstall")))
        {
            return;
        }

        foreach (var item in items)
        {
            item.State = UninstallState.Queued;
            _queue.Enqueue(item);
        }

        ResultText = string.Empty;
        Leftovers.Clear();
        OnPropertyChanged(nameof(HasLeftovers));
        if (!QueueRunning)
        {
            _queueTask = RunQueueAsync();
        }

        RaiseCommands();
        await _queueTask!.ConfigureAwait(true);
    }

    private async Task RunQueueAsync()
    {
        IsBusy = true;
        var ok = 0;
        var failed = new List<string>();
        try
        {
            while (_queue.TryDequeue(out var item))
            {
                item.State = UninstallState.Running;
                BusyText = _queue.Count == 0
                    ? Get("ui.programs.uninstalling", item.Name)
                    : Get("ui.programs.uninstalling-queue", item.Name, _queue.Count);
                try
                {
                    var code = await _engine.Programs.UninstallAsync(item.Program, CancellationToken.None).ConfigureAwait(true);
                    var stillThere = _engine.Programs.ListInstalled().Any(p => p.Key == item.Program.Key);

                    // Many uninstallers hand over to a second process and return at once; only a non-zero code with the program
                    // still listed counts as a failure.
                    if (code != 0 && stillThere)
                    {
                        item.State = UninstallState.Failed;
                        failed.Add(item.Name);
                    }
                    else
                    {
                        item.State = UninstallState.Done;
                        _uninstalled.Add(item);
                        ok++;
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    item.State = UninstallState.Failed;
                    failed.Add($"{item.Name} ({ex.Message})");
                }
            }
        }
        finally
        {
            IsBusy = false;
        }

        ResultText = failed.Count == 0
            ? Get("ui.programs.uninstall-done", ok)
            : Get("ui.programs.uninstall-done-failed", ok, string.Join(", ", failed));
        OnPropertyChanged(nameof(ShowFindLeftovers));
        OnPropertyChanged(nameof(HasLeftovers));
    }

    /// <summary>
    /// After the uninstallers have finished. Uninstallers often hand over to a second process and return at once, so this is
    /// a separate step the user starts.
    /// </summary>
    private void FindLeftovers()
    {
        if (_uninstalled.Count == 0)
        {
            return;
        }

        var programs = _engine.Programs;
        var listed = programs.ListInstalled();
        SetInstalled(listed);
        var keys = listed.Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var still = _uninstalled.Where(u => keys.Contains(u.Program.Key)).ToList();
        var gone = _uninstalled.Where(u => !keys.Contains(u.Program.Key)).ToList();
        DiagnosisViewModel.Replace(Leftovers, gone.SelectMany(u => programs.FindLeftovers(u.Program)).Distinct(StringComparer.OrdinalIgnoreCase));
        _uninstalled.RemoveAll(gone.Contains);
        ResultText = still.Count > 0
            ? Get("ui.programs.still-installed", string.Join(", ", still.Select(u => u.Name)))
            : Leftovers.Count == 0 ? Get("ui.programs.no-leftovers") : string.Empty;
        OnPropertyChanged(nameof(HasLeftovers));
        OnPropertyChanged(nameof(LeftoversTitle));
        OnPropertyChanged(nameof(ShowFindLeftovers));
    }

    private void RecycleLeftover(string path)
    {
        if (!_shell.Confirm(Get("ui.programs.recycle-title"), Get("ui.programs.recycle-confirm", path), Get("ui.programs.recycle")))
        {
            return;
        }

        try
        {
            _engine.Programs.RecycleFolder(path);
            Leftovers.Remove(path);
            ResultText = Get("ui.programs.recycled", path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            ResultText = Get("ui.programs.recycle-failed", ex.Message);
        }

        OnPropertyChanged(nameof(HasLeftovers));
        OnPropertyChanged(nameof(ShowFindLeftovers));
    }

    private async Task LoadStartupAsync(CancellationToken ct)
    {
        var entries = await Task.Run(() => _engine.Startup.List(), ct).ConfigureAwait(true);
        DiagnosisViewModel.Replace(Startup, entries.Select(e => new StartupRow(e, Toggle)));
        UpdateStartupText();
    }

    private void Toggle(StartupRow item, bool enabled)
    {
        if (item.Entry.NeedsAdmin && !_shell.IsAdministrator)
        {
            item.Set(item.Entry.Enabled);
            StartupText = Get("ui.startup.needs-admin", item.Name);
            return;
        }

        try
        {
            _engine.Startup.SetEnabled(item.Entry, enabled);
            item.Set(enabled);
            UpdateStartupText();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            item.Set(item.Entry.Enabled);
            StartupText = Get("ui.startup.failed", item.Name, ex.Message);
        }
    }

    private void UpdateStartupText() =>
        StartupText = Get("ui.startup.count", Startup.Count(s => s.IsEnabled), Startup.Count);

    private void AddLog(string line)
    {
        Log.Add(line);
        while (Log.Count > 200)
        {
            Log.RemoveAt(0);
        }
    }

    private static string Summary(int ok, List<string> failed) =>
        failed.Count == 0 ? Get("ui.programs.done", ok) : Get("ui.programs.done-failed", ok, string.Join(", ", failed));

    private void RaiseCommands()
    {
        InstallCommand.RaiseCanExecuteChanged();
        CheckUpgradesCommand.RaiseCanExecuteChanged();
        UpgradeSelectedCommand.RaiseCanExecuteChanged();
        UninstallCommand.RaiseCanExecuteChanged();
        UninstallSelectedCommand.RaiseCanExecuteChanged();
    }
}
