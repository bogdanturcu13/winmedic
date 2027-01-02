using System.Reflection;
using WinMedic.Core.Findings;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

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
            Core.Diagnostics.ErrorLog.Write("Update WinMedic", ex);
            UpdateText = Get("ui.update-app.failed", ex.Message);
        }
    }

    public string UpdateText
    {
        get => _updateText;
        private set => SetProperty(ref _updateText, value);
    }

    public bool HasDownload => _downloadUrl is not null;

    /// <summary>When WinMedic opens (if the setting is on) and when the user presses the button.</summary>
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
