namespace WinMedic.Presentation;

/// <summary>The storage page: disk analysis and cleanup as two tabs.</summary>
public sealed class SpaceViewModel(CleanersViewModel cleaners, DiskViewModel disk) : ObservableObject
{
    private int _tab;

    public CleanersViewModel Cleaners { get; } = cleaners;

    public DiskViewModel Disk { get; } = disk;

    /// <summary>0 disk analysis, 1 cleanup.</summary>
    public int Tab
    {
        get => _tab;
        set => SetProperty(ref _tab, value);
    }
}
