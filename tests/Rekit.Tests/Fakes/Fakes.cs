using Rekit.Core.Abstractions;
using Rekit.Core.Models;
using Rekit.Core.Paths;

namespace Rekit.Tests.Fakes;

public sealed class FakeFileSystem : IFileStore
{
    private sealed class Node
    {
        public bool Dir;
        public bool Reparse;
        public byte[] Data = [];
        public DateTime Write = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        public long? Length;
    }

    private readonly Dictionary<string, Node> _nodes = new(StringComparer.OrdinalIgnoreCase);

    private static string N(string p) => PathUtil.Normalize(p);

    private void EnsureParents(string path)
    {
        var parent = PathUtil.GetParent(path);
        while (parent is not null)
        {
            if (!_nodes.ContainsKey(parent)) _nodes[parent] = new Node { Dir = true };
            parent = PathUtil.GetParent(parent);
        }
    }

    public FakeFileSystem Dir(string path, bool reparse = false)
    {
        var p = N(path);
        EnsureParents(p);
        _nodes[p] = new Node { Dir = true, Reparse = reparse };
        return this;
    }

    public FakeFileSystem File(string path, string text = "", DateTime? write = null, long? length = null)
    {
        var p = N(path);
        EnsureParents(p);
        _nodes[p] = new Node { Data = System.Text.Encoding.UTF8.GetBytes(text), Write = write ?? new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), Length = length };
        return this;
    }

    public FakeFileSystem Bytes(string path, byte[] data)
    {
        var p = N(path);
        EnsureParents(p);
        _nodes[p] = new Node { Data = data };
        return this;
    }

    public bool DirectoryExists(string path) => _nodes.TryGetValue(N(path), out var n) && n.Dir;
    public bool FileExists(string path) => _nodes.TryGetValue(N(path), out var n) && !n.Dir;

    public IEnumerable<FsEntry> EnumerateEntries(string path)
    {
        var p = N(path);
        if (!DirectoryExists(p)) return [];
        return _nodes
            .Where(kv => string.Equals(PathUtil.GetParent(kv.Key), p, StringComparison.OrdinalIgnoreCase) && !kv.Key.Equals(p, StringComparison.OrdinalIgnoreCase))
            .Select(kv => ToEntry(kv.Key, kv.Value))
            .ToList();
    }

    public FsEntry? GetEntry(string path) => _nodes.TryGetValue(N(path), out var n) ? ToEntry(N(path), n) : null;

    public string ReadAllText(string path) => System.Text.Encoding.UTF8.GetString(ReadAllBytes(path));

    public byte[] ReadAllBytes(string path) =>
        _nodes.TryGetValue(N(path), out var n) && !n.Dir ? n.Data : throw new FileNotFoundException(path);

    public Stream OpenRead(string path) => Locked.Contains(N(path)) ? throw new IOException("locked: " + path) : new MemoryStream(ReadAllBytes(path), writable: false);

    /// <summary>Files that a test makes unreadable (a locked file).</summary>
    public HashSet<string> Locked { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Stream Create(string path)
    {
        var p = N(path);
        return new CommitStream(bytes => WriteAllBytes(p, bytes));
    }

    private sealed class CommitStream(Action<byte[]> commit) : MemoryStream
    {
        private bool _done;
        protected override void Dispose(bool disposing)
        {
            if (!_done) { _done = true; commit(ToArray()); }
            base.Dispose(disposing);
        }
    }

    // ---- writes (IFileStore) ----
    public List<string> Writes { get; } = new();

    public void CreateDirectory(string path) => Dir(path);
    public void WriteAllBytes(string path, byte[] data) { Bytes(path, data); Writes.Add(N(path)); }
    /// <summary>Throw from here to act like a file another program is holding.</summary>
    public Action<string>? BeforeWrite { get; set; }

    public void WriteAllText(string path, string text)
    {
        BeforeWrite?.Invoke(path);
        WriteAllBytes(path, System.Text.Encoding.UTF8.GetBytes(text));
    }

    public void CopyFile(string source, string dest, bool overwrite)
    {
        if (!FileExists(source)) throw new FileNotFoundException(source);
        if (!overwrite && FileExists(dest)) throw new IOException("exists: " + dest);
        WriteAllBytes(dest, (byte[])ReadAllBytes(source).Clone());
    }

    public void MoveFile(string source, string dest) { CopyFile(source, dest, false); DeleteFile(source); }

    public void DeleteFile(string path) => _nodes.Remove(N(path));

    public string Sha256(string path) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(ReadAllBytes(path)));

    /// <summary>Copies every file under one folder to another (what a fake robocopy does).</summary>
    public int CopyTree(string source, string dest, Func<string, bool>? skip = null)
    {
        var src = N(source);
        var n = 0;
        foreach (var kv in _nodes.Where(kv => !kv.Value.Dir && PathUtil.IsUnder(kv.Key, src)).ToList())
        {
            var rel = kv.Key[src.Length..].TrimStart('\\');
            if (skip?.Invoke(rel) == true) continue;
            var target = PathUtil.Combine(dest, rel);
            EnsureParents(N(target));
            _nodes[N(target)] = new Node { Data = kv.Value.Data, Write = kv.Value.Write };
            n++;
        }
        if (!DirectoryExists(dest)) Dir(dest);
        return n;
    }

    public IEnumerable<string> AllFiles(string under) => _nodes.Where(kv => !kv.Value.Dir && PathUtil.IsUnder(kv.Key, N(under))).Select(kv => kv.Key).ToList();

    private static FsEntry ToEntry(string key, Node n) =>
        new(key, PathUtil.GetFileName(key), n.Dir, n.Reparse, n.Length ?? n.Data.Length, n.Write);
}

public sealed class FakeRegistry : IRegistry
{
    private readonly Dictionary<string, Dictionary<string, object>> _keys = new(StringComparer.OrdinalIgnoreCase);

    private static string K(RegHive h, RegView v, string path) => $"{h}|{(h == RegHive.CurrentUser ? RegView.Registry64 : v)}|{path.TrimEnd('\\')}";

    public FakeRegistry Set(RegHive h, RegView v, string path, string name, object value)
    {
        var k = K(h, v, path);
        if (!_keys.TryGetValue(k, out var d)) _keys[k] = d = new(StringComparer.OrdinalIgnoreCase);
        d[name] = value;
        return this;
    }

    /// <summary>Adds an uninstall entry under HKLM64 unless told otherwise.</summary>
    public FakeRegistry App(string keyName, string name, string? version = null, string? publisher = null, string? location = null,
        RegHive hive = RegHive.LocalMachine, RegView view = RegView.Registry64, int? systemComponent = null, string? uninstall = null, string? link = null)
    {
        var p = Rekit.Inventory.Scanners.RegistryUninstallScanner.UninstallPath + "\\" + keyName;
        Set(hive, view, p, "DisplayName", name);
        if (version is not null) Set(hive, view, p, "DisplayVersion", version);
        if (publisher is not null) Set(hive, view, p, "Publisher", publisher);
        if (location is not null) Set(hive, view, p, "InstallLocation", location);
        if (systemComponent is not null) Set(hive, view, p, "SystemComponent", systemComponent.Value);
        if (uninstall is not null) Set(hive, view, p, "UninstallString", uninstall);
        if (link is not null) Set(hive, view, p, "URLInfoAbout", link);
        return this;
    }

    public IReadOnlyList<string> GetSubKeyNames(RegHive hive, RegView view, string path)
    {
        var prefix = K(hive, view, path) + "\\";
        return _keys.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(k => k[prefix.Length..].Split('\\')[0])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public object? GetValue(RegHive hive, RegView view, string path, string name) =>
        _keys.TryGetValue(K(hive, view, path), out var d) && d.TryGetValue(name, out var v) ? v : null;

    public bool KeyExists(RegHive hive, RegView view, string path) => _keys.ContainsKey(K(hive, view, path));

    public IReadOnlyList<string> GetValueNames(RegHive hive, RegView view, string path) =>
        _keys.TryGetValue(K(hive, view, path), out var d) ? d.Keys.ToList() : [];

    private readonly Dictionary<string, RegKind> _kinds = new(StringComparer.OrdinalIgnoreCase);

    public RegKind? GetValueKind(RegHive hive, RegView view, string path, string name)
    {
        if (GetValue(hive, view, path, name) is not { } v) return null;
        if (_kinds.TryGetValue(K(hive, view, path) + "|" + name, out var k)) return k;
        return v switch { int => RegKind.DWord, long => RegKind.QWord, string[] => RegKind.MultiString, byte[] => RegKind.Binary, _ => RegKind.String };
    }

    public void SetValue(RegHive hive, RegView view, string path, string name, object value, RegKind kind)
    {
        Set(hive, view, path, name, value);
        _kinds[K(hive, view, path) + "|" + name] = kind;
    }

    public void DeleteValue(RegHive hive, RegView view, string path, string name)
    {
        if (_keys.TryGetValue(K(hive, view, path), out var d)) d.Remove(name);
    }
}

public sealed class FakeProcessRunner : IProcessRunner
{
    public List<(string File, string[] Args)> Calls { get; } = new();
    public Func<string, string[], ProcessResult?> Handler { get; set; } = (_, _) => null;

    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct = default)
    {
        var args = arguments.ToArray();
        Calls.Add((fileName, args));
        return Task.FromResult(Handler(fileName, args) ?? new ProcessResult(-1, "", "", false, "not found"));
    }
}

public sealed class FakeSystemInfo : ISystemInfo
{
    public string OsDrive { get; set; } = "C:";
    public string UserProfile { get; set; } = @"C:\Users\aub";
    public string AppData { get; set; } = @"C:\Users\aub\AppData\Roaming";
    public string LocalAppData { get; set; } = @"C:\Users\aub\AppData\Local";
    public string ProgramData { get; set; } = @"C:\ProgramData";
    public string ProgramFiles { get; set; } = @"C:\Program Files";
    public string ProgramFilesX86 { get; set; } = @"C:\Program Files (x86)";
    public Dictionary<string, string> Known { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Desktop"] = @"C:\Users\aub\Desktop",
        ["Documents"] = @"C:\Users\aub\Documents",
        ["Pictures"] = @"C:\Users\aub\Pictures",
        ["Videos"] = @"C:\Users\aub\Videos",
        ["Music"] = @"C:\Users\aub\Music",
        ["Downloads"] = @"C:\Users\aub\Downloads",
        ["SavedGames"] = @"C:\Users\aub\Saved Games",
    };
    public Dictionary<string, string> Env { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<DriveSummary> Drives { get; } =
    [
        new() { Name = "C:", Type = "Fixed", Format = "NTFS", TotalBytes = 1_000_000_000_000, FreeBytes = 200_000_000_000, IsOsDrive = true },
        new() { Name = "D:", Type = "Fixed", Format = "NTFS", TotalBytes = 2_000_000_000_000, FreeBytes = 900_000_000_000 },
    ];

    public string? KnownFolder(string name) => Known.GetValueOrDefault(name);
    public string? GetEnvironmentVariable(string name) => Env.GetValueOrDefault(name);
    public IReadOnlyList<DriveSummary> GetDrives() => Drives;
    public MachineInfo GetMachine() => new() { Name = "BIGPP", User = "aub", OsBuild = "26100.1234 (24H2)", OsDrive = OsDrive };
}
