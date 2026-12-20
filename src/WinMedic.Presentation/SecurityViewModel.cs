using System.Collections.ObjectModel;
using WinMedic.Core.Health;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

public sealed record SecurityItem(SecurityCheck Check)
{
    public string Title => Get($"security.{Check.Key}.title");

    public string Description => Get($"security.{Check.Key}.description");

    public string StateText => Check.Key switch
    {
        "antivirus" when Check.State is not ("off" or "unknown") => Check.State,
        "updates" when Check.State != "unknown" => Get("security.updates.days", Check.State),
        _ => Get("security.state." + Check.State),
    };

    /// <summary>What to do, only when something is off.</summary>
    public string Advice => Check.Status is SecurityStatus.Critical or SecurityStatus.Warning ? Get($"security.{Check.Key}.advice") : string.Empty;

    public string StatusKind => Check.Status switch
    {
        SecurityStatus.Ok => "Ok",
        SecurityStatus.Critical => "Critical",
        SecurityStatus.Warning => "Warning",
        _ => "Neutral",
    };
}

/// <summary>Read-only check of the protections Windows has, with a link to the right page of Settings.</summary>
public sealed class SecurityViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private string _summary = string.Empty;
    private bool _loaded;

    public SecurityViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        OpenCommand = new RelayCommand<SecurityItem>(i => _shell.OpenSettings(i.Check.SettingsUri));
    }

    public AsyncRelayCommand RefreshCommand { get; }

    public RelayCommand<SecurityItem> OpenCommand { get; }

    public ObservableCollection<SecurityItem> Items { get; } = [];

    public bool NeedsAdmin => !_shell.IsAdministrator;

    public string Summary
    {
        get => _summary;
        private set => SetProperty(ref _summary, value);
    }

    public bool HasProblems => Problems > 0;

    public int Problems => Items.Count(i => i.Check.Status is SecurityStatus.Critical or SecurityStatus.Warning);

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
        var facts = await Task.Run(() => _engine.Security.Read(), ct).ConfigureAwait(true);
        var checks = SecurityEvaluator.Evaluate(facts);
        DiagnosisViewModel.Replace(Items, checks
            .OrderBy(c => c.Status switch { SecurityStatus.Critical => 0, SecurityStatus.Warning => 1, SecurityStatus.Info => 2, _ => 3 })
            .Select(c => new SecurityItem(c)));
        Summary = Problems switch
        {
            0 => Get("ui.security.all-ok"),
            1 => Get("ui.security.problems-one"),
            _ => Get("ui.security.problems", Problems),
        };
        OnPropertyChanged(nameof(Problems));
    }
}
