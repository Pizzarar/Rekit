# After a capture of the seeded runner: did the cleanup view untick the unused app, leave the big disk image
# out of the bundle (but keep the note next to it) and flag the leftover AppData folder? CI only.
param([Parameter(Mandatory)][string]$Bundle, [string]$Out = "ci-out")
New-Item -ItemType Directory -Force $Out | Out-Null
$results = [System.Collections.Generic.List[object]]::new()
function Check($name, [scriptblock]$test) {
  $ok = $false; $detail = ''
  try { $r = & $test; $ok = [bool]$r; $detail = "$r" } catch { $detail = $_.Exception.Message }
  $results.Add([pscustomobject]@{ Check = $name; Pass = $ok; Detail = ($detail -replace '\s+', ' ').Trim() })
}
$m = Get-Content (Join-Path $Bundle 'manifest.json') -Raw | ConvertFrom-Json
$report = Get-Content (Join-Path $Bundle 'report.md') -Raw
Check 'WinMerge left out as not opened lately' { $w = @($m.excluded) | Where-Object { $_.name -like 'WinMerge*' }; $w -and ($w.reason -like 'Not opened since*') }
Check 'WinMerge not in the install list' { -not (@($m.apps) | Where-Object { $_.name -like 'WinMerge*' }) }
Check 'disk image on the skip list' { @($m.skipPaths) -match 'rekit-ci-disk\.iso' }
Check 'disk image not in the bundle' { -not (Get-ChildItem (Join-Path $Bundle 'userdata') -Recurse -Filter 'rekit-ci-disk.iso' -ErrorAction SilentlyContinue) }
Check 'note next to it copied' { Get-ChildItem (Join-Path $Bundle 'userdata') -Recurse -Filter 'rekit-ci-note.txt' -ErrorAction Stop }
Check 'report has the cleanup section' { $report -match '## Cleanup' }
Check 'leftover AppData folder flagged' { ($report -split "`n" | Where-Object { $_ -match 'ContosoOldTool' }) -match 'Left over' }
Check 'WinMerge listed as not opened lately' { ($report -split "`n" | Where-Object { $_ -match 'WinMerge' }) -match '2024' }

$pass = @($results | Where-Object Pass).Count
$md = @("## Cleanup checks: $pass of $($results.Count) pass", "", "| Check | Result | Detail |", "| --- | --- | --- |")
$md += $results | ForEach-Object { "| $($_.Check) | $(if ($_.Pass) { 'pass' } else { '**FAIL**' }) | $($_.Detail.Substring(0, [math]::Min(120, $_.Detail.Length))) |" }
$text = $md -join "`n"
Set-Content (Join-Path $Out 'cleanup-checks.md') $text
if ($env:GITHUB_STEP_SUMMARY) { Add-Content $env:GITHUB_STEP_SUMMARY $text }
$text
# exit 0 on success: the last winget call (WinMerge must be missing) leaves a non-zero $LASTEXITCODE behind.
if ($pass -ne $results.Count) { exit 1 }
exit 0
