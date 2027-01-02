using System.Reflection;
using WinMedic.Cli;
using WinMedic.Core.Localization;

var parsed = Args.Parse(args);
if (parsed.Options.TryGetValue("lang", out var lang))
{
    Text.SetLanguage(lang);
}

WinMedic.Core.Diagnostics.ErrorLog.Start(Path.Combine(WinMedic.Core.Settings.JsonSettingsStore.DataFolder, "errors.log"),
    Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?");

try
{
    return parsed.Command switch
    {
        "diagnose" => await Commands.DiagnoseAsync(parsed),
        "disk" => Commands.Disk(parsed),
        "cleaners" => Commands.Cleaners(parsed),
        "tweaks" => Commands.Tweaks(parsed),
        "catalog" => Commands.Catalog(parsed),
        "clean" => Commands.Clean(parsed),
        "selftest" => Commands.SelfTest(parsed),
        "wmi-test" when OperatingSystem.IsWindows() => WmiTest(),
        "version" or "--version" or "-v" => Version(),
        _ => Help(),
    };
}
catch (OperationCanceledException)
{
    return 130;
}

static int WmiTest()
{
    Console.WriteLine(WinMedic.Windows.WmiSelfTest.Run());
    return 0;
}

static int Version()
{
    var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
    Console.WriteLine($"WinMedic {version}");
    return 0;
}

static int Help()
{
    Console.WriteLine(Text.Get("cli.help"));
    return 0;
}
