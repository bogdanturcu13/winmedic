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

public sealed class UpgradeItem(AvailableUpgrade upgrade) : ObservableObject
{
    private bool _isChecked = true;

    public AvailableUpgrade Upgrade { get; } = upgrade;

    public string Name => Upgrade.Name;

    public string Versions => $"{Upgrade.Version} → {Upgrade.Available}";

    public bool IsChecked
    {
        get => _isChecked;
        set => SetProperty(ref _isChecked, value);
    }
}

public sealed record InstalledItem(InstalledProgram Program)
{
    public string Name => Program.Name;

    public string Details => string.Join("  ·  ", new[]
    {
        Program.Publisher,
        Program.Version,
        Program.Bytes > 0 ? Loc.Size(Program.Bytes) : null,
        Program.InstalledOn?.ToString("d", CultureInfo.CurrentCulture),
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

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

    public string Details => string.Join("  ·  ", new[] { Entry.Publisher, Get("startup.location." + Entry.Location.ToString().ToLowerInvariant()) }
        .Where(s => !string.IsNullOrWhiteSpace(s)));

    public string Advice => Entry.Advice switch
    {
        StartupAdvice.Keep => Get("ui.startup.keep"),
        StartupAdvice.SafeToDisable => Get("ui.startup.safe"),
        _ => string.Empty,
    };

    public string AdviceKind => Entry.Advice == StartupAdvice.Keep ? "Warning" : "Ok";

    public string Command => Entry.Command;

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
    private InstalledItem? _lastUninstalled;

    public ProgramsViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        LoadCommand = new AsyncRelayCommand(LoadAsync);
        InstallCommand = new AsyncRelayCommand(_ => InstallAsync(), () => !_isBusy && WinGetAvailable && _apps.Any(a => a.IsChecked));
        CheckUpgradesCommand = new AsyncRelayCommand(CheckUpgradesAsync, () => !_isBusy && WinGetAvailable);
        UpgradeSelectedCommand = new AsyncRelayCommand(_ => UpgradeAsync(Upgrades.Where(u => u.IsChecked).ToList()), () => !_isBusy && Upgrades.Any(u => u.IsChecked));
        UninstallCommand = new AsyncRelayCommand<InstalledItem>(UninstallAsync, p => !_isBusy && p.Program.CanUninstall);
        FindLeftoversCommand = new RelayCommand(FindLeftovers);
        RecycleLeftoverCommand = new RelayCommand<string>(RecycleLeftover);
        RefreshStartupCommand = new AsyncRelayCommand(LoadStartupAsync);
        RestartAsAdminCommand = new RelayCommand(() => _shell.RestartAsAdministrator("--page=programs"));
    }

    public AsyncRelayCommand LoadCommand { get; }

    public AsyncRelayCommand InstallCommand { get; }

    public AsyncRelayCommand CheckUpgradesCommand { get; }

    public AsyncRelayCommand UpgradeSelectedCommand { get; }

    public AsyncRelayCommand<InstalledItem> UninstallCommand { get; }

    public RelayCommand FindLeftoversCommand { get; }

    public RelayCommand<string> RecycleLeftoverCommand { get; }

    public AsyncRelayCommand RefreshStartupCommand { get; }

    public RelayCommand RestartAsAdminCommand { get; }

    /// <summary>0 install, 1 updates, 2 installed, 3 startup.</summary>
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

    public string LeftoversTitle => _lastUninstalled is null ? string.Empty : Get("ui.programs.leftovers-title", _lastUninstalled.Name);

    public bool ShowFindLeftovers => _lastUninstalled is not null;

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

            _apps = [.. apps.Select(a => new AppItem(a, installedIds.Contains(a.Id)))];
            foreach (var a in _apps)
            {
                a.CheckedChanged += OnAppChecked;
            }

            RebuildApps();
            _installed = [.. (await Task.Run(programs.ListInstalled, ct).ConfigureAwait(true)).Select(p => new InstalledItem(p))];
            RebuildInstalled();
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
            DiagnosisViewModel.Replace(Upgrades, upgrades.Select(u => new UpgradeItem(u)));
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

    private async Task UninstallAsync(InstalledItem item)
    {
        if (!_shell.Confirm(Get("ui.programs.uninstall-title"), Get("ui.programs.uninstall-confirm", item.Name), Get("ui.programs.uninstall")))
        {
            return;
        }

        ResultText = string.Empty;
        Leftovers.Clear();
        IsBusy = true;
        BusyText = Get("ui.programs.uninstalling", item.Name);
        try
        {
            await _engine.Programs.UninstallAsync(item.Program, CancellationToken.None).ConfigureAwait(true);
            _lastUninstalled = item;
            ResultText = Get("ui.programs.uninstall-started", item.Name);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ResultText = Get("ui.programs.uninstall-failed", item.Name, ex.Message);
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(ShowFindLeftovers));
            OnPropertyChanged(nameof(HasLeftovers));
        }
    }

    /// <summary>
    /// After the program's own uninstaller has finished. Uninstallers often hand over to a second process and return
    /// at once, so this is a separate step the user starts.
    /// </summary>
    private void FindLeftovers()
    {
        if (_lastUninstalled is null)
        {
            return;
        }

        var programs = _engine.Programs;
        _installed = [.. programs.ListInstalled().Select(p => new InstalledItem(p))];
        RebuildInstalled();
        if (_installed.Any(p => p.Program.Key == _lastUninstalled.Program.Key))
        {
            ResultText = Get("ui.programs.still-installed", _lastUninstalled.Name);
            return;
        }

        DiagnosisViewModel.Replace(Leftovers, programs.FindLeftovers(_lastUninstalled.Program));
        ResultText = Leftovers.Count == 0 ? Get("ui.programs.no-leftovers", _lastUninstalled.Name) : string.Empty;
        OnPropertyChanged(nameof(HasLeftovers));
        OnPropertyChanged(nameof(LeftoversTitle));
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
    }
}
