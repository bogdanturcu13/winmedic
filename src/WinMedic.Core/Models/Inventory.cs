namespace WinMedic.Core.Models;

/// <summary>Everything WinMedic knows about a machine after a read-only diagnosis.</summary>
public sealed record Inventory
{
    public DateTimeOffset CollectedAt { get; init; } = DateTimeOffset.Now;
    public bool CollectedAsAdmin { get; init; }
    public SystemInfo? System { get; init; }
    public CpuInfo? Cpu { get; init; }
    public IReadOnlyList<MemoryModule> MemoryModules { get; init; } = [];
    public int? MemorySlots { get; init; }
    public IReadOnlyList<PhysicalDiskInfo> PhysicalDisks { get; init; } = [];
    public IReadOnlyList<VolumeInfo> Volumes { get; init; } = [];
    public bool? TrimEnabled { get; init; }
    public long? HibernationFileBytes { get; init; }
    public IReadOnlyList<GpuInfo> Gpus { get; init; } = [];
    public PowerInfo? Power { get; init; }
    public IReadOnlyList<StartupItem> StartupItems { get; init; } = [];
    public int? ProcessCount { get; init; }
    public IReadOnlyList<DriverInfo> Drivers { get; init; } = [];
    public IReadOnlyList<DeviceProblem> DeviceProblems { get; init; } = [];
    public NetworkReport? Network { get; init; }

    /// <summary>Errors from collectors that failed; a partial inventory is still useful.</summary>
    public IReadOnlyList<string> CollectorErrors { get; init; } = [];
}

public sealed record SystemInfo(
    string Manufacturer,
    string Model,
    string OsCaption,
    string OsBuild,
    string? BiosVersion,
    DateTimeOffset? LastBoot,
    long TotalMemoryBytes,
    long FreeMemoryBytes,
    bool IsLaptop);

public sealed record CpuInfo(
    string Name,
    int Cores,
    int LogicalProcessors,
    int MaxClockMhz,
    int? CurrentClockMhz,
    int? PerformancePercent);

/// <summary>A RAM module. <see cref="RatedMhz"/> is what the module advertises; <see cref="ConfiguredMhz"/> is what it runs at.</summary>
public sealed record MemoryModule(
    string Slot,
    long CapacityBytes,
    int? RatedMhz,
    int? ConfiguredMhz,
    string? Manufacturer,
    string? PartNumber,
    string? Channel);

public sealed record PhysicalDiskInfo(
    string Name,
    string MediaType,
    string BusType,
    long SizeBytes,
    string Health,
    int? TemperatureC,
    int? WearPercent,
    long? PowerOnHours,
    long? ReadErrors,
    long? WriteErrors);

public sealed record VolumeInfo(
    string Name,
    string? Label,
    string? FileSystem,
    long TotalBytes,
    long FreeBytes)
{
    public double FreePercent => TotalBytes > 0 ? 100.0 * FreeBytes / TotalBytes : 0;
}

public sealed record GpuInfo(
    string Name,
    string? DriverVersion,
    DateTimeOffset? DriverDate,
    int? RefreshRateHz,
    string? Resolution);

public sealed record PowerInfo(
    string? ActivePlanName,
    bool? OnBattery,
    int? BatteryPercent);

public sealed record StartupItem(
    string Name,
    string Command,
    string Location);

public sealed record DriverInfo(
    string DeviceClass,
    string DeviceName,
    string? Version,
    DateTimeOffset? Date,
    string? Manufacturer);

/// <summary>A device reported by Plug and Play with a ConfigManagerErrorCode other than 0.</summary>
public sealed record DeviceProblem(
    string Name,
    int ErrorCode,
    string? DeviceClass)
{
    /// <summary>Code 22 means "device disabled": a choice, not a fault.</summary>
    public bool IsJustDisabled => ErrorCode == 22;
}
