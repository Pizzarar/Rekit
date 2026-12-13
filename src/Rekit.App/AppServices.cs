using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Rekit.Core.Manifest;
using Rekit.Core.Nvidia;
using Rekit.Engine.Bundle;
using Rekit.Engine.Restore;
using Rekit.Engine.Windows;
using Rekit.Inventory.Windows;
using Rekit.Recipes;

namespace Rekit.App;

/// <summary>Wires the real Windows implementations into the bundle builder and restore engine.</summary>
public static class AppServices
{
    public static string? SelfExe => Environment.ProcessPath;

    public static INvidiaDrs Nvidia() => NvidiaFactory();

    /// <summary>Replaced in M4 with the NvAPI-backed implementation.</summary>
    public static Func<INvidiaDrs> NvidiaFactory { get; set; } = () => OperatingSystem.IsWindows() ? new Rekit.Engine.Nvidia.NvidiaDrs() : new NoNvidia();

    public static RecipeSet Recipes(string bundleRoot) =>
        RecipeLoader.LoadAll(new WindowsFileSystem(), [Path.Combine(bundleRoot, "recipes")]);

    public static RekitManifest LoadManifest(string bundleRoot)
    {
        var f = Path.Combine(bundleRoot, "manifest.json");
        if (!File.Exists(f)) throw new FileNotFoundException($"No manifest.json in {bundleRoot}. Run a capture first.");
        return ManifestSerializer.Deserialize(File.ReadAllText(f));
    }

    public static BundleContext BundleContext(string bundleRoot, BundleOptions opt, Action<string> log)
    {
        var reg = new WindowsRegistryReader();
        var proc = new ProcessRunner();
        opt.SelfExe ??= SelfExe;
        if (SelfExe is not null) opt.ExportDriversElevated ??= ExportDriversElevatedAsync;
        opt.Locale ??= System.Globalization.CultureInfo.CurrentCulture.Name is { Length: > 0 } c ? c : null;
        opt.TimeZone ??= TimeZoneInfo.Local.Id;
        return new BundleContext
        {
            Bundle = new BundleLayout(bundleRoot),
            Manifest = LoadManifest(bundleRoot),
            Fs = new WindowsFileStore(),
            Reg = reg,
            Proc = proc,
            Sys = new WindowsSystemInfo(reg),
            Platform = new WindowsPlatform(proc),
            Nvidia = Nvidia(),
            Recipes = Recipes(bundleRoot),
            Options = opt,
            LogSink = log,
        };
    }

    public static RestoreContext RestoreContext(string bundleRoot, bool dryRun, Action<string> log)
    {
        var reg = new WindowsRegistry();
        var proc = new ProcessRunner();
        return new RestoreContext
        {
            Bundle = new BundleLayout(bundleRoot),
            Manifest = LoadManifest(bundleRoot),
            Fs = new WindowsFileStore(),
            Reg = reg,
            Proc = proc,
            Sys = new WindowsSystemInfo(reg),
            Platform = new WindowsPlatform(proc),
            Nvidia = Nvidia(),
            Recipes = Recipes(bundleRoot),
            DryRun = dryRun,
            LogSink = log,
            AskSecret = dryRun ? null : r => SecretPrompt.Ask(r, "Restore", "Not now"),
        };
    }

    /// <summary>Appends to logs\restore.log (or another log in the bundle) as lines arrive.</summary>
    public static Action<string> FileLog(string file, Action<string>? also = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var gate = new object();
        return line =>
        {
            lock (gate)
            {
                try { File.AppendAllText(file, line + Environment.NewLine); } catch { }
            }
            also?.Invoke(line);
        };
    }

    /// <summary>True when this PC has a Firefox profile to back up.</summary>
    public static bool HasFirefoxProfile()
    {
        var reg = new WindowsRegistryReader();
        return Rekit.Engine.Browsers.FirefoxProfiles.Default(new WindowsFileSystem(), new WindowsSystemInfo(reg)) is not null;
    }

    public const string RestartMessage = "Rekit is restarting Windows to finish installing. It carries on by itself after you sign in.";

    /// <summary>shutdown /r with a warning. False if Windows refused.</summary>
    public static bool ScheduleRestart(int seconds)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("shutdown.exe", $"/r /t {seconds} /d p:4:2 /c \"{RestartMessage}\"") { UseShellExecute = false, CreateNoWindow = true });
            p?.WaitForExit(10_000);
            return p is { ExitCode: 0 };
        }
        catch
        {
            return false;
        }
    }

    public static void CancelRestart()
    {
        try { Process.Start(new ProcessStartInfo("shutdown.exe", "/a") { UseShellExecute = false, CreateNoWindow = true })?.WaitForExit(10_000); } catch { }
    }

    public static string ResumeArgs(string bundleRoot) => $"--restore-ui --bundle \"{bundleRoot}\" --resume";

    public static bool IsElevated => new WindowsPlatform(new ProcessRunner()).IsElevated;

    /// <summary>Starts this exe again as admin with the same arguments. False if the user said no.</summary>
    public static bool Relaunch(IEnumerable<string> args, bool elevated)
    {
        var psi = new ProcessStartInfo(SelfExe!) { UseShellExecute = true, Verb = elevated ? "runas" : "" };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            Process.Start(psi);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // user cancelled UAC
        {
            return false;
        }
    }

    /// <summary>Runs "Rekit.exe --export-drivers dir" as admin (one UAC prompt) and waits. 1223 when the user says no.</summary>
    public static async Task<int> ExportDriversElevatedAsync(string dir, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(SelfExe!) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        psi.ArgumentList.Add("--export-drivers");
        psi.ArgumentList.Add(dir);
        try
        {
            using var p = Process.Start(psi);
            if (p is null) return -1;
            await p.WaitForExitAsync(ct);
            return p.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return 1223;
        }
    }

    public static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }
}
