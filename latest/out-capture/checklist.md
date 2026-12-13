# Rekit checklist: read before you wipe

Bundle for runnervm97w80 at C:\RekitBundle, built 2026-12-13. Tick these off in order.

## Fix these first

- [ ] [Bundle] The bundle is on the OS drive (C:). Windows setup will erase it; move it to another drive before reinstalling.

## Before you wipe

- [ ] Check the bundle reads back intact: Rekit.exe --verify --bundle "C:\RekitBundle". Fix anything it lists.
- [ ] If BitLocker or Device Encryption is on for the bundle drive (C:), save its recovery key now (account.microsoft.com/devices/recoverykey, or manage-bde -protectors -get C:). A fresh Windows can't open that drive without it.
- [ ] Windows activation: Settings > System > Activation should say the digital licence is linked to your Microsoft account. If it doesn't, sign in with your Microsoft account there first.
- [ ] Sign out of, or deactivate, apps with a limited number of activations (Adobe, DAWs and plugins, some games) so the seat isn't used up.
- [ ] Have these to hand: Microsoft account password, password manager master password, authenticator app backup, and game launcher logins.
- [ ] Rekit doesn't save Wi-Fi passwords. Plan to use a network cable during setup, or have the Wi-Fi password ready.
- [ ] Google Chrome: check sync is on and finished (or export bookmarks and passwords). Rekit reinstalls the browser but not its profile.
- [ ] Microsoft Edge: check sync is on and finished (or export bookmarks and passwords). Rekit reinstalls the browser but not its profile.
- [ ] Mozilla Firefox (x64 en-US): check sync is on and finished (or export bookmarks and passwords). Rekit reinstalls the browser but not its profile.
- [ ] Know your Bitwarden master password and have your two-step login (authenticator app or key) to hand; Bitwarden is the first thing you'll sign in to.

### Apps you'll reinstall by hand

Download links where Rekit knows them:

- [ ] Contoso Widget Studio https://example.com/widget
- [ ] IIS 10.0 Express
- [ ] Microsoft .NET SDK 11.0.100 (x64) from Visual Studio
- [ ] Microsoft SQL Server 2016 Management Objects  (x64) http://go.microsoft.com/fwlink/?LinkId=149838
- [ ] Microsoft System CLR Types for SQL Server 2016 http://go.microsoft.com/fwlink/?LinkId=TestMSI
- [ ] Microsoft Visual Studio Installer
- [ ] Microsoft Visual Studio Tools for Applications 2022
- [ ] Microsoft Windows Application Compatibility Fix Database
- [ ] Mozilla Maintenance Service
- [ ] PowerShell Extensions for SQL Server 2016 http://go.microsoft.com/fwlink/?LinkId=SQLServerPowerShell
- [ ] vs_CoreEditorFonts
- [ ] Windows SDK AddOn

## Installing Windows

- [ ] Make the Windows installer on a separate USB stick (Microsoft's Media Creation Tool), not on the bundle drive.
- [ ] Copy autounattend.xml from the bundle to the root of that USB stick. It skips the licence and privacy pages and starts Rekit after your first sign-in. It doesn't choose a disk; setup still asks.
- [ ] Wipe only the Windows disk: disk 0, Virtual_Disk NVME Premium, 150 GB, NVMe, serial B179_DC1D_F108_4DC6_A3B8_DFC5_3F3B_FA01.. In setup's disk list, delete only that disk's partitions.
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

- [ ] Rekit opens by itself after the first sign-in. If it doesn't, run Rekit.exe from the bundle folder (C:\RekitBundle).
- [ ] Let it restart when it asks; it carries on after you sign back in.
- [ ] Install your graphics driver if Rekit didn't.
- [ ] Read restore\report.html for anything that failed or needs you.
- [ ] Changed your mind on a setting? Rekit.exe --revert-settings --bundle "C:\RekitBundle" puts every Windows and NVIDIA setting Rekit changed back.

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

## Scan notes

- [Matches] 4 app(s) were matched by name. Confirm them on the review screen.

