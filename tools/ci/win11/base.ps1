# First sign-in of the test VM's base image: run whatever phase the attached bundle disk asks for at every later
# sign-in, then shut down. The image is reused untouched for the capture VM and the restore VM.
powercfg /h off                     # a full shutdown, so Linux can mount the bundle disk afterwards
powercfg /change monitor-timeout-ac 0
powercfg /change standby-timeout-ac 0
New-Item -ItemType Directory -Force C:\RekitVM | Out-Null
Set-Content C:\RekitVM\agent.ps1 @'
for ($i = 0; $i -lt 60; $i++) {
  $d = Get-PSDrive -PSProvider FileSystem | Where-Object { Test-Path "$($_.Root)RekitVM\phase.ps1" } | Select-Object -First 1
  if ($d) { Set-Location C:\; & "$($d.Root)RekitVM\phase.ps1" -Root $d.Root *>> "$($d.Root)RekitVM\out\phase.log"; break }
  Start-Sleep 5
}
'@
$a = New-ScheduledTaskAction -Execute powershell.exe -Argument '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File C:\RekitVM\agent.ps1'
$p = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Highest
$s = New-ScheduledTaskSettingsSet -ExecutionTimeLimit 0 -AllowStartIfOnBatteries
Register-ScheduledTask -TaskName RekitVmAgent -Force -Trigger (New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME) -Action $a -Principal $p -Settings $s
Start-Sleep 60
shutdown /s /t 5 /f
