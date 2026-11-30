using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace EvidencePack.Desktop;

internal static class Engine
{
    public static async Task<(int Exit, JsonElement Result)> Run(IEnumerable<string> arguments, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var script = Path.Combine(AppContext.BaseDirectory, "evidencepack.py");
        if (!File.Exists(script))
            throw new InvalidOperationException("Dossier cannot find evidencepack.py. Restore or re-extract the full published folder, then reopen Dossier.");

        var start = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("EVIDENCEPACK_PYTHON") ?? "python",
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        start.ArgumentList.Add("-B");
        start.ArgumentList.Add(script);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        Process process;
        try { process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Python."); }
        catch (System.ComponentModel.Win32Exception error)
        {
            throw new InvalidOperationException("Install Python or set EVIDENCEPACK_PYTHON to its executable.", error);
        }
        using (process)
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync(cancellation);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                await process.WaitForExitAsync();
                throw;
            }
            var raw = await output;
            var diagnostics = (await errors).Trim();
            if (string.IsNullOrWhiteSpace(raw))
                throw new InvalidOperationException($"EvidencePack returned no result. {diagnostics}");
            using var document = JsonDocument.Parse(raw);
            return (process.ExitCode, document.RootElement.Clone());
        }
    }
}
