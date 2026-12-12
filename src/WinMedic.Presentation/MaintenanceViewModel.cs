using System.Collections.ObjectModel;
using System.Globalization;
using WinMedic.Core.Maintenance;
using WinMedic.Core.Network;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

public sealed record RepairItem(RepairDefinition Repair)
{
    public string Title => Get($"repair.{Repair.Id}.title");

    public string Description => Get($"repair.{Repair.Id}.description");

    public string When => Get($"repair.{Repair.Id}.when");

    public string Facts => string.Join("  ·  ", new[]
    {
        Repair.Minutes <= 1 ? Get("ui.repair.minute") : Get("ui.repair.minutes", Repair.Minutes),
        Repair.NeedsAdmin ? Get("ui.repair.admin") : null,
        Repair.NeedsRestart ? Get("ui.repair.restart") : null,
    }.Where(s => s is not null));
}

/// <summary>A choice of a combo box: a number of days and how it reads.</summary>
public sealed record DaysOption(int Days, string Text);

public sealed class DnsChoice(DnsProvider provider) : ObservableObject
{
    private string _latency = string.Empty;

    public DnsProvider Provider { get; } = provider;

    public string Name => Provider.Name;

    public string Note => Get("dns.note." + Provider.Notes);

    public string Addresses => string.Join(", ", Provider.IPv4);

    public string Latency
    {
        get => _latency;
        set => SetProperty(ref _latency, value);
    }
}

/// <summary>Repairs, Windows Update options and DNS servers.</summary>
public sealed class MaintenanceViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private RepairItem? _running;
    private string _repairResult = string.Empty;
    private string _updateResult = string.Empty;
    private string _dnsResult = string.Empty;
    private int _tab;
    private DaysOption _feature;
    private DaysOption _quality;
    private DaysOption _pause;
    private bool _stayOnRelease;
    private string _updateState = string.Empty;
    private DnsAdapter? _adapter;
    private DnsChoice? _dnsChoice;
    private bool _encrypted = true;
    private bool _loaded;

    public MaintenanceViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        Repairs = [.. RepairCatalog.All.Select(r => new RepairItem(r))];
        FeatureOptions = [.. new[] { 0, 30, 60, 90, 180, 365 }.Select(d => new DaysOption(d, d == 0 ? Get("ui.update.no-delay") : Get("ui.update.days", d)))];
        QualityOptions = [.. new[] { 0, 3, 7, 14, 30 }.Select(d => new DaysOption(d, d == 0 ? Get("ui.update.no-delay") : Get("ui.update.days", d)))];
        PauseOptions = [.. new[] { 0, 7, 14, 21, 35 }.Select(d => new DaysOption(d, d == 0 ? Get("ui.update.not-paused") : Get("ui.update.weeks", d / 7)))];
        _feature = FeatureOptions[0];
        _quality = QualityOptions[0];
        _pause = PauseOptions[0];
        DnsChoices = [.. DnsProviders.All.Select(p => new DnsChoice(p))];
        _dnsChoice = DnsChoices[0];
        RunRepairCommand = new AsyncRelayCommand<RepairItem>(RunRepairAsync, r => _running is null && (!r.Repair.NeedsAdmin || _shell.IsAdministrator));
        ApplyUpdateCommand = new RelayCommand(ApplyUpdate, () => _shell.IsAdministrator);
        RestoreUpdateCommand = new RelayCommand(RestoreUpdate, () => _shell.IsAdministrator);
        OpenUpdateSettingsCommand = new RelayCommand(() => _shell.OpenSettings("ms-settings:windowsupdate"));
        MeasureDnsCommand = new AsyncRelayCommand(MeasureDnsAsync);
        ApplyDnsCommand = new RelayCommand(ApplyDns, () => _shell.IsAdministrator && _adapter is not null && _dnsChoice is not null);
        ResetDnsCommand = new RelayCommand(ResetDns, () => _shell.IsAdministrator && _adapter is not null);
        RestartAsAdminCommand = new RelayCommand(() => _shell.RestartAsAdministrator("--page=maintenance"));
    }

    public IReadOnlyList<RepairItem> Repairs { get; }

    public IReadOnlyList<DaysOption> FeatureOptions { get; }

    public IReadOnlyList<DaysOption> QualityOptions { get; }

    public IReadOnlyList<DaysOption> PauseOptions { get; }

    public IReadOnlyList<DnsChoice> DnsChoices { get; }

    public ObservableCollection<DnsAdapter> Adapters { get; } = [];

    public ObservableCollection<string> Output { get; } = [];

    public AsyncRelayCommand<RepairItem> RunRepairCommand { get; }

    public RelayCommand ApplyUpdateCommand { get; }

    public RelayCommand RestoreUpdateCommand { get; }

    public RelayCommand OpenUpdateSettingsCommand { get; }

    public AsyncRelayCommand MeasureDnsCommand { get; }

    public RelayCommand ApplyDnsCommand { get; }

    public RelayCommand ResetDnsCommand { get; }

    public RelayCommand RestartAsAdminCommand { get; }

    public bool NeedsAdmin => !_shell.IsAdministrator;

    /// <summary>0 repairs, 1 Windows Update, 2 DNS.</summary>
    public int Tab
    {
        get => _tab;
        set => SetProperty(ref _tab, value);
    }

    public bool IsRepairing => _running is not null;

    public string RunningTitle => _running is null ? string.Empty : Get("ui.repair.running", _running.Title);

    public string RepairResult
    {
        get => _repairResult;
        private set => SetProperty(ref _repairResult, value);
    }

    public bool HasOutput => Output.Count > 0;

    public DaysOption FeatureDelay
    {
        get => _feature;
        set => SetProperty(ref _feature, value);
    }

    public DaysOption QualityDelay
    {
        get => _quality;
        set => SetProperty(ref _quality, value);
    }

    public DaysOption Pause
    {
        get => _pause;
        set => SetProperty(ref _pause, value);
    }

    public bool StayOnRelease
    {
        get => _stayOnRelease;
        set => SetProperty(ref _stayOnRelease, value);
    }

    public string Release => _engine.WindowsRelease ?? string.Empty;

    public bool CanStayOnRelease => UpdatePolicy.IsRelease(Release);

    public string StayText => Get("ui.update.stay", Release);

    public string UpdateState
    {
        get => _updateState;
        private set => SetProperty(ref _updateState, value);
    }

    public string UpdateResult
    {
        get => _updateResult;
        private set => SetProperty(ref _updateResult, value);
    }

    public DnsAdapter? Adapter
    {
        get => _adapter;
        set
        {
            if (SetProperty(ref _adapter, value))
            {
                OnPropertyChanged(nameof(CurrentDns));
                ApplyDnsCommand.RaiseCanExecuteChanged();
                ResetDnsCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string CurrentDns => _adapter is null ? string.Empty
        : Get("ui.dns.current", DnsProviders.Match(_adapter.Servers)?.Name ?? Get("ui.dns.router"), string.Join(", ", _adapter.Servers));

    public DnsChoice? DnsChoice
    {
        get => _dnsChoice;
        set
        {
            if (SetProperty(ref _dnsChoice, value))
            {
                ApplyDnsCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool Encrypted
    {
        get => _encrypted;
        set => SetProperty(ref _encrypted, value);
    }

    public string DnsResult
    {
        get => _dnsResult;
        private set => SetProperty(ref _dnsResult, value);
    }

    /// <summary>Reads Windows Update and network settings the first time the page opens.</summary>
    public void EnsureLoaded()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        ReadUpdate();
        ReadAdapters();
    }

    public void OpenTab(int tab)
    {
        EnsureLoaded();
        Tab = tab;
    }

    private async Task RunRepairAsync(RepairItem item)
    {
        _running = item;
        Output.Clear();
        RepairResult = string.Empty;
        Changed();
        try
        {
            var progress = new Progress<string>(line =>
            {
                Output.Add(line);
                while (Output.Count > 300)
                {
                    Output.RemoveAt(0);
                }

                OnPropertyChanged(nameof(HasOutput));
            });
            var ok = await _engine.Repairs.RunAsync(item.Repair, progress, CancellationToken.None).ConfigureAwait(true);
            RepairResult = ok
                ? item.Repair.NeedsRestart ? Get("ui.repair.done-restart", item.Title) : Get("ui.repair.done", item.Title)
                : Get("ui.repair.problems", item.Title);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RepairResult = Get("ui.repair.failed", item.Title, ex.Message);
        }
        finally
        {
            _running = null;
            Changed();
        }

        void Changed()
        {
            OnPropertyChanged(nameof(IsRepairing));
            OnPropertyChanged(nameof(RunningTitle));
            OnPropertyChanged(nameof(HasOutput));
            RunRepairCommand.RaiseCanExecuteChanged();
        }
    }

    private void ReadUpdate()
    {
        try
        {
            var current = new UpdatePolicy(_engine.Registry).Read();
            FeatureDelay = Closest(FeatureOptions, current.FeatureDeferDays);
            QualityDelay = Closest(QualityOptions, current.QualityDeferDays);
            StayOnRelease = current.TargetRelease is not null;
            Pause = PauseOptions[0];
            var parts = new List<string>();
            if (current.PausedUntil is DateTimeOffset until)
            {
                parts.Add(Get("ui.update.paused-until", until.ToLocalTime().ToString("D", CultureInfo.CurrentCulture)));
            }

            if (current.TargetRelease is string release)
            {
                parts.Add(Get("ui.update.staying", release));
            }

            if (current.FeatureDeferDays > 0 || current.QualityDeferDays > 0)
            {
                parts.Add(Get("ui.update.delayed", current.FeatureDeferDays, current.QualityDeferDays));
            }

            UpdateState = parts.Count == 0 ? Get("ui.update.default") : string.Join(" ", parts);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            UpdateState = Get("ui.update.read-failed", ex.Message);
        }
    }

    private void ApplyUpdate()
    {
        try
        {
            var policy = new UpdatePolicy(_engine.Registry);
            policy.SetFeatureDeferral(FeatureDelay.Days);
            policy.SetQualityDeferral(QualityDelay.Days);
            policy.SetTargetRelease(StayOnRelease && CanStayOnRelease ? Release : null);
            if (Pause.Days > 0)
            {
                policy.Pause(Pause.Days);
            }

            UpdateResult = Get("ui.update.saved");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            UpdateResult = Get("ui.update.save-failed", ex.Message);
        }

        ReadUpdate();
    }

    private void RestoreUpdate()
    {
        try
        {
            new UpdatePolicy(_engine.Registry).RestoreDefaults();
            UpdateResult = Get("ui.update.restored");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            UpdateResult = Get("ui.update.save-failed", ex.Message);
        }

        ReadUpdate();
    }

    private void ReadAdapters()
    {
        try
        {
            var previous = _adapter?.Guid;
            DiagnosisViewModel.Replace(Adapters, _engine.Dns.Adapters());
            Adapter = Adapters.FirstOrDefault(a => a.Guid == previous) ?? Adapters.FirstOrDefault();
            OnPropertyChanged(nameof(CurrentDns));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DnsResult = ex.Message;
        }
    }

    private async Task MeasureDnsAsync(CancellationToken ct)
    {
        foreach (var choice in DnsChoices)
        {
            choice.Latency = Get("ui.dns.measuring");
            var ms = await _engine.TimeDnsAsync(choice.Provider.IPv4[0], ct).ConfigureAwait(true);
            choice.Latency = ms is double v ? Get("ui.dns.ms", v.ToString("0", CultureInfo.CurrentCulture)) : Get("ui.dns.no-answer");
        }
    }

    private void ApplyDns()
    {
        try
        {
            _engine.Dns.Use(_adapter!, _dnsChoice!.Provider, Encrypted);
            DnsResult = Get(Encrypted ? "ui.dns.done-encrypted" : "ui.dns.done", _dnsChoice.Name, _adapter!.Name);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DnsResult = Get("ui.dns.failed", ex.Message);
        }

        ReadAdapters();
    }

    private void ResetDns()
    {
        try
        {
            _engine.Dns.Reset(_adapter!);
            DnsResult = Get("ui.dns.reset-done", _adapter!.Name);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DnsResult = Get("ui.dns.failed", ex.Message);
        }

        ReadAdapters();
    }

    private static DaysOption Closest(IReadOnlyList<DaysOption> options, int days) =>
        options.OrderBy(o => Math.Abs(o.Days - days)).First();
}
