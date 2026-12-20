using WinMedic.Core.Settings;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

public sealed record LanguageOption(string? Code, string Name);

/// <summary>Preferences of WinMedic itself.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    public const double MinZoom = 0.8;
    public const double MaxZoom = 1.6;

    private readonly IWinMedicEngine _engine;
    private readonly IShell _shell;
    private readonly AppSettings _settings;
    private LanguageOption _language;
    private string _message = string.Empty;
    public SettingsViewModel(IWinMedicEngine engine, IShell shell)
    {
        _engine = engine;
        _shell = shell;
        _settings = engine.Settings.Load();
        Languages = [new(null, Get("ui.settings.language-system")), new("es", "Español"), new("en", "English")];
        _language = Languages.FirstOrDefault(l => l.Code == _settings.Language) ?? Languages[0];
        ZoomInCommand = new RelayCommand(() => Zoom = Math.Round(Zoom + 0.1, 1));
        ZoomOutCommand = new RelayCommand(() => Zoom = Math.Round(Zoom - 0.1, 1));
        ZoomResetCommand = new RelayCommand(() => Zoom = 1.0);
        OpenDataCommand = new RelayCommand(() => _shell.OpenFolder(JsonSettingsStore.DataFolder));
    }

    public IReadOnlyList<LanguageOption> Languages { get; }

    public RelayCommand ZoomInCommand { get; }

    public RelayCommand ZoomOutCommand { get; }

    public RelayCommand ZoomResetCommand { get; }

    public RelayCommand OpenDataCommand { get; }

    public IReadOnlyList<LanguageOption> Themes { get; } =
        [
            new("fluent", Get("ui.settings.theme-fluent")),
            new("clinic", Get("ui.settings.theme-clinic")),
            new("minimal", Get("ui.settings.theme-minimal")),
            new("anime", Get("ui.settings.theme-anime")),
            new("cyberpunk", Get("ui.settings.theme-cyberpunk")),
        ];

    /// <summary>The look of the app; changes at once.</summary>
    public LanguageOption Theme
    {
        get => Themes.FirstOrDefault(t => t.Code == _engine.Settings.Load().Theme) ?? Themes[0];
        set
        {
            if (value?.Code is { } code && code != _engine.Settings.Load().Theme)
            {
                Update(s => s.Theme = code);
                OnPropertyChanged();
                _shell.ApplyTheme(code, _engine.Settings.Load().Mode);
            }
        }
    }

    public IReadOnlyList<LanguageOption> Modes { get; } =
        [new("system", Get("ui.settings.mode-system")), new("light", Get("ui.settings.mode-light")), new("dark", Get("ui.settings.mode-dark"))];

    /// <summary>Light or dark, for whichever theme is chosen; changes at once.</summary>
    public LanguageOption Mode
    {
        get => Modes.FirstOrDefault(m => m.Code == _engine.Settings.Load().Mode) ?? Modes[0];
        set
        {
            if (value?.Code is { } code && code != _engine.Settings.Load().Mode)
            {
                Update(s => s.Mode = code);
                OnPropertyChanged();
                _shell.ApplyTheme(_engine.Settings.Load().Theme, code);
            }
        }
    }

    public LanguageOption Language
    {
        get => _language;
        set
        {
            if (value is not null && SetProperty(ref _language, value))
            {
                Update(s => s.Language = value.Code);
                _shell.ApplyLanguage(value.Code);
            }
        }
    }

    /// <summary>Interface size, 80 % to 160 %. Ctrl + and Ctrl − change it anywhere in the app.</summary>
    public double Zoom
    {
        get => _settings.Zoom is >= MinZoom and <= MaxZoom ? _settings.Zoom : 1.0;
        set
        {
            var z = Math.Clamp(Math.Round(value, 2), MinZoom, MaxZoom);
            if (Math.Abs(z - _settings.Zoom) > 0.001)
            {
                Update(s => s.Zoom = z);
                OnPropertyChanged();
                OnPropertyChanged(nameof(ZoomText));
            }
        }
    }

    public string ZoomText => $"{Zoom * 100:0} %";

    /// <summary>Ask GitHub for a newer version when WinMedic opens.</summary>
    public bool CheckUpdatesAtStart
    {
        get => _engine.Settings.Load().CheckUpdatesAtStart;
        set
        {
            Update(s => s.CheckUpdatesAtStart = value);
            OnPropertyChanged();
        }
    }

    public string DataFolder => JsonSettingsStore.DataFolder;

    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    /// <summary>Changes one preference on top of what is saved now, so changes made by other pages are kept.</summary>
    private void Update(Action<AppSettings> change)
    {
        change(_settings);
        try
        {
            var saved = _engine.Settings.Load();
            change(saved);
            _engine.Settings.Save(saved);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Message = ex.Message;
        }
    }
}
