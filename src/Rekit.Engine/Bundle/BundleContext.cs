using Rekit.Core.Abstractions;
using Rekit.Core.Manifest;
using Rekit.Core.Nvidia;
using Rekit.Core.Paths;
using Rekit.Recipes;

namespace Rekit.Engine.Bundle;

public sealed class BundleOptions
{
    public bool DownloadInstallers { get; set; } = true;
    public bool CopyPortable { get; set; } = true;
    public bool CaptureConfigs { get; set; } = true;
    public bool CopyUserFolders { get; set; } = true;
    public bool ExportDrivers { get; set; } = true;
    public bool CaptureSettings { get; set; } = true;
    public bool CaptureNvidia { get; set; } = true;
    public bool WriteAutounattend { get; set; } = true;
    public bool WritePriority { get; set; } = true;
    /// <summary>
    /// Password for the encrypted Firefox profile backup. Null: no Firefox backup. Held in memory for the build only;
    /// never written to the bundle, the manifest or a log.
    /// </summary>
    public string? FirefoxPassword { get; set; }
    /// <summary>Adds the BypassNRO line to autounattend.xml so setup lets you make a local account offline.</summary>
    public bool BypassNro { get; set; }
    /// <summary>Windows locale for autounattend.xml, e.g. en-US. Null leaves the language pages in setup.</summary>
    public string? Locale { get; set; }
    /// <summary>Windows time zone id for autounattend.xml, e.g. "Eastern Standard Time".</summary>
    public string? TimeZone { get; set; }
    /// <summary>Tier D installers from Downloads are copied while their total stays under this.</summary>
    public long ManualInstallerBudget { get; set; } = 2L * 1024 * 1024 * 1024;
    /// <summary>The running Rekit.exe, copied into the bundle so restore works from the bundle alone.</summary>
    public string? SelfExe { get; set; }
    /// <summary>Runs "pnputil /export-driver" elevated when the build itself isn't (the app relaunches itself with runas). Returns the exit code.</summary>
    public Func<string, CancellationToken, Task<int>>? ExportDriversElevated { get; set; }
}

/// <summary>What a bundle part reads and writes. Capture only writes into the bundle folder.</summary>
public sealed class BundleContext
{
    public required BundleLayout Bundle { get; init; }
    public required RekitManifest Manifest { get; init; }
    public required IFileStore Fs { get; init; }
    public required IRegistryReader Reg { get; init; }
    public required IProcessRunner Proc { get; init; }
    public required ISystemInfo Sys { get; init; }
    public required IPlatform Platform { get; init; }
    public required INvidiaDrs Nvidia { get; init; }
    public RecipeSet Recipes { get; init; } = new();
    public BundleOptions Options { get; init; } = new();
    public Action<string> LogSink { get; init; } = _ => { };

    private PathTokens? _tokens;
    public PathTokens Tokens => _tokens ??= Manifest.Machine.Paths.Count > 0 ? PathTokens.FromDictionary(Manifest.Machine.Paths) : PathTokens.FromSystem(Sys);

    public BundleInfo Info => Manifest.Bundle ??= new BundleInfo();

    public void Log(string line) => LogSink($"{DateTime.Now:HH:mm:ss} {line}");

    public void Problem(string area, string message, string severity = "warning")
    {
        Info.Problems.Add(new ManifestFinding { Severity = severity, Area = area, Message = message });
        Log($"{area}: {message}");
    }

    public Recipe? Recipe(string id) => Recipes.Recipes.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>One piece of the bundle build (installers, configs, user folders ...). Parts never throw to the builder.</summary>
public interface IBundlePart
{
    string Name { get; }
    bool Enabled(BundleContext ctx);
    Task RunAsync(BundleContext ctx, CancellationToken ct);
}
