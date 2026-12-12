using System.Xml.Linq;

namespace Rekit.Engine.Docs;

public sealed record AutounattendOptions(string BundleFolder, string? Locale, string? TimeZone, bool BypassNro);

/// <summary>
/// autounattend.xml for the Windows install USB. It deliberately leaves the disk and product key to you (setup
/// still asks which disk to wipe), skips the EULA and privacy pages, and starts Rekit from the bundle drive at the
/// first sign-in, whatever letter that drive gets.
/// </summary>
public static class AutounattendBuilder
{
    private static readonly XNamespace U = "urn:schemas-microsoft-com:unattend";
    private static readonly XNamespace Wcm = "http://schemas.microsoft.com/WMIConfig/2002/State";

    /// <summary>Drive letters tried at first sign-in. A and B are floppies; C is Windows.</summary>
    public const string Letters = "D E F G H I J K L M N O P Q R S T U V W X Y Z";

    public static string FirstLogonCommand(string bundleFolder)
    {
        var f = bundleFolder.Trim('\\');
        var dir = f.Length == 0 ? "%d:\\." : $"%d:\\{f}";
        var exe = f.Length == 0 ? "%d:\\Rekit.exe" : $"%d:\\{f}\\Rekit.exe";
        return $"cmd /c for %d in ({Letters}) do @if exist \"{exe}\" start \"\" \"{exe}\" --restore-ui --bundle \"{dir}\" --start";
    }

    public static string Build(AutounattendOptions o)
    {
        var root = new XElement(U + "unattend", new XAttribute(XNamespace.Xmlns + "wcm", Wcm));

        if (o.BypassNro)
            root.Add(new XElement(U + "settings", new XAttribute("pass", "specialize"),
                Component("Microsoft-Windows-Deployment",
                    new XElement(U + "RunSynchronous",
                        new XElement(U + "RunSynchronousCommand", new XAttribute(Wcm + "action", "add"),
                            new XElement(U + "Order", 1),
                            new XElement(U + "Description", "Allow setup without an internet connection"),
                            new XElement(U + "Path", @"reg add HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE /v BypassNRO /t REG_DWORD /d 1 /f"))))));

        var oobe = new XElement(U + "settings", new XAttribute("pass", "oobeSystem"));
        if (!string.IsNullOrWhiteSpace(o.Locale))
            oobe.Add(Component("Microsoft-Windows-International-Core",
                new XElement(U + "InputLocale", o.Locale),
                new XElement(U + "SystemLocale", o.Locale),
                new XElement(U + "UILanguage", o.Locale),
                new XElement(U + "UserLocale", o.Locale)));
        var shell = Component("Microsoft-Windows-Shell-Setup",
            new XElement(U + "OOBE",
                new XElement(U + "HideEULAPage", "true"),
                new XElement(U + "ProtectYourPC", 3)),
            new XElement(U + "FirstLogonCommands",
                new XElement(U + "SynchronousCommand", new XAttribute(Wcm + "action", "add"),
                    new XElement(U + "Order", 1),
                    new XElement(U + "Description", "Start the Rekit restore"),
                    new XElement(U + "CommandLine", FirstLogonCommand(o.BundleFolder)))));
        if (!string.IsNullOrWhiteSpace(o.TimeZone)) shell.Add(new XElement(U + "TimeZone", o.TimeZone));
        oobe.Add(shell);
        root.Add(oobe);

        return new XDocument(new XDeclaration("1.0", "utf-8", null), root).Declaration + "\r\n" + root;
    }

    private static XElement Component(string name, params object[] content) =>
        new(U + "component",
            new XAttribute("name", name),
            new XAttribute("processorArchitecture", "amd64"),
            new XAttribute("publicKeyToken", "31bf3856ad364e35"),
            new XAttribute("language", "neutral"),
            new XAttribute("versionScope", "nonSxS"),
            content);
}
