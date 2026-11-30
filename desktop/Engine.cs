using System.Text.Json;

namespace EvidencePack.Desktop;

internal static class Engine
{
    public static async Task<(int Exit, JsonElement Result)> Run(IEnumerable<string> arguments, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var script = PythonRuntime.FindEngine();
        var start = PythonRuntime.CreateStartInfo();
        start.ArgumentList.Add("-B");
        start.ArgumentList.Add(script);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using (var process = PythonRuntime.Start(start))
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
