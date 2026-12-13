# After a restore on a fresh machine: did the seeded apps, configs, portable folder and settings come back? CI and VM loop.
param([Parameter(Mandatory)][string]$Bundle, [string]$Out = "ci-out", [switch]$SkipSeeded)
New-Item -ItemType Directory -Force $Out | Out-Null
$results = [System.Collections.Generic.List[object]]::new()
function Check($name, [scriptblock]$test) {
  $ok = $false; $detail = ''
  try { $r = & $test; $ok = [bool]$r; $detail = "$r" } catch { $detail = $_.Exception.Message }
  $results.Add([pscustomobject]@{ Check = $name; Pass = $ok; Detail = ($detail -replace '\s+', ' ').Trim() })
}
function Installed($id) {
  $o = winget list --id $id --exact --accept-source-agreements --disable-interactivity 2>&1 | Out-String
  ($LASTEXITCODE -eq 0) -and ($o -match [regex]::Escape($id))
}
$ids = @('Valve.Steam', 'Bitwarden.Bitwarden')
# WinMerge is seeded as last opened in 2024, so the cleanup view leaves it out and it must not come back.
if (-not $SkipSeeded) { $ids += Get-Content (Join-Path $PSScriptRoot 'apps.txt') | Where-Object { $_ -and -not $_.StartsWith('#') -and $_ -ne 'WinMerge.WinMerge' } }
foreach ($id in $ids) { Check "installed $id" { Installed $id } }
if (-not $SkipSeeded) {
  Check 'portable folder back' { (Get-Content 'C:\Tools\HelloPortable\settings.ini' -ErrorAction Stop) -match 'rekit-ci-portable' }
  Check 'git config back' { (Get-Content "$env:USERPROFILE\.gitconfig" -Raw -ErrorAction Stop) -match 'rekit-ci-gitconfig' }
  $docs = [Environment]::GetFolderPath('MyDocuments')
  Check 'Documents note back' { (Get-Content (Join-Path $docs 'rekit-ci-note.txt') -ErrorAction Stop) -match 'rekit-ci-userdata' }
  Check 'big disk image left behind' { -not (Test-Path (Join-Path $docs 'rekit-ci-disk.iso')) }
  Check 'unused WinMerge not reinstalled' { -not (Installed 'WinMerge.WinMerge') }
  Check 'PowerShell profile back' { (Get-Content (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'PowerShell\Microsoft.PowerShell_profile.ps1') -Raw -ErrorAction Stop) -match 'rekit-ci-profile' }
}
$p = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
Check 'dark mode (apps)' { (Get-ItemProperty $p -ErrorAction Stop).AppsUseLightTheme -eq 0 }
Check 'dark mode (system)' { (Get-ItemProperty $p -ErrorAction Stop).SystemUsesLightTheme -eq 0 }
$a = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
Check 'file extensions shown' { (Get-ItemProperty $a -ErrorAction Stop).HideFileExt -eq 0 }
Check 'hidden files shown' { (Get-ItemProperty $a -ErrorAction Stop).Hidden -eq 1 }
Check 'mouse acceleration off' { (Get-ItemProperty 'HKCU:\Control Panel\Mouse').MouseSpeed -eq '0' }
Check 'restore report written' { Test-Path (Join-Path $Bundle 'restore\report.html') }
Check 'change log written' { Test-Path (Join-Path $Bundle 'restore\changes.json') }
Check 'Contoso Widget Studio on the leftover list' { (Get-Content (Join-Path $Bundle 'restore\report.md') -Raw -ErrorAction Stop) -match 'Contoso Widget Studio' }

$pass = @($results | Where-Object Pass).Count
$md = @("## Restore checks: $pass of $($results.Count) pass", "", "| Check | Result | Detail |", "| --- | --- | --- |")
$md += $results | ForEach-Object { "| $($_.Check) | $(if ($_.Pass) { 'pass' } else { '**FAIL**' }) | $($_.Detail.Substring(0, [math]::Min(120, $_.Detail.Length))) |" }
$text = $md -join "`n"
Set-Content (Join-Path $Out 'restore-checks.md') $text
if ($env:GITHUB_STEP_SUMMARY) { Add-Content $env:GITHUB_STEP_SUMMARY $text }
$text
# exit 0 on success: the last winget call (WinMerge must be missing) leaves a non-zero $LASTEXITCODE behind.
if ($pass -ne $results.Count) { exit 1 }
exit 0
