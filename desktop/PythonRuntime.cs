using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace EvidencePack.Desktop;

internal static class PythonRuntime
{
    private const string PythonVariable = "EVIDENCEPACK_PYTHON";
    private static readonly string PreferenceFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PMGate", "Dossier");
    private static readonly string PreferencePath = Path.Combine(PreferenceFolder, "python-path.txt");
    private static string? preferredExecutable = ReadPreference();

    public static bool HasPreference => preferredExecutable is not null;

    private static string? ReadPreference()
    {
        if (!Path.IsPathFullyQualified(PreferencePath)) return null;
        try
        {
            var file = new FileInfo(PreferencePath);
            if (!file.Exists || file.Length > 32768) return null;
            var path = File.ReadAllText(PreferencePath).Trim();
            return Path.IsPathFullyQualified(path) ? path : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void SavePreference(string path)
    {
        if (!Path.IsPathFullyQualified(PreferencePath))
            throw new InvalidOperationException("Windows did not provide a folder for your app preferences.");
        Directory.CreateDirectory(PreferenceFolder);
        var pending = Path.Combine(PreferenceFolder, $"python-path-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(pending, path, new UTF8Encoding(false));
            File.Move(pending, PreferencePath, overwrite: true);
            preferredExecutable = path;
        }
        finally
        {
            File.Delete(pending);
        }
    }

    public static void ClearPreference()
    {
        if (Path.IsPathFullyQualified(PreferencePath)) File.Delete(PreferencePath);
        preferredExecutable = null;
    }

    public static string FindEngine()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "evidencepack.py");
        if (!File.Exists(path))
            throw new InvalidOperationException("Dossier cannot find evidencepack.py. " +
                "Restore or re-extract the full published folder, then reopen Dossier.");
        return path;
    }

    public static ProcessStartInfo CreateStartInfo(string? executable = null)
    {
        var start = new ProcessStartInfo
        {
            FileName = executable ?? preferredExecutable ?? Environment.GetEnvironmentVariable(PythonVariable) ?? "python",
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
            throw new InvalidOperationException("Could not start Python. Install Python 3.11 or later, " +
                "then open Help and choose Choose Python.", error);
        }
    }

    public static async Task<string> CheckSetup(string? executable = null)
    {
        FindEngine();
        var start = CreateStartInfo(executable);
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
                "In Help, choose Choose Python to select a different executable.");
        }

        if (process.ExitCode != 0 || !Version.TryParse(text, out var version))
            throw new InvalidOperationException("Could not confirm the Python version. In Help, choose Choose Python " +
                "and select a Python 3.11 or later executable.");
        if (version < new Version(3, 11))
            throw new InvalidOperationException($"Dossier found Python {version}. Install or select Python 3.11 or later.");

        return $"Python {version} is available. Bundled engine file found.";
    }
}
