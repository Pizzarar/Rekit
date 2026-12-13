# Makes sure winget is on PATH (GitHub's Windows Server images may not ship it). CI only.
$ErrorActionPreference = 'Stop'
function Show { try { $v = & winget --version 2>$null; if ($LASTEXITCODE -eq 0) { "winget $v"; return $true } } catch {} ; return $false }
if (Show) { exit 0 }
Write-Host "winget not found; installing it with Microsoft.WinGet.Client"
Install-PackageProvider -Name NuGet -MinimumVersion 2.8.5.201 -Force | Out-Null
Set-PSRepository -Name PSGallery -InstallationPolicy Trusted
Install-Module Microsoft.WinGet.Client -Force -Repository PSGallery -Scope AllUsers
Import-Module Microsoft.WinGet.Client
Repair-WinGetPackageManager -AllUsers -Force -Latest
$cands = @("$env:LOCALAPPDATA\Microsoft\WindowsApps") + (Get-ChildItem "$env:ProgramFiles\WindowsApps" -Directory -Filter 'Microsoft.DesktopAppInstaller_*x64*' -ErrorAction SilentlyContinue | Sort-Object Name -Descending | ForEach-Object FullName)
foreach ($d in $cands) {
  if (Test-Path (Join-Path $d 'winget.exe')) {
    $env:PATH = "$d;$env:PATH"
    if ($env:GITHUB_PATH) { Add-Content $env:GITHUB_PATH $d }
    if (Show) { exit 0 }
  }
}
throw "winget still isn't available"
