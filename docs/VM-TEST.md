# Testing Rekit in a Hyper-V VM

The goal is a loop you can repeat in minutes: a clean Windows 11 VM, the bundle on its own virtual disk,
a checkpoint right after setup, restore, look, revert to the checkpoint, try again.

Windows Sandbox won't do: it resets on close, can't reboot, and has no winget or Store.

## The quick way: one command, no clicks

`tools/vm-loop.ps1` does sections 1 to 5 by itself on a Windows 11 Pro PC with Hyper-V on. From an
**elevated** PowerShell (right-click PowerShell > Run as administrator):

```powershell
New-Item -ItemType Directory -Force C:\RekitTest | Out-Null; irm https://raw.githubusercontent.com/Pizzarar/Rekit/main/tools/vm-loop.ps1 -OutFile C:\RekitTest\vm-loop.ps1; powershell -ExecutionPolicy Bypass -File C:\RekitTest\vm-loop.ps1
```

It installs git, the .NET 10 SDK and the GitHub CLI if they're missing (the GitHub CLI asks you to sign in
once, in a browser, so it can push results), builds Rekit from `main`, captures this PC into a bundle on its
own virtual disk, builds a never-booted Windows 11 disk straight from the ISO in `C:\RekitTest` (no Setup
screens), boots it, lets Rekit restore through its restarts, checks the result inside the VM, and shuts the
VM down. Results land in `C:\RekitTest\results\<time>\` and on the `vm-results` branch on GitHub
(`latest/summary.md`), but only when the repo is private: they list this PC's apps, paths and disk serial.
`-PushPublic` publishes them to a public repo anyway. It takes about an hour; leave it running.

Useful switches: `-NoPush` (keep results local), `-ReuseBundle` (skip the capture), `-RebuildBase` (rebuild
the Windows disk from the ISO), `-Iso <path>`, `-Branch <name>`, `-CaptureArgs @('--firefox')`.

The VM's local account is `rekit` / `Rekit-VM-test-1`, a throwaway that exists only in the test VM.

GitHub's own Windows machines run the same capture and restore on every push (`.github/workflows/windows-e2e.yml`,
results on the `ci-results` branch). They are Windows Server, without Hyper-V, the Store, an NVIDIA card or
restarts. `.github/workflows/win11-vm.yml` covers most of that gap without your PC: it installs Windows 11
(Microsoft's evaluation ISO) in a VM on GitHub, captures it, and restores the bundle through the restore
window into a second, fresh Windows 11, restart included (results: `vm-latest/` on `ci-results`). Run it from
the Actions tab. The Hyper-V loop is still the only one that restores *your* apps.

The rest of this page is the same loop by hand.

## 1. Make the VM (once)

1. Turn on Hyper-V: Settings > System > Optional features > More Windows features > Hyper-V, then restart.
2. Download the Windows 11 ISO from Microsoft.
3. Hyper-V Manager > New > Virtual Machine:
   - Generation 2.
   - 8 GB RAM (untick dynamic memory if installs feel slow), 4 virtual processors (set after creating it).
   - Default Switch for networking.
   - New 128 GB disk. Install from the ISO.
4. Before starting it: Settings > Security > tick **Enable Trusted Platform Module**. Keep Secure Boot on
   (template "Microsoft Windows"). Windows 11 setup refuses to install without TPM.
5. Settings > Checkpoints: choose **Standard** checkpoints, so a checkpoint keeps memory too.

## 2. Get Rekit.exe and Rekit.com on the host

Either copy a published `Rekit.exe`, or build it on the Hyper-V host from GitHub (needs git and the
.NET 10 SDK; see "Building" in the README):

```powershell
git clone https://github.com/Pizzarar/Rekit.git
cd Rekit
dotnet test
dotnet publish src/Rekit.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

`publish\Rekit.exe` and `publish\Rekit.com` are the files used below; keep them together. After `git pull`, run
the publish line again.

Run commands as `.\Rekit.com ...`, not `Rekit.exe ...`: `Rekit.exe` is a window app, so PowerShell doesn't
wait for it, shows nothing and reports the wrong exit code. `Rekit.com` waits, prints its output and returns
the real exit code (0 fine, 1 failed, 2 bad arguments, 3 restore finished with failed steps).

If the host is not the PC you want to move (for example a server running the VM), you can capture the
host itself for a first loop, or capture the real PC and copy its bundle folder onto the VHDX instead.

## 3. Make the bundle disk (once per capture)

On your real PC:

1. Disk Management > Action > Create VHD: `D:\VMs\rekit-bundle.vhdx`, 200 GB, dynamically expanding.
   Initialise it (GPT), make one NTFS volume, give it a letter (say `R:`).
2. Close browsers and Discord. Run `Rekit.exe`, set the bundle folder to `R:\RekitBundle`, Scan, review,
   **Save bundle**. (Or: `.\Rekit.com --build --out R:\RekitBundle --firefox`.) For a quick first loop,
   untick user folders or use `--no-userdata`. Use a throwaway password for the Firefox backup in a test.
3. Run `.\Rekit.com --verify --bundle R:\RekitBundle`.
4. Disk Management: right-click the VHD's disk > **Detach VHD**. A VHD can't be in two places at once.

## 4. First boot of the VM

1. Optional: copy `autounattend.xml` to the root of a second small VHDX (FAT32 or NTFS) and attach it to
   the VM's SCSI controller before first boot. Windows setup reads autounattend.xml from the root of any
   drive, so this tests that path too.
2. Start the VM, install Windows, create the local or Microsoft account.
3. When the desktop appears, shut the VM down and take a checkpoint called **fresh-oobe**. This is the
   point you'll go back to every time.

## 5. The loop

1. VM Settings > SCSI Controller > Hard Drive > attach `rekit-bundle.vhdx`. Start the VM.
2. Open the bundle drive and run `Rekit.exe` (it opens the restore window when it finds `manifest.json`
   next to itself). Try **Dry run** first and read `restore\plan.md`, then **Start**.
3. Watch it through the reboots: it adds a "Rekit Resume" scheduled task and picks up at sign-in.
4. Check the results:
   - `restore\report.html`: anything Failed or Needs you.
   - Apps installed, configs in place (VS Code settings, PowerShell profile, Terminal settings).
   - Windows settings: dark mode, file extensions, taskbar alignment, power plan.
   - Steam and Bitwarden installed before everything else (`restore\report.html`, phase "Install first").
   - Firefox: the password box at the end, then Firefox opening with the old tabs and sites still signed in.
   - The "Sign back in, in this order" list at the top of the report.
   - `.\Rekit.com --revert-settings --bundle E:\RekitBundle` (use the letter the VM gave the bundle), sign out
     and back in, check the settings went back.
5. Shut down and **Apply** the **fresh-oobe** checkpoint. The bundle disk keeps its `restore\` folder
   (state, report, change log) between rounds; delete `state.json` and `restore\` from it to start clean.

Run it at least twice: the second run on the same VM (without reverting) should show nearly every step as
"Already done". That checks every step is safe to repeat.

## 6. What a VM can't test

- **NVIDIA settings.** The VM has no NVIDIA GPU, so the NVIDIA step shows "Waiting" and the restore ends
  with it deferred. That's the expected result in a VM. Test this one on the real PC after the reinstall:
  `.\Rekit.com --nvidia-diff --bundle <dir>` lists any captured setting that doesn't match. You can also test
  it before wiping, without reinstalling: take a capture, change a global setting in NVIDIA Control Panel,
  then `.\Rekit.com --restore --bundle <dir>` and run `--nvidia-diff`. `--revert-settings` restores the
  driver's database from the backup Rekit took first.
- **Driver import from the bundle** (pre-flight, offline only): Hyper-V's network adapter doesn't need it.
  To see it run, disconnect the VM's network adapter before Start.
- **Game libraries** need the games' drive; attach a VHDX holding a small Steam library if you want to see
  the Steam re-link.

## Needs a real-Windows check

Already run on real Windows by the GitHub workflow: `Rekit.com` output and exit codes, capture, `--verify`,
winget installs, portable apps, app configs, Windows settings, running restore twice, `--revert-settings`.

Covered by unit tests with fakes on Linux, not yet run against real Windows:

- NvAPI calls (struct versions on your driver, admin needed for saving, profile/program creation).
- The Steam `libraryfolders.vdf` edit being accepted by Steam on next launch.
- `SHSetKnownFolderPath` re-pointing Documents and friends.
- The elevated `pnputil /export-driver` helper and `pnputil /add-driver` in pre-flight.
- The "Rekit Resume" scheduled task and the de-elevated per-user installer launch.
- `powercfg` import and Ultimate Performance duplication.
- The Firefox password box and default-profile switch, Steam's first run.
- The power plan export (`powercfg /export`); its error now includes powercfg's own message.
- autounattend.xml in real setup (BypassNRO may not work on the newest Windows 11 builds).
- Store app installs through winget's msstore source.
- The WPF restore window.
