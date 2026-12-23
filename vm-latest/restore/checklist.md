# Rekit checklist: read before you wipe

Bundle for REKIT-VM at D:\RekitBundle, built 2026-12-23. Tick these off in order.

## Fix these first

- [ ] [Configs] Windows Terminal: %LOCALAPPDATA%\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json wasn't found.

## Before you wipe

- [ ] Check the bundle reads back intact: Rekit.exe --verify --bundle "D:\RekitBundle". Fix anything it lists.
- [ ] If BitLocker or Device Encryption is on for the bundle drive (D:), save its recovery key now (account.microsoft.com/devices/recoverykey, or manage-bde -protectors -get D:). A fresh Windows can't open that drive without it.
- [ ] Windows activation: Settings > System > Activation should say the digital licence is linked to your Microsoft account. If it doesn't, sign in with your Microsoft account there first.
- [ ] Sign out of, or deactivate, apps with a limited number of activations (Adobe, DAWs and plugins, some games) so the seat isn't used up.
- [ ] Have these to hand: Microsoft account password, password manager master password, authenticator app backup, and game launcher logins.
- [ ] Rekit doesn't save Wi-Fi passwords. Plan to use a network cable during setup, or have the Wi-Fi password ready.
- [ ] Microsoft Edge: check sync is on and finished (or export bookmarks and passwords). Rekit reinstalls the browser but not its profile.
- [ ] Know your Bitwarden master password and have your two-step login (authenticator app or key) to hand; Bitwarden is the first thing you'll sign in to.
- [ ] Drivers weren't exported. If your network adapter needs a driver Windows doesn't include, download it to the bundle drive now.

### On the Windows drive but NOT in the bundle

The wipe erases these. Copy anything you want to keep to another drive, or tick it in Rekit and build again.

- [ ] C:\Users\rekit\Downloads (282 B, 1 files): Downloads isn't ticked.
- [ ] C:\Users\rekit\.ssh (16 B, 1 files): keys or sign-ins, not copied.
- [ ] C:\dev (19 B, 1 files): not copied.
- [ ] C:\RekitVM (300 B, 1 files): not copied.
- [ ] C:\Tools (64 KB, 2 files): only partly copied.
- [ ] C:\Users\rekit\AppData\LocalLow (320.3 KB, 38 files): not copied; many Unity games keep saves here. Check yours have cloud saves.

### Apps you'll reinstall by hand

Download links where Rekit knows them:

- [ ] Clipchamp https://apps.microsoft.com/search?query=Clipchamp
- [ ] Microsoft Edge WebView2 Runtime https://www.bing.com/search?q=Microsoft%20Edge%20WebView2%20Runtime%20download

### Store apps Rekit won't reinstall

Rekit takes these to be part of Windows or a driver. If you installed one yourself, get it from the Microsoft Store afterwards: Win App Runtime Main 1 8, Application Compatibility Enhancements, AV1Video Extension, AVCEncoder Video Extension, Bing News, Bing Search, Bing Weather, Client Web Experience, Cross Device, Gaming App, Get Help, HEIFImage Extension, HEVCVideo Extension, Microsoft Solitaire Collection, Microsoft Sticky Notes, MPEG2Video Extension, Paint, Power Automate Desktop, Raw Image Extension, Screen Sketch, Store Purchase App, Todos, VP9Video Extensions, Web Media Extensions, Webp Image Extension, Win App Runtime Singleton, Windows Alarms, Windows Calculator, Windows Camera, Windows Feedback Hub, Windows Photos, Windows Sound Recorder, Windows Store, Winget Source, Xbox Gaming Overlay, Xbox Identity Provider, Xbox Speech To Text Overlay, Xbox TCUI, Your Phone, Zune Music.

## Installing Windows

- [ ] Make the Windows installer on a separate USB stick (Microsoft's Media Creation Tool), not on the bundle drive.
- [ ] Copy autounattend.xml from the bundle to the root of that USB stick. It skips the licence and privacy pages and starts Rekit after your first sign-in. It doesn't choose a disk; setup still asks.
- [ ] Wipe only the Windows disk: disk 0, QEMU HARDDISK, 100 GB, SATA, serial QM00001. In setup's disk list, delete only that disk's partitions.
- [ ] Safest: unplug every other drive during setup. Plug the bundle drive back in before the first sign-in so Rekit can start.
- [ ] Use a network cable so winget can download apps straight away.

## After Windows is installed

### Sign back in, in this order

Rekit doesn't copy saved logins or cookies from Chrome, Edge, Brave, Discord or other apps: Windows locks them to the old install, so they wouldn't open on the new one. Signing in again, in this order, is the quick route.

- [ ] Bitwarden: sign in to the desktop app first (master password, then your two-step code). Then add the Bitwarden extension to each browser from its own extension store and sign in there too. Every other login below comes out of Bitwarden.
- [ ] Edge: sign in with your Microsoft account and turn on sync.
- [ ] Steam: sign in and approve it in the Steam Mobile app (Steam Guard). Your games on other drives show up as installed; if any say 'Install', point it at the same drive and Steam checks the files instead of downloading.

### Then

- [ ] Rekit opens by itself after the first sign-in. If it doesn't, run Rekit.exe from the bundle folder (D:\RekitBundle).
- [ ] Let it restart when it asks; it carries on after you sign back in.
- [ ] Install your graphics driver if Rekit didn't.
- [ ] Read restore\report.html for anything that failed or needs you.
- [ ] Changed your mind on a setting? Rekit.exe --revert-settings --bundle "D:\RekitBundle" puts every Windows and NVIDIA setting Rekit changed back.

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

