namespace Rekit.Engine.Capture;

public static class InstallerDetect
{
    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>True when an uninstall entry's DisplayName matches the glob (all three uninstall locations).</summary>
    public static bool IsInstalled(IRegistryReader reg, string displayNameGlob)
    {
        foreach (var (hive, view) in new[] { (RegHive.LocalMachine, RegView.Registry64), (RegHive.LocalMachine, RegView.Registry32), (RegHive.CurrentUser, RegView.Registry64) })
            foreach (var sub in reg.GetSubKeyNames(hive, view, Uninstall))
                if (reg.GetValue(hive, view, Uninstall + "\\" + sub, "DisplayName") is string n && PathUtil.GlobMatch(n, displayNameGlob))
                    return true;
        return false;
    }

    public static string FileNameFromUrl(string url)
    {
        try
        {
            var name = Uri.UnescapeDataString(new Uri(url).AbsolutePath.Split('/').LastOrDefault() ?? "");
            name = new string(name.Where(c => !Path.GetInvalidFileNameChars().Contains(c) && c is not ('\\' or '/' or ':')).ToArray());
            return string.IsNullOrWhiteSpace(name) || !name.Contains('.') ? "setup.exe" : name;
        }
        catch { return "setup.exe"; }
    }
}
