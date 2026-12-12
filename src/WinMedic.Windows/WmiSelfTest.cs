using System.Runtime.Versioning;
using System.Text;

namespace WinMedic.Windows;

/// <summary>
/// Troubleshooting aid: runs the same WMI query in several ways and reports exactly which step fails.
/// Read-only. Used by "winmedic-cli wmi-test".
/// </summary>
[SupportedOSPlatform("windows")]
public static class WmiSelfTest
{
    private const string Wql = "SELECT Name, NumberOfCores FROM Win32_Processor";

    public static string Run()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Thread apartment: {Thread.CurrentThread.GetApartmentState()}, .NET {Environment.Version}, 64-bit: {Environment.Is64BitProcess}");
        Try(sb, "1 fresh, no flags, names only", () => Raw(flags: null, readValues: false));
        Try(sb, "2 fresh, no flags, values", () => Raw(flags: null, readValues: true));
        Try(sb, "4 Wmi.Query, this thread", () => $"{Wmi.Query(Wql).Count} rows");
        Try(sb, "5 Wmi.Query, thread pool", () => Task.Run(() => $"{Wmi.Query(Wql).Count} rows").GetAwaiter().GetResult());
        Try(sb, "6 Wmi.Query, 8 in parallel", () =>
        {
            var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() => Wmi.Query(Wql).Count)).ToArray();
            Task.WaitAll(tasks);
            return $"{tasks.Sum(t => t.Result)} rows in total";
        });
        return sb.ToString();
    }

    private static string Raw(int? flags, bool readValues)
    {
        var step = "create locator";
        try
        {
            var type = Type.GetTypeFromProgID("WbemScripting.SWbemLocator")!;
            dynamic locator = Activator.CreateInstance(type)!;
            step = "ConnectServer";
            dynamic service = locator.ConnectServer(".", @"root\cimv2");
            step = "ExecQuery";
            dynamic results = flags is int f ? service.ExecQuery(Wql, "WQL", f) : service.ExecQuery(Wql);
            var count = 0;
            step = "enumerate rows";
            foreach (dynamic obj in results)
            {
                step = "enumerate Properties_";
                foreach (dynamic prop in obj.Properties_)
                {
                    step = "read prop.Name";
                    string name = prop.Name;
                    if (readValues)
                    {
                        step = $"read prop.Value ({name})";
                        object? value = prop.Value;
                        GC.KeepAlive(value);
                    }
                }

                count++;
                step = "enumerate rows";
            }

            return $"{count} rows";
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"failed at step: {step}", ex);
        }
    }

    private static void Try(StringBuilder sb, string name, Func<string> test)
    {
        try
        {
            sb.AppendLine($"[OK]   {name}: {test()}");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"[FAIL] {name}");
            for (var e = ex; e is not null; e = e.InnerException)
            {
                sb.AppendLine($"       {e.GetType().FullName} 0x{e.HResult:X8}: {e.Message}");
            }

            sb.AppendLine("       " + ex.ToString().Replace("\n", "\n       ", StringComparison.Ordinal));
        }
    }
}
