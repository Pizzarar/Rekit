# After a restore: which of the bundle's apps are installed now? Writes manifest-checks.md with the restored rate.
# Used by the CI restore job and the Hyper-V VM loop.
param([Parameter(Mandatory)][string]$Bundle, [string]$Out = "ci-out")
New-Item -ItemType Directory -Force $Out | Out-Null
$m = Get-Content (Join-Path $Bundle 'manifest.json') -Raw | ConvertFrom-Json
$exp = Join-Path $env:TEMP "rekit-after-$PID.json"
winget export -o $exp --include-versions --accept-source-agreements --disable-interactivity *> $null
$have = @{}
if (Test-Path $exp) {
  foreach ($s in (Get-Content $exp -Raw | ConvertFrom-Json).Sources) { foreach ($p in $s.Packages) { $have[$p.PackageIdentifier] = $true } }
}
$names = @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | ForEach-Object DisplayName | Where-Object { $_ })
$rows = foreach ($a in @($m.apps)) {
  $ok = switch ($a.tier) {
    { $_ -in 'A', 'B' } { [bool]$have[$a.id] -or [bool]($names | Where-Object { $_ -like "$($a.name.TrimEnd('…'))*" }) }
    'E' { $a.path -and (Test-Path $a.path) }
    'C' { [bool]($names | Where-Object { $_ -like "$($a.name)*" }) }
    default { $null }
  }
  [pscustomobject]@{ Tier = $a.tier; Name = $a.name; Id = $a.id; Back = $ok }
}
$auto = @($rows | Where-Object { $_.Tier -ne 'D' })
$back = @($auto | Where-Object Back)
$rate = if ($auto.Count) { [math]::Round(100.0 * $back.Count / $auto.Count, 1) } else { 0 }
$all = if ($rows.Count) { [math]::Round(100.0 * $back.Count / @($rows).Count, 1) } else { 0 }
$md = @("## Apps back after restore: $($back.Count) of $($auto.Count) automatic apps ($rate%); $all% of all $(@($rows).Count) apps", "", "Not back:", "")
$md += $auto | Where-Object { -not $_.Back } | Sort-Object Tier, Name | ForEach-Object { "- [$($_.Tier)] $($_.Name) ($($_.Id))" }
$text = $md -join "`n"
Set-Content (Join-Path $Out 'manifest-checks.md') $text
@{ automatic = $auto.Count; back = $back.Count; rate = $rate; ofAll = $all } | ConvertTo-Json | Set-Content (Join-Path $Out 'manifest-checks.json')
if ($env:GITHUB_STEP_SUMMARY) { Add-Content $env:GITHUB_STEP_SUMMARY $text }
$text | Select-Object -First 1
