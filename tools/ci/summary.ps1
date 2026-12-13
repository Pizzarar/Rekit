# Tier counts, automatic-install rate and the Tier D list from a bundle's manifest.json. CI and VM loop.
param([Parameter(Mandatory)][string]$Bundle, [string]$Out = "ci-out", [string]$Title = "Capture")
New-Item -ItemType Directory -Force $Out | Out-Null
$m = Get-Content (Join-Path $Bundle 'manifest.json') -Raw | ConvertFrom-Json
$apps = @($m.apps)
$by = $apps | Group-Object tier -AsHashTable -AsString
function N($t) { if ($by -and $by.ContainsKey($t)) { $by[$t].Count } else { 0 } }
$total = $apps.Count
$auto = (N 'A') + (N 'B') + (N 'C') + (N 'E')
$rate = if ($total) { [math]::Round(100.0 * $auto / $total, 1) } else { 0 }
$likely = @($apps | Where-Object { $_.match -like 'likely*' }).Count
$lines = @(
  "## $Title",
  "",
  "Apps: $total  (A $(N 'A'), B $(N 'B'), C $(N 'C'), D $(N 'D'), E $(N 'E'))  automatic: **$rate%**  to confirm: $likely  excluded: $(@($m.excluded).Count)",
  "",
  "### Tier D (manual)",
  ""
)
$lines += $apps | Where-Object tier -eq 'D' | Sort-Object name | ForEach-Object { "- $($_.name) | $($_.publisher) | $($_.capturedVersion) | $($_.category)" }
$lines += "", "### Likely matches (confirm)", ""
$lines += $apps | Where-Object { $_.match -like 'likely*' } | Sort-Object name | ForEach-Object { "- $($_.name) -> $($_.id) ($($_.source))" }
$lines += "", "### Excluded", ""
$lines += @($m.excluded) | Sort-Object name | ForEach-Object { "- $($_.name) ($($_.tier))" }
$text = $lines -join "`n"
Set-Content (Join-Path $Out "summary-$($Title.ToLower() -replace '\W','-').md") $text
@{ total = $total; auto = $auto; rate = $rate; A = (N 'A'); B = (N 'B'); C = (N 'C'); D = (N 'D'); E = (N 'E'); likely = $likely } |
  ConvertTo-Json | Set-Content (Join-Path $Out "stats-$($Title.ToLower() -replace '\W','-').json")
if ($env:GITHUB_STEP_SUMMARY) { Add-Content $env:GITHUB_STEP_SUMMARY $text }
$text | Select-Object -First 3
