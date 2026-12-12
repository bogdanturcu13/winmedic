using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using WinMedic.Core.Catalog;
using WinMedic.Core.Health;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

/// <summary>One line of the home page: how something is now and the one action that helps.</summary>
public sealed class HomeRow(string glyph, string title, string action, ICommand command) : ObservableObject
{
    private string _detail = Get("ui.home.checking");
    private string _kind = "Neutral";
    private string _actionText = action;
    private bool _showAction;

    public string Glyph { get; } = glyph;

    public string Title { get; } = title;

    public string ActionText
    {
        get => _actionText;
        set => SetProperty(ref _actionText, value);
    }

    public ICommand Command { get; internal set; } = command;

    public string Detail
    {
        get => _detail;
        set => SetProperty(ref _detail, value);
    }

    /// <summary>"Ok", "Warning", "Critical" or "Neutral" (status colour).</summary>
    public string Kind
    {
        get => _kind;
        set => SetProperty(ref _kind, value);
    }

    public bool ShowAction
    {
        get => _showAction;
        set => SetProperty(ref _showAction, value);
    }

    internal void Set(string detail, string kind, bool showAction)
    {
        Detail = detail;
        Kind = kind;
        ShowAction = showAction;
    }
}

public sealed record MetricRow(string Name, string Before, string After, string Difference, string Kind);

/// <summary>Home page: first steps, the state of the PC in a few lines, and before/after measurements.</summary>
public sealed class HomeViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private readonly Action<string> _navigate;
    private readonly Func<string, Task> _openProfile;
    private bool _showFirstSteps;
    private ProfileItem? _selectedProfile;
    private string _comparisonTitle = string.Empty;
    private string _measureHint = string.Empty;
    private bool _loaded;

    public HomeViewModel(IWinMedicEngine engine, IShell shell, Action<string> navigate, Func<string, Task> openProfile)
    {
        _engine = engine;
        _shell = shell;
        _navigate = navigate;
        _openProfile = openProfile;
        Guard = new HomeRow("", Get("ui.home.guard"), Get("ui.home.review"), new RelayCommand(() => _navigate("tweaks")));
        Space = new HomeRow("", Get("ui.home.space"), Get("ui.home.clean"), new RelayCommand(() => _navigate("cleaners")));
        Startup = new HomeRow("", Get("ui.home.startup"), Get("ui.home.review"), new RelayCommand(() => _navigate("programs:2")));
        // Looking for updates contacts WinGet's servers, so it only happens when the user presses the button.
        Updates = new HomeRow("\uE895", Get("ui.home.updates"), Get("ui.home.check"), new RelayCommand(() => { }));
        Updates.Command = new AsyncRelayCommand(_ => UpdatesActionAsync());
        Security = new HomeRow("", Get("ui.home.security"), Get("ui.home.see"), new RelayCommand(() => _navigate("security")));
        Rows = [Guard, Updates, Space, Startup, Security];

        DiagnoseCommand = new RelayCommand(() => _navigate("diagnosis"));
        StartProfileCommand = new AsyncRelayCommand(StartProfileAsync, () => _selectedProfile is not null);
        SkipFirstStepsCommand = new RelayCommand(() => FinishFirstSteps());
        MeasureCommand = new AsyncRelayCommand(MeasureAsync);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        _showFirstSteps = !engine.Settings.Load().FirstRunDone;
    }

    public HomeRow Guard { get; }

    public HomeRow Space { get; }

    public HomeRow Startup { get; }

    public HomeRow Updates { get; }

    public HomeRow Security { get; }

    public IReadOnlyList<HomeRow> Rows { get; }

    public RelayCommand DiagnoseCommand { get; }

    public AsyncRelayCommand StartProfileCommand { get; }

    public RelayCommand SkipFirstStepsCommand { get; }

    public AsyncRelayCommand MeasureCommand { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public ObservableCollection<ProfileItem> Profiles { get; } = [];

    public ObservableCollection<MetricRow> Metrics { get; } = [];

    public bool ShowFirstSteps
    {
        get => _showFirstSteps;
        private set => SetProperty(ref _showFirstSteps, value);
    }

    public ProfileItem? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (SetProperty(ref _selectedProfile, value))
            {
                StartProfileCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string ComparisonTitle
    {
        get => _comparisonTitle;
        private set => SetProperty(ref _comparisonTitle, value);
    }

    public string MeasureHint
    {
        get => _measureHint;
        private set => SetProperty(ref _measureHint, value);
    }

    public bool HasMetrics => Metrics.Count > 0;

    /// <summary>Loads once, the first time the page is shown.</summary>
    public Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            return Task.CompletedTask;
        }

        _loaded = true;
        return RefreshCommand.ExecuteAsync();
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        if (ShowFirstSteps && Profiles.Count == 0)
        {
            var ids = _engine.LoadTweaks().Tweaks.Select(t => t.Id).ToHashSet();
            DiagnosisViewModel.Replace(Profiles, _engine.LoadProfiles(ids).Profiles.Select(p => new ProfileItem(p)));
            SelectedProfile = Profiles.FirstOrDefault();
        }

        LoadComparison();

        // Each line fills in on its own; the slow ones (WinGet, measuring folders) do not hold up the rest.
        await Task.WhenAll(
            Fill(Updates, UpdatesNotChecked),
            Fill(Guard, CheckGuard),
            Fill(Startup, CheckStartup),
            Fill(Security, CheckSecurity),
            Fill(Space, CheckSpace)).ConfigureAwait(true);
    }

    private bool _updatesChecked;

    private async Task UpdatesActionAsync()
    {
        if (_updatesChecked)
        {
            _navigate("programs:1");
            return;
        }

        Updates.Set(Get("ui.home.checking"), "Neutral", false);
        await Fill(Updates, CheckUpdates).ConfigureAwait(true);
        _updatesChecked = true;
        Updates.ActionText = Get("ui.home.update");
    }

    private static async Task Fill(HomeRow row, Func<(string, string, bool)> check)
    {
        try
        {
            var (detail, kind, action) = await Task.Run(check).ConfigureAwait(true);
            row.Set(detail, kind, action);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            row.Set(Get("ui.home.unavailable"), "Neutral", false);
        }
    }

    private static async Task Fill(HomeRow row, Func<Task<(string, string, bool)>> check)
    {
        try
        {
            var (detail, kind, action) = await Task.Run(check).ConfigureAwait(true);
            row.Set(detail, kind, action);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            row.Set(Get("ui.home.unavailable"), "Neutral", false);
        }
    }

    private (string, string, bool) UpdatesNotChecked() =>
        _engine.Programs.WinGetAvailable ? (Get("ui.home.updates-ask"), "Neutral", true) : (Get("ui.home.no-winget"), "Neutral", false);

    private (string, string, bool) CheckGuard()
    {
        var history = _engine.TweakHistory.Load();
        if (history.Count == 0)
        {
            return (Get("ui.home.guard-none"), "Neutral", true);
        }

        var catalog = _engine.LoadTweaks().Tweaks.ToDictionary(t => t.Id);
        var drift = TweakGuard.FindDrift(history, catalog, _engine.CreateTweakEngine(), _engine.Settings.Load().GuardDismissed);
        return drift.Count switch
        {
            0 => (Get("ui.home.guard-ok"), "Ok", false),
            1 => (Get("ui.guard.title-one"), "Warning", true),
            _ => (Get("ui.guard.title", drift.Count), "Warning", true),
        };
    }

    private (string, string, bool) CheckStartup()
    {
        var entries = _engine.Startup.List();
        var enabled = entries.Count(e => e.Enabled);
        return (Get("ui.home.startup-count", enabled), enabled > 10 ? "Warning" : "Ok", enabled > 0);
    }

    private (string, string, bool) CheckSecurity()
    {
        var checks = SecurityEvaluator.Evaluate(_engine.Security.Read());
        var critical = checks.Count(c => c.Status == SecurityStatus.Critical);
        var warnings = checks.Count(c => c.Status == SecurityStatus.Warning);
        return (critical + warnings) switch
        {
            0 => (Get("ui.security.all-ok"), "Ok", false),
            1 => (Get("ui.security.problems-one"), critical > 0 ? "Critical" : "Warning", true),
            var n => (Get("ui.security.problems", n), critical > 0 ? "Critical" : "Warning", true),
        };
    }

    private (string, string, bool) CheckSpace()
    {
        var (cleaners, _) = _engine.LoadCleaners();
        var bytes = _engine.MeasureCleaners(cleaners).DeletableBytes;
        const long gb = 1024L * 1024 * 1024;
        return bytes < 256L * 1024 * 1024
            ? (Get("ui.home.space-little"), "Ok", false)
            : (Get("ui.home.space-free", Loc.Size(bytes)), bytes > 5 * gb ? "Warning" : "Ok", true);
    }

    private async Task<(string, string, bool)> CheckUpdates()
    {
        var programs = _engine.Programs;
        if (!programs.WinGetAvailable)
        {
            return (Get("ui.home.no-winget"), "Neutral", false);
        }

        var upgrades = await programs.UpgradesAsync(CancellationToken.None).ConfigureAwait(false);
        return upgrades.Count switch
        {
            0 => (Get("ui.programs.up-to-date"), "Ok", false),
            1 => (Get("ui.programs.upgrades-one"), "Warning", true),
            var n => (Get("ui.programs.upgrades", n), "Warning", true),
        };
    }

    private async Task StartProfileAsync(CancellationToken ct)
    {
        var profile = SelectedProfile!;
        FinishFirstSteps();
        _navigate("tweaks");
        await _openProfile(profile.Profile.Id).ConfigureAwait(true);
    }

    private void FinishFirstSteps()
    {
        ShowFirstSteps = false;
        try
        {
            var settings = _engine.Settings.Load();
            settings.FirstRunDone = true;
            _engine.Settings.Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The panel shows again next time; nothing else depends on it.
        }
    }

    private async Task MeasureAsync(CancellationToken ct)
    {
        MeasureHint = Get("ui.home.measuring");
        try
        {
            var measurement = await Task.Run(() => _engine.Measurements.Measure(SystemLabels.Manual), ct).ConfigureAwait(true);
            _engine.MeasurementHistory.Save([.. _engine.MeasurementHistory.Load(), measurement]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException)
        {
            MeasureHint = ex.Message;
            return;
        }

        LoadComparison();
    }

    /// <summary>
    /// Compares the newest measurement with the one taken before the last changes (or, without changes, with the
    /// previous measurement).
    /// </summary>
    internal void LoadComparison()
    {
        var all = _engine.MeasurementHistory.Load();
        Metrics.Clear();
        if (all.Count == 0)
        {
            ComparisonTitle = string.Empty;
            MeasureHint = Get("ui.home.measure-first");
            OnPropertyChanged(nameof(HasMetrics));
            return;
        }

        var after = all[^1];
        var before = all.Take(all.Count - 1).LastOrDefault(m => m.Label == SystemLabels.BeforeChanges)
                     ?? (all.Count > 1 ? all[^2] : null);
        if (before is null)
        {
            ComparisonTitle = string.Empty;
            MeasureHint = after.Label == SystemLabels.BeforeChanges ? Get("ui.home.measure-after") : Get("ui.home.measure-again");
            OnPropertyChanged(nameof(HasMetrics));
            return;
        }

        foreach (var m in MeasurementComparer.Compare(before, after, Loc.Size))
        {
            Metrics.Add(new MetricRow(Get("metric." + m.Key), m.Before, m.After, m.Difference,
                m.Direction > 0 ? "Ok" : m.Direction < 0 ? "Warning" : "Neutral"));
        }

        ComparisonTitle = Get("ui.home.comparison", When(before), When(after));
        MeasureHint = after.Label == SystemLabels.BeforeChanges ? Get("ui.home.measure-after") : string.Empty;
        OnPropertyChanged(nameof(HasMetrics));
    }

    private static string When(SystemMeasurement m) =>
        m.At.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) + (m.Label == SystemLabels.BeforeChanges ? " " + Get("ui.home.before-changes") : string.Empty);
}
