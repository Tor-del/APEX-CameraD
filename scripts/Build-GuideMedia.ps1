param([string]$Recordings = (Join-Path $PSScriptRoot '../artifacts/guide-recording-final'),[string[]]$Steps = @('camera','effects','background','obs'))
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$sourceRoot = (Resolve-Path -LiteralPath $Recordings).Path
if (-not (Test-Path -LiteralPath ($sourceRoot + '.complete.txt'))) { throw 'Guide recording is incomplete' }
foreach ($language in @('ru','en')) {
    $destination = Join-Path $projectRoot "Assets/Guide/$language"
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    foreach ($step in $Steps) {
        $frames = Join-Path $sourceRoot "$language/$step"
        $video = Join-Path $destination "$step.mp4"
        & ffmpeg -hide_banner -loglevel error -y -framerate 10 -i (Join-Path $frames '%04d.png') -vf 'fps=30,scale=trunc(iw/2)*2:trunc(ih/2)*2' -c:v libx264 -preset medium -crf 18 -pix_fmt yuv420p -movflags +faststart -an $video
        if ($LASTEXITCODE -ne 0) { throw "Video encoding failed: $language/$step" }
        $images = @(Get-ChildItem -LiteralPath $frames -Filter '*.png' | Sort-Object Name)
        $poster = $images[[Math]::Floor($images.Count * .65)].FullName
        Copy-Item -LiteralPath $poster -Destination (Join-Path $destination "$step.png") -Force
        Write-Output "${language}/${step}: $($images.Count) frames"
    }
}
