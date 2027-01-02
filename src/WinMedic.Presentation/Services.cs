using WinMedic.Core.Catalog;
using WinMedic.Core.Health;
using WinMedic.Core.Maintenance;
using WinMedic.Core.Network;
using WinMedic.Core.Programs;
using WinMedic.Core.Reporting;
using WinMedic.Core.Settings;
using WinMedic.Core.Startup;
using WinMedic.Core.Storage;
using WinMedic.Windows;

namespace WinMedic.Presentation;

/// <summary>Things only the desktop shell can do (dialogs, Explorer, elevation).</summary>
public interface IShell
{
    /// <summary>Shows a save dialog. Returns the chosen path or null.</summary>
    string? AskSavePath(string suggestedName, string filter);

    void OpenFolder(string path);

    void OpenUrl(string url);

    bool IsAdministrator { get; }

    /// <summary>
    /// Restarts the app with administrator rights (UAC prompt), passing <paramref name="arguments"/> to the new instance.
    /// Returns false if the user declined.
    /// </summary>
    bool RestartAsAdministrator(string? arguments = null);

    /// <summary>Starts a downloaded WinMedic installer in silent mode and closes the app; the installer opens it again.</summary>
    void RunInstallerAndExit(string installer);

    /// <summary>Changes the look of the app at once.</summary>
    void ApplyTheme(string theme, string mode);

    /// <summary>Shows the app in another language straight away (null: the language of Windows).</summary>
    void ApplyLanguage(string? code);

    /// <summary>Restarts File Explorer so taskbar and Explorer settings show up.</summary>
    void RestartExplorer();

    /// <summary>Opens the Microsoft Store searching for <paramref name="query"/>.</summary>
    void OpenStoreSearch(string query);

    /// <summary>Shows an open dialog. Returns the chosen path or null.</summary>
    string? AskOpenPath(string filter);

    /// <summary>Opens a page of Settings or Windows Security ("ms-settings:..." or "windowsdefender://...").</summary>
    void OpenSettings(string uri);

    /// <summary>Asks a yes/no question; <paramref name="confirm"/> is the text of the button that goes ahead.</summary>
    bool Confirm(string title, string message, string confirm);
}

/// <summary>Access to the engine, abstracted so view models can be tested with fakes.</summary>
public interface IWinMedicEngine
{
    Task<DiagnosisResult> DiagnoseAsync(DiagnosisOptions options, IProgress<string> step, IProgress<DiagnosisResult>? hardware, CancellationToken ct);

    ScanResult ScanFolder(string root, int depth, IProgress<long> progress, CancellationToken ct);

    IReadOnlyList<string> FixedDrives();

    (IReadOnlyList<CleanerDefinition> Cleaners, IReadOnlyList<string> Errors) LoadCleaners();

    StorageSummary MeasureCleaners(IEnumerable<CleanerDefinition> cleaners);

    CatalogLoadResult LoadTweaks();

    /// <summary>Windows build number, to hide tweaks that need a newer Windows.</summary>
    int OsBuild { get; }

    /// <summary>A tweak engine bound to the real registry, commands and Store apps.</summary>
    TweakEngine CreateTweakEngine();

    ITweakHistory TweakHistory { get; }

    /// <summary>Applies and reverts tweaks in batches, with restore point and history.</summary>
    TweakBatch CreateTweakBatch(TweakEngine engine);

    (IReadOnlyList<TweakProfile> Profiles, IReadOnlyList<string> Errors) LoadProfiles(IReadOnlyCollection<string> knownTweaks);

    (IReadOnlyList<AppDefinition> Apps, IReadOnlyList<string> Errors) LoadApps();

    IReadOnlyList<CleanPreview> PreviewCleanup(IEnumerable<CleanerDefinition> cleaners, CancellationToken ct);

    CleanResult Clean(IEnumerable<CleanerDefinition> cleaners, IProgress<string>? progress, CancellationToken ct);

    ISettingsStore Settings { get; }

    IStartupManager Startup { get; }

    Core.Games.IGameManager Games { get; }

    Core.Games.IRecycleBin RecycleBin { get; }

    IRepairRunner Repairs { get; }

    IProgramManager Programs { get; }

    IMeasurementSource Measurements { get; }

    IMeasurementStore MeasurementHistory { get; }

    ISecuritySource Security { get; }

    IDnsManager Dns { get; }

    /// <summary>The registry, for Windows Update settings.</summary>
    IRegistryAccess Registry { get; }

    /// <summary>Time of one DNS server for the DNS page (average of a few lookups, null if it does not answer).</summary>
    Task<double?> TimeDnsAsync(string server, CancellationToken ct);

    /// <summary>The Windows 11 version ("25H2"), or null.</summary>
    string? WindowsRelease { get; }

    /// <summary>The newest published release of WinMedic, only when the user asks. Null if it cannot be read.</summary>
    Task<ReleaseInfo?> LatestReleaseAsync(string repository, CancellationToken ct);

    /// <summary>True when WinMedic was installed with the installer (not the portable copy), so it can update itself.</summary>
    bool CanSelfUpdate { get; }

    /// <summary>Downloads a release's installer and checks it against its SHA-256. Returns its path.</summary>
    Task<string> DownloadUpdateAsync(ReleaseInfo release, CancellationToken ct);
}

/// <summary>A published release: its version ("1.2.0") and its page.</summary>
public sealed record ReleaseInfo(string Version, string Url, string? SetupUrl = null, string? SumsUrl = null);

/// <summary>The real engine. Windows-only operations are guarded so the type is safe to construct anywhere.</summary>
/// <param name="catalog">Where the settings, cleaners, profiles and apps are read from; by default the catalog folder.</param>
public sealed class WinMedicEngine(CatalogSource? catalog = null) : IWinMedicEngine
{
    private readonly CatalogSource? _catalog = catalog ?? (CatalogLocator.Find() is { } folder ? CatalogSource.FromFolder(folder) : null);

    public Task<DiagnosisResult> DiagnoseAsync(DiagnosisOptions options, IProgress<string> step, IProgress<DiagnosisResult>? hardware, CancellationToken ct) =>
        OperatingSystem.IsWindows()
            ? DiagnosisRunner.RunAsync(options, step, hardware, ct)
            : throw new PlatformNotSupportedException("Windows only");

    public ScanResult ScanFolder(string root, int depth, IProgress<long> progress, CancellationToken ct) =>
        FolderScanner.Scan(root, depth, progress: progress, cancellationToken: ct);

    public IReadOnlyList<string> FixedDrives() =>
        [.. DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.Name)];

    public (IReadOnlyList<CleanerDefinition> Cleaners, IReadOnlyList<string> Errors) LoadCleaners() =>
        _catalog?.Files("cleaners") is { } files ? CleanerCatalog.Load(files) : ([], ["catalog not found"]);

    public StorageSummary MeasureCleaners(IEnumerable<CleanerDefinition> cleaners) => StorageAnalyzer.Measure(cleaners);

    public CatalogLoadResult LoadTweaks() =>
        _catalog?.Files("tweaks") is { } files ? CatalogLoader.Load(files) : new CatalogLoadResult([], ["catalog not found"]);

    public int OsBuild => OperatingSystem.IsWindows() ? Environment.OSVersion.Version.Build : 0;

    public ITweakHistory TweakHistory { get; } = new JsonTweakHistory(JsonTweakHistory.DefaultPath);

    public TweakEngine CreateTweakEngine() =>
        OperatingSystem.IsWindows()
            ? new TweakEngine(new WindowsRegistry(), new System32CommandRunner(), new PowerShellAppxManager())
            : throw new PlatformNotSupportedException("Windows only");

    public TweakBatch CreateTweakBatch(TweakEngine engine) =>
        OperatingSystem.IsWindows()
            ? new TweakBatch(engine, TweakHistory, new WindowsRestorePoint())
            : throw new PlatformNotSupportedException("Windows only");

    public (IReadOnlyList<TweakProfile> Profiles, IReadOnlyList<string> Errors) LoadProfiles(IReadOnlyCollection<string> knownTweaks) =>
        _catalog?.Files("profiles") is { } files ? ProfileCatalog.Load(files, knownTweaks) : ([], ["catalog not found"]);

    public (IReadOnlyList<AppDefinition> Apps, IReadOnlyList<string> Errors) LoadApps() =>
        _catalog?.Files("apps") is { } files ? AppCatalog.Load(files) : ([], ["catalog not found"]);

    public IReadOnlyList<CleanPreview> PreviewCleanup(IEnumerable<CleanerDefinition> cleaners, CancellationToken ct) =>
        CleanerRunner.Preview(cleaners, ct: ct);

    public CleanResult Clean(IEnumerable<CleanerDefinition> cleaners, IProgress<string>? progress, CancellationToken ct) =>
        CleanerRunner.Clean(cleaners, progress: progress, ct: ct);

    public ISettingsStore Settings { get; } = new JsonSettingsStore(JsonSettingsStore.DefaultPath);

    private IStartupManager? _startup;

    public IStartupManager Startup => _startup ??= OperatingSystem.IsWindows() ? new WindowsStartupManager() : throw new PlatformNotSupportedException("Windows only");

    private Core.Games.IGameManager? _games;

    public Core.Games.IGameManager Games => _games ??= OperatingSystem.IsWindows() ? new WindowsGameManager() : throw new PlatformNotSupportedException("Windows only");

    private Core.Games.IRecycleBin? _recycleBin;

    public Core.Games.IRecycleBin RecycleBin => _recycleBin ??= OperatingSystem.IsWindows() ? new WindowsRecycleBin() : throw new PlatformNotSupportedException("Windows only");

    private IRepairRunner? _repairs;

    public IRepairRunner Repairs => _repairs ??= OperatingSystem.IsWindows() ? new WindowsRepairRunner() : throw new PlatformNotSupportedException("Windows only");

    private IProgramManager? _programs;

    public IProgramManager Programs => _programs ??= OperatingSystem.IsWindows() ? new WindowsProgramManager() : throw new PlatformNotSupportedException("Windows only");

    public IMeasurementSource Measurements =>
        OperatingSystem.IsWindows() ? new WindowsMeasurementSource(new WindowsStartupManager()) : throw new PlatformNotSupportedException("Windows only");

    public IMeasurementStore MeasurementHistory { get; } =
        new JsonMeasurementStore(Path.Combine(JsonSettingsStore.DataFolder, "measurements.json"));

    private ISecuritySource? _security;

    public ISecuritySource Security => _security ??= OperatingSystem.IsWindows() ? new WindowsSecuritySource() : throw new PlatformNotSupportedException("Windows only");

    private IDnsManager? _dns;

    public IDnsManager Dns => _dns ??= OperatingSystem.IsWindows() ? new WindowsDnsManager() : throw new PlatformNotSupportedException("Windows only");

    private IRegistryAccess? _registry;

    public IRegistryAccess Registry => _registry ??= OperatingSystem.IsWindows() ? new WindowsRegistry() : throw new PlatformNotSupportedException("Windows only");

    public async Task<double?> TimeDnsAsync(string server, CancellationToken ct) =>
        (await WinMedic.Core.Network.DnsProbe.TimeServerAsync(server, isCurrent: false, ct: ct).ConfigureAwait(false)).AverageMs;

    public async Task<ReleaseInfo?> LatestReleaseAsync(string repository, CancellationToken ct)
    {
        // https://github.com/owner/repo → the public releases API; nothing about the PC is sent.
        var path = new Uri(repository).AbsolutePath.Trim('/');
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WinMedic");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.GetAsync(new Uri($"https://api.github.com/repos/{path}/releases/latest"), ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        using var doc = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        var tag = doc.RootElement.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
        var url = doc.RootElement.TryGetProperty("html_url", out var u) ? u.GetString() : null;
        return tag is null || url is null || !url.StartsWith("https://github.com/", StringComparison.Ordinal)
            ? null
            : new ReleaseInfo(tag.TrimStart('v', 'V'), url, Asset(doc.RootElement, Core.Updates.UpdateFiles.Setup),
                Asset(doc.RootElement, Core.Updates.UpdateFiles.Sums));
    }

    private static string? Asset(System.Text.Json.JsonElement release, string name) =>
        release.TryGetProperty("assets", out var assets) && assets.ValueKind == System.Text.Json.JsonValueKind.Array
            ? assets.EnumerateArray()
                .Where(a => a.TryGetProperty("name", out var n) && n.GetString() == name)
                .Select(a => a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null)
                .FirstOrDefault(u => u is not null && u.StartsWith("https://github.com/", StringComparison.Ordinal))
            : null;

    /// <summary>The checked installer, held open. Static: it lasts as long as the process.</summary>
    private static FileStream? _installer;

    public bool CanSelfUpdate => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    public async Task<string> DownloadUpdateAsync(ReleaseInfo release, CancellationToken ct)
    {
        if (release.SetupUrl is null || release.SumsUrl is null)
        {
            throw new InvalidDataException("This release has no installer.");
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WinMedic");
        var sums = await http.GetStringAsync(new Uri(release.SumsUrl), ct).ConfigureAwait(false);
        var expected = Core.Updates.UpdateFiles.ExpectedHash(sums, Core.Updates.UpdateFiles.Setup)
                       ?? throw new InvalidDataException("SHA256SUMS.txt does not list the installer.");
        var folder = Path.Combine(Path.GetTempPath(), "WinMedic-update");
        Directory.CreateDirectory(folder);
        _installer?.Dispose();
        _installer = null;
        var path = Path.Combine(folder, Core.Updates.UpdateFiles.Setup);
        await using (var source = await http.GetStreamAsync(new Uri(release.SetupUrl), ct).ConfigureAwait(false))
        await using (var target = File.Create(path))
        {
            await source.CopyToAsync(target, ct).ConfigureAwait(false);
        }

        // Kept open for reading until WinMedic closes, so the file cannot be swapped between the check and its start.
        _installer = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!Core.Updates.UpdateFiles.Matches(path, expected))
        {
            _installer.Dispose();
            _installer = null;
            File.Delete(path);
            throw new InvalidDataException("The download does not match its SHA-256; nothing was installed.");
        }

        return path;
    }

    public string? WindowsRelease => OperatingSystem.IsWindows()
        ? new WindowsRegistry().GetValue("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion") as string
        : null;
}
