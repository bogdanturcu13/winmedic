using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Win32;
using WinMedic.Core.Models;

namespace WinMedic.Windows;

/// <summary>
/// Collects the hardware and system part of the inventory. Strictly read-only.
/// Each collector is isolated: if one fails, the error is recorded and the rest continue.
/// </summary>
[SupportedOSPlatform("windows")]
public static class InventoryCollector
{
    public static Inventory Collect(NetworkReport? network = null) =>
        CollectAsync(CancellationToken.None).GetAwaiter().GetResult() with { Network = network };

    /// <summary>
    /// Runs every collector at the same time (they are independent and mostly wait on WMI),
    /// so the total time is that of the slowest one instead of the sum of all.
    /// </summary>
    public static async Task<Inventory> CollectAsync(CancellationToken ct)
    {
        var errors = new System.Collections.Concurrent.ConcurrentQueue<string>();

        Task<T?> Run<T>(string name, Func<T> collect) => Task.Run(() =>
        {
            try
            {
                return collect();
            }
            catch (Exception ex)
            {
                errors.Enqueue($"{name}: {ex.Message}");
                return default;
            }
        }, ct);

        var system = Run("system", CollectSystem);
        var cpu = Run("cpu", CollectCpu);
        var memory = Run("memory", CollectMemory);
        var slots = Run("memory-slots", () => (int?)Wmi.Query("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray").Sum(r => r.Int("MemoryDevices") ?? 0));
        var disks = Run("disks", CollectDisks);
        var volumes = Run("volumes", CollectVolumes);
        var trim = Run("trim", ReadTrim);
        var hibernation = Run("hibernation", ReadHibernationFile);
        var gpus = Run("gpu", CollectGpus);
        var power = Run("power", CollectPower);
        var startup = Run("startup", CollectStartup);
        var processes = Run("processes", () => (int?)Process.GetProcesses().Length);
        var drivers = Run("drivers", CollectDrivers);
        var devices = Run("devices", CollectDeviceProblems);
        await Task.WhenAll(system, cpu, memory, slots, disks, volumes, trim, hibernation, gpus, power, startup, processes, drivers, devices)
            .ConfigureAwait(false);

        // Report errors in a stable order, whatever order the collectors finished in.
        return new Inventory
        {
            CollectedAsAdmin = IsAdministrator(),
            System = system.Result,
            Cpu = cpu.Result,
            MemoryModules = memory.Result ?? [],
            MemorySlots = slots.Result,
            PhysicalDisks = disks.Result ?? [],
            Volumes = volumes.Result ?? [],
            TrimEnabled = trim.Result,
            HibernationFileBytes = hibernation.Result,
            Gpus = gpus.Result ?? [],
            Power = power.Result,
            StartupItems = startup.Result ?? [],
            ProcessCount = processes.Result,
            Drivers = drivers.Result ?? [],
            DeviceProblems = devices.Result ?? [],
            CollectorErrors = [.. errors.Order(StringComparer.Ordinal)],
        };
    }

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static SystemInfo CollectSystem()
    {
        var cs = Wmi.Query("SELECT Manufacturer, Model, TotalPhysicalMemory, PCSystemType FROM Win32_ComputerSystem").First();
        var os = Wmi.Query("SELECT Caption, BuildNumber, LastBootUpTime, FreePhysicalMemory FROM Win32_OperatingSystem").First();
        var bios = Wmi.Query("SELECT SMBIOSBIOSVersion FROM Win32_BIOS").FirstOrDefault();
        var hasBattery = Wmi.Query("SELECT Name FROM Win32_Battery").Count > 0;
        return new SystemInfo(
            cs.Str("Manufacturer") ?? "?",
            cs.Str("Model") ?? "?",
            os.Str("Caption") ?? "Windows",
            os.Str("BuildNumber") ?? "?",
            bios?.Str("SMBIOSBIOSVersion"),
            os.Date("LastBootUpTime"),
            cs.Long("TotalPhysicalMemory") ?? 0,
            (os.Long("FreePhysicalMemory") ?? 0) * 1024,
            cs.Int("PCSystemType") == 2 || hasBattery);
    }

    private static CpuInfo CollectCpu()
    {
        var p = Wmi.Query("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, CurrentClockSpeed FROM Win32_Processor").First();
        int? performance = null;
        try
        {
            performance = Wmi.Query("SELECT PercentProcessorPerformance FROM Win32_PerfFormattedData_Counters_ProcessorInformation WHERE Name='_Total'")
                .FirstOrDefault()?.Int("PercentProcessorPerformance");
        }
        catch (Exception)
        {
            // Counter not available on every edition; it is optional.
        }

        return new CpuInfo(
            p.Str("Name") ?? "?",
            p.Int("NumberOfCores") ?? 0,
            p.Int("NumberOfLogicalProcessors") ?? 0,
            p.Int("MaxClockSpeed") ?? 0,
            p.Int("CurrentClockSpeed"),
            performance);
    }

    private static List<MemoryModule> CollectMemory() =>
        [.. Wmi.Query("SELECT DeviceLocator, BankLabel, Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber FROM Win32_PhysicalMemory")
            .Select(r => new MemoryModule(
                r.Str("DeviceLocator") ?? "?",
                r.Long("Capacity") ?? 0,
                r.Int("Speed"),
                r.Int("ConfiguredClockSpeed"),
                r.Str("Manufacturer"),
                r.Str("PartNumber"),
                r.Str("BankLabel")))];

    private static List<PhysicalDiskInfo> CollectDisks()
    {
        const string ns = @"root\Microsoft\Windows\Storage";
        var counters = new Dictionary<string, Dictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var c in Wmi.Query("SELECT DeviceId, Temperature, Wear, PowerOnHours, ReadErrorsTotal, WriteErrorsTotal FROM MSFT_StorageReliabilityCounter", ns))
            {
                if (c.Str("DeviceId") is { } id)
                {
                    counters[id] = c;
                }
            }
        }
        catch (Exception)
        {
            // Reliability counters need administrator rights; the rest of the disk data does not.
        }

        return [.. Wmi.Query("SELECT DeviceId, FriendlyName, MediaType, BusType, Size, HealthStatus FROM MSFT_PhysicalDisk", ns)
            .Select(d =>
            {
                counters.TryGetValue(d.Str("DeviceId") ?? string.Empty, out var c);
                return new PhysicalDiskInfo(
                    d.Str("FriendlyName") ?? "?",
                    d.Int("MediaType") switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", _ => "Unknown" },
                    d.Int("BusType") switch { 7 => "USB", 8 => "RAID", 11 => "SATA", 17 => "NVMe", 15 => "File-backed", int b => $"Bus {b}", null => "?" },
                    d.Long("Size") ?? 0,
                    d.Int("HealthStatus") switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown" },
                    NullIfZero(c?.Int("Temperature")),
                    c?.Int("Wear"),
                    c?.Long("PowerOnHours"),
                    c?.Long("ReadErrorsTotal"),
                    c?.Long("WriteErrorsTotal"));
            })];
    }

    private static int? NullIfZero(int? v) => v is 0 ? null : v;

    private static List<VolumeInfo> CollectVolumes() =>
        [.. DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .Select(d => new VolumeInfo(d.Name.TrimEnd('\\'), d.VolumeLabel, d.DriveFormat, d.TotalSize, d.AvailableFreeSpace))];

    private static bool? ReadTrim()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\FileSystem");
        return key?.GetValue("DisableDeleteNotification") is int v ? v == 0 : null;
    }

    private static long? ReadHibernationFile()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true };
        return new DirectoryInfo(root).EnumerateFiles("hiberfil.sys", options).FirstOrDefault()?.Length;
    }

    private static List<GpuInfo> CollectGpus() =>
        [.. Wmi.Query("SELECT Name, DriverVersion, DriverDate, CurrentRefreshRate, CurrentHorizontalResolution, CurrentVerticalResolution FROM Win32_VideoController")
            .Select(g => new GpuInfo(
                g.Str("Name") ?? "?",
                g.Str("DriverVersion"),
                g.Date("DriverDate"),
                g.Int("CurrentRefreshRate"),
                g.Int("CurrentHorizontalResolution") is int w ? $"{w}x{g.Int("CurrentVerticalResolution")}" : null))];

    private static PowerInfo CollectPower()
    {
        string? plan = null;
        try
        {
            plan = Wmi.Query("SELECT ElementName FROM Win32_PowerPlan WHERE IsActive = TRUE", @"root\cimv2\power").FirstOrDefault()?.Str("ElementName");
        }
        catch (Exception)
        {
            // Some editions block the power namespace; the plan name is optional.
        }

        var battery = Wmi.Query("SELECT BatteryStatus, EstimatedChargeRemaining FROM Win32_Battery").FirstOrDefault();
        // BatteryStatus 1 = discharging (running on battery); 2 = on AC power.
        return new PowerInfo(plan, battery is null ? null : battery.Int("BatteryStatus") == 1, battery?.Int("EstimatedChargeRemaining"));
    }

    // Same source as the Startup tab, and only what is switched on: WMI's Win32_StartupCommand also lists entries
    // that were turned off, so the two counts did not match.
    private static List<StartupItem> CollectStartup() =>
        [.. new WindowsStartupManager().List()
            .Where(e => e.Enabled)
            .Select(e => new StartupItem(e.Name, e.Command, e.Location.ToString()))];

    private static List<DriverInfo> CollectDrivers() =>
        [.. Wmi.Query("SELECT DeviceClass, DeviceName, DriverVersion, DriverDate, Manufacturer FROM Win32_PnPSignedDriver " +
                      "WHERE DeviceClass = 'DISPLAY' OR DeviceClass = 'NET' OR DeviceClass = 'SCSIADAPTER' OR DeviceClass = 'HDC'")
            .Where(d => d.Str("DeviceName") is not null)
            .Select(d => new DriverInfo(d.Str("DeviceClass")!, d.Str("DeviceName")!, d.Str("DriverVersion"), d.Date("DriverDate"), d.Str("Manufacturer")))];

    private static List<DeviceProblem> CollectDeviceProblems() =>
        [.. Wmi.Query("SELECT Name, ConfigManagerErrorCode, PNPClass FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0")
            .Select(d => new DeviceProblem(d.Str("Name") ?? "?", d.Int("ConfigManagerErrorCode") ?? 0, d.Str("PNPClass")))];
}
