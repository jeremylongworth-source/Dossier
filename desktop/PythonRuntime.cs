using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace EvidencePack.Desktop;

internal static class PythonRuntime
{
    private const string PythonVariable = "EVIDENCEPACK_PYTHON";

    public static string FindEngine()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "evidencepack.py");
        if (!File.Exists(path))
            throw new InvalidOperationException("Dossier cannot find evidencepack.py. " +
                "Restore or re-extract the full published folder, then reopen Dossier.");
        return path;
    }

    public static ProcessStartInfo CreateStartInfo()
    {
        var start = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable(PythonVariable) ?? "python",
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        return start;
    }

    public static Process Start(ProcessStartInfo start)
    {
        try { return Process.Start(start) ?? throw new InvalidOperationException("Could not start Python."); }
        catch (Win32Exception error)
        {
            throw new InvalidOperationException($"Install Python 3.11 or later, or set {PythonVariable} to the full path to python.exe. " +
                "Reopen Dossier after changing setup.", error);
        }
    }

    public static async Task<string> CheckSetup()
    {
        FindEngine();
        var start = CreateStartInfo();
        start.ArgumentList.Add("-I");
        start.ArgumentList.Add("-S");
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("import sys; print('.'.join(map(str, sys.version_info[:3])))");

        using var process = Start(start);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        string text;
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            text = (await output).Trim();
            await errors;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            throw new InvalidOperationException("Python did not answer the setup check. " +
                $"Set {PythonVariable} to the full path to python.exe and reopen Dossier.");
        }

        if (process.ExitCode != 0 || !Version.TryParse(text, out var version))
            throw new InvalidOperationException("Could not confirm the Python version. Check python --version " +
                $"or set {PythonVariable} to the full path to python.exe, then reopen Dossier.");
        if (version < new Version(3, 11))
            throw new InvalidOperationException($"Dossier found Python {version}. Install Python 3.11 or later and reopen Dossier.");

        return $"Python {version} is available. Bundled engine file found.";
    }
}
