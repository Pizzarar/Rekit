using Rekit.Core.Abstractions;
using Rekit.Core.Manifest;
using Rekit.Engine.Bundle;
using Rekit.Engine.Restore;
using Rekit.Recipes;

namespace Rekit.Tests.Fakes;

/// <summary>A bundle at D:\RekitBundle on a fake machine, with every dependency faked.</summary>
public sealed class TestRestore
{
    public const string Root = @"D:\RekitBundle";
    public FakeFileSystem Fs { get; } = new();
    public FakeRegistry Reg { get; } = new();
    public FakeProcessRunner Proc { get; } = new();
    public FakeSystemInfo Sys { get; } = new();
    public FakePlatform Platform { get; } = new();
    public FakeNvidia Nvidia { get; } = new();
    public RekitManifest Manifest { get; } = new()
    {
        CapturedAt = new DateTime(2026, 12, 12, 15, 0, 0, DateTimeKind.Utc),
        Machine = new ManifestMachine
        {
            Name = "BIGPP", User = "aub", OsDrive = "C:",
            Paths = new()
            {
                ["%USERPROFILE%"] = @"C:\Users\aub",
                ["%APPDATA%"] = @"C:\Users\aub\AppData\Roaming",
                ["%LOCALAPPDATA%"] = @"C:\Users\aub\AppData\Local",
            },
        },
    };
    public RecipeSet Recipes { get; set; } = new();
    public List<string> Log { get; } = new();
    public HashSet<string> Installed { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> RegKeys { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Imported { get; } = new();

    public TestRestore()
    {
        Platform.Fs = Fs;
        Fs.Dir(Root);
        Proc.Handler = DefaultHandler;
    }

    public Func<string, string[], ProcessResult?>? Extra { get; set; }

    private ProcessResult? DefaultHandler(string file, string[] args)
    {
        if (Extra?.Invoke(file, args) is { } r) return r;
        if (file == "robocopy.exe")
        {
            if (!Fs.DirectoryExists(args[0])) return new ProcessResult(16, "source missing", "", false);
            var n = Fs.CopyTree(args[0], args[1]);
            return new ProcessResult(n > 0 ? 1 : 0, "", "", false);
        }
        if (file == "reg.exe" && args[0] == "export")
        {
            if (!RegKeys.Contains(args[1])) return new ProcessResult(1, "", "ERROR: The system was unable to find the specified registry key", false);
            Fs.WriteAllBytes(args[2], [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("Windows Registry Editor Version 5.00\r\n\r\n[" + args[1] + "]\r\n\"Path\"=\"C:\\\\Users\\\\aub\\\\x\"\r\n")]);
            return Ok("");
        }
        if (file == "reg.exe" && args[0] == "import") { Imported.Add(args[1]); return Ok(""); }
        if (file == "winget")
        {
            if (args[0] == "--version") return Ok("v1.9.25200");
            if (args[0] == "source") return Ok("");
            if (args[0] == "list") return Installed.Contains(args[2]) ? Ok("Name Id Version\n----\nX " + args[2] + " 1.0") : new ProcessResult(Rekit.Engine.Tools.Winget.NoApplicationsFound, "No installed package found", "", false);
            if (args[0] == "install") { Installed.Add(args[2]); return Ok("Successfully installed"); }
        }
        return Ok("");
    }

    public static ProcessResult Ok(string stdout) => new(0, stdout, "", false);

    public BundleLayout Layout => new(Root);

    public RestoreContext Context(bool dryRun = false) => new()
    {
        Bundle = Layout, Manifest = Manifest, Fs = Fs, Reg = Reg, Proc = Proc, Sys = Sys, Platform = Platform, Nvidia = Nvidia,
        Recipes = Recipes, DryRun = dryRun, LogSink = Log.Add, Delay = (_, _) => Task.CompletedTask,
    };

    public BundleContext BundleContext(BundleOptions? opt = null) => new()
    {
        Bundle = Layout, Manifest = Manifest, Fs = Fs, Reg = Reg, Proc = Proc, Sys = Sys, Platform = Platform, Nvidia = Nvidia,
        Recipes = Recipes, Options = opt ?? new BundleOptions(), LogSink = Log.Add,
    };

    public RestoreEngine Engine(RestoreContext? ctx = null)
    {
        ctx ??= Context();
        return new RestoreEngine(ctx, PlanBuilder.Build(ctx));
    }

    /// <summary>An empty install-first list, for tests about the rest of the plan.</summary>
    public TestRestore NoPriority()
    {
        Fs.File(Layout.Priority, "{\"apps\": []}");
        return this;
    }

    public ManifestApp App(string id, string name, string source = "winget", string category = "app")
    {
        var a = new ManifestApp { Id = id, Name = name, Source = source, Tier = source switch { "winget" => "A", "msstore" => "B", "recipe" => "C", "portable" => "E", _ => "D" }, Category = category };
        Manifest.Apps.Add(a);
        return a;
    }
}
