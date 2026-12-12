using System.Collections.ObjectModel;
using System.Globalization;
using WinMedic.Core.Catalog;
using WinMedic.Core.Health;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

public sealed record ChangeLine(string Text);

/// <summary>
/// One setting on the page. The check box is what the user wants; <see cref="IsApplied"/> is how Windows is now.
/// The difference between the two is a pending change, applied with the rest when the user presses Apply.
/// </summary>
public sealed class TweakItem : ObservableObject
{
    private readonly bool _canRevert;
    private bool _isChecked;
    private bool _isDetailsOpen;

    public TweakItem(TweakDefinition definition, TweakState state, IReadOnlyList<PlannedChange> applyPlan,
        IReadOnlyList<PlannedChange> revertPlan, bool canRevert)
    {
        Definition = definition;
        IsApplied = state == TweakState.Applied;
        IsPartial = state == TweakState.Partial;
        _canRevert = canRevert;
        _isChecked = IsApplied;
        Changes = Lines(IsApplied ? revertPlan : applyPlan);
    }

    /// <summary>Raised when the check box changes, so the page can update the pending changes.</summary>
    public event EventHandler? CheckedChanged;

    public TweakDefinition Definition { get; }

    public string Id => Definition.Id;

    public string Title => Definition.Title.ToString();

    public string Description => Definition.Description.ToString();

    public bool IsApplied { get; }

    public bool IsPartial { get; }

    public bool IsRecommended => Definition.Recommended;

    public bool IsAdvanced => Definition.IsAdvanced;

    /// <summary>A removed app cannot be "unchecked" back: it is reinstalled from the Store.</summary>
    public bool CanToggle => !IsApplied || _canRevert;

    public bool ShowReinstall => IsApplied && Definition.Undo == "store";

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (!CanToggle && !value)
            {
                return;
            }

            if (SetProperty(ref _isChecked, value))
            {
                OnPropertyChanged(nameof(IsPending));
                OnPropertyChanged(nameof(WillApply));
                OnPropertyChanged(nameof(WillRevert));
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusKind));
                OnPropertyChanged(nameof(Tags));
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool WillApply => _isChecked && !IsApplied;

    public bool WillRevert => !_isChecked && IsApplied;

    public bool IsPending => WillApply || WillRevert;

    public string StatusText =>
        WillApply ? Get("ui.tweaks.state.will-apply")
        : WillRevert ? Get("ui.tweaks.state.will-revert")
        : IsApplied ? Get("ui.tweaks.state.active")
        : IsPartial ? Get("ui.tweaks.state.partial")
        : string.Empty;

    /// <summary>For the status colour: "Pending", "Applied", "Partial" or "None".</summary>
    public string StatusKind => IsPending ? "Pending" : IsApplied ? "Applied" : IsPartial ? "Partial" : "None";

    /// <summary>
    /// Short labels under the description: recommended, and what has to restart. Only useful before a change, so
    /// settings that are already active and untouched show none.
    /// </summary>
    public string Tags
    {
        get
        {
            if (IsApplied && !IsPending)
            {
                return string.Empty;
            }

            var tags = new List<string>();
            if (IsRecommended)
            {
                tags.Add(Get("ui.tweaks.recommended"));
            }

            if (Definition.Restart != "none")
            {
                tags.Add(Get("ui.tweaks.restart." + Definition.Restart));
            }

            return string.Join(" · ", tags);
        }
    }

    public bool IsDetailsOpen
    {
        get => _isDetailsOpen;
        set => SetProperty(ref _isDetailsOpen, value);
    }

    public string Facts
    {
        get
        {
            var facts = Get("ui.tweaks.facts", RiskText(Definition.Risk),
                Definition.Requires.Admin ? Get("ui.tweaks.admin") : Get("ui.tweaks.no-admin"),
                Definition.Documented ? Get("ui.tweaks.documented") : Get("ui.tweaks.community"));
            // Policies make Settings say "Some settings are managed by your organization"; say so before it surprises anyone.
            return IsPolicy ? facts + ". " + Get("ui.tweaks.policy-note") : facts;
        }
    }

    public bool IsPolicy => Definition.Apply.Any(a => a.Path?.Contains(@"\Policies\", StringComparison.OrdinalIgnoreCase) == true);

    public string Source => Definition.Source;

    public IReadOnlyList<ChangeLine> Changes { get; }

    /// <summary>Case and accent insensitive match on title and description.</summary>
    public bool Matches(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        var compare = CultureInfo.CurrentCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
            compare.IndexOf(Title, word, options) >= 0 || compare.IndexOf(Description, word, options) >= 0);
    }

    internal void Reset() => IsChecked = IsApplied;

    private static ChangeLine[] Lines(IReadOnlyList<PlannedChange> plan) =>
        plan.Count == 0
            ? [new ChangeLine(Get("cli.apply.not-yet"))]
            : [.. plan.Select(c => new ChangeLine(c.CurrentValue is null && c.NewValue is null
                ? c.Description
                : $"{c.Description}: {c.CurrentValue ?? Get("cli.plan.missing")} → {c.NewValue}"))];
}

public sealed record TweakGroup(string Title, string CountText, IReadOnlyList<TweakItem> Items);

/// <summary>A setting Windows undid after WinMedic applied it.</summary>
public sealed record DriftEntry(DriftItem Item)
{
    public string Title => Item.Tweak.Title.ToString();
}

/// <summary>A ready-made profile as shown in the profile menu.</summary>
public sealed record ProfileItem(TweakProfile Profile)
{
    public string Name => Profile.Name.ToString();

    public string Description => Profile.Description.ToString();
}

/// <summary>
/// The Windows settings page: check boxes grouped by topic, a search box, Essentials and Advanced, a "recommended"
/// preset, and one Apply for all pending changes (restore point first, everything recorded so it can be undone).
/// </summary>
public sealed class TweaksViewModel : ObservableObject
{
    /// <summary>Order of the groups on the page, from what most people want to the specialised.</summary>
    private static readonly string[] ModuleOrder =
        ["privacy", "start", "ai", "edge", "search", "explorer", "performance", "gaming", "power", "storage", "update", "network", "startup", "debloat"];

    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private List<TweakItem> _items = [];
    private Task? _firstLoad;
    private string? _preselect;
    private string _searchText = string.Empty;
    private bool _showAdvanced;
    private bool _isBusy;
    private string _busyText = string.Empty;
    private string _counts = string.Empty;
    private string _resultText = string.Empty;
    private string _loadError = string.Empty;
    private bool _showRestartExplorer;
    private bool _showApplyWithoutRestore;
    private bool _hasHistory;
    private string _profileText = string.Empty;

    public TweaksViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        ApplyCommand = new AsyncRelayCommand(_ => ApplyAsync(createRestorePoint: true), () => CanApply);
        ApplyWithoutRestoreCommand = new AsyncRelayCommand(_ => ApplyAsync(createRestorePoint: false), () => CanApply);
        UndoLastCommand = new AsyncRelayCommand(_ => UndoLastAsync(), () => _hasHistory && _shell.IsAdministrator && !_isBusy);
        DiscardCommand = new RelayCommand(Discard);
        SelectRecommendedCommand = new RelayCommand(SelectRecommended);
        RestartAsAdminCommand = new RelayCommand(() => _shell.RestartAsAdministrator(PendingArgument()));
        RestartExplorerCommand = new RelayCommand(() =>
        {
            _shell.RestartExplorer();
            ShowRestartExplorer = false;
        });
        OpenSourceCommand = new RelayCommand<TweakItem>(t => _shell.OpenUrl(t.Source));
        ReinstallCommand = new RelayCommand<TweakItem>(t => _shell.OpenStoreSearch(t.Definition.StoreQuery ?? t.Title));
        ToggleDetailsCommand = new RelayCommand<TweakItem>(t => t.IsDetailsOpen = !t.IsDetailsOpen);
        ReapplyDriftCommand = new AsyncRelayCommand(_ => ReapplyDriftAsync(), () => Drift.Count > 0 && _shell.IsAdministrator && !_isBusy);
        DismissDriftCommand = new RelayCommand(DismissDrift);
        UseProfileCommand = new RelayCommand<ProfileItem>(p => UseProfile(p.Profile.Tweaks, p.Name));
        ExportCommand = new RelayCommand(Export);
        ImportCommand = new RelayCommand(Import);
    }

    public AsyncRelayCommand ReapplyDriftCommand { get; }

    public RelayCommand DismissDriftCommand { get; }

    public RelayCommand<ProfileItem> UseProfileCommand { get; }

    public RelayCommand ExportCommand { get; }

    public RelayCommand ImportCommand { get; }

    /// <summary>Settings Windows undid (usually after a feature update).</summary>
    public ObservableCollection<DriftEntry> Drift { get; } = [];

    public bool HasDrift => Drift.Count > 0;

    public string DriftText => Drift.Count == 1 ? Get("ui.guard.title-one") : Get("ui.guard.title", Drift.Count);

    public string DriftList => string.Join(", ", Drift.Select(d => d.Title));

    public ObservableCollection<ProfileItem> Profiles { get; } = [];

    /// <summary>What the last profile, import or export did.</summary>
    public string ProfileText
    {
        get => _profileText;
        private set => SetProperty(ref _profileText, value);
    }

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand ApplyCommand { get; }

    public AsyncRelayCommand ApplyWithoutRestoreCommand { get; }

    public AsyncRelayCommand UndoLastCommand { get; }

    public RelayCommand DiscardCommand { get; }

    public RelayCommand SelectRecommendedCommand { get; }

    public RelayCommand RestartAsAdminCommand { get; }

    public RelayCommand RestartExplorerCommand { get; }

    public RelayCommand<TweakItem> OpenSourceCommand { get; }

    public RelayCommand<TweakItem> ReinstallCommand { get; }

    public RelayCommand<TweakItem> ToggleDetailsCommand { get; }

    public ObservableCollection<TweakGroup> Groups { get; } = [];

    public ObservableCollection<string> Errors { get; } = [];

    public ObservableCollection<string> ResultErrors { get; } = [];

    public IReadOnlyList<TweakItem> Items => _items;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                Rebuild();
            }
        }
    }

    public bool ShowAdvanced
    {
        get => _showAdvanced;
        set
        {
            if (SetProperty(ref _showAdvanced, value))
            {
                OnPropertyChanged(nameof(ShowEssentials));
                Rebuild();
            }
        }
    }

    /// <summary>The other half of the Essentials / Advanced switch (two radio buttons).</summary>
    public bool ShowEssentials
    {
        get => !_showAdvanced;
        set
        {
            if (value)
            {
                ShowAdvanced = false;
            }
        }
    }

    public bool ShowAdvancedNote => _showAdvanced && string.IsNullOrWhiteSpace(_searchText);

    public string NoResultsText => Groups.Count == 0 && !string.IsNullOrWhiteSpace(_searchText) && _items.Count > 0
        ? Get("ui.tweaks.no-results", _searchText.Trim())
        : string.Empty;

    public string Counts
    {
        get => _counts;
        private set => SetProperty(ref _counts, value);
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

    public string LoadError
    {
        get => _loadError;
        private set => SetProperty(ref _loadError, value);
    }

    public bool ShowRestartExplorer
    {
        get => _showRestartExplorer;
        private set => SetProperty(ref _showRestartExplorer, value);
    }

    public bool ShowApplyWithoutRestore
    {
        get => _showApplyWithoutRestore;
        private set => SetProperty(ref _showApplyWithoutRestore, value);
    }

    public int PendingCount => _items.Count(i => i.IsPending);

    public bool HasPending => PendingCount > 0;

    public string PendingText => PendingCount == 1 ? Get("ui.tweaks.pending-one") : Get("ui.tweaks.pending", PendingCount);

    public string PendingDetail
    {
        get
        {
            var advanced = _items.Count(i => i.IsPending && i.IsAdvanced);
            var note = Get("ui.tweaks.pending-note");
            return advanced > 0 ? note + " " + Get("ui.tweaks.pending-advanced", advanced) : note;
        }
    }

    /// <summary>Applying needs administrator rights: the restore point and most settings require them.</summary>
    public bool NeedsAdmin => !_shell.IsAdministrator;

    public bool CanApply => HasPending && _shell.IsAdministrator && !_isBusy;

    /// <summary>Loads once, the first time the page is shown.</summary>
    public Task EnsureLoadedAsync() => _firstLoad ??= RefreshCommand.ExecuteAsync();

    /// <summary>
    /// Checks the boxes passed on the command line after restarting as administrator, so the user does not have to
    /// choose again. Format: "+id" to apply, "-id" to undo, separated by commas.
    /// </summary>
    public void Preselect(string? spec)
    {
        _preselect = spec;
        if (_items.Count > 0)
        {
            ApplyPreselection();
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        BusyText = Get("ui.tweaks.loading");
        IsBusy = true;
        try
        {
            var loaded = await Task.Run(() => Load(), ct).ConfigureAwait(true);
            foreach (var old in _items)
            {
                old.CheckedChanged -= OnItemChanged;
            }

            _items = loaded.Items;
            foreach (var item in _items)
            {
                item.CheckedChanged += OnItemChanged;
            }

            _hasHistory = loaded.HasHistory;
            DiagnosisViewModel.Replace(Drift, loaded.Drift.Select(d => new DriftEntry(d)));
            OnPropertyChanged(nameof(HasDrift));
            OnPropertyChanged(nameof(DriftText));
            OnPropertyChanged(nameof(DriftList));
            if (Profiles.Count == 0)
            {
                DiagnosisViewModel.Replace(Profiles, loaded.Profiles.Select(p => new ProfileItem(p)));
            }

            LoadError = string.Empty;
            DiagnosisViewModel.Replace(Errors, loaded.Errors);
            ApplyPreselection();
            Rebuild();
            UpdatePending();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LoadError = Get("ui.tweaks.load-failed", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private sealed record Loaded(List<TweakItem> Items, IReadOnlyList<string> Errors, bool HasHistory, IReadOnlyList<DriftItem> Drift, IReadOnlyList<TweakProfile> Profiles);

    private Loaded Load()
    {
        var load = _engine.LoadTweaks();
        var history = _engine.TweakHistory.Load();
        var engine = _engine.CreateTweakEngine();
        var settings = _engine.Settings.Load();
        var catalog = load.Tweaks.ToDictionary(t => t.Id);
        var drift = TweakGuard.FindDrift(history, catalog, engine, settings.GuardDismissed);
        var (profiles, profileErrors) = _engine.LoadProfiles(catalog.Keys);
        var build = _engine.OsBuild;
        var items = new List<TweakItem>();
        foreach (var t in load.Tweaks)
        {
            if (t.Requires.MinBuild is int min && build < min)
            {
                continue;
            }

            var snapshot = TweakBatch.LastSnapshot(history, t.Id);
            var touchedByUs = history.Any(b => b.Entries.Any(e => e.TweakId == t.Id));
            if (!engine.IsAvailable(t) && !touchedByUs)
            {
                continue;
            }

            items.Add(new TweakItem(t, engine.Detect(t), engine.Plan(t), engine.PlanRevert(t),
                TweakEngine.CanRevert(t, snapshot is not null)));
        }

        return new Loaded(items, [.. load.Errors, .. profileErrors], history.Count > 0, drift, profiles);
    }

    private void ApplyPreselection()
    {
        if (string.IsNullOrWhiteSpace(_preselect))
        {
            return;
        }

        foreach (var part in _preselect.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var item = _items.FirstOrDefault(i => i.Id == part[1..]);
            if (item is not null && part[0] is '+' or '-')
            {
                item.IsChecked = part[0] == '+';
            }
        }

        _preselect = null;
    }

    private string? PendingArgument()
    {
        var pending = _items.Where(i => i.IsPending).Select(i => (i.WillApply ? "+" : "-") + i.Id).ToList();
        return pending.Count == 0 ? null : "--tweaks=" + string.Join(',', pending);
    }

    private void Rebuild()
    {
        var searching = !string.IsNullOrWhiteSpace(_searchText);
        var visible = _items
            .Where(i => searching ? i.Matches(_searchText) : i.IsAdvanced == _showAdvanced)
            .ToList();

        DiagnosisViewModel.Replace(Groups, visible
            .GroupBy(i => i.Definition.Module)
            .OrderBy(g => Array.IndexOf(ModuleOrder, g.Key) is var n && n < 0 ? int.MaxValue : n)
            .Select(g =>
            {
                var list = g.OrderBy(i => i.IsRecommended ? 0 : 1).ThenBy(i => i.Title, StringComparer.CurrentCulture).ToList();
                return new TweakGroup(Get("module." + g.Key), Get("ui.tweaks.group-count", list.Count(i => i.IsApplied), list.Count), list);
            }));
        Counts = Get("ui.tweaks.counts", _items.Count(i => i.IsApplied), _items.Count);
        OnPropertyChanged(nameof(NoResultsText));
        OnPropertyChanged(nameof(ShowAdvancedNote));
    }

    private void OnItemChanged(object? sender, EventArgs e) => UpdatePending();

    private void UpdatePending()
    {
        OnPropertyChanged(nameof(PendingCount));
        OnPropertyChanged(nameof(HasPending));
        OnPropertyChanged(nameof(PendingText));
        OnPropertyChanged(nameof(PendingDetail));
        OnPropertyChanged(nameof(NeedsAdmin));
        RaiseCommands();
    }

    private void RaiseCommands()
    {
        OnPropertyChanged(nameof(CanApply));
        ApplyCommand.RaiseCanExecuteChanged();
        ApplyWithoutRestoreCommand.RaiseCanExecuteChanged();
        UndoLastCommand.RaiseCanExecuteChanged();
        ReapplyDriftCommand.RaiseCanExecuteChanged();
    }

    private void Discard()
    {
        foreach (var item in _items)
        {
            item.Reset();
        }
    }

    /// <summary>Adds the recommended settings of the Essentials tab; never unchecks anything.</summary>
    private void SelectRecommended()
    {
        foreach (var item in _items.Where(i => i.IsRecommended && !i.IsAdvanced))
        {
            item.IsChecked = true;
        }
    }

    private async Task ApplyAsync(bool createRestorePoint)
    {
        var apply = _items.Where(i => i.WillApply).Select(i => i.Definition).ToList();
        var revert = _items.Where(i => i.WillRevert).Select(i => i.Definition).ToList();
        if (apply.Count + revert.Count == 0)
        {
            return;
        }

        ClearResult();
        IsBusy = true;
        BusyText = Get("ui.tweaks.step.restore");
        var progress = new Progress<string>(step => BusyText = step);
        BatchResult result;
        try
        {
            result = await Task.Run(() =>
            {
                MeasureBefore();
                var engine = _engine.CreateTweakEngine();
                return _engine.CreateTweakBatch(engine).Run(apply, revert, createRestorePoint, progress);
            }).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            IsBusy = false;
            ResultText = ex.Message;
            return;
        }

        IsBusy = false;
        if (result.Aborted)
        {
            ResultText = Get("ui.tweaks.restore-failed", result.RestorePointError ?? string.Empty);
            ShowApplyWithoutRestore = true;
            return;
        }

        await RefreshCommand.ExecuteAsync().ConfigureAwait(true);
        ShowResult(result);
    }

    private async Task UndoLastAsync()
    {
        ClearResult();
        IsBusy = true;
        var progress = new Progress<string>(step => BusyText = step);
        BatchResult result;
        try
        {
            result = await Task.Run(() =>
            {
                var catalog = _engine.LoadTweaks().Tweaks.ToDictionary(t => t.Id);
                var engine = _engine.CreateTweakEngine();
                return _engine.CreateTweakBatch(engine).UndoLast(catalog, progress);
            }).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            IsBusy = false;
            ResultText = ex.Message;
            return;
        }

        IsBusy = false;
        await RefreshCommand.ExecuteAsync().ConfigureAwait(true);
        if (result.Outcomes.Count == 0)
        {
            ResultText = Get("ui.tweaks.nothing-to-undo");
            return;
        }

        ShowResult(result);
    }

    private void ClearResult()
    {
        ResultText = string.Empty;
        ResultErrors.Clear();
        ShowRestartExplorer = false;
        ShowApplyWithoutRestore = false;
    }

    private void ShowResult(BatchResult result)
    {
        var parts = new List<string>();
        if (result.Succeeded > 0)
        {
            parts.Add(result.Succeeded == 1 ? Get("ui.tweaks.result.ok-one") : Get("ui.tweaks.result.ok", result.Succeeded));
            var restarts = result.Outcomes.Where(o => o.Success)
                .Select(o => _items.FirstOrDefault(i => i.Id == o.TweakId)?.Definition.Restart ?? "none")
                .ToHashSet();
            foreach (var r in new[] { "explorer", "signout", "reboot" }.Where(restarts.Contains))
            {
                parts.Add(Get("ui.tweaks.result." + r));
            }
        }

        if (result.Failed > 0)
        {
            parts.Add(result.Failed == 1 ? Get("ui.tweaks.result.failed-one") : Get("ui.tweaks.result.failed", result.Failed));
            var titles = _engine.LoadTweaks().Tweaks.ToDictionary(t => t.Id, t => t.Title.ToString());
            DiagnosisViewModel.Replace(ResultErrors, result.Outcomes.Where(o => !o.Success)
                .Select(o => $"{titles.GetValueOrDefault(o.TweakId, o.TweakId)}: {o.Error}"));
        }

        ResultText = string.Join(" ", parts);
        // Explorer restarts are offered for any batch that needs one, even when signing out is also needed.
        ShowRestartExplorer = result.Succeeded > 0 && NeedsExplorer(result);
    }

    private bool NeedsExplorer(BatchResult result) =>
        result.Outcomes.Where(o => o.Success)
            .Select(o => _items.FirstOrDefault(i => i.Id == o.TweakId)?.Definition.Restart)
            .Any(r => r == "explorer");

    /// <summary>
    /// Opens the page with a profile already checked (from the first-steps panel). Profiles add settings; they never
    /// uncheck anything.
    /// </summary>
    public async Task UseProfileAsync(string profileId)
    {
        await EnsureLoadedAsync().ConfigureAwait(true);
        var profile = Profiles.FirstOrDefault(p => p.Profile.Id == profileId);
        if (profile is not null)
        {
            UseProfile(profile.Profile.Tweaks, profile.Name);
        }
    }

    private void UseProfile(IEnumerable<string> ids, string name)
    {
        var wanted = ids.ToHashSet(StringComparer.Ordinal);
        var marked = 0;
        var advanced = 0;
        foreach (var item in _items.Where(i => wanted.Contains(i.Id) && !i.IsApplied && !i.IsChecked))
        {
            item.IsChecked = true;
            marked++;
            if (item.IsAdvanced)
            {
                advanced++;
            }
        }

        var already = _items.Count(i => wanted.Contains(i.Id) && i.IsApplied);
        ProfileText = marked == 0
            ? Get("ui.profiles.nothing", name)
            : advanced > 0
                ? Get("ui.profiles.marked-advanced", marked, name, advanced)
                : Get("ui.profiles.marked", marked, name);
        if (already > 0)
        {
            ProfileText += " " + Get("ui.profiles.already", already);
        }
    }

    /// <summary>Saves the settings that are applied or checked, to load them on another PC or after reinstalling.</summary>
    private void Export()
    {
        var path = _shell.AskSavePath("winmedic-profile.json", Get("ui.profiles.filter"));
        if (path is null)
        {
            return;
        }

        var ids = _items.Where(i => i.IsChecked).Select(i => i.Id).ToList();
        try
        {
            File.WriteAllText(path, ProfileCatalog.Export(ids, Environment.MachineName));
            ProfileText = Get("ui.profiles.exported", ids.Count, Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ProfileText = Get("ui.profiles.export-failed", ex.Message);
        }
    }

    private void Import()
    {
        var path = _shell.AskOpenPath(Get("ui.profiles.filter"));
        if (path is null)
        {
            return;
        }

        try
        {
            var import = ProfileCatalog.Import(File.ReadAllText(path), _engine.LoadTweaks().Tweaks.Select(t => t.Id).ToHashSet());
            UseProfile(import.Known, Path.GetFileNameWithoutExtension(path));
            if (import.Unknown.Count > 0)
            {
                ProfileText += " " + Get("ui.profiles.unknown", import.Unknown.Count);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ProfileText = Get("ui.profiles.import-failed", ex.Message);
        }
    }

    /// <summary>Applies again the settings Windows undid, with a restore point first.</summary>
    private async Task ReapplyDriftAsync()
    {
        var apply = Drift.Select(d => d.Item.Tweak).ToList();
        ClearResult();
        IsBusy = true;
        var progress = new Progress<string>(step => BusyText = step);
        BatchResult result;
        try
        {
            result = await Task.Run(() =>
            {
                var engine = _engine.CreateTweakEngine();
                return _engine.CreateTweakBatch(engine).Run(apply, [], createRestorePoint: true, progress);
            }).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            IsBusy = false;
            ResultText = ex.Message;
            return;
        }

        IsBusy = false;
        if (result.Aborted)
        {
            ResultText = Get("ui.tweaks.restore-failed", result.RestorePointError ?? string.Empty);
            return;
        }

        await RefreshCommand.ExecuteAsync().ConfigureAwait(true);
        ShowResult(result);
    }

    /// <summary>"Leave as it is": these warnings are not shown again, until the setting is applied again.</summary>
    private void DismissDrift()
    {
        var settings = _engine.Settings.Load();
        settings.GuardDismissed = [.. settings.GuardDismissed.Union(Drift.Select(d => d.Item.DismissKey))];
        _engine.Settings.Save(settings);
        Drift.Clear();
        OnPropertyChanged(nameof(HasDrift));
        RaiseCommands();
    }

    /// <summary>A measurement before the changes, to compare after restarting. Never stops the apply.</summary>
    private void MeasureBefore()
    {
        try
        {
            if (!_engine.Settings.Load().MeasureBeforeApply)
            {
                return;
            }

            var measurement = _engine.Measurements.Measure(SystemLabels.BeforeChanges);
            _engine.MeasurementHistory.Save([.. _engine.MeasurementHistory.Load(), measurement]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A failed measurement only means there is nothing to compare later.
        }
    }
}

/// <summary>Labels of measurements, stored in the file and translated when shown.</summary>
public static class SystemLabels
{
    public const string BeforeChanges = "before-changes";
    public const string Manual = "manual";
}
