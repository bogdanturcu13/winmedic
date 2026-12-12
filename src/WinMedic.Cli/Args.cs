namespace WinMedic.Cli;

/// <summary>Tiny argument parser: `command [positional...] [--flag] [--option value]`.</summary>
internal sealed record Args(string Command, IReadOnlyList<string> Positional, IReadOnlyDictionary<string, string> Options, IReadOnlySet<string> Flags)
{
    private static readonly HashSet<string> ValueOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "plan-mbps", "md", "json", "lang", "depth", "top", "catalog", "engine",
    };

    public static Args Parse(string[] args)
    {
        var positional = new List<string>();
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a.StartsWith("--", StringComparison.Ordinal) && a.Length > 2)
            {
                var name = a[2..];
                var eq = name.IndexOf('=', StringComparison.Ordinal);
                if (eq > 0)
                {
                    options[name[..eq]] = name[(eq + 1)..];
                }
                else if (ValueOptions.Contains(name) && i + 1 < args.Length)
                {
                    options[name] = args[++i];
                }
                else
                {
                    flags.Add(name);
                }
            }
            else
            {
                positional.Add(a);
            }
        }

        var command = positional.Count > 0 ? positional[0].ToLowerInvariant() : "help";
        return new Args(command, positional.Skip(1).ToList(), options, flags);
    }

    public bool Has(string flag) => Flags.Contains(flag);

    public int Int(string name, int fallback) =>
        Options.TryGetValue(name, out var v) && int.TryParse(v, out var n) ? n : fallback;

    public double? Double(string name) =>
        Options.TryGetValue(name, out var v) && double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
}
