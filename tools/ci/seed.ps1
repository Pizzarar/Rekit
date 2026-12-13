# Makes the capture runner look like a used PC: extra apps, a portable folder, configs and changed settings.
# The marker values are checked by check-restore.ps1 on a fresh runner. CI only.
param([string]$Out = "ci-out")
$ErrorActionPreference = 'Continue'
New-Item -ItemType Directory -Force $Out | Out-Null
$ids = Get-Content (Join-Path $PSScriptRoot 'apps.txt') | Where-Object { $_ -and -not $_.StartsWith('#') }
$log = Join-Path $Out 'seed.log'
foreach ($id in $ids) {
  $t = [Diagnostics.Stopwatch]::StartNew()
  winget install --id $id --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity --source winget *>> $log
  "{0,-34} exit 0x{1:X8}  {2:n0}s" -f $id, $LASTEXITCODE, $t.Elapsed.TotalSeconds | Tee-Object -FilePath (Join-Path $Out 'seed-installs.txt') -Append
}

# An app winget has never heard of: must land in Tier D with a checklist line.
$k = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RekitCiWidget'
New-Item -Force $k | Out-Null
New-ItemProperty -Force $k -Name DisplayName -Value 'Contoso Widget Studio' | Out-Null
New-ItemProperty -Force $k -Name Publisher -Value 'Contoso Ltd' | Out-Null
New-ItemProperty -Force $k -Name DisplayVersion -Value '3.2.1' | Out-Null
New-ItemProperty -Force $k -Name URLInfoAbout -Value 'https://example.com/widget' | Out-Null
New-ItemProperty -Force $k -Name UninstallString -Value 'C:\Program Files\Contoso\Widget\uninstall.exe' | Out-Null

# Portable app folder (Tier E).
New-Item -ItemType Directory -Force 'C:\Tools\HelloPortable' | Out-Null
Copy-Item "$env:WINDIR\System32\where.exe" 'C:\Tools\HelloPortable\hello.exe' -Force
Set-Content 'C:\Tools\HelloPortable\settings.ini' "marker=rekit-ci-portable"

# Configs from the starter recipes (Git, PowerShell profile).
Add-Content "$env:USERPROFILE\.gitconfig" "`n[rekitci]`n`tmarker = rekit-ci-gitconfig"
$prof = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'PowerShell\Microsoft.PowerShell_profile.ps1'
New-Item -ItemType Directory -Force (Split-Path $prof) | Out-Null
Add-Content $prof '# rekit-ci-profile'

# Windows settings that differ from a fresh install.
$p = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
New-Item -Force $p -ErrorAction SilentlyContinue | Out-Null
Set-ItemProperty $p AppsUseLightTheme 0 -Type DWord
Set-ItemProperty $p SystemUsesLightTheme 0 -Type DWord
$a = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
Set-ItemProperty $a HideFileExt 0 -Type DWord
Set-ItemProperty $a Hidden 1 -Type DWord
Set-ItemProperty 'HKCU:\Control Panel\Mouse' MouseSpeed '0'
Set-ItemProperty 'HKCU:\Control Panel\Mouse' MouseThreshold1 '0'
Set-ItemProperty 'HKCU:\Control Panel\Mouse' MouseThreshold2 '0'
"seeded" | Out-File (Join-Path $Out 'seeded.txt')
