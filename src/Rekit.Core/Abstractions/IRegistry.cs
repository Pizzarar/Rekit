namespace Rekit.Core.Abstractions;

public enum RegKind
{
    String,
    ExpandString,
    DWord,
    QWord,
    MultiString,
    Binary,
}

/// <summary>Registry access that can write. Only restore uses the write half, and every write is logged with the old value.</summary>
public interface IRegistry : IRegistryReader
{
    RegKind? GetValueKind(RegHive hive, RegView view, string path, string name);
    void SetValue(RegHive hive, RegView view, string path, string name, object value, RegKind kind);
    void DeleteValue(RegHive hive, RegView view, string path, string name);
}
