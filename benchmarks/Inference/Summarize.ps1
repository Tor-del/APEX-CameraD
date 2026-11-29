param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
$Directory = [IO.Path]::GetFullPath($Directory)
$reports = @(Get-ChildItem -LiteralPath $Directory -Filter 'round-*.json' | ForEach-Object {
    $data = Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json
    [pscustomobject]@{ File = $_.Name; Data = $data }
})
if (!$reports.Count) { throw "No round reports in $Directory" }
$validReports = @($reports | Where-Object { !$_.Data.Error })
foreach ($property in @('NativeOrtVersion', 'AppSha256')) {
    $values = @($validReports | ForEach-Object { $_.Data.$property } | Sort-Object -Unique)
    if ($values.Count -gt 1) { throw "Reports use different $property values; do not combine builds/runtimes." }
}
$environmentFile = Join-Path $Directory 'environment.json'
$environment = if (Test-Path -LiteralPath $environmentFile) { Get-Content -LiteralPath $environmentFile -Raw | ConvertFrom-Json } else { $null }
$placements = @{}
foreach ($provider in @('CPU', 'DirectML', 'CUDA', 'CUDA-NHWC')) {
    $file = Join-Path $Directory "placement-$provider.json"
    if (Test-Path -LiteralPath $file) { $placements[$provider] = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json }
}
function Median($values) {
    $a = @($values | Sort-Object)
    if (!$a.Count) { return $null }
    if ($a.Count % 2) { return [double]$a[[int][Math]::Floor($a.Count / 2)] }
    return ([double]$a[$a.Count / 2 - 1] + [double]$a[$a.Count / 2]) / 2
}
$rows = @()
$ids = @($reports | ForEach-Object { $_.Data.Cases | ForEach-Object Id } | Sort-Object -Unique)
foreach ($id in $ids) {
    $reference = @($reports | Where-Object { $_.Data.Provider -eq 'CPU' } | ForEach-Object {
        $_.Data.Cases | Where-Object { $_.Id -eq $id -and !$_.Error }
    }) | Select-Object -First 1
    foreach ($provider in @('CPU', 'DirectML', 'CUDA', 'CUDA-NHWC')) {
        $runs = @($reports | Where-Object { $_.Data.Provider -eq $provider } | ForEach-Object {
            $_.Data.Cases | Where-Object { $_.Id -eq $id -and !$_.Error }
        })
        if (!$runs.Count) { continue }
        $samples = @($runs | ForEach-Object SamplesMs | Sort-Object)
        if (!$samples.Count) { continue }
        $drift = $null
        if ($reference -and $reference.Output.Values.Count -eq $runs[0].Output.Values.Count) {
            $max = 0.0; $squares = 0.0
            for ($i = 0; $i -lt $reference.Output.Values.Count; $i++) {
                $delta = [Math]::Abs([double]$reference.Output.Values[$i] - [double]$runs[0].Output.Values[$i])
                $max = [Math]::Max($max, $delta)
                $squares += $delta * $delta
            }
            $drift = [ordered]@{
                MaxAbsolute = $max
                Rms = [Math]::Sqrt($squares / $reference.Output.Values.Count)
                CountMatchesCpu = $reference.Output.Count -eq $runs[0].Output.Count
                SemanticsMatchCpu = $reference.Output.Semantics -eq $runs[0].Output.Semantics
                Note = 'Diagnostic drift, not an accuracy score. Face/hand vectors mix XYZ and confidence; pose mixes XY and confidence; segmentation is mask probability.'
            }
        }
        $placementCase = if ($placements.ContainsKey($provider)) {
            $placements[$provider].Cases | Where-Object Id -eq $id | Select-Object -First 1
        } else { $null }
        $rows += [pscustomobject][ordered]@{
            Case = $id; Provider = $provider; Width = $runs[0].Width; Height = $runs[0].Height
            Rounds = $runs.Count; Samples = $samples.Count
            MedianMs = Median $samples
            P95Ms = [double]$samples[[Math]::Ceiling(.95 * $samples.Count) - 1]
            MeanMs = ($samples | Measure-Object -Average).Average
            RoundMediansMs = @($runs | ForEach-Object { $_.Timing.MedianMs })
            MedianLoadMs = Median @($runs | ForEach-Object LoadMs)
            MedianFirstRunMs = Median @($runs | ForEach-Object FirstRunMs)
            ManagedBytesPerFrame = Median @($runs | ForEach-Object ManagedBytesPerFrame)
            ProcessCpuMsPerFrame = Median @($runs | ForEach-Object ProcessCpuMsPerFrame)
            ProcessCpuPercent = Median @($runs | ForEach-Object ProcessCpuPercent)
            PrivateBytesAfterCase = Median @($runs | ForEach-Object PrivateBytes)
            Semantics = $runs[0].Output.Semantics
            OutputDriftVsCpu = $drift
            Placement = @($placementCase.Placement)
            PlacementError = if ($placementCase) { $placementCase.Error } else { 'No placement report' }
        }
    }
}
$errors = @($reports | ForEach-Object {
    if ($_.Data.Error) { "$($_.File): $($_.Data.Error)" }
    foreach ($case in $_.Data.Cases) { if ($case.Error) { "$($_.File) / $($case.Id): $($case.Error)" } }
})
if ($environment) { $errors += @($environment.Failures) }
foreach ($provider in $placements.Keys) {
    if ($placements[$provider].Error) { $errors += "Profile $provider`: $($placements[$provider].Error)" }
    foreach ($case in $placements[$provider].Cases) { if ($case.Error) { $errors += "Profile $provider / $($case.Id): $($case.Error)" } }
}
$first = $reports | Where-Object { !$_.Data.Error } | Select-Object -First 1
$summary = [ordered]@{
    SchemaVersion = 1; Environment = $environment
    NativeOrtVersion = $first.Data.NativeOrtVersion; AppSha256 = $first.Data.AppSha256
    DirectMlAdapter = ($reports | Where-Object { $_.Data.Provider -eq 'DirectML' } | Select-Object -First 1).Data.DirectMlAdapter
    Models = $first.Data.Models; Fixtures = $first.Data.Fixtures; Method = $first.Data.Notes; Errors = $errors; Results = $rows
}
$summary | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath (Join-Path $Directory 'summary.json') -Encoding utf8
$rows | Select-Object Case,Provider,MedianMs,P95Ms,Rounds,Samples | Export-Csv -LiteralPath (Join-Path $Directory 'timings.csv') -NoTypeInformation -Encoding utf8
$htmlRows = foreach ($row in $rows) {
    $name = [Net.WebUtility]::HtmlEncode($row.Case)
    $labels = [Net.WebUtility]::HtmlEncode($row.Semantics)
    "<tr><td>$name</td><td>$($row.Provider)</td><td>$('{0:F3}' -f $row.MedianMs)</td><td>$('{0:F3}' -f $row.P95Ms)</td><td>$($row.Samples)</td><td>$labels</td></tr>"
}
$errorHtml = [Net.WebUtility]::HtmlEncode(($errors -join "`n"))
@"
<!doctype html><html lang="en"><meta charset="utf-8"><title>APEX CameraD inference benchmark</title>
<style>body{font:15px system-ui;max-width:1300px;margin:40px auto;padding:0 24px;background:#10141b;color:#e5e9f0}table{border-collapse:collapse;width:100%}td,th{padding:10px;border-bottom:1px solid #334155;text-align:left}th{background:#1e293b}pre{white-space:pre-wrap;color:#fca5a5}</style>
<h1>APEX CameraD inference benchmark</h1>
<p>Original still fixtures; batch 1; preprocessing + inference + decoding. Model loading, image decoding, capture, rendering and outputs excluded. GPU/CPU node placement measured separately. See summary.json for environment, per-round medians, output drift and node placement.</p>
<table><thead><tr><th>Case</th><th>Provider</th><th>Median ms</th><th>P95 ms</th><th>Samples</th><th>Output</th></tr></thead><tbody>
$($htmlRows -join "`n")
</tbody></table><h2>Errors</h2><pre>$errorHtml</pre></html>
"@ | Set-Content -LiteralPath (Join-Path $Directory 'summary.html') -Encoding utf8
$rows | Format-Table Case,Provider,@{N='Median ms';E={'{0:F3}' -f $_.MedianMs}},@{N='P95 ms';E={'{0:F3}' -f $_.P95Ms}},Rounds,Samples -AutoSize
Write-Host "Reports: $Directory"
