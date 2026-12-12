using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;

namespace WinMedic.Windows;

/// <summary>Starts console programs and streams what they print, as a terminal would show it.</summary>
[SupportedOSPlatform("windows")]
internal static class ProcessRunner
{
    static ProcessRunner() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>The console code page of Windows (850 in Spain), used by ipconfig, netsh, DISM and chkdsk.</summary>
    public static Encoding Oem => Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);

    /// <summary>
    /// Runs <paramref name="exe"/> and reports each line. Progress lines that overwrite themselves with a carriage return
    /// are reported as they change. Returns the exit code.
    /// </summary>
    public static async Task<int> RunAsync(string exe, IEnumerable<string> args, Encoding encoding, IProgress<string>? output, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding,
        };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {exe}");
        using var registration = ct.Register(() =>
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Already finished.
            }
        });

        var stdout = Pump(process.StandardOutput, output);
        var stderr = Pump(process.StandardError, output);
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return process.ExitCode;
    }

    /// <summary>Runs a program and returns its standard output untouched (tables keep their spacing and blank lines).</summary>
    public static async Task<(int Code, string Output)> CaptureAsync(string exe, IEnumerable<string> args, Encoding encoding, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding,
        };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {exe}");
        using var registration = ct.Register(() =>
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Already finished.
            }
        });
        var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        var text = await stdout.ConfigureAwait(false);
        await stderr.ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return (process.ExitCode, text);
    }

    private static async Task Pump(StreamReader reader, IProgress<string>? output)
    {
        var buffer = new char[4096];
        var line = new StringBuilder();
        int read;
        while ((read = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                var c = buffer[i];
                if (c is '\r' or '\n')
                {
                    Flush(line, output);
                }
                else if (c != '\0')
                {
                    line.Append(c);
                }
            }
        }

        Flush(line, output);
    }

    private static void Flush(StringBuilder line, IProgress<string>? output)
    {
        var text = line.ToString().Trim();
        line.Clear();
        // Spinner frames ("-", "\", "|", "/") and empty lines carry nothing.
        if (text.Length > 1)
        {
            output?.Report(text);
        }
    }
}
