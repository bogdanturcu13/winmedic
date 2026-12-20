using System.Collections.ObjectModel;
using System.Globalization;
using WinMedic.Core.Programs;
using WinMedic.Core.Startup;
using static WinMedic.Core.Localization.Text;

namespace WinMedic.Presentation;

/// <summary>An app of the install catalog with a check box.</summary>
public sealed class AppItem(AppDefinition app, bool installed) : ObservableObject
{
    private bool _isChecked;
    private bool _installed = installed;

    public event EventHandler? CheckedChanged;

    public AppDefinition App { get; } = app;

    public string Name => App.Name;

    /// <summary>The icon of the installed copy, when there is one; otherwise the view shows the first letter.</summary>
    public IconLocation? Icon { get; set; }

    public string Description => App.Description.ToString();

    public bool IsInstalled
    {
        get => _installed;
        set
        {
            if (SetProperty(ref _installed, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(CanCheck));
                if (value)
                {
                    IsChecked = false;
                }
            }
        }
    }

    public bool CanCheck => !IsInstalled;

    public string StatusText => IsInstalled ? Get("ui.programs.installed") : string.Empty;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value && !IsInstalled))
            {
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool Matches(string query) =>
        Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        Description.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        App.Id.Contains(query, StringComparison.OrdinalIgnoreCase);
}

public sealed record AppGroup(string Title, IReadOnlyList<AppItem> Items);

public sealed class UpgradeItem(AvailableUpgrade upgrade, IconLocation? icon = null) : ObservableObject
{
    private bool _isChecked = true;

    public AvailableUpgrade Upgrade { get; } = upgrade;

    public string Name => Upgrade.Name;

    public IconLocation? Icon { get; } = icon;

    public string Versions => $"{Upgrade.Version} → {Upgrade.Available}";

    public bool IsChecked
    {
        get => _isChecked;
        set => SetProperty(ref _isChecked, value);
    }
}

public enum UninstallState
{
    None,
    Queued,
    Running,
    Done,
    Failed,
}

/// <summary>An installed program with a check box for the uninstall queue.</summary>
public sealed class InstalledItem(InstalledProgram program) : ObservableObject
{
    private bool _isChecked;
    private UninstallState _state;

    public event EventHandler? CheckedChanged;

    public InstalledProgram Program { get; } = program;

    public string Name => Program.Name;

    public IconLocation? Icon { get; } = AppIcons.Parse(program.DisplayIcon);

    /// <summary>Version and size only: enough to tell two copies apart.</summary>
    public string Details => string.Join("  ·  ", new[]
    {
        Program.Version,
        Program.Bytes > 0 ? Loc.Size(Program.Bytes) : null,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public bool CanCheck => Program.CanUninstall && State is UninstallState.None or UninstallState.Failed;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value && CanCheck))
            {
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public UninstallState State
    {
        get => _state;
        internal set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusKind));
                OnPropertyChanged(nameof(CanCheck));
                if (!CanCheck)
                {
                    IsChecked = false;
                }
            }
        }
    }

    public string StatusText => State switch
    {
        UninstallState.Queued => Get("ui.programs.state-queued"),
        UninstallState.Running => Get("ui.programs.state-running"),
        UninstallState.Done => Get("ui.programs.state-done"),
        UninstallState.Failed => Get("ui.programs.state-failed"),
        _ => string.Empty,
    };

    public string StatusKind => State switch
    {
        UninstallState.Done => "Ok",
        UninstallState.Failed => "Warning",
        _ => "Info",
    };

    public bool Matches(string query) =>
        Program.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        (Program.Publisher?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false);
}

/// <summary>A program that starts with Windows, with an on/off switch.</summary>
public sealed class StartupRow : ObservableObject
{
    private readonly Action<StartupRow, bool> _toggle;
    private bool _enabled;

    public StartupRow(StartupEntry entry, Action<StartupRow, bool> toggle)
    {
        Entry = entry;
        _enabled = entry.Enabled;
        _toggle = toggle;
    }

    public StartupEntry Entry { get; private set; }

    public string Name => Entry.Name;

    /// <summary>The name without ".lnk" for shortcuts in a Startup folder.</summary>
    public string DisplayName => Entry.Location is StartupLocation.UserFolder or StartupLocation.CommonFolder
        ? Path.GetFileNameWithoutExtension(Entry.Name)
        : Entry.Name;

    public IconLocation? Icon => Entry.FilePath is { Length: > 0 } f ? new IconLocation(f, 0) : null;

    /// <summary>Only the publisher; the file path stays in the tooltip.</summary>
    public string Details => Entry.Publisher ?? string.Empty;

    public string Advice => Entry.Advice switch
    {
        StartupAdvice.Keep => Get("ui.startup.keep"),
        StartupAdvice.SafeToDisable => Get("ui.startup.safe"),
        _ => string.Empty,
    };

    public string AdviceKind => Entry.Advice == StartupAdvice.Keep ? "Warning" : "Ok";

    public string Command => Entry.Command;

    /// <summary>Where the entry is and what it runs, for the tooltip.</summary>
    public string Tooltip => Get("startup.location." + Entry.Location.ToString().ToLowerInvariant()) + "\n" + Entry.Command;

    public bool IsEnabled
    {
        get => _enabled;
        set
        {
            if (_enabled != value)
            {
                _toggle(this, value);
            }
        }
    }

    /// <summary>Called after the change was written, or to put the switch back when it failed.</summary>
    internal void Set(bool enabled)
    {
        _enabled = enabled;
        Entry = Entry with { Enabled = enabled };
        OnPropertyChanged(nameof(IsEnabled));
    }
}
