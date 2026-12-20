using System.Collections.ObjectModel;
using System.Globalization;
using WinMedic.Core.Health;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

public sealed record MetricRow(string Name, string Before, string After, string Difference, string Kind);

/// <summary>"Before and after": the PC measured before the last changes and now. Shown on the changes page.</summary>
public sealed class MeasurementsViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private string _comparisonTitle = string.Empty;
    private string _measureHint = string.Empty;

    public MeasurementsViewModel(IWinMedicEngine engine)
    {
        _engine = engine;
        MeasureCommand = new AsyncRelayCommand(MeasureAsync);
    }

    public AsyncRelayCommand MeasureCommand { get; }

    public ObservableCollection<MetricRow> Metrics { get; } = [];

    public bool HasMetrics => Metrics.Count > 0;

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
