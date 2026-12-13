using System.Runtime.Versioning;
using Microsoft.Win32;
using Rekit.Inventory.Windows;

namespace Rekit.Engine.Windows;

/// <summary>Registry with writes, for restore only. Every write goes through RestoreContext.SetRegistry, which logs the old value.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRegistry : IRegistry
{
    private readonly WindowsRegistryReader _read = new();

    public IReadOnlyList<string> GetSubKeyNames(RegHive hive, RegView view, string path) => _read.GetSubKeyNames(hive, view, path);
    public object? GetValue(RegHive hive, RegView view, string path, string name) => _read.GetValue(hive, view, path, name);
    public bool KeyExists(RegHive hive, RegView view, string path) => _read.KeyExists(hive, view, path);
    public IReadOnlyList<string> GetValueNames(RegHive hive, RegView view, string path) => _read.GetValueNames(hive, view, path);

    private static RegistryKey Base(RegHive hive, RegView view) => RegistryKey.OpenBaseKey(
        hive == RegHive.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser,
        view == RegView.Registry64 ? RegistryView.Registry64 : RegistryView.Registry32);

    public RegKind? GetValueKind(RegHive hive, RegView view, string path, string name)
    {
        try
        {
            using var k = Base(hive, view).OpenSubKey(path, false);
            if (k is null || k.GetValue(name) is null) return null;
            return k.GetValueKind(name) switch
            {
                RegistryValueKind.String => RegKind.String,
                RegistryValueKind.ExpandString => RegKind.ExpandString,
                RegistryValueKind.DWord => RegKind.DWord,
                RegistryValueKind.QWord => RegKind.QWord,
                RegistryValueKind.MultiString => RegKind.MultiString,
                _ => RegKind.Binary,
            };
        }
        catch { return null; }
    }

    public void SetValue(RegHive hive, RegView view, string path, string name, object value, RegKind kind)
    {
        using var k = Base(hive, view).CreateSubKey(path, true);
        k.SetValue(name, value, kind switch
        {
            RegKind.String => RegistryValueKind.String,
            RegKind.ExpandString => RegistryValueKind.ExpandString,
            RegKind.DWord => RegistryValueKind.DWord,
            RegKind.QWord => RegistryValueKind.QWord,
            RegKind.MultiString => RegistryValueKind.MultiString,
            _ => RegistryValueKind.Binary,
        });
    }

    public void DeleteValue(RegHive hive, RegView view, string path, string name)
    {
        using var k = Base(hive, view).OpenSubKey(path, true);
        k?.DeleteValue(name, throwOnMissingValue: false);
    }
}
