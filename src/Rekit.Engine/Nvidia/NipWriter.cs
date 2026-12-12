using System.Xml.Linq;
using Rekit.Core.Nvidia;

namespace Rekit.Engine.Nvidia;

/// <summary>
/// Writes the captured settings in NVIDIA Profile Inspector's .nip format, as a manual fallback: if Rekit's own
/// restore can't run, Profile Inspector can import this file.
/// </summary>
public static class NipWriter
{
    public static string Write(NvidiaCapture cap)
    {
        var root = new XElement("ArrayOfProfile");
        foreach (var p in cap.Profiles)
        {
            var settings = new XElement("Settings");
            foreach (var s in p.Settings.Where(s => s.Type != NvSettingType.Binary))
                settings.Add(new XElement("ProfileSetting",
                    new XElement("SettingNameInfo", s.Name ?? ""),
                    new XElement("SettingID", s.Id),
                    new XElement("SettingValue", s.Type == NvSettingType.Dword ? (s.DwordValue ?? 0).ToString() : s.StringValue ?? ""),
                    new XElement("ValueType", s.Type == NvSettingType.Dword ? "Dword" : "String")));
            // "Executeables" is Profile Inspector's own spelling.
            root.Add(new XElement("Profile",
                new XElement("ProfileName", p.Name),
                new XElement("Executeables", p.Apps.Select(a => new XElement("string", a.AppName))),
                settings));
        }
        return new XDocument(new XDeclaration("1.0", "utf-16", null), root).Declaration + Environment.NewLine + root;
    }
}
