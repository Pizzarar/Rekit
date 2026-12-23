# Rekit

(Called "Rebuild" in the original spec.)

A Windows 11 reinstall assistant. Before you wipe a PC, Rekit takes stock of what's on it and writes a
bundle you can rebuild from, then restores that bundle onto the fresh install.

Built with C#, .NET 10, WPF, CommunityToolkit.Mvvm and YamlDotNet. Ships as one self-contained `Rekit.exe`, plus `Rekit.com`, a small console front for the command line.

## Status: v1.1, tested on real Windows (GitHub's Windows Server machines); Hyper-V VM test on Windows 11 pending

| Milestone | What it does |
| --- | --- |
| M1 | Read-only inventory: apps, Store apps, portable apps, runtimes, game libraries, drivers, user folders, config folders |
| M2 | Bundle build and a resumable restore engine (winget, Store) that survives reboots |
| M3 | Recipe installers (hash-checked), portable apps, app configs with path rewriting, user folders |
| M4 | Windows settings, NVIDIA Control Panel 3D settings, driver export, game library re-linking, known folders |
| M5 | Checklist, autounattend.xml, Windows disk identification, bundle verify |
| 0.6 | Install-first list (Steam, Bitwarden), encrypted Firefox profile backup, sign-in order, `Rekit.com` |
| 1.0 | Restarts by itself when a step needs it, parts of Visual Studio, SQL Server and the Windows SDK no longer counted as manual apps, every manual app gets a link, stricter `winget search` matches, Windows tests on every push, unattended Hyper-V test loop |
| 1.1 | Cleanup in the review step, C: only (the reset only wipes the Windows drive): a **Last opened** column, apps not opened in 90 days start unticked (never Steam, Bitwarden or the install-first list), a size per app, and a **Big files on C:** tab listing the biggest files and folders, what happens to each, and leftover AppData folders from apps that aren't installed now. Untick a big item to keep it out of the bundle. Rekit never deletes anything on your PC |

### What's been tested where

| Where | What |
| --- | --- |
| Linux, every build | 201 unit tests with fakes |
| GitHub's Windows Server 2025 machines, every push (`.github/workflows/windows-e2e.yml`) | Unit tests; `Rekit.com` output and exit codes; capture of a machine seeded with 8 apps, a fake manual app, a portable app, configs and settings; `--verify`; restore onto a fresh machine; running restore a second time; `--revert-settings`. Last run: 98.5% of apps automatic (the one manual app is the fake one), all 66 automatic apps back, 21 of 21 checks passed. Results: `ci-results` branch |
| The same machines, when a window changes (`.github/workflows/ui-shots.yml`) | Pictures of both windows, light and dark; a real scan, a stopped build and a full build through the capture window. Pictures: `ui-latest/` on `ci-results` |
| Windows 11 VM on Hyper-V (`tools/vm-loop.ps1`) | Store apps, restarts and the resume task, the restore window, autounattend's first sign-in start. Results: `vm-results` branch |
| Your PC only | NVIDIA settings (a VM has no NVIDIA card), game library re-linking, your own Firefox backup |

Testing in a VM: see [docs/VM-TEST.md](docs/VM-TEST.md). Resetting a PC tonight: [docs/TONIGHT.md](docs/TONIGHT.md).

### Safety rules

- Capture only reads the PC. Everything it writes goes into the bundle folder.
- Restore backs up any file it replaces as `<name>.rekit-bak`.
- Every registry, power plan, known folder and NVIDIA change is logged with its earlier value in
  `restore\changes.json`. `--revert-settings` undoes them, newest first.
- **Dry run** writes `restore\plan.md` and changes nothing.
- Recipe installers are checked against their pinned SHA-256 after download and again before running.
- Browser and Discord sign-in data (Login Data, Cookies, Local Storage, logins.json, key4.db) is never copied
  unencrypted. Chromium-based apps lock theirs to the old Windows install, so Rekit lists them to sign back
  into instead. The one exception is the optional Firefox backup below, which is encrypted.

### Install first

`priority.json` in the bundle lists apps installed straight after the pre-flight check, in order: Steam,
then Bitwarden, unless you edit it (`--no-priority` leaves the file out). An app on the list installs once,
in that phase, whether or not the scan found it.

### Firefox profile backup

`--firefox` (or the tick box in the window) packs the whole Firefox profile into
`secure\firefox-profile.rekitsec`: AES-256-GCM in 1 MiB chunks, key from PBKDF2-SHA256 (600,000 rounds) of a
password you type. The password is never written anywhere. Caches and lock files are left out. Restore asks
for the password again (three tries), unpacks into a new profile `rekit-restored` and makes it Firefox's
default. Firefox must be closed for both. Firefox is a reminder line on the checklist when there's no backup.

### Sign back in

The checklist and the restore report start their after-the-reinstall part with the order to sign back in:
Bitwarden (app, then browser extension), browser sync, Steam, Discord, then any other launchers found.

### NVIDIA Control Panel settings

Rekit reads, through NVIDIA's own API (NvAPI DRS), every "Manage 3D settings" value you changed from the
driver default: the Global Settings tab and each program's settings, plus programs you added and profiles
you created. On the new install it waits until the NVIDIA driver is there, backs up the new driver's
settings, then writes your values one by one. It never copies the old driver's database file over a newer
driver. The bundle also keeps a Profile Inspector `.nip` file and a full database backup as fallbacks.

Pages outside "Manage 3D settings" (resolution, colour depth and range, vibrance, scaling, G-SYNC tick box,
Surround, PhysX) aren't in that database; they go on the checklist.

### Windows settings carried over

Dark mode, transparency, accent colour on taskbar, file extensions, hidden files, Explorer's start page,
compact view, taskbar alignment, Task View and search buttons, clock seconds, End task, Start layout and
recommendations, mouse acceleration and speed, key repeat, Num Lock at startup, Sticky Keys shortcut,
clipboard history, Game Mode, Game Bar, background recording, hardware-accelerated GPU scheduling, Fast
Startup and the power plan (including custom and Ultimate Performance). Default apps, display layout, HDR,
pins, wallpaper and sound devices go on the checklist instead.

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

**Tonight's reset:** follow [docs/TONIGHT.md](docs/TONIGHT.md).

**Before the wipe:** run `Rekit.exe`, pick the bundle folder (it defaults to `RekitBundle` on your first
non-OS drive), add portable folders if you have any, press **Scan**, review the tabs, then **Save bundle**.
It builds the whole bundle and opens `checklist.html`. One admin prompt appears for the driver export.
Work through the checklist, including `.\Rekit.com --verify --bundle <dir>`.

**Cleanup while you review:** only the Windows drive (C:) is looked at, because the reset leaves other
drives alone. On the **Apps** tab, **Last opened** comes from Windows' Start menu and Explorer history and,
when Rekit runs as admin, Windows Prefetch; hover it to see which. "Unknown" means Windows kept no record,
and those apps stay ticked. Tick **Only not opened in 90 days** to review the ones Rekit left out. The
**Big files on C:** tab shows what the reset will wipe and what Rekit copies; untick a copied item (a
disk image or installer in Documents, say) to leave it out of the bundle. Nothing is deleted.

**After the reinstall:** run `Rekit.exe` from the bundle folder (or let autounattend.xml start it), check
the plan with **Dry run**, then **Start**. It asks for admin once, restarts Windows by itself when a step
needs it (untick **Restart by itself when needed** to do it yourself) and carries on after you sign in. `restore\report.html` lists anything left for you.

**Command line:** use `Rekit.com`, which sits next to `Rekit.exe`. `Rekit.exe` is a window app, so a
terminal doesn't wait for it or show its output; `Rekit.com` runs it, prints its output and returns its exit
code (0 fine, 1 failed, 2 bad arguments, 3 restore finished with failed steps, or the build left something out).

```
.\Rekit.com --build --out D:\RekitBundle --firefox   scan and build the bundle without the review step
    --keep-unused        keep apps not opened lately ticked     --unused-days <n>   change the 90 days
    --no-cleanup         skip the big files scan
.\Rekit.com --restore --bundle D:\RekitBundle --dry-run
.\Rekit.com --restore --bundle D:\RekitBundle
.\Rekit.com --verify --bundle D:\RekitBundle
.\Rekit.com --nvidia-diff --bundle D:\RekitBundle
.\Rekit.com --revert-settings --bundle D:\RekitBundle
.\Rekit.com --firefox-backup --bundle D:\RekitBundle    redo the Firefox backup (Firefox closed)
.\Rekit.com --firefox-restore --bundle D:\RekitBundle
.\Rekit.com --help
```

## Bundle layout

```
RekitBundle\
  Rekit.exe, Rekit.com   the tool itself, so the bundle is all you need
  priority.json          apps installed first, in order (edit freely)
  secure\firefox-profile.rekitsec  optional encrypted Firefox profile
  manifest.json          inventory and what the build bundled (schema 2)
  checklist.html/.md     read before you wipe
  autounattend.xml       optional: copy to the root of the Windows install USB
  hashes.json            SHA-256 of every bundled file, for --verify
  report.md, report.html inventory report
  matches.json           matches you confirmed or fixed
  winget\apps.json       raw winget export
  recipes\suggested\     config folders you ticked, as recipes
  installers\<id>\       Tier C installers (hash-checked); _manual\ holds Tier D installers from Downloads
  portable\<id>\         portable app folders
  configs\<id>\          app config files, registry exports and command output
  userdata\<folder>\     Desktop, Documents, Pictures ... copies (robocopy)
  settings\settings.json Windows settings and power plan
  nvidia\               profiles.json (customised settings), customized.nip, full-database.nvdrs
  drivers\              pnputil export of third-party drivers
  restore\              state, plan, report, change log and backups written during restore
  logs\                  build and restore logs
```

Paths in the manifest use tokens (`%APPDATA%`, `%LOCALAPPDATA%`, `%USERPROFILE%`, `%DOCUMENTS%`,
`%SAVEDGAMES%`, ...) so they still work if your user name or profile path changes.

## Not yet checked on a real PC

These are covered by unit tests with fakes, and some by the Windows runs in the table above, but not on a real
PC yet; [docs/VM-TEST.md](docs/VM-TEST.md) lists how to check each one:

- winget output parsing on a real machine (other languages, truncated names)
- NvAPI calls on your driver (struct versions, admin for saving, creating profiles and adding programs)
- Steam accepting the edited `libraryfolders.vdf`
- re-pointing known folders, `powercfg` import and Ultimate Performance
- the elevated driver export, pre-flight driver import, the resume task and de-elevated per-user installers
- autounattend.xml in real setup (BypassNRO may not work on the newest builds)
- both WPF windows and the password box
- `Rekit.com` passing output and exit codes through
- Firefox taking the restored profile as its default (profiles.ini and installs.ini), and Steam's first run
  started through Explorer and closed with `steam.exe -shutdown`
- SmartScreen will warn about the unsigned exe the first time

## Building

### On Windows, from a fresh clone

You need git and the .NET 10 SDK. In PowerShell:

```powershell
winget install --id Git.Git -e
winget install --id Microsoft.DotNet.SDK.10 -e
# open a new PowerShell window so both are on PATH
git clone https://github.com/Pizzarar/Rekit.git
cd Rekit
dotnet test
dotnet publish src/Rekit.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

The result is `publish\Rekit.exe` (about 62 MB, no .NET install needed on the target PC) and `publish\Rekit.com`
(a few KB, uses the .NET Framework 4.8 every Windows 10/11 has). Keep them together.
The `.pdb` files next to it are debug symbols and can be left behind.

To update later: `git pull`, then run the `dotnet publish` line again.

### On Linux or macOS

The same `dotnet test` and `dotnet publish` commands work. The WPF project builds there too
(`EnableWindowsTargeting`), so CI can run without Windows; the exe only runs on Windows.

## Layout

| Project | Purpose |
| --- | --- |
| Rekit.Core | models, manifest, report, path tokens, name matching, I/O abstractions |
| Rekit.Inventory | scanners, winget matching, Windows implementations, capture writer |
| Rekit.Recipes | YAML recipe model, loader, matcher, starter recipes |
| Rekit.Engine | bundle build, restore engine and steps, NvAPI, checklist and autounattend |
| Rekit.Scene | the workbench picture: what the crew is doing and how it's drawn, with no Windows dependency |
| Rekit.App | WPF windows and command line |
| Rekit.Cli | `Rekit.com`, the console front for the command line |
| Rekit.Tests | xUnit tests against fakes |
| tools/Rekit.Shots | CI only: opens the real windows and saves pictures of them |

Headings use the Chakra Petch font (SIL Open Font License, `src/Rekit.App/Fonts/OFL.txt`).
