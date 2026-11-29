param(
    [ValidateRange(1, 100000)][int]$Samples = 100,
    [ValidateRange(1, 10000)][int]$Warmup = 20,
    [ValidateRange(1, 20)][int]$Rounds = 3,
    [ValidateRange(0, 64)][int]$Device = 0,
    [string[]]$CudaBin = @(),
    [string]$OutputDirectory = '',
    [switch]$SkipBuild,
    [switch]$SkipProfiles,
    [switch]$IncludeCudaNhwc
)

$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (!$OutputDirectory) {
    $OutputDirectory = Join-Path $repo ('artifacts/inference-benchmark/' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$buildRoot = Join-Path $repo 'artifacts/inference-build'
$project = Join-Path $PSScriptRoot 'InferenceBenchmark.csproj'
$originalPath = $env:PATH
try {
    foreach ($path in $CudaBin) {
        $resolved = (Resolve-Path -LiteralPath $path).Path
        $env:PATH = $resolved + ';' + $env:PATH
    }
    if (!$SkipBuild) {
        & dotnet build (Join-Path $repo 'APEX.Camera.csproj') -c Release -v minimal
        if ($LASTEXITCODE) { throw 'Application build failed.' }
        foreach ($runtime in @('DirectML', 'CUDA')) {
            & dotnet build $project -c Release --artifacts-path (Join-Path $buildRoot $runtime.ToLowerInvariant()) "-p:BenchmarkRuntime=$runtime" -v minimal
            if ($LASTEXITCODE) { throw "Benchmark build failed: $runtime" }
        }
    }
    $commands = @{}
    $providers = @('CPU', 'DirectML', 'CUDA')
    if ($IncludeCudaNhwc) { $providers += 'CUDA-NHWC' }
    foreach ($provider in $providers) {
        $runtime = if ($provider -like 'CUDA*') { 'cuda' } else { 'directml' }
        $commands[$provider] = Join-Path $buildRoot "$runtime/bin/InferenceBenchmark/release/InferenceBenchmark.dll"
        if (!(Test-Path -LiteralPath $commands[$provider])) { throw "Missing benchmark: $($commands[$provider])" }
    }
    $hardware = [ordered]@{
        CollectedUtc = [DateTimeOffset]::UtcNow.ToString('O')
        Cpu = $env:PROCESSOR_IDENTIFIER
        CudaBin = $CudaBin
        SampleCount = $Samples
        WarmupCount = $Warmup
        Rounds = $Rounds
        Device = $Device
        Order = @()
        Note = 'Providers run sequentially in separate processes; order rotates each round. Existing external CPU/GPU load is not controlled.'
    }
    if (Get-Command nvidia-smi -ErrorAction SilentlyContinue) {
        $hardware.Nvidia = @(& nvidia-smi --query-gpu=name,driver_version,memory.total,pci.bus_id --format=csv)
        $hardware.NvidiaAtStart = @(& nvidia-smi --query-gpu=utilization.gpu,memory.used,power.draw --format=csv)
    }
    $hardware.CudaLibraries = @($CudaBin | ForEach-Object {
        Get-ChildItem -LiteralPath $_ -Filter '*.dll' | Where-Object Name -match '^(cudnn|cublas|cudart|cufft|nvrtc)' | ForEach-Object {
            [pscustomobject]@{ Name = $_.Name; Version = $_.VersionInfo.FileVersion; Bytes = $_.Length }
        }
    })
    $failures = @()
    for ($round = 0; $round -lt $Rounds; $round++) {
        for ($slot = 0; $slot -lt $providers.Count; $slot++) {
            $provider = $providers[($round + $slot) % $providers.Count]
            $hardware.Order += "round-$($round + 1):$provider"
            $out = Join-Path $OutputDirectory "round-$($round + 1)-$provider.json"
            & dotnet $commands[$provider] $provider $repo $out $Samples $Warmup $Device false *> (Join-Path $OutputDirectory "round-$($round + 1)-$provider.log")
            if ($LASTEXITCODE) { $failures += "$provider round $($round + 1) exited $LASTEXITCODE" }
            Write-Host "Completed round $($round + 1): $provider (exit $LASTEXITCODE)"
        }
    }
    if (!$SkipProfiles) {
        foreach ($provider in $providers) {
            & dotnet $commands[$provider] $provider $repo (Join-Path $OutputDirectory "placement-$provider.json") 1 1 $Device true *> (Join-Path $OutputDirectory "placement-$provider.log")
            if ($LASTEXITCODE) { $failures += "$provider profile exited $LASTEXITCODE" }
            Write-Host "Completed provider placement: $provider (exit $LASTEXITCODE)"
        }
    }
    $hardware.Failures = $failures
    if (Get-Command nvidia-smi -ErrorAction SilentlyContinue) {
        $hardware.NvidiaAtEnd = @(& nvidia-smi --query-gpu=utilization.gpu,memory.used,power.draw --format=csv)
    }
    $hardware | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'environment.json') -Encoding utf8
    & (Join-Path $PSScriptRoot 'Summarize.ps1') -Directory $OutputDirectory
    if ($failures.Count) { throw "Benchmark incomplete. See report and logs: $OutputDirectory" }
}
finally {
    $env:PATH = $originalPath
}
