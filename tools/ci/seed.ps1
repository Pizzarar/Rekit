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

# Cleanup view: a big disk image in Documents (copied folder, so Rekit should leave it out of the bundle),
# a small note next to it (must be copied), a leftover AppData folder from an app that isn't installed,
# and Explorer history saying WinMerge was last opened in January 2024 (so it starts unticked).
$docs = [Environment]::GetFolderPath('MyDocuments')
fsutil file createnew (Join-Path $docs 'rekit-ci-disk.iso') 629145600 | Out-Null
Set-Content (Join-Path $docs 'rekit-ci-note.txt') 'rekit-ci-userdata'
$old = Join-Path $env:LOCALAPPDATA 'ContosoOldTool'
New-Item -ItemType Directory -Force $old | Out-Null
fsutil file createnew (Join-Path $old 'cache.bin') 1181116006 | Out-Null
function Rot13([string]$s) {
  -join ($s.ToCharArray() | ForEach-Object {
    $c = [int]$_
    if ($c -ge 65 -and $c -le 90) { [char](65 + ($c - 65 + 13) % 26) }
    elseif ($c -ge 97 -and $c -le 122) { [char](97 + ($c - 97 + 13) % 26) }
    else { $_ } })
}
$ua = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count'
New-Item -Force $ua -ErrorAction SilentlyContinue | Out-Null
$rec = New-Object byte[] 72
[BitConverter]::GetBytes([DateTime]::new(2024, 1, 15, 12, 0, 0, [DateTimeKind]::Utc).ToFileTimeUtc()).CopyTo($rec, 60)
# winget may install WinMerge per user (AppData\Local\Programs) or for everyone (Program Files); Explorer writes
# the path with a known-folder id in front, so do the same for wherever it landed.
$exe = Get-ChildItem "$env:LOCALAPPDATA\Programs", $env:ProgramFiles, ${env:ProgramFiles(x86)} -Filter WinMergeU.exe -Recurse -Depth 3 -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
$name = if (-not $exe) { '{6D809377-6AF0-444B-8957-A3773F02200E}\WinMerge\WinMergeU.exe' }
  elseif ($exe.StartsWith("$env:LOCALAPPDATA\", 'OrdinalIgnoreCase')) { '{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}' + $exe.Substring($env:LOCALAPPDATA.Length) }
  elseif ($exe.StartsWith("$env:ProgramFiles\", 'OrdinalIgnoreCase')) { '{6D809377-6AF0-444B-8957-A3773F02200E}' + $exe.Substring($env:ProgramFiles.Length) }
  else { $exe }
"UserAssist record for $exe as $name" | Out-File (Join-Path $Out 'seeded.txt') -Append
New-ItemProperty -Force $ua -Name (Rot13 $name) -PropertyType Binary -Value $rec | Out-Null
"cleanup seeded" | Out-File (Join-Path $Out 'seeded.txt') -Append
