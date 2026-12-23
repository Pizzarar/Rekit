## Locked file checks

- pass: build exits 3 (got 3)
- pass: verify exits 1 (got 1)
- pass: the other files were copied
- pass: Documents is still restored
- pass: checklist lists Downloads or C:\Tools as not copied

```
Scanning runnervm8z2it. This only reads; nothing on the PC changes.
  Reading machine info and drives
  Loading recipes
  Reading registry uninstall keys
  Found 66 programs in the registry
  Running winget export and list
  winget v1.11.510: 57 packages exported, 78 rows listed
  Finding game libraries
  Matching apps to winget
  Matching recipes
  Left out 12 component(s) that come back with their parent app
  Checking when each app was last opened
  Last opened known for 1 of 73 apps (Prefetch unreadable; run as administrator for more); 1 not opened in 90 days left out
  Sizing user folders
  Finding the biggest files and folders on C:
  12 big items on C:; 1 kept out of the bundle (600 MB)
  Scan finished

Apps to reinstall: 60  (A winget 55, B Store 0, C recipe 0, D manual 5, E portable 0)
Excluded: 13   To confirm: 0
Game libraries: 0   Config folders ticked: 0 of 0
User folders to copy: Desktop 0 B, Documents 0 B, Pictures 0 B, Videos 0 B, Music 0 B
Last opened known for 1 of 73 apps; left out as unused: WinMerge x64 (Current user, 64-bit) (2024-01-15)
Big items on the OS drive: 12; left out of the bundle: C:\Users\runneradmin\Documents\rekit-ci-disk.iso (600 MB)

Wrote D:\RekitLocked\manifest.json
Wrote D:\RekitLocked\report.html
Open the window (run Rekit with no options) to review matches and ticks before you rely on it.

Building the bundle. This copies files into it and changes nothing else on this PC.
  Copy Rekit.exe into the bundle
  Identify the Windows disk
  Copy portable apps
  Capture app configs
  Copy user folders
  Write the install-first list (priority.json)
  Capture Windows settings
  Write autounattend.xml
  List what isn't in the bundle
  Write the checklist
  Record file hashes for Verify
Bundle built: 0 installers, 0 portable apps, 2 app configs, 5 user folders, 0 driver files, NVIDIA settings 0.
warning: [Configs] WindowsTerminal.exe was running. Close it and build again to capture Windows Terminal's settings.
error: [User folders] Documents: robocopy exit 9 (3 files are in the bundle). Look for ERROR lines in logs\robocopy-userdata.log, close whatever has those files open and build again. Log File : D:\RekitLocked\logs\robocopy-userdata.log
Read before you wipe: D:\RekitLocked\checklist.html
Not in the bundle: 28 item(s) on the Windows drive. The checklist lists them.
INCOMPLETE: 1 error(s) above. Don't wipe this PC until they're fixed and the build ends without errors.

Reading every file in the bundle back; this can take a while...
1 problem(s):
  Incomplete when built: [User folders] Documents: robocopy exit 9 (3 files are in the bundle). Look for ERROR lines in logs\robocopy-userdata.log, close whatever has those files open and build again. Log File : D:\RekitLocked\logs\robocopy-userdata.log

```
