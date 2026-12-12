using System.Diagnostics;
using System.Text;
using Rebuild.Core.Abstractions;

namespace Rebuild.Inventory.Windows;

/// <summary>Runs a tool in a subprocess (crash-isolated, spec §2) and captures its output.</summary>
public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in arguments) psi.ArgumentList.Add(a);

        Process p;
        try
        {
            p = Process.Start(psi) ?? throw new InvalidOperationException("Process did not start.");
        }
        catch (Exception ex)
        {
            return new ProcessResult(-1, "", "", false, ex.Message);
        }

        using (p)
        {
            p.StandardInput.Close(); // never let a tool wait on a prompt
            var stdout = p.StandardOutput.ReadToEndAsync(ct);
            var stderr = p.StandardError.ReadToEndAsync(ct);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);
            try
            {
                await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(entireProcessTree: true); } catch { /* already gone */ }
                if (ct.IsCancellationRequested) throw;
                return new ProcessResult(-1, await SafeAsync(stdout), await SafeAsync(stderr), true);
            }
            return new ProcessResult(p.ExitCode, await SafeAsync(stdout), await SafeAsync(stderr), false);
        }
    }

    private static async Task<string> SafeAsync(Task<string> t)
    {
        try { return await t.ConfigureAwait(false); } catch { return ""; }
    }
}
