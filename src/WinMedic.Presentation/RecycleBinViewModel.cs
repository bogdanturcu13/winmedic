using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

/// <summary>The Recycle Bin bar shown on the cleanup and disk pages.</summary>
public sealed class RecycleBinViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private long _bytes;
    private long _items;

    public RecycleBinViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        EmptyCommand = new AsyncRelayCommand(EmptyAsync, () => _items > 0);
    }

    public AsyncRelayCommand EmptyCommand { get; }

    public bool HasItems => _items > 0;

    public string Text => _items > 0 ? Get("ui.recycle.size", Loc.Size(_bytes), _items) : Get("ui.recycle.empty");

    public async Task RefreshAsync()
    {
        try
        {
            var bin = _engine.RecycleBin;
            (_bytes, _items) = await Task.Run(bin.Measure).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or System.Runtime.InteropServices.COMException)
        {
            (_bytes, _items) = (0, 0);
        }

        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(HasItems));
        EmptyCommand.RaiseCanExecuteChanged();
    }

    private async Task EmptyAsync(CancellationToken ct)
    {
        if (!_shell.Confirm(Get("ui.recycle.title"), Get("ui.recycle.confirm", Loc.Size(_bytes)), Get("ui.recycle.button")))
        {
            return;
        }

        var bin = _engine.RecycleBin;
        await Task.Run(bin.Empty, ct).ConfigureAwait(true);
        await RefreshAsync().ConfigureAwait(true);
    }
}
