# Rekit restore plan (dry run)

Bundle: D:\RekitBundle
Captured 2026-12-13 10:23 UTC on runnervm97w80


## Pre-flight
- **Check admin rights, network and winget**: Confirm Rekit runs as admin, the internet works and winget answers; re-register App Installer if winget is missing. If there's no network, add the exported drivers from the bundle with pnputil and check again.

## Install first
- **Install Steam**: winget install --id Valve.Steam --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Bitwarden**: winget install --id Bitwarden.Bitwarden --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)

## Runtimes
- **Install Microsoft Visual C++ 2013 Redistributable (x64) - 12.0.40660**: winget install --id Microsoft.VCRedist.2013.x64 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Visual C++ 2015 UWP Runtime **: winget install --id Microsoft.VCLibs.14 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Visual C++ v14 Redistributab**: winget install --id Microsoft.VCRedist.2015+.x64 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Visual C++ v14 Redistributable (x86) - 14.52.37029**: winget install --id Microsoft.VCRedist.2015+.x86 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)

## Apps
- **Install 7-Zip 26.06 (x64)**: winget install --id 7zip.7zip --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install App Installer**: winget install --id Microsoft.AppInstaller --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Audacity 4.0**: winget install --id Audacity.Audacity --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install AWS Command Line Interface v2**: winget install --id Amazon.AWSCLI --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install AWS SAM Command Line Interface**: winget install --id Amazon.SAM-CLI --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Azure Cosmos DB Emulator**: winget install --id Microsoft.Azure.CosmosEmulator --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install CMake**: winget install --id Kitware.CMake --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Everything 1.4.1.1032 (x64)**: winget install --id voidtools.Everything --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Git**: winget install --id Git.Git --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install GitHub CLI**: winget install --id GitHub.cli --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Google Chrome**: winget install --id Google.Chrome --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install ImageMagick 7.1.2-25 Q16-HDRI (64-bit) (2026-06-04)**: winget install --id ImageMagick.ImageMagick --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Inno Setup version 6.7.1**: winget install --id JRSoftware.InnoSetup --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install KeePassXC**: winget install --id KeePassXCTeam.KeePassXC --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install LLVM**: winget install --id LLVM.LLVM --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Azure CLI (64-bit)**: winget install --id Microsoft.AzureCLI --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Azure Service Fabric**: winget install --id Microsoft.ServiceFabricRuntime --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Azure Service Fabric SDK**: winget install --id Microsoft.ServiceFabricSDK --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Edge**: winget install --id Microsoft.Edge --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Edge WebView2 Runtime**: winget install --id Microsoft.EdgeWebView2Runtime --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft ODBC Driver 17 for SQL Server**: winget install --id Microsoft.msodbcsql.17 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft OLE DB Driver 19 for SQL Server**: winget install --id Microsoft.SQLServer.OLEDBDriver.19 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft SQL Server 2025 LocalDB**: winget install --id Microsoft.SQLServer.2025.Developer --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft SQL Server Data-Tier Application Framework**: winget install --id Microsoft.SqlPackage.NETFramework --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft SQL Server Integration Services Projects**: winget install --id Microsoft.DataTools.IntegrationServices --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft System CLR Types for SQL Server 2019**: winget install --id Microsoft.CLRTypesSQLServer.2019 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Visual C++ 2015 UWP Desktop **: winget install --id Microsoft.VCLibs.Desktop.14 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Web Deploy 4.0**: winget install --id Microsoft.WebDeploy --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft Web Platform Installer 5.1**: winget install --id Microsoft.webpicmd --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Microsoft.UI.Xaml.2.8**: winget install --id Microsoft.UI.Xaml.2.8 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Miniconda3 py314_26.9.4-1 (Python 3.14.10 64-bit)**: winget install --id Anaconda.Miniconda3 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install MongoDB 7.0.48 2008R2Plus SSL (64 bit)**: winget install --id MongoDB.Server --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install MongoDB Shell**: winget install --id MongoDB.Shell --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Mozilla Firefox (x64 en-US)**: winget install --id Mozilla.Firefox --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install MySQL Server 8.4**: winget install --id Oracle.MySQL --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Node.js**: winget install --id OpenJS.NodeJS.22 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Notepad++ (64-bit x64)**: winget install --id Notepad++.Notepad++ --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install OBS Studio**: winget install --id OBSProject.OBSStudio --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install OpenSSL 3.6.5 (64-bit)**: winget install --id ShiningLight.OpenSSL.Dev --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install PostgreSQL 17**: winget install --id PostgreSQL.PostgreSQL.17 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install PowerShell 7-x64**: winget install --id Microsoft.PowerShell --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Python Launcher**: winget install --id Python.Launcher --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install qBittorrent**: winget install --id qBittorrent.qBittorrent --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install R for Windows 4.6.2**: winget install --id RProject.R --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Rtools 4.5 (6768-6492)**: winget install --id RProject.Rtools --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install sbt 1.12.12**: winget install --id sbt.sbt --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Session Manager Plugin**: winget install --id Amazon.SessionManagerPlugin --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Strawberry Perl (64-bit)**: winget install --id StrawberryPerl.StrawberryPerl --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Unity Hub 3.22.6**: winget install --id Unity.UnityHub --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Visual Studio Enterprise 2026**: winget install --id Microsoft.VisualStudio.Enterprise --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install VLC media player**: winget install --id VideoLAN.VLC --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Windows Application Driver**: winget install --id Microsoft.WindowsApplicationDriver --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Windows Software Development Kit - Windows 10.0.26100.7705**: winget install --id Microsoft.WindowsSDK.10.0.19041 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Windows Software Development Kit - Windows 10.0.26100.9457**: winget install --id Microsoft.WindowsSDK.10.0.26100 --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install Windows Subsystem for Linux**: winget install --id Microsoft.WSL --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install WinMerge x64 (Current user, 64-bit)**: winget install --id WinMerge.WinMerge --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)
- **Install WiX Toolset v3.14.1.8722**: winget install --id WiXToolset.WiXToolset --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget (skipped when winget already lists it)

## Portable apps
- **Put back Apache24**: robocopy portable\portable-apache24 to C:\Tools\Apache24, keeping any newer files already there.
- **Put back HelloPortable**: robocopy portable\portable-helloportable to C:\Tools\HelloPortable, keeping any newer files already there.
- **Put back nginx-1.31.10**: robocopy portable\portable-nginx to C:\Tools\nginx-1.31.10, keeping any newer files already there.
- **Put back php**: robocopy portable\portable-php to C:\Tools\php, keeping any newer files already there.
- **Put back zstd**: robocopy portable\portable-zstd to C:\Tools\zstd, keeping any newer files already there.

## App configs
- **Restore Notepad++ (64-bit x64) config settings**: copy 4 file(s) to C:\Users\runneradmin\AppData\Roaming\Notepad++. Anything replaced is kept as .rekit-bak.
- **Restore Git settings**: copy 1 file(s) to C:\Users\runneradmin\.gitconfig. Anything replaced is kept as .rekit-bak.
- **Restore PowerShell profiles settings**: copy 1 file(s) to C:\Users\runneradmin\Documents\PowerShell\Microsoft.PowerShell_profile.ps1. Anything replaced is kept as .rekit-bak.

## Windows settings
- **Apply Windows settings**: Set: Dark mode (apps and Windows), Show file name extensions, Show hidden files, Search on the taskbar (hidden / icon / box), Mouse acceleration (Enhance pointer precision), Pointer speed, Keyboard repeat delay and rate, Num Lock at sign-in, Sticky / Toggle / Filter keys shortcuts, Fast Startup. Power plan: High performance. Each change is logged so Revert can undo it.
