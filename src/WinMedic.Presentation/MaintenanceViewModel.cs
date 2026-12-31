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

    public string Facts => string.Join(", ", new[]
    {
        Repair.Minutes <= 1 ? Get("ui.repair.minute") : Get("ui.repair.minutes", Repair.Minutes),
        Repair.NeedsAdmin ? Get("ui.repair.admin") : null,
        Repair.NeedsRestart ? Get("ui.repair.restart") : null,
    }.Where(s => s is not null));
}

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

/// <summary>Repairs and DNS servers.</summary>
public sealed class MaintenanceViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private RepairItem? _running;
    private string _repairResult = string.Empty;
    private string _dnsResult = string.Empty;
    private int _tab;
    private DnsAdapter? _adapter;
    private DnsChoice? _dnsChoice;
    private bool _encrypted = true;
    private bool _loaded;

    public MaintenanceViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        Repairs = [.. RepairCatalog.All.Select(r => new RepairItem(r))];
        DnsChoices = [.. DnsProviders.All.Select(p => new DnsChoice(p))];
        _dnsChoice = DnsChoices[0];
        RunRepairCommand = new AsyncRelayCommand<RepairItem>(RunRepairAsync, r => _running is null && (!r.Repair.NeedsAdmin || _shell.IsAdministrator));
        MeasureDnsCommand = new AsyncRelayCommand(MeasureDnsAsync);
        ApplyDnsCommand = new RelayCommand(ApplyDns, () => _shell.IsAdministrator && _adapter is not null && _dnsChoice is not null);
        ResetDnsCommand = new RelayCommand(ResetDns, () => _shell.IsAdministrator && _adapter is not null);
        RestartAsAdminCommand = new RelayCommand(() => _shell.RestartAsAdministrator("--page=maintenance"));
    }

    public IReadOnlyList<RepairItem> Repairs { get; }

    public IReadOnlyList<DnsChoice> DnsChoices { get; }

    public ObservableCollection<DnsAdapter> Adapters { get; } = [];

    public ObservableCollection<string> Output { get; } = [];

    public AsyncRelayCommand<RepairItem> RunRepairCommand { get; }

    public AsyncRelayCommand MeasureDnsCommand { get; }

    public RelayCommand ApplyDnsCommand { get; }

    public RelayCommand ResetDnsCommand { get; }

    public RelayCommand RestartAsAdminCommand { get; }

    public bool NeedsAdmin => !_shell.IsAdministrator;

    /// <summary>0 repairs, 1 DNS.</summary>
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

    /// <summary>Reads the network settings the first time the page opens.</summary>
    public void EnsureLoaded()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        ReadAdapters();
    }

    public void OpenTab(int tab)
    {
        EnsureLoaded();
        Tab = tab;
    }

    private async Task RunRepairAsync(RepairItem item)
    {
        if (!_shell.Confirm(item.Title, Get("ui.fix.repair-confirm", item.Description, item.Facts), Get("ui.repair.run")))
        {
            return;
        }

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

}
