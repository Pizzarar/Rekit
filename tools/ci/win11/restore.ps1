# Test VM 2, a fresh Windows 11: start Rekit the way the bundle's autounattend.xml does, let it restart by itself
# and resume, then check the result. Runs at every sign-in. A flag that always says "reboot pending" is set at
# every start: Rekit must restart for it once, not forever.
param([string]$Root)
$out = Join-Path $Root 'RekitVM\out'; $b = Join-Path $Root 'RekitBundle'; $times = "$out\signins.txt"
Add-Content $times "sign-in $(Get-Date -Format o)"
$first = @(Get-Content $times).Count -eq 1
"--- sign-in $(@(Get-Content $times).Count), winget $(winget --version 2>&1)"
if ($first) {
  $flag = "Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' PendingFileRenameOperations ([string[]]@('\??\C:\RekitVM\gone.tmp', '')) -Type MultiString"
  Invoke-Expression $flag
  $enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($flag))
  Register-ScheduledTask -TaskName RekitVmFlag -Force -User SYSTEM -Trigger (New-ScheduledTaskTrigger -AtStartup) -Action (New-ScheduledTaskAction -Execute powershell.exe -Argument "-NoProfile -EncodedCommand $enc") | Out-Null
  $cmd = ([xml](Get-Content "$b\autounattend.xml" -Raw)).GetElementsByTagName('CommandLine')[0].InnerText
  "first sign-in command: $cmd"
  $exe, $rest = $cmd -split ' ', 2
  Start-Process $exe $rest -WindowStyle Hidden
}
$sw = [Diagnostics.Stopwatch]::StartNew(); $state = $null
while ($sw.Elapsed.TotalMinutes -lt 60) {
  Start-Sleep 15
  try { $state = Get-Content "$b\state.json" -Raw | ConvertFrom-Json } catch { }
  if ($state.finished) { break }
}
Start-Sleep 90   # a wrong extra restart (60 s warning) would hit here and show up as another sign-in
$flagSet = [bool](Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager').PendingFileRenameOperations
$p = Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize
$n = @(Get-Content $times).Count
& "$Root\RekitVM\check-manifest.ps1" -Bundle $b -Out $out
$rate = Get-Content "$out\manifest-checks.json" -Raw | ConvertFrom-Json
$checks = [ordered]@{
  'restore finished'                                       = [bool]$state.finished
  "restarted and resumed by itself, once ($n sign-ins)"    = $n -eq 2
  'reboot flag was still set at the end (loop test valid)' = $flagSet
  'resume task removed'                                    = -not (Get-ScheduledTask -TaskName 'Rekit Resume' -ErrorAction SilentlyContinue)
  'restore window still open'                              = [bool](Get-Process Rekit -ErrorAction SilentlyContinue)
  "automatic apps back: $($rate.back) of $($rate.automatic)" = $rate.back -eq $rate.automatic -and $rate.automatic -gt 3
  'Store app back'                                         = [bool](Get-AppxPackage *Sysinternals*)
  'portable app back'                                      = Test-Path C:\Tools\HelloPortable\settings.ini
  'Documents back'                                         = Test-Path (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'rekit-ci-note.txt')
  'dark mode back'                                         = $p.AppsUseLightTheme -eq 0
  'file extensions shown'                                  = (Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced).HideFileExt -eq 0
  'checklist warned about C:\dev and .ssh'                 = ((Get-Content "$b\checklist.md" -Raw) -match 'C:\\dev') -and ((Get-Content "$b\checklist.md" -Raw) -match '\.ssh')
}
$pass = @($checks.Values | Where-Object { $_ }).Count
(@("## Windows 11 VM: $pass of $($checks.Count) checks pass", "") + ($checks.GetEnumerator() | ForEach-Object { "- $(if ($_.Value) { 'pass' } else { '**FAIL**' }): $($_.Key)" })) -join "`n" | Set-Content "$out\vm-checks.md"
if ($pass -eq $checks.Count) { 'ok' | Set-Content "$out\ok.txt" }
Stop-Computer -Force
