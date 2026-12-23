# Rekit checklist: read before you wipe

Bundle for runnervm8z2it at D:\RekitLocked, built 2026-12-23. Tick these off in order.

## Fix these first

- [ ] [Configs] WindowsTerminal.exe was running. Close it and build again to capture Windows Terminal's settings.
- [ ] [User folders] Documents: robocopy exit 9 (3 files are in the bundle). Look for ERROR lines in logs\robocopy-userdata.log, close whatever has those files open and build again. Log File : D:\RekitLocked\logs\robocopy-userdata.log

## Before you wipe

- [ ] Check the bundle reads back intact: Rekit.exe --verify --bundle "D:\RekitLocked". Fix anything it lists.
- [ ] If BitLocker or Device Encryption is on for the bundle drive (D:), save its recovery key now (account.microsoft.com/devices/recoverykey, or manage-bde -protectors -get D:). A fresh Windows can't open that drive without it.
- [ ] Windows activation: Settings > System > Activation should say the digital licence is linked to your Microsoft account. If it doesn't, sign in with your Microsoft account there first.
- [ ] Sign out of, or deactivate, apps with a limited number of activations (Adobe, DAWs and plugins, some games) so the seat isn't used up.
- [ ] Have these to hand: Microsoft account password, password manager master password, authenticator app backup, and game launcher logins.
- [ ] Rekit doesn't save Wi-Fi passwords. Plan to use a network cable during setup, or have the Wi-Fi password ready.
- [ ] Google Chrome: check sync is on and finished (or export bookmarks and passwords). Rekit reinstalls the browser but not its profile.
- [ ] Microsoft Edge: check sync is on and finished (or export bookmarks and passwords). Rekit reinstalls the browser but not its profile.
- [ ] Know your Bitwarden master password and have your two-step login (authenticator app or key) to hand; Bitwarden is the first thing you'll sign in to.
- [ ] Drivers weren't exported. If your network adapter needs a driver Windows doesn't include, download it to the bundle drive now.

### On the Windows drive but NOT in the bundle

The wipe erases these. Copy anything you want to keep to another drive, or tick it in Rekit and build again.

- [ ] C:\Users\runneradmin\Downloads (282 B, 1 files): Downloads isn't ticked.
- [ ] C:\Users\runneradmin\Documents\rekit-ci-disk.iso: left out on the Big files tab.
- [ ] C:\actionarchivecache (291.7 MB, 203 files): not copied.
- [ ] C:\actions-runner (417.1 MB, 560 files): not copied.
- [ ] C:\azureCli (5.1 KB, 13 files): not copied.
- [ ] C:\cobertura-2.1.1 (4.6 MB, 36 files): not copied.
- [ ] C:\ghcup (4.2 GB, 20,814 files): not copied.
- [ ] C:\hostedtoolcache (over 4.2 GB, 178,791 files): not copied.
- [ ] C:\image (474.3 KB, 58 files): not copied.
- [ ] C:\Julia (1 GB, 5,206 files): not copied.
- [ ] C:\mingw32 (724.4 MB, 13,362 files): not copied.
- [ ] C:\mingw64 (738.7 MB, 13,887 files): not copied.
- [ ] C:\Miniconda (1.6 GB, 37,847 files): not copied.
- [ ] C:\Modules (577.4 MB, 2,705 files): not copied.
- [ ] C:\msys64 (275 MB, 13,954 files): not copied.
- [ ] C:\npm (217 MB, 15,878 files): not copied.
- [ ] C:\post-generation (754.8 KB, 8 files): not copied.
- [ ] C:\PostgreSQL (39.4 MB, 972 files): not copied.
- [ ] C:\PSModuleAnalysisCachePath (1.9 MB, 1 files): not copied.
- [ ] C:\rtools45 (3.1 GB, 52,479 files): not copied.
- [ ] C:\selenium (54.3 MB, 2 files): not copied.
- [ ] C:\SeleniumWebDrivers (62.8 MB, 13 files): not copied.
- [ ] C:\shells (186 B, 1 files): not copied.
- [ ] C:\Strawberry (980.3 MB, 20,669 files): not copied.
- [ ] C:\tools (243.3 MB, 1,103 files): not copied.
- [ ] C:\vcpkg (156 MB, 14,780 files): not copied.
- [ ] C:\WindowsAzure (38.3 MB, 174 files): not copied.
- [ ] C:\Users\runneradmin\AppData\LocalLow (33.9 KB, 48 files): not copied; many Unity games keep saves here. Check yours have cloud saves.

### Apps you'll reinstall by hand

Download links where Rekit knows them:

- [ ] Contoso Widget Studio https://example.com/widget
- [ ] Microsoft Azure Service Fabric https://go.microsoft.com/fwlink/?linkid=837821
- [ ] Mozilla Firefox (x64 en-US) https://www.mozilla.org
- [ ] Mozilla Maintenance Service https://www.bing.com/search?q=Mozilla%20Maintenance%20Service%20Mozilla%20download
- [ ] Windows Software Development Kit - Windows 10.0.26100.7705 https://www.bing.com/search?q=Windows%20Software%20Development%20Kit%20-%20Windows%2010.0.26100.7705%20Microsoft%20Corporation%20download

## Installing Windows

- [ ] Make the Windows installer on a separate USB stick (Microsoft's Media Creation Tool), not on the bundle drive.
- [ ] Copy autounattend.xml from the bundle to the root of that USB stick. It skips the licence and privacy pages and starts Rekit after your first sign-in. It doesn't choose a disk; setup still asks.
- [ ] Wipe only the Windows disk: disk 0, Virtual_Disk NVME Premium, 150 GB, NVMe, serial 2083_797E_22CD_478B_98DD_4204_F810_B501.. In setup's disk list, delete only that disk's partitions.
- [ ] Safest: unplug every other drive during setup. Plug the bundle drive back in before the first sign-in so Rekit can start.
- [ ] Use a network cable so winget can download apps straight away.

## After Windows is installed

### Sign back in, in this order

Rekit doesn't copy saved logins or cookies from Chrome, Edge, Brave, Discord or other apps: Windows locks them to the old install, so they wouldn't open on the new one. Signing in again, in this order, is the quick route.

- [ ] Bitwarden: sign in to the desktop app first (master password, then your two-step code). Then add the Bitwarden extension to each browser from its own extension store and sign in there too. Every other login below comes out of Bitwarden.
- [ ] Chrome: sign in with your Google account and turn on sync (bookmarks, passwords, extensions, open tabs).
- [ ] Edge: sign in with your Microsoft account and turn on sync.
- [ ] Firefox: sign in to your Mozilla account (menu > Sign in to sync) to bring back bookmarks, passwords and tabs.
- [ ] Steam: sign in and approve it in the Steam Mobile app (Steam Guard). Your games on other drives show up as installed; if any say 'Install', point it at the same drive and Steam checks the files instead of downloading.

### Then

- [ ] Rekit opens by itself after the first sign-in. If it doesn't, run Rekit.exe from the bundle folder (D:\RekitLocked).
- [ ] Let it restart when it asks; it carries on after you sign back in.
- [ ] Install your graphics driver if Rekit didn't.
- [ ] Read restore\report.html for anything that failed or needs you.
- [ ] Changed your mind on a setting? Rekit.exe --revert-settings --bundle "D:\RekitLocked" puts every Windows and NVIDIA setting Rekit changed back.

## Set again by hand

Windows doesn't let tools set these reliably, so they're yours to redo:

- [ ] Default apps (browser, PDF, media): Settings > Apps > Default apps. Windows 11 protects these from scripts.
- [ ] HDR, refresh rate and resolution for each monitor: Settings > System > Display (also see the NVIDIA list).
- [ ] Display scaling and multi-monitor arrangement: Settings > System > Display.
- [ ] Night light schedule: Settings > System > Display > Night light.
- [ ] Start menu pins and taskbar pins: pin them again; Windows keeps them in a format that doesn't carry over.
- [ ] Widgets on the taskbar: Settings > Personalization > Taskbar (Windows blocks scripts from changing it).
- [ ] Wallpaper and lock screen picture: Settings > Personalization.
- [ ] Default sound output and input devices: Settings > System > Sound.
- [ ] Windows Hello PIN, fingerprint or face sign-in.

