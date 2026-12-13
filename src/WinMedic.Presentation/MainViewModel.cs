using System.Reflection;
using WinMedic.Core.Findings;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

/// <summary>An entry of the side navigation. <see cref="Glyph"/> is a Segoe Fluent Icons code point.</summary>
public sealed record NavItem(string Key, string Title, string Glyph, object Page);

public sealed class AboutViewModel : ObservableObject
{
    /// <summary>Change this to the public repository once it exists.</summary>
    public const string Repository = "https://github.com/bogdanturcu13/winmedic";

    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private string _updateText = string.Empty;
    private string? _downloadUrl;
    private ReleaseInfo? _latest;

    public AboutViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        OpenUrlCommand = new RelayCommand<string>(shell.OpenUrl);
        CheckUpdatesCommand = new AsyncRelayCommand(ct => CheckUpdatesAsync(silent: false, ct));
        DownloadCommand = new RelayCommand(() => _shell.OpenUrl(_downloadUrl!), () => _downloadUrl is not null);
        UpdateCommand = new AsyncRelayCommand(UpdateAsync, () => _downloadUrl is not null);
    }

    public string RepositoryUrl => Repository;

    public string IssuesUrl => Repository + "/issues";

    public string Version { get; } =
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "0.1.0";

    public RelayCommand<string> OpenUrlCommand { get; }

    public AsyncRelayCommand CheckUpdatesCommand { get; }

    public RelayCommand DownloadCommand { get; }

    /// <summary>
    /// Installed copies download the new installer, check its SHA-256 and update themselves; the portable copy opens the
    /// release page instead.
    /// </summary>
    public AsyncRelayCommand UpdateCommand { get; }

    /// <summary>When WinMedic opens, if the setting is on. Says nothing when there is no update or no connection.</summary>
    public Task CheckAtStartAsync() =>
        _engine.Settings.Load().CheckUpdatesAtStart ? CheckUpdatesAsync(silent: true, CancellationToken.None) : Task.CompletedTask;

    private async Task UpdateAsync(CancellationToken ct)
    {
        if (_latest?.SetupUrl is null || !_engine.CanSelfUpdate)
        {
            _shell.OpenUrl(_downloadUrl!);
            return;
        }

        UpdateText = Get("ui.update-app.downloading", _latest.Version);
        try
        {
            var installer = await _engine.DownloadUpdateAsync(_latest, ct).ConfigureAwait(true);
            UpdateText = Get("ui.update-app.installing");
            _shell.RunInstallerAndExit(installer);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException)
        {
            UpdateText = Get("ui.update-app.failed", ex.Message);
        }
    }

    public string UpdateText
    {
        get => _updateText;
        private set => SetProperty(ref _updateText, value);
    }

    public bool HasDownload => _downloadUrl is not null;

    /// <summary>Only when the user presses the button: WinMedic never connects on its own.</summary>
    private async Task CheckUpdatesAsync(bool silent, CancellationToken ct)
    {
        if (!silent)
        {
            UpdateText = Get("ui.about.checking");
        }

        ReleaseInfo? latest;
        try
        {
            latest = await _engine.LatestReleaseAsync(Repository, ct).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            latest = null;
        }

        if (latest is null)
        {
            if (!silent)
            {
                UpdateText = Get("ui.about.check-failed");
            }

            return;
        }

        var newer = IsNewer(latest.Version, Version);
        _latest = newer ? latest : null;
        _downloadUrl = newer ? latest.Url : null;
        if (newer || !silent)
        {
            UpdateText = newer ? Get("ui.about.update-available", latest.Version) : Get("ui.about.up-to-date");
        }

        OnPropertyChanged(nameof(HasDownload));
        DownloadCommand.RaiseCanExecuteChanged();
        UpdateCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Compares "1.2.0" style versions; anything after a dash (pre-release) is ignored.</summary>
    internal static bool IsNewer(string candidate, string current) =>
        System.Version.TryParse(candidate.Split('-')[0], out var c) && System.Version.TryParse(current.Split('-')[0], out var v) && c > v;
}

public sealed class MainViewModel : ObservableObject
{
    private readonly IShell _shell;
    private NavItem _selected;

    public MainViewModel(IWinMedicEngine engine, IShell shell)
    {
        _shell = shell;
        Diagnosis = new DiagnosisViewModel(engine, shell);
        Disk = new DiskViewModel(engine, shell);
        Cleaners = new CleanersViewModel(engine, shell);
        Tweaks = new TweaksViewModel(engine, shell);
        Programs = new ProgramsViewModel(engine, shell);
        Maintenance = new MaintenanceViewModel(engine, shell);
        Security = new SecurityViewModel(engine, shell);
        Changes = new ChangesViewModel(engine, shell);
        Settings = new SettingsViewModel(engine, shell);
        About = new AboutViewModel(engine, shell);
        Home = new HomeViewModel(engine, shell, Navigate, Tweaks.UseProfileAsync);
        Diagnosis.Fixer = FixAsync;
        RecycleBin = new RecycleBinViewModel(engine, shell);
        Games = new GamesViewModel(engine, shell, ApplyProfileHereAsync);

        Pages =
        [
            new NavItem("diagnosis", Get("ui.nav.diagnosis"), "\uE9D9", Diagnosis),
            new NavItem("tweaks", Get("ui.nav.tweaks"), "\uEC4A", Tweaks),
            new NavItem("games", Get("ui.nav.games"), "\uE7FC", Games),
            new NavItem("programs", Get("ui.nav.programs"), "\uE71D", Programs),
            new NavItem("cleaners", Get("ui.nav.cleaners"), "\uE74D", Cleaners),
            new NavItem("disk", Get("ui.nav.disk"), "\uEDA2", Disk),
            new NavItem("maintenance", Get("ui.nav.maintenance"), "\uE90F", Maintenance),
            new NavItem("security", Get("ui.nav.security"), "\uEA18", Security),
            new NavItem("changes", Get("ui.nav.changes"), "\uE81C", Changes),
        ];
        FooterPages =
        [
            new NavItem("settings", Get("ui.nav.settings"), "\uE713", Settings),
            new NavItem("about", Get("ui.nav.about"), "\uE946", About),
        ];
        _selected = Pages[0];
        Diagnosis.EnsureStarted();
        _ = About.CheckAtStartAsync();
        RestartAsAdminCommand = new RelayCommand(() => _shell.RestartAsAdministrator("--page=" + _selected.Key));
    }

    /// <summary>
    /// Opens the Windows settings page with the changes the user had chosen before restarting as administrator
    /// (command line "--tweaks=+id,-id").
    /// </summary>
    public void OpenTweaks(string? preselect)
    {
        Tweaks.Preselect(preselect);
        Navigate("tweaks");
    }

    /// <summary>
    /// Applies a profile without leaving the current page: only its settings, with the same restore point as the
    /// optimization page. Returns what happened, for the page to show.
    /// </summary>
    internal Task<string?> ApplyProfileHereAsync(string profileId) =>
        ApplyHereAsync(() => Tweaks.UseProfileAsync(profileId), Get("ui.games.settings-title"), Get("ui.games.settings-button"));

    private async Task<string?> ApplyHereAsync(Func<Task> mark, string title, string button)
    {
        if (!_shell.IsAdministrator)
        {
            _shell.RestartAsAdministrator("--page=" + _selected.Key);
            return Get("ui.tweaks.need-admin");
        }

        Tweaks.DiscardCommand.Execute(null);
        await mark().ConfigureAwait(true);
        if (!Tweaks.HasPending)
        {
            return Get("ui.games.already");
        }

        if (!_shell.Confirm(title, Get("ui.games.apply-confirm", Tweaks.PendingCount), button))
        {
            Tweaks.DiscardCommand.Execute(null);
            return null;
        }

        await Tweaks.ApplyCommand.ExecuteAsync().ConfigureAwait(true);
        return Tweaks.ResultText;
    }

    /// <summary>Carries out a recommendation of the diagnosis. Returns a message for the diagnosis page, or null.</summary>
    internal async Task<string?> FixAsync(FixAction fix)
    {
        switch (fix.Kind)
        {
            case FixKind.Page:
                Navigate(fix.Target);
                return null;
            case FixKind.Tweak:
                return await ApplyHereAsync(async () =>
                {
                    await Tweaks.EnsureLoadedAsync().ConfigureAwait(true);
                    Tweaks.Preselect(string.Join(',', fix.Target.Split(',').Select(id => "+" + id)));
                }, Get("fix." + fix.Label), Get("fix." + fix.Label)).ConfigureAwait(true);
            case FixKind.Repair:
                var item = Maintenance.Repairs.FirstOrDefault(r => r.Repair.Id == fix.Target);
                Navigate("maintenance:0");
                if (item is not null && Maintenance.RunRepairCommand.CanExecute(item) &&
                    _shell.Confirm(item.Title, Get("ui.fix.repair-confirm", item.Description, item.Repair.Minutes), Get("fix." + fix.Label)))
                {
                    await Maintenance.RunRepairCommand.ExecuteAsync(item).ConfigureAwait(true);
                }

                return null;
            default:
                return null;
        }
    }

    /// <summary>Goes to a page by key; "programs:1" also picks a tab.</summary>
    public void Navigate(string key)
    {
        var parts = key.Split(':');
        var page = Pages.Concat(FooterPages).FirstOrDefault(p => p.Key == parts[0]);
        if (page is null)
        {
            return;
        }

        Selected = page;
        if (parts.Length > 1 && int.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var tab))
        {
            if (page.Page is ProgramsViewModel programs)
            {
                _ = programs.OpenTabAsync(tab);
            }
            else if (page.Page is MaintenanceViewModel maintenance)
            {
                maintenance.OpenTab(tab);
            }
        }
    }

    public HomeViewModel Home { get; }

    public DiagnosisViewModel Diagnosis { get; }

    public DiskViewModel Disk { get; }

    public GamesViewModel Games { get; }

    /// <summary>Shown on the cleanup and disk pages.</summary>
    public RecycleBinViewModel RecycleBin { get; }

    public CleanersViewModel Cleaners { get; }

    public TweaksViewModel Tweaks { get; }

    public ProgramsViewModel Programs { get; }

    public MaintenanceViewModel Maintenance { get; }

    public SecurityViewModel Security { get; }

    public ChangesViewModel Changes { get; }

    public SettingsViewModel Settings { get; }

    public AboutViewModel About { get; }

    public IReadOnlyList<NavItem> Pages { get; }

    public IReadOnlyList<NavItem> FooterPages { get; }

    public NavItem Selected
    {
        get => _selected;
        set
        {
            if (value is null || !SetProperty(ref _selected, value))
            {
                return;
            }

            // Pages load the first time they are shown; the history reloads every time, it is cheap.
            switch (value.Page)
            {
                case HomeViewModel home:
                    _ = home.EnsureLoadedAsync();
                    break;
                case TweaksViewModel tweaks:
                    _ = tweaks.EnsureLoadedAsync();
                    break;
                case ProgramsViewModel programs:
                    _ = programs.EnsureLoadedAsync();
                    break;
                case MaintenanceViewModel maintenance:
                    maintenance.EnsureLoaded();
                    break;
                case SecurityViewModel security:
                    _ = security.EnsureLoadedAsync();
                    break;
                case ChangesViewModel changes:
                    _ = changes.RefreshCommand.ExecuteAsync();

                    // "Before and after" lives on the changes page.
                    _ = Home.EnsureLoadedAsync();
                    break;
                case CleanersViewModel or DiskViewModel:
                    _ = RecycleBin.RefreshAsync();
                    break;
                case GamesViewModel games:
                    _ = games.EnsureLoadedAsync();
                    break;
            }
        }
    }

    public bool ShowAdminNotice => !_shell.IsAdministrator;

    public RelayCommand RestartAsAdminCommand { get; }
}
