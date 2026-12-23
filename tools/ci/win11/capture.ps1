# Test VM 1: make this Windows 11 look used, build a bundle on the bundle disk, verify it, shut down.
param([string]$Root)
$out = Join-Path $Root 'RekitVM\out'; $b = Join-Path $Root 'RekitBundle'; $rekit = Join-Path $Root 'RekitVM\app\Rekit.com'
"capture start $(Get-Date -Format o)"
for ($i = 0; $i -lt 60 -and -not (Get-Command winget -ErrorAction SilentlyContinue); $i++) { Start-Sleep 5 }
"winget as shipped: $(winget --version 2>&1)"
winget list --accept-source-agreements --disable-interactivity | Out-Null
"winget list exit 0x{0:X8}" -f $LASTEXITCODE
if ($LASTEXITCODE -ne 0) {
  [Net.ServicePointManager]::SecurityProtocol = 'Tls12'; $ProgressPreference = 'SilentlyContinue'
  Install-PackageProvider NuGet -Force | Out-Null
  Install-Module Microsoft.WinGet.Client -Force -Scope AllUsers; Repair-WinGetPackageManager -Latest -Force
  "winget repaired: $(winget --version 2>&1)"
}
# The winget a fresh Windows 11 ships with can't use the Store source (0x8A15005E); a PC in use has a newer one.
winget upgrade --id Microsoft.AppInstaller -e --source winget --silent --accept-package-agreements --accept-source-agreements --disable-interactivity | Out-Null
for ($i = 0; $i -lt 24; $i++) { Start-Sleep 5; $v = winget --version 2>$null; if ($LASTEXITCODE -eq 0 -and $v) { break } }
"winget after update: $v"
foreach ($x in '7zip.7zip', 'Notepad++.Notepad++', 'voidtools.Everything') {
  winget install --id $x -e --silent --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity | Out-Null
  "seed $x exit 0x{0:X8}" -f $LASTEXITCODE
}
winget install --id 9P7KNL5RWT25 -e --silent --source msstore --accept-package-agreements --accept-source-agreements --disable-interactivity | Out-Null   # Sysinternals Suite
"seed Store app exit 0x{0:X8}" -f $LASTEXITCODE
New-Item -ItemType Directory -Force C:\Tools\HelloPortable, C:\dev\game, "$env:USERPROFILE\.ssh" | Out-Null
Copy-Item "$env:WINDIR\System32\where.exe" C:\Tools\HelloPortable\hello.exe
Set-Content C:\Tools\HelloPortable\settings.ini 'marker=rekit-ci-portable'
Set-Content C:\dev\game\main.gd 'not in the bundle'
Set-Content "$env:USERPROFILE\.ssh\id_test" 'not a real key'
Set-Content (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'rekit-ci-note.txt') 'rekit-ci-userdata'
$p = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
Set-ItemProperty $p AppsUseLightTheme 0 -Type DWord; Set-ItemProperty $p SystemUsesLightTheme 0 -Type DWord
Set-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced HideFileExt 0 -Type DWord
& $rekit --build --out $b --portable C:\Tools 2>&1 | Out-File "$out\capture.txt" -Encoding utf8
"build exit $LASTEXITCODE"
& $rekit --verify --bundle $b 2>&1 | Out-File "$out\verify.txt" -Encoding utf8
"verify exit $LASTEXITCODE"
"capture end $(Get-Date -Format o)"
Stop-Computer -Force
