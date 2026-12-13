using System.Collections.ObjectModel;
using WinMedic.Core.Games;
using WinMedic.Core.Programs;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

/// <summary>A game with its graphics card choice. Changing the box writes the Windows setting at once.</summary>
public sealed class GameRow(GameEntry game, bool dedicated, Action<GameRow, bool> changed) : ObservableObject
{
    private bool _dedicated = dedicated;

    public GameEntry Game { get; } = game;

    public string Name => Game.Name;

    public string Store => Game.Store;

    public IconLocation Icon { get; } = new(game.Exe, 0);

    public bool DedicatedGpu
    {
        get => _dedicated;
        set
        {
            if (SetProperty(ref _dedicated, value))
            {
                changed(this, value);
            }
        }
    }
}

public sealed class GamesViewModel : ObservableObject
{
    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private readonly Func<string, Task<string?>> _applyProfile;
    private string _status = string.Empty;
    private bool _isLoading;
    private bool _loaded;

    public GamesViewModel(IWinMedicEngine engine, IShell shell, Func<string, Task<string?>> applyProfile)
    {
        _engine = engine;
        _shell = shell;
        _applyProfile = applyProfile;
        RefreshCommand = new AsyncRelayCommand(LoadAsync);
        AddGameCommand = new RelayCommand(AddGame);
        AllDedicatedCommand = new RelayCommand(() =>
        {
            foreach (var g in Games)
            {
                g.DedicatedGpu = true;
            }
        }, () => Games.Count > 0);
        GamingSettingsCommand = new AsyncRelayCommand(async _ => Status = await _applyProfile("gaming").ConfigureAwait(true) ?? string.Empty);
    }

    public ObservableCollection<GameRow> Games { get; } = [];

    public AsyncRelayCommand RefreshCommand { get; }

    public RelayCommand AddGameCommand { get; }

    /// <summary>Puts every game on the dedicated graphics card.</summary>
    public RelayCommand AllDedicatedCommand { get; }

    /// <summary>Applies the "Gaming" profile here, with a restore point first.</summary>
    public AsyncRelayCommand GamingSettingsCommand { get; }

    public bool HasGames => Games.Count > 0;

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            return Task.CompletedTask;
        }

        _loaded = true;
        return RefreshCommand.ExecuteAsync();
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        IsLoading = true;
        try
        {
            var games = _engine.Games;
            var (found, preferred) = await Task.Run(() => (games.Find(), games.DedicatedGpuPrograms()), ct).ConfigureAwait(true);
            var known = found.Select(g => g.Exe).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var manual = preferred.Where(p => !known.Contains(p) && File.Exists(p))
                .Select(p => new GameEntry(Path.GetFileNameWithoutExtension(p), p, Get("ui.games.added")));
            var set = preferred.ToHashSet(StringComparer.OrdinalIgnoreCase);
            DiagnosisViewModel.Replace(Games, found.Concat(manual).Select(g => new GameRow(g, set.Contains(g.Exe), OnChanged)));
            Status = Games.Count == 0 ? Get("ui.games.none") : string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Status = ex.Message;
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(HasGames));
            AllDedicatedCommand.RaiseCanExecuteChanged();
        }
    }

    private void AddGame()
    {
        var exe = _shell.AskOpenPath(Get("ui.games.exe-filter"));
        if (exe is null || Games.Any(g => g.Game.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var row = new GameRow(new GameEntry(Path.GetFileNameWithoutExtension(exe), exe, Get("ui.games.added")), false, OnChanged);
        Games.Add(row);
        row.DedicatedGpu = true;
        OnPropertyChanged(nameof(HasGames));
        AllDedicatedCommand.RaiseCanExecuteChanged();
    }

    private void OnChanged(GameRow row, bool on)
    {
        try
        {
            _engine.Games.SetDedicatedGpu(row.Game.Exe, on);
            Status = Get(on ? "ui.games.set-on" : "ui.games.set-off", row.Name);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Status = ex.Message;
        }
    }
}
