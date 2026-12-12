using Rebuild.Core.Models;

namespace Rebuild.Core.Abstractions;

/// <summary>Machine facts and well-known folders.</summary>
public interface ISystemInfo
{
    MachineInfo GetMachine();
    /// <summary>e.g. "C:".</summary>
    string OsDrive { get; }
    string UserProfile { get; }
    string AppData { get; }
    string LocalAppData { get; }
    string ProgramData { get; }
    string ProgramFiles { get; }
    string ProgramFilesX86 { get; }
    /// <summary>Known folder by name: Desktop, Documents, Pictures, Videos, Music, Downloads, SavedGames. Null if not resolvable.</summary>
    string? KnownFolder(string name);
    string? GetEnvironmentVariable(string name);
    IReadOnlyList<DriveSummary> GetDrives();
}
