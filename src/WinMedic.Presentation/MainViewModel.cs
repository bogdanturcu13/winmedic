using System.Reflection;
using WinMedic.Core.Findings;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

/// <summary>An entry of the side navigation. <see cref="Glyph"/> is a Segoe Fluent Icons code point.</summary>
public sealed record NavItem(string Key, string Title, string Glyph, object Page);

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
        Space = new SpaceViewModel(Cleaners, Disk);
        Tweaks = new TweaksViewModel(engine, shell);
        Programs = new ProgramsViewModel(engine, shell);
        Maintenance = new MaintenanceViewModel(engine, shell);
        Security = new SecurityViewModel(engine, shell);
        Changes = new ChangesViewModel(engine, shell);
        Settings = new SettingsViewModel(engine, shell);
        About = new AboutViewModel(engine, shell);
        Measurements = new MeasurementsViewModel(engine);
        Diagnosis.Fixer = FixAsync;
        RecycleBin = new RecycleBinViewModel(engine, shell);
        Games = new GamesViewModel(engine, shell, ApplyProfileHereAsync);

        Pages =
        [
            new NavItem("diagnosis", Get("ui.nav.diagnosis"), "\uE9D9", Diagnosis),
            new NavItem("tweaks", Get("ui.nav.tweaks"), "\uEC4A", Tweaks),
            new NavItem("programs", Get("ui.nav.programs"), "\uE71D", Programs),
            new NavItem("space", Get("ui.nav.space"), "\uEDA2", Space),
        ];
        FooterPages =
        [
            new NavItem("games", Get("ui.nav.games"), "\uE7FC", Games),
            new NavItem("maintenance", Get("ui.nav.maintenance"), "\uE90F", Maintenance),
            new NavItem("changes", Get("ui.nav.changes"), "\uE81C", Changes),
            new NavItem("settings", Get("ui.nav.settings"), "\uE713", Settings),
        ];
        _selected = Pages[0];
        Diagnosis.EnsureStarted();

        // Reading the state of every setting asks Windows PowerShell for the Store apps, which takes a moment.
        // It is done once the analysis has finished, so the optimization page opens ready.
        Diagnosis.AnalyzeCommand.PropertyChanged += (_, _) =>
        {
            if (!Diagnosis.IsRunning)
            {
                _ = Tweaks.EnsureLoadedAsync();
            }
        };
        _ = Security.EnsureLoadedAsync();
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
                if (item is not null && Maintenance.RunRepairCommand.CanExecute(item))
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
        // Disk analysis and cleanup are the two tabs of the storage page.
        key = key switch
        {
            "disk" => "space:0",
            "cleaners" => "space:1",
            "security" => "diagnosis",
            "about" => "settings",
            _ => key,
        };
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
            else if (page.Page is SpaceViewModel space)
            {
                space.Tab = tab;
            }
        }
    }

    /// <summary>"Before and after", shown on the changes page.</summary>
    public MeasurementsViewModel Measurements { get; }

    public DiagnosisViewModel Diagnosis { get; }

    public DiskViewModel Disk { get; }

    /// <summary>Disk analysis and cleanup, as two tabs.</summary>
    public SpaceViewModel Space { get; }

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

    /// <summary>The pages people use most.</summary>
    public IReadOnlyList<NavItem> Pages { get; }

    /// <summary>The rest, below: games, repairs, history and settings.</summary>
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
                case TweaksViewModel tweaks:
                    _ = tweaks.EnsureLoadedAsync();
                    break;
                case ProgramsViewModel programs:
                    _ = programs.EnsureLoadedAsync();
                    break;
                case MaintenanceViewModel maintenance:
                    maintenance.EnsureLoaded();
                    break;
                case ChangesViewModel changes:
                    _ = changes.RefreshCommand.ExecuteAsync();

                    // "Before and after" lives on the changes page.
                    Measurements.LoadComparison();
                    break;
                case SpaceViewModel space:
                    space.Tab = 0; // always opens on the disk analysis
                    _ = RecycleBin.RefreshAsync();
                    _ = Cleaners.EnsureMeasuredAsync();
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
