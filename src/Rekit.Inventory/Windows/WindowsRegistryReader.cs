using System.Runtime.Versioning;
using Microsoft.Win32;
using Rekit.Core.Abstractions;

namespace Rekit.Inventory.Windows;

[SupportedOSPlatform("windows")]
public sealed class WindowsRegistryReader : IRegistryReader
{
    private static RegistryKey? Open(RegHive hive, RegView view, string path)
    {
        try
        {
            var baseKey = RegistryKey.OpenBaseKey(
                hive == RegHive.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser,
                view == RegView.Registry64 ? RegistryView.Registry64 : RegistryView.Registry32);
            // writable: false. Capture never writes to the registry.
            return baseKey.OpenSubKey(path, writable: false);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    public IReadOnlyList<string> GetSubKeyNames(RegHive hive, RegView view, string path)
    {
        using var k = Open(hive, view, path);
        if (k is null) return [];
        try { return k.GetSubKeyNames(); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return []; }
    }

    public object? GetValue(RegHive hive, RegView view, string path, string name)
    {
        using var k = Open(hive, view, path);
        if (k is null) return null;
        try { return k.GetValue(name); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    public bool KeyExists(RegHive hive, RegView view, string path)
    {
        using var k = Open(hive, view, path);
        return k is not null;
    }
    public IReadOnlyList<string> GetValueNames(RegHive hive, RegView view, string path)
    {
        using var k = Open(hive, view, path);
        if (k is null) return [];
        try { return k.GetValueNames(); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return []; }
    }
}
