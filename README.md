# Rekit

(Called "Rebuild" in the original spec.)

A Windows 11 reinstall assistant. Before you wipe a PC, Rekit takes stock of what's on it and writes a
bundle you can rebuild from. Later milestones restore that bundle onto the fresh install.

Built with C#, .NET 10, WPF, CommunityToolkit.Mvvm and YamlDotNet. Ships as one self-contained `Rekit.exe`.

## Status: M1, read-only inventory

M1 only reads. It changes nothing on the PC. The only files it writes are winget's export (into a temp
folder) and the bundle in the folder you choose.

What it scans:

| Area | Source |
| --- | --- |
| Installed apps | `winget export`, `winget list`, registry uninstall keys (HKLM, HKLM WOW6432Node, HKCU) |
| Store apps | winget's msstore source plus `Get-AppxPackage` (inbox Microsoft apps start unticked) |
| Portable apps | folders you pick; each subfolder holding an exe is one app |
| Runtimes | VC++, .NET, DirectX and friends, tagged so restore installs them first |
| Game libraries | Steam `libraryfolders.vdf` and app manifests, Epic manifests, GOG registry, EA / Battle.net / Ubisoft uninstall entries, Xbox `.GamingRoot` |
| Drivers | third-party (`oem*.inf`) drivers, listed only |
| User folders | Desktop, Documents, Pictures, Videos, Music, Downloads: size and location. Skipped when not on the OS drive or inside OneDrive. Downloads is opt-in |
| Config folders | the recipe suggester (below) |

### Tiers

| Tier | Meaning |
| --- | --- |
| A | winget package |
| B | Microsoft Store (winget msstore) |
| C | recipe with a pinned installer URL and SHA-256 |
| D | manual: goes on the checklist in the report |
| E | portable folder |

Matching order: saved matches from an earlier review, then winget's own `list` correlation, then registry
names against exported ids, then `winget search`. Name-only matches are marked "likely" and wait for you to
confirm them. Anything you confirm or correct is saved to `matches.json` in the bundle and reused next time.

### Recipe suggester

Looks through `%APPDATA%`, `%LOCALAPPDATA%`, `%USERPROFILE%\.*`, `Documents\My Games` and `Saved Games`,
matches folder names to installed apps and games, and ranks them by match strength, recency and size.
Folders under 200 MB that changed in the last 90 days and match an app are pre-ticked. Caches, logs, crash
dumps, cookies, `Login Data` and `Local Storage` are always left out. An app's own program folder in
AppData (Discord, for example) is never ticked, since the app is reinstalled. Ticked folders are saved as
generic recipes in `recipes\suggested\`.

Hand-written recipes live in `<bundle>\recipes\*.yaml` and override the starter recipes by id. Starter
recipes: VS Code, Git, Windows Terminal, PowerShell profile, MSI Afterburner, RTSS, NVIDIA Profile
Inspector, CapFrameX, RuneLite.

## Running it

Run `Rekit.exe` as yourself (it doesn't need admin for M1).

**Window:** pick the bundle folder (it defaults to `RekitBundle` on your first non-OS drive), add portable
folders if you have any, press **Scan**, review the tabs, then **Save bundle**. The report opens when it's saved.

**Command line:**

```
Rekit.exe --scan --out D:\RekitBundle
Rekit.exe --scan --out D:\RekitBundle --portable D:\Tools --no-search
Rekit.exe --help
```

The command line runs the same scan without the review step. Open the window afterwards to confirm matches.

## Bundle layout

```
RekitBundle\
  manifest.json          machine-readable inventory (schema 1)
  report.md, report.html readable report with the manual-install checklist
  matches.json           matches you confirmed or fixed
  winget\apps.json       raw winget export
  recipes\suggested\     config folders you ticked, as recipes
  logs\                  scan log
```

Paths in the manifest use tokens (`%APPDATA%`, `%LOCALAPPDATA%`, `%USERPROFILE%`, `%DOCUMENTS%`,
`%SAVEDGAMES%`, ...) so they still work if your user name or profile path changes.

## Not yet checked on real Windows

Everything below is covered by unit tests with fakes on Linux, but hasn't run against a real PC yet:

- winget output parsing (export JSON, list and search tables, especially the `…` truncation and other languages)
- registry reads and known-folder lookups
- the PowerShell scripts for Store apps and drivers
- the WPF window itself
- EA, Battle.net and Ubisoft library detection (best effort from uninstall entries) and the Xbox `.GamingRoot` format
- SmartScreen will warn about the unsigned exe the first time

## Building

```
dotnet test
dotnet publish src/Rekit.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

The WPF project builds on Linux too (`EnableWindowsTargeting`), so CI can run without Windows.

## Layout

| Project | Purpose |
| --- | --- |
| Rekit.Core | models, manifest, report, path tokens, name matching, I/O abstractions |
| Rekit.Inventory | scanners, winget matching, Windows implementations, capture writer |
| Rekit.Recipes | YAML recipe model, loader, matcher, starter recipes |
| Rekit.Engine | restore engine (M2 onward; placeholder) |
| Rekit.App | WPF window and command line |
| Rekit.Tests | xUnit tests against fakes |
