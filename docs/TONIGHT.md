# Tonight: reset bigpp with Rekit

The order: capture, check, wipe, reinstall, restore, sign back in. Allow about an hour before the wipe.

**Don't wipe until the VM test has passed.** Everything below the line "Wipe" is only safe once it has.

## 1. Get Rekit onto bigpp

Put `Rekit.exe` and `Rekit.com` in the same folder (the project files have both, or build them:
`dotnet publish src/Rekit.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish`
writes both into `publish\`).

Use `.\Rekit.com` for every command below. `Rekit.exe` is the window app: a terminal doesn't wait for it and
shows none of its output. `Rekit.com` runs it, prints everything and returns the real exit code
(0 fine, 1 failed, 2 bad arguments, 3 restore finished with failed steps, or the bundle is incomplete).

## 2. Capture (bigpp, before the wipe)

1. Close Firefox, Chrome, Edge, Brave and Discord. Open browsers lock their files, so those copies fail.
2. In PowerShell, from the Rekit folder (use a drive that isn't C:, D: here):

   ```powershell
   .\Rekit.com --build --out D:\RekitBundle --firefox
   ```

   - `--firefox` opens a password box. Pick a new password, put it in Bitwarden **and** write it down: the
     Firefox backup can't be opened without it, and Rekit never saves it. Press Skip to leave Firefox out.
   - One admin prompt appears for the driver export.
   - Add `--portable <folder>` for any portable apps folder, `--include-downloads` to copy Downloads.
3. Check it:

   ```powershell
   .\Rekit.com --verify --bundle D:\RekitBundle
   ```

   It must say "Bundle OK". It also fails when the build couldn't copy something; fix that and rebuild.
4. Open `D:\RekitBundle\checklist.html` and read "Before you wipe", the warnings at the top and
   "On the Windows drive but NOT in the bundle" (Downloads, C:\ folders, SSH keys, game saves, WSL).
5. Optional: edit `D:\RekitBundle\priority.json` to change what installs first (Steam, then Bitwarden).

If Firefox was open during the build, close it and run `.\Rekit.com --firefox-backup --bundle D:\RekitBundle`.

## 3. Before you wipe

- [ ] The checklist has no "Fix these first" item you haven't dealt with.
- [ ] The bundle is on a drive you are **not** formatting (`D:\RekitBundle`), and `--verify` passed.
- [ ] The VM test passed.
- [ ] Bitwarden master password: you know it without looking it up. Everything else comes back through it.
- [ ] Firefox backup password: in Bitwarden and on paper (only if you used `--firefox`).
- [ ] BitLocker: run `manage-bde -status` in an admin PowerShell. If any drive says "Protection On", have its
      recovery key (account.microsoft.com/devices/recoverykey, or your saved copy). Data drives that stay
      locked after the reinstall need it.
- [ ] A Windows 11 install USB (Media Creation Tool), tested to boot.
- [ ] Steam games on C: are gone after the wipe. Games in a library on D: (or any other drive) come back
      without downloading.
- [ ] Anything else only on C: that isn't in the bundle: the checklist lists what Rekit couldn't take.

## Wipe

## 4. Reinstall Windows

1. Boot the USB, pick **Custom install**, and delete/format only the partitions on the Windows disk. The
   checklist names that disk and says if another drive letter (your bundle's, say) is a partition on it: then
   delete only the C: partition.
2. Finish setup and sign in. Connect the network cable (Rekit doesn't bring Wi-Fi passwords).
3. `autounattend.xml` in the bundle is optional and untested on real setup. Skip it tonight.

## 5. Restore

1. Open `D:\RekitBundle` in Explorer and double-click `Rekit.exe`. It finds the bundle next to itself.
2. Press **Dry run (show plan)** first and glance at the plan, then **Start**. It asks for admin once.
3. Steam and Bitwarden install first, then runtimes, then everything else. It restarts when needed and
   carries on after you sign in.
4. Steam: Rekit opens Steam once to let it set itself up, closes it, re-adds the D: library and opens it
   again. Sign in to Steam when it asks.
5. Firefox comes last: a box asks for the Firefox backup password (three tries). Your profile comes back as the
   default profile, signed in to the sites you were signed in to. If Firefox opens to a blank profile
   anyway, go to `about:profiles` and pick **rekit-restored** as the default.
6. NVIDIA settings apply once the NVIDIA driver is in. If that step says it is waiting, install the driver (or let Windows Update finish) and restart; Rekit picks it up after you sign in.
7. `D:\RekitBundle\restore\report.html` lists anything left for you.

From a terminal instead: `.\Rekit.com --restore --bundle D:\RekitBundle`.

## 6. Sign back in, in this order

The report and checklist list this for your apps. Chrome, Edge, Discord and other Chromium-based apps lock
their saved sign-ins to the old Windows install (DPAPI), so no tool can carry those over. You sign in again.

1. **Bitwarden** desktop app, then the Bitwarden browser extension in each browser.
2. **Browser sync**: Chrome (Google account), Edge (Microsoft account). Firefox is already back if you used
   `--firefox`; otherwise sign in to Firefox sync.
3. **Steam** (have your phone for Steam Guard).
4. **Discord**.
5. Other launchers: Epic, Battle.net, EA app, Ubisoft Connect, GOG Galaxy, RuneLite/Jagex.

## If something goes wrong

- A step fails: fix the cause and press **Retry failed** (or `.\Rekit.com --restore --bundle D:\RekitBundle --retry-failed`).
- A Windows setting looks wrong: `.\Rekit.com --revert-settings --bundle D:\RekitBundle` undoes every
  setting Rekit changed.
- Logs: `D:\RekitBundle\logs\`.
