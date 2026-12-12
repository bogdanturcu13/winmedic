using System.Globalization;
using System.Runtime.Versioning;

namespace WinMedic.Windows;

/// <summary>
/// Minimal WMI access through the built-in WbemScripting COM objects, so no NuGet package is needed.
/// Returns each object as a case-insensitive property bag.
/// </summary>
[SupportedOSPlatform("windows")]
public static class Wmi
{
    // Connecting is the slow part of a WMI query; reuse one connection per thread and namespace.
    [ThreadStatic]
    private static Dictionary<string, object>? _services;

    private static dynamic Service(string ns)
    {
        _services ??= new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        if (!_services.TryGetValue(ns, out var service))
        {
            var locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator")
                ?? throw new InvalidOperationException("WMI scripting (WbemScripting.SWbemLocator) is not available");
            dynamic locator = Activator.CreateInstance(locatorType)!;
            service = (object)locator.ConnectServer(".", ns);
            _services[ns] = service;
        }

        return service;
    }

    public static List<Dictionary<string, object?>> Query(string wql, string ns = @"root\cimv2")
    {
        var rows = new List<Dictionary<string, object?>>();
        dynamic service = Service(ns);
        // No wbemFlagForwardOnly: .NET enumerates COM collections through _NewEnum,
        // which a forward-only result set refuses (DISP_E_EXCEPTION).
        dynamic results = service.ExecQuery(wql);
        foreach (dynamic obj in results)
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (dynamic prop in obj.Properties_)
            {
                object? value = prop.Value;
                // A NULL property arrives as DBNull; the readers below expect null.
                row[(string)prop.Name] = value is DBNull ? null : value;
            }

            rows.Add(row);
        }

        return rows;
    }

    public static string? Str(this Dictionary<string, object?> row, string key) =>
        row.TryGetValue(key, out var v) && v is not null ? Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() : null;

    /// <summary>SWbemScripting returns 64-bit integers as strings; this handles both.</summary>
    public static long? Long(this Dictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var v) || v is null)
        {
            return null;
        }

        return v switch
        {
            string s => long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : null,
            IConvertible c => c.ToInt64(CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    public static int? Int(this Dictionary<string, object?> row, string key) => row.Long(key) is long l ? (int)l : null;

    public static bool? Bool(this Dictionary<string, object?> row, string key) =>
        row.TryGetValue(key, out var v) && v is bool b ? b : null;

    /// <summary>Parses a CIM datetime such as "20240221000000.000000-000".</summary>
    public static DateTimeOffset? Date(this Dictionary<string, object?> row, string key)
    {
        var s = row.Str(key);
        if (s is null || s.Length < 14)
        {
            return null;
        }

        if (!DateTime.TryParseExact(s[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            return null;
        }

        var offsetMinutes = 0;
        if (s.Length >= 25 && int.TryParse(s[21..25], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var minutes))
        {
            offsetMinutes = minutes;
        }

        return new DateTimeOffset(dt, TimeSpan.FromMinutes(offsetMinutes));
    }
}
