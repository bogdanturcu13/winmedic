using System.Globalization;
using WinMedic.Core.Localization;

namespace WinMedic.Presentation;

/// <summary>
/// Exposes localized strings to XAML: {Binding [ui.nav.diagnosis], Source={StaticResource L}}.
/// </summary>
public sealed class Loc
{
    public string this[string key] => Text.Get(key);

    /// <summary>Formats bytes as "12.3 GB" / "850 MB" using the current culture.</summary>
    public static string Size(long bytes)
    {
        const double mb = 1024d * 1024, gb = mb * 1024;
        if (bytes > 0 && bytes < mb)
        {
            return "< 1 MB";
        }

        return bytes >= gb
            ? (bytes / gb).ToString(bytes >= 100 * gb ? "0" : "0.0", CultureInfo.CurrentCulture) + " GB"
            : (bytes / mb).ToString("0", CultureInfo.CurrentCulture) + " MB";
    }
}
