param([string]$Version, [string]$ExtractedDirectory)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
[xml]$project = Get-Content -LiteralPath (Join-Path $projectRoot 'APEX.Camera.csproj')
if (-not $Version) { $Version = [string]$project.Project.PropertyGroup.Version }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid release version' }
if ($Version -ne [string]$project.Project.PropertyGroup.Version) { throw 'Release version differs from project' }
$artifacts = Join-Path $projectRoot 'artifacts'
$payload = Join-Path $artifacts "App-$Version"
$setupName = "APEX-CameraD-Setup-$Version-x64.exe"
$zipName = "APEX-CameraD-Portable-$Version-x64.zip"
$setup = Join-Path $artifacts $setupName
$archive = Join-Path $artifacts $zipName
$checksums = Join-Path $artifacts "APEX-CameraD-$Version-SHA256SUMS.txt"
$plan = Get-Content -LiteralPath (Join-Path $projectRoot '.github/release-plan.json') -Raw | ConvertFrom-Json
if ($plan.version -ne $Version) { throw 'Release plan version mismatch' }
$notes = Get-Content -LiteralPath (Join-Path $projectRoot '.github/RELEASE.md') -Raw
if (-not $notes.StartsWith("# APEX CameraD $Version`n") -and -not $notes.StartsWith("# APEX CameraD $Version`r`n")) { throw 'Release notes version mismatch' }
$changelog = Get-Content -LiteralPath (Join-Path $projectRoot 'CHANGELOG.md') -Raw
if ($changelog -notmatch "(?m)^## $([regex]::Escape($Version)) ") { throw 'Changelog version missing' }

$hashes = @{}
foreach ($line in Get-Content -LiteralPath $checksums) {
    if ($line -notmatch '^(?<hash>[0-9a-f]{64})  (?<name>.+)$') { throw 'Invalid checksum entry' }
    $fileName = $Matches.name
    if ($fileName -notin @($setupName, $zipName) -or $hashes.ContainsKey($fileName)) { throw 'Unexpected or duplicate checksum filename' }
    $expectedHash = $Matches.hash
    $actualHash = (Get-FileHash -LiteralPath (Join-Path $artifacts $fileName) -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -cne $expectedHash) { throw "Checksum mismatch: $fileName" }
    $hashes[$fileName] = $actualHash
}
if ($hashes.Count -ne 2) { throw 'Expected installer and portable checksums' }
Write-Output 'PASS release versions, notes and both SHA-256 checksums'

$required = @('APEX CameraD.exe', 'APEX CameraD.dll', 'APEX CameraD.deps.json', 'APEX CameraD.runtimeconfig.json',
    'coreclr.dll', 'hostfxr.dll', 'hostpolicy.dll', 'PresentationFramework.dll', 'WindowsBase.dll',
    'Microsoft.ML.OnnxRuntime.dll', 'onnxruntime.dll', 'DirectML.dll', 'Native/APEXCameraD.VirtualCamera.dll',
    'Shaders/Video.hlsl', 'Shaders/Stylization.hlsl', 'Shaders/OutputGeometry.hlsl', 'docs/ART-EFFECTS.md',
    'Web/obs.html', 'Assets/app-icon.ico', 'README.md', 'README.ru.md', 'CHANGELOG.md',
    'models/manifest.json', 'docs/FRAME-OPTIMIZATION.md')
foreach ($file in $required) {
    if (-not (Test-Path -LiteralPath (Join-Path $payload $file) -PathType Leaf)) { throw "Missing payload file: $file" }
}
$assemblyVersion = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $payload 'APEX CameraD.dll')).Version.ToString(3)
if ($assemblyVersion -ne $Version) { throw 'Application assembly version mismatch' }
foreach ($exe in @($setup, (Join-Path $payload 'APEX CameraD.exe'))) {
    $info = (Get-Item -LiteralPath $exe).VersionInfo
    $fileVersion = @($info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart) -join '.'
    if ($fileVersion -ne "$Version.0") { throw "Executable version mismatch: $exe" }
}
foreach ($relative in @('APEX CameraD.exe', 'APEX CameraD.dll', 'coreclr.dll', 'onnxruntime.dll', 'DirectML.dll', 'Native/APEXCameraD.VirtualCamera.dll')) {
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead((Join-Path $payload $relative)))
    try {
        $reader.BaseStream.Position = 0x3c
        $peOffset = $reader.ReadInt32()
        $reader.BaseStream.Position = $peOffset
        if ($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne 0x8664) { throw "Expected x64 PE image: $relative" }
    } finally { $reader.Dispose() }
}
$runtime = Get-Content -LiteralPath (Join-Path $payload 'APEX CameraD.runtimeconfig.json') -Raw | ConvertFrom-Json
foreach ($framework in @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App', 'Microsoft.AspNetCore.App')) {
    if ($framework -notin $runtime.runtimeOptions.includedFrameworks.name) { throw "Self-contained framework missing: $framework" }
}
Write-Output 'PASS self-contained runtime, x64 native components and executable versions'

$modelManifest = Get-Content -LiteralPath (Join-Path $payload 'models/manifest.json') -Raw | ConvertFrom-Json
foreach ($model in $modelManifest) {
    $actualHash = (Get-FileHash -LiteralPath (Join-Path $payload "models/$($model.file)") -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -cne $model.sha256) { throw "Packaged model hash mismatch: $($model.id)" }
}
Write-Output "PASS all $($modelManifest.Count) packaged model hashes"

$payloadFiles = @{}
foreach ($file in Get-ChildItem -LiteralPath $payload -File -Recurse) {
    $relative = [IO.Path]::GetRelativePath($payload, $file.FullName).Replace('\', '/')
    if ($relative -match '(^|/)(\.git|tests|benchmarks|artifacts|obj|bin)/|(^|/)(\.env(\..*)?|credentials\.json|authorized-apps\.json|settings\.json)$') {
        throw "Development or private file in payload: $relative"
    }
    $payloadFiles[$relative] = @{ length = $file.Length; sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
}
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $zip.Entries) {
        $relative = $entry.FullName.Replace('\', '/')
        if ($relative.EndsWith('/')) { continue }
        if ($relative.StartsWith('/') -or $relative -match '(^|/)\.\.(/|$)|:' -or -not $seen.Add($relative)) { throw "Unsafe or duplicate ZIP path: $relative" }
        if (-not $payloadFiles.ContainsKey($relative)) { throw "Unexpected ZIP file: $relative" }
        $expected = $payloadFiles[$relative]
        if ($entry.Length -ne $expected.length) { throw "ZIP length mismatch: $relative" }
        $stream = $entry.Open()
        try { $hash = [Convert]::ToHexStringLower([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
        if ($hash -cne $expected.sha256) { throw "ZIP content mismatch: $relative" }
    }
    if ($seen.Count -ne $payloadFiles.Count) { throw 'Portable ZIP omits published files' }
} finally { $zip.Dispose() }
Write-Output "PASS all $($payloadFiles.Count) portable ZIP entries match the published payload"

if ($ExtractedDirectory) {
    $extracted = (Resolve-Path -LiteralPath $ExtractedDirectory).Path
    $files = @(Get-ChildItem -LiteralPath $extracted -File -Recurse)
    if ($files.Count -ne $payloadFiles.Count) { throw 'Extracted portable file count mismatch' }
    foreach ($file in $files) {
        $relative = [IO.Path]::GetRelativePath($extracted, $file.FullName).Replace('\', '/')
        if (-not $payloadFiles.ContainsKey($relative) -or $file.Length -ne $payloadFiles[$relative].length -or
            (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant() -cne $payloadFiles[$relative].sha256) {
            throw "Extracted portable content mismatch: $relative"
        }
    }
    Write-Output 'PASS extracted portable contents match every published file'
}
$result = [ordered]@{ version = $Version; payloadFiles = $payloadFiles.Count; modelCount = $modelManifest.Count; assemblyVersion = $assemblyVersion; checksums = $hashes }
$result | ConvertTo-Json -Depth 4
