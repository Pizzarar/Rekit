<#
.SYNOPSIS
  Unattended Rekit test in a Hyper-V Windows 11 VM: build, capture this PC, restore into a fresh VM, push results.

.DESCRIPTION
  Run once from an elevated PowerShell on a Windows 11 Pro PC with Hyper-V on (MediaPP). It:
    1. pulls Rekit from GitHub and builds Rekit.exe/Rekit.com,
    2. captures THIS PC into a bundle on its own virtual disk (bundle.vhdx),
    3. builds a clean Windows 11 disk straight from the ISO (no Setup screens, no "press any key"),
       with an answer file that signs in a local admin and starts Rekit from the bundle disk, the same
       first-sign-in command Rekit's own autounattend.xml uses,
    4. boots the VM and waits; Rekit restores, restarts when it needs to and carries on; a small watcher in the
       VM checks the result and shuts the VM down,
    5. reads the bundle disk back, writes summary.md, and pushes everything to the vm-results branch on GitHub.

  Nothing on this PC changes apart from files under -Work, the VM and its disks. The capture only reads.
  The first run builds os-base.vhdx from the ISO (about 10 minutes); later runs reuse it through a
  differencing disk, so every run starts from a never-booted Windows.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File C:\RekitTest\vm-loop.ps1
#>
[CmdletBinding()]
param(
    [string]$Branch = 'main',
    [string]$Repo = 'https://github.com/Pizzarar/Rekit.git',
    [string]$Work = 'C:\RekitTest',
    [string]$Iso,
    [string]$VmName = 'RekitTest',
    [int]$MemoryGB = 8,
    [int]$Cpu = 4,
    [int]$TimeoutMinutes = 240,
    [string[]]$CaptureArgs = @('--no-userdata'),
    [switch]$ReuseBundle,
    [switch]$NoPush,
    [switch]$PushPublic,
    [switch]$RebuildBase
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$results = Join-Path $Work "results\$stamp"
New-Item -ItemType Directory -Force $results, (Join-Path $results 'screens') | Out-Null
Start-Transcript -Path (Join-Path $results 'host.log') | Out-Null
$timer = [Diagnostics.Stopwatch]::StartNew()
$VmUser = 'rekit'
$VmPass = 'Rekit-VM-test-1'   # throwaway local account inside the test VM only
$env:REKIT_TEST_PASSWORD = 'rekit-vm-throwaway'

function Step($m) { Write-Host ("[{0:hh\:mm\:ss}] {1}" -f $timer.Elapsed, $m) -ForegroundColor Cyan }
function Need($cond, $msg) { if (-not $cond) { throw $msg } }
function Run($exe, [string[]]$a) { & $exe @a; if ($LASTEXITCODE -ne 0) { throw "$exe $($a -join ' ') exited $LASTEXITCODE" } }

# --- 0. Prerequisites --------------------------------------------------------------------------------------
Step 'Checking prerequisites'
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')
Need $admin 'Run this from an elevated PowerShell (right-click PowerShell > Run as administrator).'
Need (Get-Command New-VM -ErrorAction SilentlyContinue) 'Hyper-V PowerShell isn''t available. Turn on Hyper-V (Windows features) and restart.'
Need (Get-VMSwitch -Name 'Default Switch' -ErrorAction SilentlyContinue) 'Hyper-V''s "Default Switch" is missing.'

function Ensure-Tool($cmd, $wingetId) {
    if (Get-Command $cmd -ErrorAction SilentlyContinue) { return }
    Step "Installing $wingetId"
    winget install --id $wingetId --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity | Out-Null
    $env:PATH = [Environment]::GetEnvironmentVariable('PATH', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('PATH', 'User')
    Need (Get-Command $cmd -ErrorAction SilentlyContinue) "$cmd still isn't available after installing $wingetId."
}
Ensure-Tool git Git.Git
Ensure-Tool dotnet Microsoft.DotNet.SDK.10
if (-not $NoPush) {
    Ensure-Tool gh GitHub.cli
    gh auth status 2>$null | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Step 'Sign in to GitHub once so results can be pushed (a browser opens)'
        gh auth login --hostname github.com --git-protocol https --web
        Need ($LASTEXITCODE -eq 0) 'GitHub sign-in failed; run again, or pass -NoPush.'
    }
    gh auth setup-git | Out-Null
    # The results describe this PC: every installed app, folder paths, the Windows disk's serial number.
    $slug = $Repo -replace '^https://github\.com/', '' -replace '\.git$', ''
    $vis = gh api "repos/$slug" --jq .visibility 2>$null
    if ($vis -ne 'private' -and -not $PushPublic) {
        Write-Warning "$slug isn't private, so results stay on this PC. Pass -PushPublic to publish them anyway."
        $NoPush = $true
    }
}

if (-not $Iso) {
    $Iso = Get-ChildItem $Work -Filter *.iso -Recurse -ErrorAction SilentlyContinue | Where-Object Name -match 'win' |
        Sort-Object Length -Descending | Select-Object -First 1 -ExpandProperty FullName
}
$baseVhd = Join-Path $Work 'os-base.vhdx'
Need ($Iso -or ((Test-Path $baseVhd) -and -not $RebuildBase)) "No Windows 11 ISO found under $Work. Download it from https://www.microsoft.com/software-download/windows11 into $Work, or pass -Iso <path>."

# --- 1. Remove the last run's VM ----------------------------------------------------------------------------
if (Get-VM -Name $VmName -ErrorAction SilentlyContinue) {
    Step "Removing the previous $VmName VM"
    Stop-VM -Name $VmName -TurnOff -Force -ErrorAction SilentlyContinue
    Remove-VM -Name $VmName -Force
}
foreach ($v in 'os.vhdx', 'answer.iso') { Remove-Item (Join-Path $Work $v) -Force -ErrorAction SilentlyContinue }
Get-VHD -Path (Join-Path $Work 'bundle.vhdx') -ErrorAction SilentlyContinue | Where-Object Attached | ForEach-Object { Dismount-VHD $_.Path }

# --- 2. Build Rekit -----------------------------------------------------------------------------------------
$src = Join-Path $Work 'Rekit'
Step "Getting Rekit ($Branch)"
if (-not (Test-Path (Join-Path $src '.git'))) { Run git @('clone', $Repo, $src) }
Run git @('-C', $src, 'fetch', 'origin', $Branch)
Run git @('-C', $src, 'checkout', '-B', $Branch, "origin/$Branch")
Run git @('-C', $src, 'reset', '--hard', "origin/$Branch")
$sha = (git -C $src rev-parse --short HEAD).Trim()
Step "Building Rekit $sha"
$pub = Join-Path $Work 'publish'
Remove-Item $pub -Recurse -Force -ErrorAction SilentlyContinue
Run dotnet @('publish', (Join-Path $src 'src\Rekit.App'), '-c', 'Release', '-r', 'win-x64', '--self-contained', '-p:PublishSingleFile=true', '-o', $pub, '-nologo', '-v', 'q')
$rekit = Join-Path $pub 'Rekit.com'
Need (Test-Path $rekit) 'The build produced no Rekit.com.'
$ci = Join-Path $src 'tools\ci'

# --- 3. Capture this PC onto bundle.vhdx --------------------------------------------------------------------
$bundleVhd = Join-Path $Work 'bundle.vhdx'
function Mount-Bundle([switch]$ReadOnly) {
    $d = if ($ReadOnly) { Mount-VHD $bundleVhd -ReadOnly -Passthru } else { Mount-VHD $bundleVhd -Passthru }
    Start-Sleep 2
    $vol = $d | Get-Disk | Get-Partition | Get-Volume | Where-Object FileSystemLabel -eq 'REKITBUNDLE' | Select-Object -First 1
    if (-not $vol.DriveLetter) {
        $p = $d | Get-Disk | Get-Partition | Where-Object Type -eq 'Basic' | Select-Object -First 1
        $p | Add-PartitionAccessPath -AssignDriveLetter
        $vol = $p | Get-Volume
    }
    "$($vol.DriveLetter):\"
}
if ($ReuseBundle -and (Test-Path $bundleVhd)) {
    Step 'Reusing the existing bundle.vhdx (clearing its last restore)'
    $root = Mount-Bundle
    Remove-Item (Join-Path $root 'RekitBundle\restore'), (Join-Path $root 'RekitBundle\state.json'), (Join-Path $root 'RekitVM') -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $pub 'Rekit.*') (Join-Path $root 'RekitBundle') -Force
} else {
    Step 'Making bundle.vhdx'
    Remove-Item $bundleVhd -Force -ErrorAction SilentlyContinue
    New-VHD -Path $bundleVhd -SizeBytes 300GB -Dynamic | Out-Null
    $d = Mount-VHD $bundleVhd -Passthru | Get-Disk
    $d | Initialize-Disk -PartitionStyle GPT
    $p = $d | New-Partition -UseMaximumSize -AssignDriveLetter
    $p | Format-Volume -FileSystem NTFS -NewFileSystemLabel REKITBUNDLE -Confirm:$false | Out-Null
    $root = "$((Get-Partition -DiskNumber $d.Number -PartitionNumber $p.PartitionNumber).DriveLetter):\"
    $bundle = Join-Path $root 'RekitBundle'
    Step "Capturing this PC into $bundle ($($CaptureArgs -join ' '))"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    & $rekit --build --out $bundle @CaptureArgs 2>&1 | Tee-Object (Join-Path $results 'capture.txt')
    $code = $LASTEXITCODE
    "capture exit $code in $([math]::Round($sw.Elapsed.TotalMinutes, 1)) min" | Tee-Object (Join-Path $results 'capture-time.txt')
    Need ($code -in 0, 3) "Capture failed (exit $code); see capture.txt."   # 3 = built, but something couldn't be copied
    & $rekit --verify --bundle $bundle 2>&1 | Tee-Object (Join-Path $results 'verify.txt')
}
$bundle = Join-Path $root 'RekitBundle'
& (Join-Path $ci 'summary.ps1') -Bundle $bundle -Out $results -Title Capture | Out-Null
Copy-Item (Join-Path $bundle 'report.md'), (Join-Path $bundle 'checklist.md') $results -ErrorAction SilentlyContinue
# The VM's first sign-in runs exactly what the bundle's own autounattend.xml would.
$firstLogon = $null
$au = Join-Path $bundle 'autounattend.xml'
if (Test-Path $au) { $firstLogon = ([xml](Get-Content $au -Raw)).GetElementsByTagName('CommandLine') | Select-Object -First 1 -ExpandProperty '#text' }
if (-not $firstLogon) { $firstLogon = 'cmd /c for %d in (D E F G H I J K L M N O P Q R S T U V W X Y Z) do @if exist "%d:\RekitBundle\Rekit.exe" start "" "%d:\RekitBundle\Rekit.exe" --restore-ui --bundle "%d:\RekitBundle" --start' }
Copy-Item (Join-Path $ci 'check-manifest.ps1') (Join-Path $root 'RekitVM-check.ps1') -Force
Dismount-VHD $bundleVhd

# --- 4. Windows 11 base disk, straight from the ISO ---------------------------------------------------------
if ($RebuildBase -or -not (Test-Path $baseVhd)) {
    Step "Building os-base.vhdx from $Iso"
    Remove-Item $baseVhd -Force -ErrorAction SilentlyContinue
    $img = Mount-DiskImage -ImagePath $Iso -PassThru
    try {
        $isoRoot = "$(($img | Get-Volume).DriveLetter):\"
        $wim = @('sources\install.wim', 'sources\install.esd') | ForEach-Object { Join-Path $isoRoot $_ } | Where-Object { Test-Path $_ } | Select-Object -First 1
        Need $wim 'The ISO has no sources\install.wim or install.esd.'
        $images = Get-WindowsImage -ImagePath $wim
        $pick = $images | Where-Object ImageName -eq 'Windows 11 Pro' | Select-Object -First 1
        if (-not $pick) { $pick = $images | Where-Object ImageName -match 'Pro$' | Select-Object -First 1 }
        if (-not $pick) { $pick = $images | Select-Object -First 1 }
        Step "Applying $($pick.ImageName) (index $($pick.ImageIndex))"
        New-VHD -Path $baseVhd -SizeBytes 160GB -Dynamic | Out-Null
        $d = Mount-VHD $baseVhd -Passthru | Get-Disk
        $d | Initialize-Disk -PartitionStyle GPT
        $efi = $d | New-Partition -Size 300MB -GptType '{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}'
        $efi | Format-Volume -FileSystem FAT32 -NewFileSystemLabel System -Confirm:$false | Out-Null
        $d | New-Partition -Size 16MB -GptType '{e3c9e316-0b5c-4db8-817d-f92df00215ae}' | Out-Null
        $win = $d | New-Partition -UseMaximumSize
        $win | Format-Volume -FileSystem NTFS -NewFileSystemLabel Windows -Confirm:$false | Out-Null
        $efi | Add-PartitionAccessPath -AssignDriveLetter
        $win | Add-PartitionAccessPath -AssignDriveLetter
        $s = (Get-Partition -DiskNumber $d.Number -PartitionNumber $efi.PartitionNumber).DriveLetter
        $w = (Get-Partition -DiskNumber $d.Number -PartitionNumber $win.PartitionNumber).DriveLetter
        Run dism.exe @('/Apply-Image', "/ImageFile:$wim", "/Index:$($pick.ImageIndex)", "/ApplyDir:${w}:\")
        Run "$w`:\Windows\System32\bcdboot.exe" @("${w}:\Windows", '/s', "${s}:", '/f', 'UEFI')
        $efi | Remove-PartitionAccessPath -AccessPath "${s}:\"
    } finally {
        Dismount-VHD $baseVhd -ErrorAction SilentlyContinue
        Dismount-DiskImage -ImagePath $Iso | Out-Null
    }
    Set-ItemProperty $baseVhd -Name IsReadOnly -Value $true
}

# --- 5. This run's OS disk: a differencing child with the answer file and the watcher -----------------------
Step 'Preparing the VM disk'
$osVhd = Join-Path $Work 'os.vhdx'
New-VHD -Path $osVhd -ParentPath $baseVhd -Differencing | Out-Null
$d = Mount-VHD $osVhd -Passthru | Get-Disk
Start-Sleep 2
$winPart = $d | Get-Partition | Where-Object { $_.Type -eq 'Basic' } | Sort-Object Size -Descending | Select-Object -First 1
if (-not $winPart.DriveLetter) { $winPart | Add-PartitionAccessPath -AssignDriveLetter; $winPart = Get-Partition -DiskNumber $d.Number -PartitionNumber $winPart.PartitionNumber }
$w = "$($winPart.DriveLetter):"

$watcher = @'
# Runs in the test VM at every sign-in: waits for Rekit's restore to finish, checks it, and shuts the VM down.
$ErrorActionPreference = 'Continue'
$root = (Get-PSDrive -PSProvider FileSystem | Where-Object { Test-Path "$($_.Root)RekitBundle\manifest.json" } | Select-Object -First 1).Root
if (-not $root) { 'no bundle drive' | Out-File C:\RekitVM\error.txt; exit 1 }
$b = Join-Path $root 'RekitBundle'
$out = Join-Path $root 'RekitVM'
New-Item -ItemType Directory -Force $out | Out-Null
$times = Join-Path $out 'times.txt'
if (-not (Test-Path $times)) { "first sign-in $(Get-Date -Format o)" | Out-File $times }
"sign-in $(Get-Date -Format o)" | Add-Content $times
$start = [datetime]::Parse(((Get-Content $times)[0] -split ' ', 3)[2])
$fallback = $false
while ($true) {
    Start-Sleep 30
    $state = $null
    try { $state = Get-Content (Join-Path $b 'state.json') -Raw -ErrorAction Stop | ConvertFrom-Json } catch {}
    $running = @(Get-Process Rekit -ErrorAction SilentlyContinue).Count -gt 0
    $mins = ((Get-Date) - $start).TotalMinutes
    if ($state -and $state.finished) { break }   # the restore window stays open when it's done
    if (-not $running -and -not $fallback -and $mins -gt 20 -and -not ($state -and ($state.steps | Where-Object { $_.status -eq 'Running' }))) {
        # Rekit isn't running and hasn't finished: note it, then run the command-line restore once.
        "fallback CLI restore at $(Get-Date -Format o) (window not running, state finished=$($state.finished))" | Add-Content $times
        $fallback = $true
        & (Join-Path $b 'Rekit.com') --restore --bundle $b --auto-restart *>> (Join-Path $out 'fallback-restore.txt')
        continue
    }
    if ($mins -gt __TIMEOUT__) { "timed out after $([int]$mins) min" | Add-Content $times; break }
}
"finished $(Get-Date -Format o) after $([math]::Round(((Get-Date) - $start).TotalMinutes, 1)) min" | Add-Content $times
Start-Sleep 20
& (Join-Path $root 'RekitVM-check.ps1') -Bundle $b -Out $out *> (Join-Path $out 'check.txt')
winget export -o (Join-Path $out 'winget-after.json') --accept-source-agreements --disable-interactivity *> $null
Get-ScheduledTask | Where-Object TaskName -like 'Rekit*' | Select-Object TaskName, State | Out-File (Join-Path $out 'tasks.txt')
Copy-Item "$env:LOCALAPPDATA\Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalState\DiagOutputDir" (Join-Path $out 'winget-logs') -Recurse -ErrorAction SilentlyContinue
"done" | Out-File (Join-Path $out 'done.txt')
Stop-Computer -Force
'@
New-Item -ItemType Directory -Force "$w\RekitVM" | Out-Null
Set-Content "$w\RekitVM\watcher.ps1" ($watcher -replace '__TIMEOUT__', ($TimeoutMinutes - 10))

$fl = [Security.SecurityElement]::Escape($firstLogon)
$unattend = @"
<?xml version="1.0" encoding="utf-8"?>
<unattend xmlns="urn:schemas-microsoft-com:unattend" xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State">
  <settings pass="specialize">
    <component name="Microsoft-Windows-Shell-Setup" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS">
      <ComputerName>REKIT-VM</ComputerName>
    </component>
    <component name="Microsoft-Windows-Deployment" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS">
      <RunSynchronous>
        <RunSynchronousCommand wcm:action="add"><Order>1</Order><Description>Test VM only: no UAC prompts, so Rekit's own elevation goes through unattended</Description><Path>reg add HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System /v ConsentPromptBehaviorAdmin /t REG_DWORD /d 0 /f</Path></RunSynchronousCommand>
        <RunSynchronousCommand wcm:action="add"><Order>2</Order><Path>reg add HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE /v BypassNRO /t REG_DWORD /d 1 /f</Path></RunSynchronousCommand>
      </RunSynchronous>
    </component>
  </settings>
  <settings pass="oobeSystem">
    <component name="Microsoft-Windows-International-Core" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS">
      <InputLocale>en-US</InputLocale><SystemLocale>en-US</SystemLocale><UILanguage>en-US</UILanguage><UserLocale>en-US</UserLocale>
    </component>
    <component name="Microsoft-Windows-Shell-Setup" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS">
      <OOBE>
        <HideEULAPage>true</HideEULAPage>
        <HideOEMRegistrationScreen>true</HideOEMRegistrationScreen>
        <HideOnlineAccountScreens>true</HideOnlineAccountScreens>
        <HideWirelessSetupInOOBE>true</HideWirelessSetupInOOBE>
        <HideLocalAccountScreen>true</HideLocalAccountScreen>
        <ProtectYourPC>3</ProtectYourPC>
      </OOBE>
      <UserAccounts>
        <LocalAccounts>
          <LocalAccount wcm:action="add"><Name>$VmUser</Name><Group>Administrators</Group><Password><Value>$VmPass</Value><PlainText>true</PlainText></Password></LocalAccount>
        </LocalAccounts>
      </UserAccounts>
      <AutoLogon><Enabled>true</Enabled><Username>$VmUser</Username><LogonCount>50</LogonCount><Password><Value>$VmPass</Value><PlainText>true</PlainText></Password></AutoLogon>
      <TimeZone>Eastern Standard Time</TimeZone>
      <FirstLogonCommands>
        <SynchronousCommand wcm:action="add"><Order>1</Order><Description>Test VM: watcher at every sign-in</Description><CommandLine>powershell -NoProfile -ExecutionPolicy Bypass -Command "Register-ScheduledTask -TaskName RekitVmWatcher -Force -Trigger (New-ScheduledTaskTrigger -AtLogOn -User $VmUser) -Action (New-ScheduledTaskAction -Execute powershell.exe -Argument '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File C:\RekitVM\watcher.ps1') -Principal (New-ScheduledTaskPrincipal -UserId $VmUser -LogonType Interactive -RunLevel Highest) -Settings (New-ScheduledTaskSettingsSet -ExecutionTimeLimit 0 -AllowStartIfOnBatteries); Start-ScheduledTask -TaskName RekitVmWatcher"</CommandLine></SynchronousCommand>
        <SynchronousCommand wcm:action="add"><Order>2</Order><Description>Start the Rekit restore (same command as the bundle's autounattend.xml)</Description><CommandLine>$fl</CommandLine></SynchronousCommand>
      </FirstLogonCommands>
    </component>
  </settings>
</unattend>
"@
New-Item -ItemType Directory -Force "$w\Windows\Panther" | Out-Null
Set-Content "$w\Windows\Panther\unattend.xml" $unattend -Encoding UTF8
Copy-Item "$w\Windows\Panther\unattend.xml" (Join-Path $results 'unattend.xml')
Dismount-VHD $osVhd

# --- 6. The VM ----------------------------------------------------------------------------------------------
Step "Creating VM $VmName"
$vm = New-VM -Name $VmName -Generation 2 -MemoryStartupBytes ($MemoryGB * 1GB) -VHDPath $osVhd -SwitchName 'Default Switch' -Path (Join-Path $Work 'vm')
Set-VM -VM $vm -ProcessorCount $Cpu -StaticMemory -AutomaticCheckpointsEnabled $false -CheckpointType Disabled
Set-VMFirmware -VM $vm -EnableSecureBoot On -SecureBootTemplate MicrosoftWindows -FirstBootDevice (Get-VMHardDiskDrive -VM $vm)
Set-VMKeyProtector -VM $vm -NewLocalKeyProtector
Enable-VMTPM -VM $vm
Enable-VMIntegrationService -VM $vm -Name 'Guest Service Interface'
Add-VMHardDiskDrive -VM $vm -Path $bundleVhd

function Save-Screen($file) {
    try {
        $ns = 'root\virtualization\v2'
        $svc = Get-CimInstance -Namespace $ns -ClassName Msvm_VirtualSystemManagementService
        $cs = Get-CimInstance -Namespace $ns -ClassName Msvm_ComputerSystem -Filter "ElementName='$VmName'"
        $set = Get-CimAssociatedInstance $cs -ResultClassName Msvm_VirtualSystemSettingData | Where-Object VirtualSystemType -eq 'Microsoft:Hyper-V:System:Realized'
        $wpx = 1024; $hpx = 768
        $r = Invoke-CimMethod $svc -MethodName GetVirtualSystemThumbnailImage -Arguments @{ TargetSystem = $set; WidthPixels = [uint16]$wpx; HeightPixels = [uint16]$hpx }
        if (-not $r.ImageData) { return }
        Add-Type -AssemblyName System.Drawing
        $bmp = New-Object System.Drawing.Bitmap $wpx, $hpx, ([System.Drawing.Imaging.PixelFormat]::Format16bppRgb565)
        $data = $bmp.LockBits((New-Object System.Drawing.Rectangle 0, 0, $wpx, $hpx), 'WriteOnly', $bmp.PixelFormat)
        [Runtime.InteropServices.Marshal]::Copy([byte[]]$r.ImageData, 0, $data.Scan0, [math]::Min($r.ImageData.Length, $data.Stride * $hpx))
        $bmp.UnlockBits($data)
        $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
    } catch { Write-Host "screenshot failed: $($_.Exception.Message)" }
}

Step "Starting the VM; waiting up to $TimeoutMinutes min for the restore (screenshot every 5 min)"
Start-VM -VM $vm
$vmTimer = [Diagnostics.Stopwatch]::StartNew()
$n = 0
while ((Get-VM -Name $VmName).State -ne 'Off') {
    if ($vmTimer.Elapsed.TotalMinutes -ge $n * 5) { Save-Screen (Join-Path $results ('screens\{0:000}-{1}min.png' -f $n, [int]$vmTimer.Elapsed.TotalMinutes)); $n++ }
    if ($vmTimer.Elapsed.TotalMinutes -gt $TimeoutMinutes) {
        Step 'Timed out; turning the VM off'
        Save-Screen (Join-Path $results 'screens\timeout.png')
        Stop-VM -Name $VmName -TurnOff -Force
        break
    }
    Start-Sleep 20
}
$vmMinutes = [math]::Round($vmTimer.Elapsed.TotalMinutes, 1)
Step "VM is off after $vmMinutes min"

# --- 7. Read the results back -------------------------------------------------------------------------------
$root = Mount-Bundle -ReadOnly
$bundle = Join-Path $root 'RekitBundle'
Copy-Item (Join-Path $root 'RekitVM') (Join-Path $results 'vm') -Recurse -ErrorAction SilentlyContinue
Copy-Item (Join-Path $bundle 'restore') (Join-Path $results 'restore') -Recurse -ErrorAction SilentlyContinue
Copy-Item (Join-Path $bundle 'logs') (Join-Path $results 'logs') -Recurse -ErrorAction SilentlyContinue
Copy-Item (Join-Path $bundle 'state.json') $results -ErrorAction SilentlyContinue
Dismount-VHD $bundleVhd

$cap = Get-Content (Join-Path $results 'stats-capture.json') -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json
$state = Get-Content (Join-Path $results 'state.json') -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json
$counts = if ($state) { ($state.steps | Group-Object status | ForEach-Object { "$($_.Name) $($_.Count)" }) -join ', ' } else { 'no state.json' }
$summary = @(
    "# Rekit VM run $stamp",
    "",
    "- Rekit: $Branch @ $sha",
    "- Capture: $(if ($cap) { "$($cap.total) apps, automatic $($cap.rate)% (A $($cap.A), B $($cap.B), C $($cap.C), D $($cap.D), E $($cap.E))" } else { 'reused bundle' })",
    "- VM: $vmMinutes min from power-on to shut-down; restore finished: $(if ($state) { $state.finished } else { 'unknown' })",
    "- Steps: $counts",
    "- Times: $((Get-Content (Join-Path $results 'vm\times.txt') -ErrorAction SilentlyContinue) -join ' | ')",
    "",
    ((Get-Content (Join-Path $results 'vm\manifest-checks.md') -Raw -ErrorAction SilentlyContinue) + ''),
    "",
    "Failed and needs-you steps:",
    ""
)
if ($state) { $summary += $state.steps | Where-Object { $_.status -in 'Failed', 'NeedsUser', 'Deferred' } | ForEach-Object { "- [$($_.status)] $($_.id): $($_.message)" } }
$summary -join "`n" | Set-Content (Join-Path $results 'summary.md')
Get-Content (Join-Path $results 'summary.md')

# --- 8. Push to the vm-results branch -----------------------------------------------------------------------
Stop-Transcript | Out-Null
if ($NoPush) { Write-Host "Results: $results"; return }
Step 'Pushing results to the vm-results branch'
$rg = Join-Path $Work 'results-git'
if (-not (Test-Path (Join-Path $rg '.git'))) { Run git @('clone', '--no-checkout', '--filter=blob:none', $Repo, $rg) }
git -C $rg fetch origin vm-results 2>$null
if ($LASTEXITCODE -eq 0) { Run git @('-C', $rg, 'checkout', '-B', 'vm-results', 'origin/vm-results') }
else { Run git @('-C', $rg, 'checkout', '--orphan', 'vm-results'); git -C $rg rm -rf --quiet . 2>$null }
$dest = Join-Path $rg "runs\$stamp"
Copy-Item $results $dest -Recurse
Get-ChildItem $dest -Recurse -File | Where-Object Length -gt 20MB | Remove-Item -Force
Remove-Item (Join-Path $rg 'latest') -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item $dest (Join-Path $rg 'latest') -Recurse
Run git @('-C', $rg, 'add', '-A')
Run git @('-C', $rg, '-c', 'user.name=rekit-vm', '-c', 'user.email=rekit-vm@users.noreply.github.com', 'commit', '-q', '-m', "VM run $stamp ($Branch $sha)")
Run git @('-C', $rg, 'push', '-q', 'origin', 'vm-results')
Write-Host "Done. Results: $results and the vm-results branch on GitHub." -ForegroundColor Green
