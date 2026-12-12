using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using WinMedic.Core.Maintenance;
using WinMedic.Core.Settings;

namespace WinMedic.Windows;

/// <summary>Runs the fixed repairs of <see cref="RepairCatalog"/>.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRepairRunner : IRepairRunner
{
    public async Task<bool> RunAsync(RepairDefinition repair, IProgress<string> output, CancellationToken ct)
    {
        var ok = true;
        foreach (var step in repair.Steps)
        {
            ct.ThrowIfCancellationRequested();
            switch (step)
            {
                case RunStep run:
                {
                    if (!RepairCatalog.AllowedPrograms.Contains(run.Program))
                    {
                        throw new InvalidOperationException($"Program not allowed: {run.Program}");
                    }

                    output.Report("> " + run.Program + " " + Environment.ExpandEnvironmentVariables(run.Arguments));
                    var code = await ProcessRunner.RunAsync(ProgramPath(run.Program), SplitArgs(run.Arguments), EncodingFor(run.Program), output, ct)
                        .ConfigureAwait(false);
                    if (code != 0 && !run.IgnoreExitCode)
                    {
                        output.Report(string.Format(CultureInfo.InvariantCulture, "exit code {0}", code));
                        ok = false;
                    }

                    break;
                }

                case StopServiceStep stop:
                    output.Report("> net stop " + stop.Service);
                    await ProcessRunner.RunAsync(Path.Combine(Environment.SystemDirectory, "net.exe"), ["stop", stop.Service, "/y"],
                        ProcessRunner.Oem, output, ct).ConfigureAwait(false);
                    break;

                case StartServiceStep start:
                    output.Report("> net start " + start.Service);
                    await ProcessRunner.RunAsync(Path.Combine(Environment.SystemDirectory, "net.exe"), ["start", start.Service],
                        ProcessRunner.Oem, output, ct).ConfigureAwait(false);
                    break;

                case RenameFolderStep rename:
                {
                    var path = Environment.ExpandEnvironmentVariables(rename.Path);
                    if (Directory.Exists(path))
                    {
                        // Never delete: an older copy gets a time stamp, so nothing is lost.
                        var target = path + ".old";
                        if (Directory.Exists(target))
                        {
                            target = path + ".old-" + DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                        }

                        try
                        {
                            Directory.Move(path, target);
                            output.Report($"{path} → {target}");
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            output.Report($"{path}: {ex.Message}");
                            ok = false;
                        }
                    }

                    break;
                }

                case DeleteFilesStep delete:
                {
                    var folder = Environment.ExpandEnvironmentVariables(delete.Folder);
                    if (!Directory.Exists(folder))
                    {
                        break;
                    }

                    foreach (var file in Directory.EnumerateFiles(folder, delete.Pattern, SearchOption.TopDirectoryOnly))
                    {
                        try
                        {
                            File.Delete(file);
                            output.Report(file);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            // In use: Windows rebuilds it anyway.
                        }
                    }

                    break;
                }

                case StopExplorerStep:
                    foreach (var p in Process.GetProcessesByName("explorer"))
                    {
                        using (p)
                        {
                            try
                            {
                                p.Kill();
                                await p.WaitForExitAsync(ct).ConfigureAwait(false);
                            }
                            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                            {
                                // Gone already or not ours.
                            }
                        }
                    }

                    await Task.Delay(1000, ct).ConfigureAwait(false);
                    break;

                case StartExplorerStep:
                    if (Process.GetProcessesByName("explorer").Length == 0)
                    {
                        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
                        {
                            UseShellExecute = true,
                        })?.Dispose();
                    }

                    break;
            }
        }

        return ok;
    }

    /// <summary>System32 for everything except WinGet, which lives in the user's WindowsApps folder.</summary>
    internal static string ProgramPath(string program) => program.Equals("winget", StringComparison.OrdinalIgnoreCase)
        ? WinGet.Path
        : Path.Combine(Environment.SystemDirectory, program + ".exe");

    /// <summary>sfc writes UTF-16 when redirected; WinGet writes UTF-8; the rest use the console code page.</summary>
    private static Encoding EncodingFor(string program) => program.ToLowerInvariant() switch
    {
        "sfc" => Encoding.Unicode,
        "winget" => Encoding.UTF8,
        _ => ProcessRunner.Oem,
    };

    private static IEnumerable<string> SplitArgs(string args) =>
        Environment.ExpandEnvironmentVariables(args).Split(' ', StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>
/// The sign-in check (a value in the user's Run key that starts WinMedic with --guard) and the weekly cleanup
/// (a scheduled task of the current user that starts WinMedic with --clean).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsScheduler : IScheduler
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string CleanupTask = @"WinMedic\Weekly cleanup";

    private static string Exe => Environment.ProcessPath ?? throw new InvalidOperationException("Unknown program path");

    public bool GuardEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunPath, writable: false);
            return key?.GetValue(WindowsStartupManager.GuardValueName) is string;
        }
    }

    public void SetGuard(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunPath, writable: true);
        if (enabled)
        {
            key.SetValue(WindowsStartupManager.GuardValueName, $"\"{Exe}\" --guard", RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(WindowsStartupManager.GuardValueName, throwOnMissingValue: false);
        }
    }

    public bool CleanupEnabled
    {
        get
        {
            var psi = Schtasks("/Query", "/TN", CleanupTask);
            using var p = Process.Start(psi)!;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode == 0;
        }
    }

    public void SetCleanup(bool enabled)
    {
        if (!enabled)
        {
            var delete = Schtasks("/Delete", "/TN", CleanupTask, "/F");
            using var d = Process.Start(delete)!;
            d.StandardOutput.ReadToEnd();
            d.StandardError.ReadToEnd();
            d.WaitForExit();
            return;
        }

        var xml = Path.Combine(Path.GetTempPath(), "winmedic-cleanup-task.xml");
        File.WriteAllText(xml, TaskXml(Exe, WindowsIdentity.GetCurrent().Name), Encoding.Unicode);
        try
        {
            using var p = Process.Start(Schtasks("/Create", "/TN", CleanupTask, "/XML", xml, "/F"))!;
            p.StandardOutput.ReadToEnd();
            var error = p.StandardError.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0)
            {
                throw new InvalidOperationException(error.Trim());
            }
        }
        finally
        {
            File.Delete(xml);
        }
    }

    /// <summary>
    /// Weekly on Sunday at 12:00, run as soon as possible if the PC was off, only while the user is signed in, without
    /// administrator rights, never on battery.
    /// </summary>
    internal static string TaskXml(string exe, string user) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>WinMedic: weekly cleanup of caches and old temporary files.</Description></RegistrationInfo>
          <Triggers>
            <CalendarTrigger>
              <StartBoundary>2026-01-04T12:00:00</StartBoundary>
              <ScheduleByWeek><DaysOfWeek><Sunday /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek>
            </CalendarTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author">
              <UserId>{SecurityElement.Escape(user)}</UserId>
              <LogonType>InteractiveToken</LogonType>
              <RunLevel>LeastPrivilege</RunLevel>
            </Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>true</StopIfGoingOnBatteries>
            <StartWhenAvailable>true</StartWhenAvailable>
            <ExecutionTimeLimit>PT1H</ExecutionTimeLimit>
            <Priority>7</Priority>
          </Settings>
          <Actions Context="Author">
            <Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>--clean</Arguments></Exec>
          </Actions>
        </Task>
        """;

    private static ProcessStartInfo Schtasks(params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = ProcessRunner.Oem,
            StandardErrorEncoding = ProcessRunner.Oem,
        };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        return psi;
    }
}
