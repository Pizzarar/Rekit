using System.Text.Json;
using Rekit.Core.Manifest;
using Rekit.Core.Paths;
using Rekit.Engine.Bundle;
using Rekit.Engine.Docs;

namespace Rekit.Engine.Capture;

/// <summary>Records which physical disk holds Windows, so the checklist can say exactly which disk to wipe.</summary>
public sealed class OsDiskPart : IBundlePart
{
    public string Name => "Identify the Windows disk";
    public bool Enabled(BundleContext ctx) => true;

    public async Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        var letter = ctx.Sys.OsDrive.TrimEnd(':', '\\');
        var cmd = $"Get-Partition -DriveLetter {letter} | Get-Disk | Select-Object Number,FriendlyName,Size,SerialNumber,BusType | ConvertTo-Json -Compress";
        var r = await ctx.Proc.RunAsync("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", cmd], TimeSpan.FromMinutes(1), ct);
        if (!r.Started || r.ExitCode != 0 || string.IsNullOrWhiteSpace(r.StdOut)) { ctx.Log("Couldn't read the Windows disk details."); return; }
        ctx.Info.OsDisk = Parse(r.StdOut);
    }

    public static OsDiskInfo? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json.Trim());
        var e = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement[0] : doc.RootElement;
        string? Str(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        long? Num(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : null;
        string? bus = Str("BusType") ?? (Num("BusType") is { } b ? Bus((int)b) : null);
        return new OsDiskInfo { Number = (int?)Num("Number"), Model = Str("FriendlyName"), SizeBytes = Num("Size"), Serial = Str("SerialNumber")?.Trim(), Bus = bus };
    }

    /// <summary>MSFT_Disk.BusType values.</summary>
    public static string Bus(int b) => b switch
    {
        1 => "SCSI", 3 => "ATA", 7 => "USB", 8 => "RAID", 10 => "SAS", 11 => "SATA", 17 => "NVMe", _ => $"bus {b}",
    };
}

public sealed class AutounattendPart : IBundlePart
{
    public string Name => "Write autounattend.xml";
    public bool Enabled(BundleContext ctx) => ctx.Options.WriteAutounattend;

    public Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        var drive = PathUtil.DriveOf(ctx.Bundle.Root) ?? "";
        var folder = ctx.Bundle.Root.Length > drive.Length ? ctx.Bundle.Root[drive.Length..] : "";
        ctx.Fs.WriteAllText(ctx.Bundle.Autounattend, AutounattendBuilder.Build(new AutounattendOptions(folder, ctx.Options.Locale, ctx.Options.TimeZone, ctx.Options.BypassNro)));
        ctx.Info.AutounattendWritten = true;
        return Task.CompletedTask;
    }
}

public sealed class ChecklistPart : IBundlePart
{
    public string Name => "Write the checklist";
    public bool Enabled(BundleContext ctx) => true;

    public Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        Write(ctx.Fs, ctx.Manifest, ctx.Bundle);
        return Task.CompletedTask;
    }

    public static void Write(IFileStore fs, RekitManifest m, BundleLayout b)
    {
        var doc = ChecklistBuilder.Build(m, b, fs);
        fs.WriteAllText(b.Checklist, doc.ToMarkdown());
        fs.WriteAllText(b.ChecklistHtml, doc.ToHtml());
    }
}

/// <summary>Last part: hashes every bundled file for Verify.</summary>
public sealed class IndexPart : IBundlePart
{
    public string Name => "Record file hashes for Verify";
    public bool Enabled(BundleContext ctx) => true;

    public Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        ctx.Fs.WriteAllText(ctx.Bundle.Hashes, BundleIndex.Build(ctx.Fs, ctx.Bundle).Serialize());
        return Task.CompletedTask;
    }
}
