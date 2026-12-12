namespace Rebuild.Core.Abstractions;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool TimedOut, string? StartError = null)
{
    public bool Started => StartError is null;
}

public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct = default);
}
