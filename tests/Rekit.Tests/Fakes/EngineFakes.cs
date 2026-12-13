using Rekit.Core.Abstractions;
using Rekit.Core.Nvidia;

namespace Rekit.Tests.Fakes;

public sealed class FakePlatform : IPlatform
{
    public bool Online { get; set; } = true;
    public bool Elevated { get; set; } = true;
    public bool RebootPending { get; set; }
    public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Started { get; } = new();
    public Dictionary<string, string> KnownFolderSets { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Events { get; } = new();
    public bool ResumeRegistered { get; private set; }
    public Func<string, string, byte[]?> Downloads { get; set; } = (_, _) => null;
    public Action<string, byte[]>? OnDownload { get; set; }
    public Func<string, string, ProcessResult> DeElevated { get; set; } = (_, _) => new ProcessResult(0, "", "", false);
    public List<(string File, string Args)> DeElevatedCalls { get; } = new();

    public bool IsElevated => Elevated;
    public Task<bool> HasInternetAsync(CancellationToken ct) => Task.FromResult(Online);
    public bool IsProcessRunning(string exeName) => Running.Contains(exeName);

    public Task<bool> CloseProcessAsync(string exeName, TimeSpan grace, CancellationToken ct)
    {
        Events.Add("close " + exeName);
        Running.Remove(exeName);
        return Task.FromResult(true);
    }

    public List<(string File, string Args)> StartedWith { get; } = new();
    public Action<string, string>? OnStart { get; set; }
    public bool StartDetached(string fileName, string arguments)
    {
        Started.Add(fileName);
        StartedWith.Add((fileName, arguments));
        OnStart?.Invoke(fileName, arguments);
        return true;
    }
    public void SetKnownFolder(string name, string path) => KnownFolderSets[name] = path;
    public bool IsRebootPending() => RebootPending;
    public void RefreshPath() => Events.Add("refresh-path");

    public Task<bool> RegisterResumeAsync(string exe, string arguments, CancellationToken ct)
    {
        ResumeRegistered = true;
        Events.Add("resume+");
        return Task.FromResult(true);
    }

    public Task UnregisterResumeAsync(CancellationToken ct)
    {
        ResumeRegistered = false;
        Events.Add("resume-");
        return Task.CompletedTask;
    }

    public Task<ProcessResult> RunDeElevatedAsync(string fileName, string arguments, TimeSpan timeout, CancellationToken ct)
    {
        DeElevatedCalls.Add((fileName, arguments));
        return Task.FromResult(DeElevated(fileName, arguments));
    }

    public FakeFileSystem? Fs { get; set; }

    public Task DownloadAsync(string url, string dest, CancellationToken ct)
    {
        var data = Downloads(url, dest) ?? throw new HttpRequestException("404 " + url);
        Fs?.Bytes(dest, data);
        return Task.CompletedTask;
    }
}

public sealed class FakeNvidia : INvidiaDrs
{
    public bool IsAvailable { get; set; } = true;
    public string? DriverVersion { get; set; } = "566.36";
    public NvidiaCapture Current { get; set; } = new();
    public List<NvidiaCapture> Applied { get; } = new();
    public List<string> Saved { get; } = new();
    public List<string> Loaded { get; } = new();
    public NvApplyResult Result { get; set; } = new(0, 0, 0, []);

    public NvidiaCapture ExportCustomized() => Current;

    public NvApplyResult Apply(NvidiaCapture capture)
    {
        Applied.Add(capture);
        var n = capture.Profiles.Sum(p => p.Settings.Count);
        return Result.Applied == 0 && Result.Problems.Count == 0 ? new NvApplyResult(n, 0, capture.Profiles.Count(p => !p.IsBase && !p.IsPredefined), []) : Result;
    }

    public void SaveDatabase(string file) => Saved.Add(file);
    public void LoadDatabase(string file) => Loaded.Add(file);
}
