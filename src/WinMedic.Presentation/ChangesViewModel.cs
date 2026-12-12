using System.Collections.ObjectModel;
using System.Globalization;
using WinMedic.Core.Catalog;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

public sealed record ChangeDetailLine(string What, string Values);

/// <summary>One change in the history: a setting applied or undone, with what it changed.</summary>
public sealed class ChangeItem(ChangeRecord record, bool canUndo, bool undoneByWindows) : ObservableObject
{
    private bool _isOpen;

    public ChangeRecord Record { get; } = record;

    public string Title => Record.Tweak?.Title.ToString() ?? Record.TweakId;

    public string ActionText => Record.Failed ? Get("ui.changes.failed")
        : Record.Action == HistoryEntry.Applied ? Get("ui.changes.applied") : Get("ui.changes.reverted");

    public string StatusKind => Record.Failed ? "Critical" : undoneByWindows ? "Warning" : Record.Action == HistoryEntry.Applied ? "Applied" : "None";

    public string Note => undoneByWindows ? Get("ui.changes.undone-by-windows") : string.Empty;

    public string TimeText => Record.At.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);

    public bool CanUndo => canUndo;

    public string UndoText => Record.Action == HistoryEntry.Applied ? Get("ui.changes.undo") : Get("ui.changes.redo");

    public IReadOnlyList<ChangeDetailLine> Details { get; } =
        [.. record.Details.Select(d => new ChangeDetailLine(d.What, Values(d)))];

    public bool HasDetails => Details.Count > 0;

    public bool IsOpen
    {
        get => _isOpen;
        set => SetProperty(ref _isOpen, value);
    }

    private static string Values(ChangeDetail d) => (d.Before, d.After) switch
    {
        (null, null) => string.Empty,
        (null, var after) => "→ " + after,
        (var before, null) => before + " →",
        var (before, after) => $"{before} → {after}",
    };
}

public sealed record ChangeGroup(string Title, IReadOnlyList<ChangeItem> Items);

/// <summary>Everything WinMedic changed, newest first, with the values before and after and undo for each change.</summary>
public sealed class ChangesViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private string _resultText = string.Empty;
    private bool _isBusy;
    private bool _isEmpty;

    public ChangesViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        UndoCommand = new AsyncRelayCommand<ChangeItem>(UndoAsync, i => i.CanUndo && _shell.IsAdministrator && !_isBusy);
        ToggleCommand = new RelayCommand<ChangeItem>(i => i.IsOpen = !i.IsOpen);
        RestartAsAdminCommand = new RelayCommand(() => _shell.RestartAsAdministrator("--page=changes"));
    }

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand<ChangeItem> UndoCommand { get; }

    public RelayCommand<ChangeItem> ToggleCommand { get; }

    public RelayCommand RestartAsAdminCommand { get; }

    public ObservableCollection<ChangeGroup> Groups { get; } = [];

    public bool NeedsAdmin => !_shell.IsAdministrator;

    public bool IsEmpty
    {
        get => _isEmpty;
        private set => SetProperty(ref _isEmpty, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                UndoCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string ResultText
    {
        get => _resultText;
        private set => SetProperty(ref _resultText, value);
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        IsBusy = true;
        try
        {
            var groups = await Task.Run(Build, ct).ConfigureAwait(true);
            DiagnosisViewModel.Replace(Groups, groups);
            IsEmpty = Groups.Count == 0;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private List<ChangeGroup> Build()
    {
        var history = _engine.TweakHistory.Load();
        var catalog = _engine.LoadTweaks().Tweaks.ToDictionary(t => t.Id);
        var records = ChangeLog.Build(history, catalog);
        TweakEngine? engine = null;
        try
        {
            engine = _engine.CreateTweakEngine();
        }
        catch (PlatformNotSupportedException)
        {
            // Without Windows the history is still shown, without undo.
        }

        var drift = engine is null ? [] : TweakGuard.FindDrift(history, catalog, engine).Select(d => d.Tweak.Id).ToHashSet();
        return [.. records
            .GroupBy(r => r.BatchIndex)
            .Select(g =>
            {
                var at = g.First().At.ToLocalTime();
                var title = at.ToString("D", CultureInfo.CurrentCulture) + ", " + at.ToString("t", CultureInfo.CurrentCulture);
                return new ChangeGroup(title, [.. g.Select(r => new ChangeItem(r, CanUndo(r, engine, history), r.IsLatest && drift.Contains(r.TweakId)))]);
            })];
    }

    private static bool CanUndo(ChangeRecord r, TweakEngine? engine, IReadOnlyList<HistoryBatch> history)
    {
        if (engine is null || r.Tweak is null || !r.IsLatest || r.Failed)
        {
            return false;
        }

        if (r.Action == HistoryEntry.Applied)
        {
            return TweakEngine.CanRevert(r.Tweak, TweakBatch.LastSnapshot(history, r.TweakId) is not null) && engine.Detect(r.Tweak) != TweakState.NotApplied;
        }

        return engine.Detect(r.Tweak) != TweakState.Applied;
    }

    private async Task UndoAsync(ChangeItem item)
    {
        var tweak = item.Record.Tweak!;
        IsBusy = true;
        ResultText = string.Empty;
        try
        {
            var undoApply = item.Record.Action == HistoryEntry.Applied;
            var result = await Task.Run(() =>
            {
                var engine = _engine.CreateTweakEngine();
                // A single change is quick to redo by hand, so no restore point: the history keeps the previous values.
                return _engine.CreateTweakBatch(engine).Run(undoApply ? [] : [tweak], undoApply ? [tweak] : [], createRestorePoint: false);
            }).ConfigureAwait(true);
            var outcome = result.Outcomes.FirstOrDefault();
            ResultText = outcome is { Success: true }
                ? Get(undoApply ? "ui.changes.undone" : "ui.changes.redone", tweak.Title.ToString())
                : Get("ui.changes.undo-failed", tweak.Title.ToString(), outcome?.Error ?? string.Empty);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ResultText = Get("ui.changes.undo-failed", tweak.Title.ToString(), ex.Message);
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshCommand.ExecuteAsync().ConfigureAwait(true);
    }
}
