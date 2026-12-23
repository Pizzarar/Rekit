# Holds one file in Documents open while Rekit builds a bundle: the build must exit 3, --verify must fail, and
# everything else in the folder must still be in the bundle and in the restore plan. CI only.
param([Parameter(Mandatory)][string]$Rekit, [string]$Out = "ci-out", [string]$Bundle = "D:\RekitLocked")
$docs = [Environment]::GetFolderPath('MyDocuments')
$locked = Join-Path $docs 'rekit-ci-locked.pst'
Set-Content $locked 'mail'
$h = [IO.File]::Open($locked, 'Open', 'ReadWrite', 'None')
try {
  $build = & $Rekit --build --out $Bundle --quick --no-search --no-store --no-drivers --no-configs --no-installers --no-driver-export --no-nvidia 2>&1 | Out-String
  $buildCode = $LASTEXITCODE
  $verify = & $Rekit --verify --bundle $Bundle 2>&1 | Out-String
  $verifyCode = $LASTEXITCODE
  $plan = & $Rekit --restore --bundle $Bundle --dry-run 2>&1 | Out-String
} finally { $h.Dispose(); Remove-Item $locked -Force }
$checks = [ordered]@{
  "build exits 3 (got $buildCode)"   = $buildCode -eq 3
  "verify exits 1 (got $verifyCode)" = $verifyCode -eq 1 -and $verify -match 'Documents'
  'the other files were copied'      = Test-Path "$Bundle\userdata\Documents\rekit-ci-note.txt"
  'Documents is still restored'      = $plan -match 'Copy back Documents'
  'checklist lists Downloads or C:\Tools as not copied' = (Get-Content "$Bundle\checklist.md" -Raw) -match 'NOT in the bundle'
}
$md = @('## Locked file checks', '') + ($checks.GetEnumerator() | ForEach-Object { "- $(if ($_.Value) { 'pass' } else { '**FAIL**' }): $($_.Key)" })
$md += '', '```', $build, $verify, '```'
$md -join "`n" | Tee-Object (Join-Path $Out 'locked-checks.md')
Copy-Item "$Bundle\checklist.md" (Join-Path $Out 'locked-checklist.md')
if ($checks.Values -contains $false) { exit 1 }
exit 0
