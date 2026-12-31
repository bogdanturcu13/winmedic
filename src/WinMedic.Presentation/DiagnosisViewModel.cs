using System.Collections.ObjectModel;
using System.Globalization;
using WinMedic.Core.Findings;
using WinMedic.Core.Models;
using WinMedic.Core.Reporting;
using WinMedic.Windows;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

public enum ScreenState
{
    Idle,
    Running,
    Done,
    Failed,
}

public sealed record FindingItem(string Title, string Detail, string Severity, bool IsSuspected, FixAction? Fix = null)
{
    public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);

    public string CertaintyText => IsSuspected ? Get("ui.finding.suspected") : string.Empty;

    public bool HasFix => Fix is not null;

    public string FixLabel => Fix is null ? string.Empty : Get("fix." + Fix.Label);

    public static FindingItem From(Finding f, bool withFix = false) =>
        new(f.Title, f.Detail, f.Severity.ToString(), f.Certainty == Certainty.Suspected, withFix ? Fixes.For(f) : null);
}

/// <summary>A ranked recommendation, with the button that carries it out when WinMedic can.</summary>
public sealed record RecommendationItem(int Number, string Action, string Facts, string Measure, FixAction? Fix = null)
{
    public bool HasFix => Fix is not null;

    public string FixLabel => Fix is null ? string.Empty : Get("fix." + Fix.Label);

    public string MeasureTip => string.IsNullOrWhiteSpace(Measure) ? string.Empty : Get("ui.diagnosis.measure-tip", Measure);
}

public sealed record SummaryRow(string Label, string Value);

public sealed class DiagnosisViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private ScreenState _state = ScreenState.Idle;
    private string _step = string.Empty;
    private string _planMbps = string.Empty;
    private bool _includeSpeedTest;
    private bool _started;
    private string _verdict = string.Empty;
    private string _verdictDetail = string.Empty;
    private string _verdictLevel = "Good";
    private string _error = string.Empty;
    private DiagnosisResult? _result;
    private bool _isPartial;
    private string _fixText = string.Empty;

    public DiagnosisViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        AnalyzeCommand = new AsyncRelayCommand(AnalyzeAsync);
        AnalyzeCommand.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsRunning));
        CancelCommand = new RelayCommand(AnalyzeCommand.Cancel);
        SaveReportCommand = new RelayCommand(SaveReport, () => _result is not null);
        FixCommand = new RelayCommand<FixAction>(f => _ = FixAsync(f), _ => !IsRunning);
        FixAllCommand = new RelayCommand(() => _ = FixAllAsync(), () => AutoFixes.Count > 0 && !IsRunning);
        FullAnalyzeCommand = new RelayCommand(() =>
        {
            // The options are read when the analysis starts, before its first await.
            IncludeSpeedTest = true;
            AnalyzeCommand.Execute(null);
            IncludeSpeedTest = false;
        }, () => !IsRunning);
        AnalyzeCommand.PropertyChanged += (_, _) =>
        {
            FixAllCommand.RaiseCanExecuteChanged();
            FullAnalyzeCommand.RaiseCanExecuteChanged();
            FixCommand.RaiseCanExecuteChanged();
        };
    }

    /// <summary>Changes and repairs WinMedic can make without leaving the page, from every problem found.</summary>
    public IReadOnlyList<FixAction> AutoFixes { get; private set; } = [];

    public bool HasAutoFixes => AutoFixes.Count > 0;

    /// <summary>Applies every change and runs every repair the analysis recommends, then checks again.</summary>
    public RelayCommand FixAllCommand { get; }

    /// <summary>The analysis with the download speed test (about 15 seconds more).</summary>
    public RelayCommand FullAnalyzeCommand { get; }

    /// <summary>The quick analysis runs by itself the first time the page is shown.</summary>
    public void EnsureStarted()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        if (_result is null && !IsRunning)
        {
            AnalyzeCommand.Execute(null);
        }
    }

    private async Task FixAllAsync()
    {
        var tweaks = AutoFixes.Where(f => f.Kind == FixKind.Tweak).Select(f => f.Target).ToList();
        var fixes = AutoFixes.Where(f => f.Kind != FixKind.Tweak).ToList();
        if (tweaks.Count > 0)
        {
            fixes.Insert(0, new FixAction(FixKind.Tweak, string.Join(',', tweaks), "all"));
        }

        var said = new List<string>();
        foreach (var fix in fixes)
        {
            if (Fixer is not null && await Fixer(fix).ConfigureAwait(true) is { Length: > 0 } text)
            {
                said.Add(text);
            }
        }

        // After the new analysis, which clears the text of the previous one.
        await AnalyzeCommand.ExecuteAsync().ConfigureAwait(true);
        FixText = string.Join(" ", said);
    }

    /// <summary>Carries out a recommendation: opens the page, marks the change or starts the repair.</summary>
    public RelayCommand<FixAction> FixCommand { get; }

    /// <summary>Set by the main window: goes to pages, marks changes and runs repairs.</summary>
    public Func<FixAction, Task<string?>>? Fixer { get; set; }

    /// <summary>What the last fix did, when it needs saying (a change marked on another page).</summary>
    public string FixText
    {
        get => _fixText;
        private set => SetProperty(ref _fixText, value);
    }

    internal async Task FixAsync(FixAction fix)
    {
        FixText = string.Empty;
        switch (fix.Kind)
        {
            case FixKind.Settings:
                _shell.OpenSettings(fix.Target);
                break;
            case FixKind.Admin:
                _shell.RestartAsAdministrator("--page=" + fix.Target);
                break;
            default:
                if (Fixer is not null)
                {
                    var text = await Fixer(fix).ConfigureAwait(true) ?? string.Empty;
                    if (fix.Kind is FixKind.Tweak or FixKind.Repair)
                    {
                        await AnalyzeCommand.ExecuteAsync().ConfigureAwait(true);
                    }

                    FixText = text;
                }

                break;
        }
    }

    public AsyncRelayCommand AnalyzeCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand SaveReportCommand { get; }

    public bool IsRunning => AnalyzeCommand.IsRunning;

    public ScreenState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(HasResult));
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(HasFailed));
            }
        }
    }

    /// <summary>True as soon as there is something to read: the hardware part comes seconds before the network part.</summary>
    public bool HasResult => State == ScreenState.Done || (State == ScreenState.Running && _isPartial);

    public bool IsIdle => State == ScreenState.Idle;

    public bool HasFailed => State == ScreenState.Failed;

    public string Step
    {
        get => _step;
        private set => SetProperty(ref _step, value);
    }

    /// <summary>Contracted download speed in Mbps, as typed (optional).</summary>
    public string PlanMbps
    {
        get => _planMbps;
        set => SetProperty(ref _planMbps, value);
    }

    public bool IncludeSpeedTest
    {
        get => _includeSpeedTest;
        set => SetProperty(ref _includeSpeedTest, value);
    }

    /// <summary>The one-sentence answer shown in large type.</summary>
    public string Verdict
    {
        get => _verdict;
        private set => SetProperty(ref _verdict, value);
    }

    public string VerdictDetail
    {
        get => _verdictDetail;
        private set => SetProperty(ref _verdictDetail, value);
    }

    /// <summary>"Good", "Attention" or "Critical": drives the colour of the verdict marker.</summary>
    public string VerdictLevel
    {
        get => _verdictLevel;
        private set => SetProperty(ref _verdictLevel, value);
    }

    public string Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    public ObservableCollection<RecommendationItem> Recommendations { get; } = [];

    public ObservableCollection<FindingItem> Problems { get; } = [];

    public ObservableCollection<FindingItem> Passed { get; } = [];

    public ObservableCollection<SummaryRow> Summary { get; } = [];

    public string PassedHeader => Get("ui.diagnosis.passed", Passed.Count);

    internal static double? ParsePlan(string text) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : null;

    private async Task AnalyzeAsync(CancellationToken ct)
    {
        _isPartial = false;
        State = ScreenState.Running;
        Error = string.Empty;
        var progress = new Progress<string>(s => Step = s);
        var hardware = new Progress<DiagnosisResult>(ShowHardware);
        try
        {
            var result = await _engine.DiagnoseAsync(new DiagnosisOptions(true, IncludeSpeedTest, ParsePlan(PlanMbps)), progress, hardware, ct).ConfigureAwait(true);
            Show(result);
        }
        catch (OperationCanceledException)
        {
            State = _result is null ? ScreenState.Idle : ScreenState.Done;
            throw;
        }
        catch (Exception ex)
        {
            Error = Get("ui.diagnosis.failed", ex.Message);
            State = ScreenState.Failed;
        }
    }

    /// <summary>The hardware part, while the network is still being measured.</summary>
    internal void ShowHardware(DiagnosisResult result)
    {
        // Progress arrives through the message queue: ignore it if the whole analysis has already ended.
        if (State != ScreenState.Running)
        {
            return;
        }

        Fill(result, partial: true);
        _isPartial = true;
        OnPropertyChanged(nameof(HasResult));
    }

    internal void Show(DiagnosisResult result)
    {
        _result = result;
        Fill(result, partial: false);
        SaveReportCommand.RaiseCanExecuteChanged();
        State = ScreenState.Done;
    }

    private void Fill(DiagnosisResult result, bool partial)
    {
        var problems = result.Findings.Where(f => f.Severity > Severity.Ok).ToList();
        var toFix = problems.Count(f => f.Severity >= Severity.Warning && f.Certainty == Certainty.Confirmed);
        var suspected = problems.Count(f => f.Certainty == Certainty.Suspected);
        var passed = result.Findings.Where(f => f.Severity == Severity.Ok).ToList();

        // Saying "everything looks fine" when some parts could not be read would be false.
        var incomplete = result.Inventory.CollectorErrors.Count > 0;
        Verdict = toFix switch
        {
            0 when partial => Get("ui.verdict.partial"),
            0 when incomplete => Get("ui.verdict.incomplete"),
            0 => Get("ui.verdict.none"),
            1 => Get("ui.verdict.one"),
            _ => Get("ui.verdict.some", toFix),
        };
        var minor = problems.Count - toFix;
        VerdictDetail = minor == 0
            ? Get("ui.verdict.detail-none", passed.Count)
            : Get("ui.verdict.detail", minor, suspected, passed.Count);
        VerdictLevel = problems.Any(f => f.Severity == Severity.Critical) ? "Critical" : toFix > 0 || incomplete ? "Attention" : partial ? "Info" : "Good";

        Replace(Recommendations, result.Top.Select((f, i) => new RecommendationItem(
            i + 1,
            f.Recommendation!.Action,
            Get("ui.recommendation.facts",
                Get("impact." + f.Recommendation.Impact.ToString().ToLowerInvariant()),
                RiskText(f.Recommendation.Risk),
                f.Recommendation.Reversible ? Get("ui.reversible") : Get("ui.not-reversible")),
            f.Recommendation.HowToMeasure,
            Fixes.For(f))));

        // A problem already in the list above keeps its button there only.
        var ranked = result.Top.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        Replace(Problems, problems.Select(f => FindingItem.From(f, withFix: !ranked.Contains(f.Id))));
        Replace(Passed, passed.Select(f => FindingItem.From(f)));
        AutoFixes = [.. problems.Select(Fixes.For).OfType<FixAction>().Where(f => f.Kind is FixKind.Tweak or FixKind.Repair).Distinct()];
        OnPropertyChanged(nameof(AutoFixes));
        OnPropertyChanged(nameof(HasAutoFixes));
        FixAllCommand.RaiseCanExecuteChanged();
        FixText = string.Empty;
        Replace(Summary, BuildSummary(result.Inventory));
        OnPropertyChanged(nameof(PassedHeader));
    }

    internal static IEnumerable<SummaryRow> BuildSummary(Inventory inv)
    {
        if (inv.System is { } s)
        {
            yield return new SummaryRow(Get("ui.summary.pc"), $"{s.Manufacturer} {s.Model}");
            yield return new SummaryRow("Windows", $"{s.OsCaption} ({s.OsBuild})");
        }

        if (inv.Cpu is { } cpu)
        {
            yield return new SummaryRow(Get("ui.summary.cpu"), cpu.Name);
        }

        if (inv.MemoryModules.Count > 0)
        {
            var total = inv.MemoryModules.Sum(m => m.CapacityBytes);
            var speed = inv.MemoryModules.Select(m => m.ConfiguredMhz ?? m.RatedMhz).FirstOrDefault(v => v is not null);
            yield return new SummaryRow(Get("ui.summary.ram"),
                Get("ui.summary.ram-value", Loc.Size(total), inv.MemoryModules.Count, speed?.ToString(CultureInfo.CurrentCulture) ?? "?"));
        }

        foreach (var g in inv.Gpus)
        {
            yield return new SummaryRow(Get("ui.summary.gpu"), g.Name);
        }

        foreach (var v in inv.Volumes)
        {
            yield return new SummaryRow(Get("ui.summary.drive", v.Name), Get("ui.summary.drive-value", Loc.Size(v.FreeBytes), Loc.Size(v.TotalBytes)));
        }

        if (inv.Network?.Wifi is { } w)
        {
            yield return new SummaryRow("Wi-Fi", Get("ui.summary.wifi-value", w.Ssid ?? "?", w.Band ?? "?", w.RssiDbm?.ToString(CultureInfo.CurrentCulture) ?? "?",
                w.ReceiveRateMbps?.ToString("0", CultureInfo.CurrentCulture) ?? "?"));
        }

        if (inv.Network?.Throughput is { } t)
        {
            yield return new SummaryRow(Get("ui.summary.download"), Get("ui.summary.download-value", t.DownloadMbps.ToString("0", CultureInfo.CurrentCulture),
                t.BufferbloatMs?.ToString("0", CultureInfo.CurrentCulture) ?? "?"));
        }
    }

    private void SaveReport()
    {
        if (_result is null)
        {
            return;
        }

        var name = $"winmedic-{DateTime.Now:yyyy-MM-dd-HHmm}.md";
        var path = _shell.AskSavePath(name, Get("ui.save.filter"));
        if (path is null)
        {
            return;
        }

        File.WriteAllText(path, path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? Report.ToJson(_result) : Report.ToMarkdown(_result));
    }

    internal static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }
}
