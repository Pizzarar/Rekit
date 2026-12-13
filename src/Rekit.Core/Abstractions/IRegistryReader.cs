namespace Rekit.Core.Abstractions;

public enum RegHive
{
    LocalMachine,
    CurrentUser,
}

public enum RegView
{
    Registry64,
    Registry32,
}

/// <summary>Read-only registry access.</summary>
public interface IRegistryReader
{
    IReadOnlyList<string> GetSubKeyNames(RegHive hive, RegView view, string path);
    object? GetValue(RegHive hive, RegView view, string path, string name);
    bool KeyExists(RegHive hive, RegView view, string path);
    /// <summary>Names of the values in a key; empty when the key is missing or unreadable.</summary>
    IReadOnlyList<string> GetValueNames(RegHive hive, RegView view, string path);
}
