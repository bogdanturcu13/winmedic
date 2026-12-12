using System.Globalization;

namespace WinMedic.Core.Localization;

/// <summary>
/// Minimal, dependency-free localization. English is the source language; Spanish is complete.
/// Keys missing from a language fall back to English, and missing English keys return the key itself
/// (a test checks that every key exists in both languages).
/// </summary>
public static class Text
{
    private static string? _forced;

    /// <summary>Force a language ("en", "es"); null follows the OS UI language.</summary>
    public static void SetLanguage(string? language) => _forced = language;

    public static string Language =>
        _forced ?? (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es" : "en");

    /// <summary>Risk level 0-3 as a word ("no risk", "low"...), for people rather than a number.</summary>
    public static string RiskText(int risk) => Get("risk." + Math.Clamp(risk, 0, 3).ToString(System.Globalization.CultureInfo.InvariantCulture));

    public static string Get(string key, params object[] args)
    {
        var table = Language == "es" ? Strings.Es : Strings.En;
        if (!table.TryGetValue(key, out var format) && !Strings.En.TryGetValue(key, out format))
        {
            return key;
        }

        return args.Length == 0 ? format : string.Format(CultureInfo.CurrentCulture, format, args);
    }
}
