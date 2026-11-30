param([string]$Compiler = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source, [bool]$EnableDirectUpdates = $true)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
[xml]$project = Get-Content -LiteralPath (Join-Path $projectRoot 'APEX.Camera.csproj')
$version = [string]$project.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid project version' }
& (Join-Path $projectRoot 'scripts/Build-VirtualCamera.ps1')
$payload = Join-Path $projectRoot "artifacts/App-$version"
# Publishing to a fresh directory prevents removed documentation from entering a release.
if (Test-Path -LiteralPath $payload) {
    $resolved = (Resolve-Path -LiteralPath $payload).Path
    $expected = [IO.Path]::GetFullPath((Join-Path $projectRoot "artifacts/App-$version"))
    if ($resolved -ne $expected -or -not $resolved.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe publish directory' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
dotnet publish (Join-Path $projectRoot 'APEX.Camera.csproj') -c Release -r win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false "-p:EnableDirectUpdates=$($EnableDirectUpdates.ToString().ToLowerInvariant())" -o $payload
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
if (-not $Compiler) {
    $Compiler = @((Join-Path $env:ProgramFiles 'Inno Setup 7/ISCC.exe'),(Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $Compiler -or -not (Test-Path -LiteralPath $Compiler)) { throw 'Inno Setup 6.6 or newer ISCC.exe is required' }
& $Compiler "/DPayload=$payload" "/DReleaseVersion=$version" (Join-Path $PSScriptRoot 'APEXCameraD.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer failed' }
$archive = Join-Path $projectRoot "artifacts/APEX-CameraD-Portable-$version-x64.zip"
if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
[IO.Compression.ZipFile]::CreateFromDirectory($payload, $archive, [IO.Compression.CompressionLevel]::Fastest, $false)
$installer = Join-Path $projectRoot "artifacts/APEX-CameraD-Setup-$version-x64.exe"
$checksums = foreach($file in @($installer,$archive)) { $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant(); "$hash  $([IO.Path]::GetFileName($file))" }
$checksums | Set-Content -LiteralPath (Join-Path $projectRoot "artifacts/APEX-CameraD-$version-SHA256SUMS.txt") -Encoding utf8NoBOM
$checksums
