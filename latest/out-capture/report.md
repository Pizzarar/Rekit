# Rekit inventory: runnervm97w80

Captured 2026-12-13 10:00 on `runnervm97w80` as `runneradmin`, Windows build 26100.33828 (24H2), OS drive C:. winget v1.11.510. This scan is read-only: nothing on this PC was changed.

## Summary

|  | Count |
| --- | --- |
| Apps included | 78 |
| Reinstall automatically (A, B, C, E) | 66 (85%) |
| Tier A: winget | 61 |
| Tier B: Microsoft Store | 0 |
| Tier C: recipe installer | 0 |
| Tier D: manual | 12 |
| Tier E: portable folder | 5 |
| Excluded on review | 3 |
| Matches to confirm | 4 |
| Game libraries | 0 |
| Third-party drivers | 2 |
| Config folders suggested (ticked) | 7 (1) |

The spec target is at least 90% automatic. This PC is at 85%. Confirming likely matches, adding recipes, or excluding apps you don't need raises it.

## Warnings

- **Matches**: 4 app(s) were matched by name. Confirm them on the review screen.

## Manual reinstalls (Tier D)

- [ ] Contoso Widget Studio 3.2.1 (Contoso Ltd): https://example.com/widget
- [ ] IIS 10.0 Express 10.0.11304 (Microsoft Corporation)
- [ ] Microsoft .NET SDK 11.0.100 (x64) from Visual Studio 44.11.32122 (Microsoft Corporation)
- [ ] Microsoft SQL Server 2016 Management Objects  (x64) 13.2.5026.0 (Microsoft Corporation): http://go.microsoft.com/fwlink/?LinkId=149838
- [ ] Microsoft System CLR Types for SQL Server 2016 13.2.5026.0 (Microsoft Corporation): http://go.microsoft.com/fwlink/?LinkId=TestMSI
- [ ] Microsoft Visual Studio Installer 4.12.34.54489 (Microsoft Corporation)
- [ ] Microsoft Visual Studio Tools for Applications 2022 17.1.37110 (Microsoft Corporation)
- [ ] Microsoft Windows Application Compatibility Fix Database
- [ ] Mozilla Maintenance Service 161.0.1 (Mozilla)
- [ ] PowerShell Extensions for SQL Server 2016 13.2.5026.0 (Microsoft Corporation): http://go.microsoft.com/fwlink/?LinkId=SQLServerPowerShell
- [ ] vs_CoreEditorFonts 17.7.40001 (Microsoft Corporation)
- [ ] Windows SDK AddOn 10.1.0.0 (Microsoft Corporation)

## Matches to confirm

These were matched by name, not by winget itself. Confirm or correct them on the review screen; your answers are saved to matches.json for next time.

| Installed as | Publisher | Matched winget id | Score | How |
| --- | --- | --- | --- | --- |
| Microsoft Azure Service Fabric | Microsoft Corporation | Microsoft.ServiceFabricRuntime | 0.91 | winget search |
| Microsoft SQL Server 2025 LocalDB | Microsoft Corporation | Microsoft.SQLServer.2025.Developer | 0.84 | winget search |
| Mozilla Firefox (x64 en-US) | Mozilla | Mozilla.Firefox | 0.85 | winget search |
| Windows Software Development Kit - Windows 10.0.26100.7705 | Microsoft Corporation | Microsoft.WindowsSDK.10.0.19041 | 0.91 | winget search |

## Apps

| Name | Version | Publisher | Tier | Source / id | Pin | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| Microsoft Visual C++ 2013 Redistributable (x64) - 12.0.40660 | 12.0.40660.0 | Microsoft Corporation | A | `Microsoft.VCRedist.2013.x64` |  | runtime, installed first |
| Microsoft Visual C++ 2015 UWP Runtime  | 14.0.33519.0 |  | A | `Microsoft.VCLibs.14` |  | runtime, installed first |
| Microsoft Visual C++ v14 Redistributab | 14.52.37029.0 |  | A | `Microsoft.VCRedist.2015+.x64` |  | runtime, installed first |
| Microsoft Visual C++ v14 Redistributable (x86) - 14.52.37029 | 14.52.37029.0 | Microsoft Corporation | A | `Microsoft.VCRedist.2015+.x86` |  | runtime, installed first |
| 7-Zip 26.06 (x64) | 26.06 | Igor Pavlov | A | `7zip.7zip` |  |  |
| App Installer | 1.26.510.0 |  | A | `Microsoft.AppInstaller` |  |  |
| Audacity 4.0 | 4.0.2.263060742 | Audacity | A | `Audacity.Audacity` |  |  |
| AWS Command Line Interface v2 | 2.43.3.0 | Amazon Web Services | A | `Amazon.AWSCLI` |  |  |
| AWS SAM Command Line Interface | 1.174.1 | AWS Serverless Applications | A | `Amazon.SAM-CLI` |  |  |
| Azure Cosmos DB Emulator | 2.14.29 | Microsoft® Corporation | A | `Microsoft.Azure.CosmosEmulator` |  |  |
| CMake | 4.5.0 | Kitware | A | `Kitware.CMake` |  |  |
| Everything 1.4.1.1032 (x64) | 1.4.1.1032 | voidtools | A | `voidtools.Everything` |  |  |
| Git | 2.56.1.2 | The Git Development Community | A | `Git.Git` |  | recipe git |
| GitHub CLI | 2.106.1 | GitHub, Inc. | A | `GitHub.cli` |  |  |
| Google Chrome | 158.0.8127.108 | Google LLC | A | `Google.Chrome` |  |  |
| ImageMagick 7.1.2-25 Q16-HDRI (64-bit) (2026-06-04) | 7.1.2.25 | ImageMagick Studio LLC | A | `ImageMagick.ImageMagick` |  |  |
| Inno Setup version 6.7.1 | 6.7.1 | jrsoftware.org | A | `JRSoftware.InnoSetup` |  |  |
| KeePassXC | 2.8.0 | KeePassXC Team | A | `KeePassXCTeam.KeePassXC` |  |  |
| LLVM | 20.1.8 | LLVM | A | `LLVM.LLVM` |  |  |
| Microsoft Azure CLI (64-bit) | 2.94.0 | Microsoft Corporation | A | `Microsoft.AzureCLI` |  |  |
| Microsoft Azure Service Fabric | 11.7.157.1 | Microsoft Corporation | A | `Microsoft.ServiceFabricRuntime` (to confirm) |  |  |
| Microsoft Azure Service Fabric SDK | 8.7.157.1 | Microsoft Corporation | A | `Microsoft.ServiceFabricSDK` |  |  |
| Microsoft Edge | 158.0.4370.61 | Microsoft Corporation | A | `Microsoft.Edge` |  |  |
| Microsoft Edge WebView2 Runtime | 158.0.4370.61 | Microsoft Corporation | A | `Microsoft.EdgeWebView2Runtime` |  |  |
| Microsoft ODBC Driver 17 for SQL Server | 17.10.6.1 | Microsoft Corporation | A | `Microsoft.msodbcsql.17` |  |  |
| Microsoft OLE DB Driver 19 for SQL Server | 19.4.1.0 | Microsoft Corporation | A | `Microsoft.SQLServer.OLEDBDriver.19` |  |  |
| Microsoft SQL Server 2025 LocalDB | 17.0.4025.3 | Microsoft Corporation | A | `Microsoft.SQLServer.2025.Developer` (to confirm) |  |  |
| Microsoft SQL Server Data-Tier Application Framework | 170.6.60.2 | Microsoft Corporation | A | `Microsoft.SqlPackage.NETFramework` |  |  |
| Microsoft SQL Server Integration Services Projects | 17.0.1016.0 | Microsoft Corporation | A | `Microsoft.DataTools.IntegrationServices` |  |  |
| Microsoft System CLR Types for SQL Server 2019 | 15.0.2000.5 | Microsoft Corporation | A | `Microsoft.CLRTypesSQLServer.2019` |  |  |
| Microsoft Visual C++ 2015 UWP Desktop  | 14.0.33728.0 |  | A | `Microsoft.VCLibs.Desktop.14` |  |  |
| Microsoft Web Deploy 4.0 | 10.0.9419 | Microsoft Corporation | A | `Microsoft.WebDeploy` |  |  |
| Microsoft Web Platform Installer 5.1 | 5.1.51515.0 | Microsoft Corporation | A | `Microsoft.webpicmd` |  |  |
| Microsoft.UI.Xaml.2.8 | 8.2511.26001.0 |  | A | `Microsoft.UI.Xaml.2.8` |  |  |
| Miniconda3 py314_26.9.4-1 (Python 3.14.10 64-bit) | py314_26.9.4-1 | Anaconda, Inc. | A | `Anaconda.Miniconda3` |  |  |
| MongoDB 7.0.48 2008R2Plus SSL (64 bit) | 7.0.48 | MongoDB Inc. | A | `MongoDB.Server` |  |  |
| MongoDB Shell | 2.14.3 | MongoDB Inc. | A | `MongoDB.Shell` |  |  |
| Mozilla Firefox (x64 en-US) | 161.0.1 | Mozilla | A | `Mozilla.Firefox` (to confirm) |  |  |
| MySQL Server 8.4 | 8.4.13 | Oracle Corporation | A | `Oracle.MySQL` |  |  |
| Node.js | 22.23.5 | Node.js Foundation | A | `OpenJS.NodeJS.22` |  |  |
| Notepad++ (64-bit x64) | 8.9.9.1 | Notepad++ Team | A | `Notepad++.Notepad++` |  |  |
| OBS Studio | 33.0.3 | OBS Project | A | `OBSProject.OBSStudio` |  |  |
| OpenSSL 3.6.5 (64-bit) | 3.6.5 | OpenSSL Win64 Installer Team | A | `ShiningLight.OpenSSL.Dev` |  |  |
| PostgreSQL 17 | 17.12-3 | PostgreSQL Global Development Group | A | `PostgreSQL.PostgreSQL.17` |  |  |
| PowerShell 7-x64 | 7.6.10.0 | Microsoft Corporation | A | `Microsoft.PowerShell` |  | recipe powershell |
| Python Launcher | 3.15.2150.0 | Python Software Foundation | A | `Python.Launcher` |  |  |
| qBittorrent | 5.3.1 | The qBittorrent project | A | `qBittorrent.qBittorrent` |  |  |
| R for Windows 4.6.2 | 4.6.2 | R Core Team | A | `RProject.R` |  |  |
| Rtools 4.5 (6768-6492) | 4.5.6768 | The R Foundation | A | `RProject.Rtools` |  |  |
| sbt 1.12.12 | 1.12.12 | Scala Center | A | `sbt.sbt` |  |  |
| Session Manager Plugin | 1.2.896.0 | Amazon Web Services | A | `Amazon.SessionManagerPlugin` |  |  |
| Strawberry Perl (64-bit) | 5.42.1 | strawberryperl.com project | A | `StrawberryPerl.StrawberryPerl` |  |  |
| Unity Hub 3.22.6 | 3.22.6 | Unity Technologies Inc. | A | `Unity.UnityHub` |  |  |
| Visual Studio Enterprise 2026 | 18.12.1 | Microsoft Corporation | A | `Microsoft.VisualStudio.Enterprise` |  |  |
| VLC media player | 3.0.24 | VideoLAN | A | `VideoLAN.VLC` |  |  |
| Windows Application Driver | 1.2.1.0 | Microsoft Corporation | A | `Microsoft.WindowsApplicationDriver` |  |  |
| Windows Software Development Kit - Windows 10.0.26100.7705 | 10.1.26100.7705 | Microsoft Corporation | A | `Microsoft.WindowsSDK.10.0.19041` (to confirm) |  |  |
| Windows Software Development Kit - Windows 10.0.26100.9457 | 10.1.26100.9457 | Microsoft Corporation | A | `Microsoft.WindowsSDK.10.0.26100` |  |  |
| Windows Subsystem for Linux | 3.0.5.0 |  | A | `Microsoft.WSL` |  |  |
| WinMerge x64 (Current user, 64-bit) | 2.16.60.2 | Thingamahoochie Software | A | `WinMerge.WinMerge` |  |  |
| WiX Toolset v3.14.1.8722 | 3.14.1.8722 | .NET Foundation | A | `WiXToolset.WiXToolset` |  |  |
| Contoso Widget Studio | 3.2.1 | Contoso Ltd | D |  |  |  |
| IIS 10.0 Express | 10.0.11304 | Microsoft Corporation | D |  |  |  |
| Microsoft .NET SDK 11.0.100 (x64) from Visual Studio | 44.11.32122 | Microsoft Corporation | D |  |  |  |
| Microsoft SQL Server 2016 Management Objects  (x64) | 13.2.5026.0 | Microsoft Corporation | D |  |  |  |
| Microsoft System CLR Types for SQL Server 2016 | 13.2.5026.0 | Microsoft Corporation | D |  |  |  |
| Microsoft Visual Studio Installer | 4.12.34.54489 | Microsoft Corporation | D |  |  |  |
| Microsoft Visual Studio Tools for Applications 2022 | 17.1.37110 | Microsoft Corporation | D |  |  |  |
| Microsoft Windows Application Compatibility Fix Database |  |  | D |  |  |  |
| Mozilla Maintenance Service | 161.0.1 | Mozilla | D |  |  |  |
| PowerShell Extensions for SQL Server 2016 | 13.2.5026.0 | Microsoft Corporation | D |  |  |  |
| vs_CoreEditorFonts | 17.7.40001 | Microsoft Corporation | D |  |  |  |
| Windows SDK AddOn | 10.1.0.0 | Microsoft Corporation | D |  |  |  |
| Apache24 |  |  | E | `C:\Tools\Apache24` |  |  |
| HelloPortable |  |  | E | `C:\Tools\HelloPortable` |  |  |
| nginx-1.31.10 |  |  | E | `C:\Tools\nginx-1.31.10` |  |  |
| php |  |  | E | `C:\Tools\php` |  |  |
| zstd |  |  | E | `C:\Tools\zstd` |  |  |

### Excluded

- Windows Feedback Hub (D)
- Windows Terminal (A)
- Winget Source (D)

## Game libraries

_None._

## Config folders (recipe suggester)

Ticked items are under 200 MB and changed in the last 90 days. Caches, logs, crash dumps and browser credential stores are left out automatically. Ticked items are saved as generic recipes when you save.

| Include | App | Path | Size | Changed | Why |
| --- | --- | --- | --- | --- | --- |
| yes | Notepad++ (64-bit x64) | `%APPDATA%\Notepad++` | 27.4 KB | 2026-10-16 | Folder name matches the installed app |
|  |  | `%USERPROFILE%\.gitconfig` | 41 B | 2026-12-13 | covered by recipe git |
|  |  | `%APPDATA%\NuGet` | 210 B | 2026-12-08 | No installed app matched this name |
|  |  | `%USERPROFILE%\.docker` | 168 B | 2026-12-08 | No installed app matched this name |
|  |  | `%USERPROFILE%\.cargo` | 171.4 MB | 2026-12-08 | No installed app matched this name |
|  |  | `%LOCALAPPDATA%\AzureFunctionsTools` | 911.3 MB | 2026-12-08 | No installed app matched this name |
|  |  | `%USERPROFILE%\.rustup` | 888.8 MB | 2026-12-08 | No installed app matched this name |

## User folders

| Folder | Path | Size | Files | Plan (M3) |
| --- | --- | --- | --- | --- |
| Desktop | `C:\Users\runneradmin\Desktop` | 1.4 KB | 2 | Copy |
| Documents | `C:\Users\runneradmin\Documents` | 422 B | 2 | Copy |
| Pictures | `C:\Users\runneradmin\Pictures` | 504 B | 1 | Copy |
| Videos | `C:\Users\runneradmin\Videos` | 504 B | 1 | Copy |
| Music | `C:\Users\runneradmin\Music` | 504 B | 1 | Copy |
| Downloads | `C:\Users\runneradmin\Downloads` | 282 B | 1 | Opt-in (usually mostly junk) |

## Third-party drivers

Exported with pnputil in M2. Network drivers matter most: Rekit installs them first if the new install has no network. GPU and chipset drivers are installed fresh from the vendor instead.

| Device | Class | Provider | Version | INF |
| --- | --- | --- | --- | --- |
| Mellanox ConnectX-5 Ex Virtual Adapter (network) | NET | Mellanox Technologies Ltd. | 23.4.26054.1 | oem5.inf |
| ASAP NVM Express Controller | SCSIADAPTER | Microsoft | 6.70.2.29 | oem9.inf |

## Drives

| Drive | Type | Format | Label | Free | Total |
| --- | --- | --- | --- | --- | --- |
| C: (OS) | Fixed | NTFS | Windows | 25.3 GB | 149.9 GB |
| D: | Fixed | NTFS | Temp | 219.8 GB | 220 GB |

## Scan notes

- Scan: Running as administrator. If you elevated with a different account, per-user apps and AppData belong to that account.
- Drivers: Network driver(s) to keep for the network rescue step: Mellanox ConnectX-5 Ex Virtual Adapter (Mellanox Technologies Ltd. 23.4.26054.1).
- User folders: Desktop, Documents, Pictures, Videos, Music live on the OS drive (3.3 KB). M3 copies them into the bundle; M4 can move them to another drive permanently so future reinstalls need no copy.

