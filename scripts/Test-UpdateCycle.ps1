param([string]$PreviousVersion = '1.3.21')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
[xml]$project = Get-Content -LiteralPath (Join-Path $root 'APEX.Camera.csproj')
$version = [string]$project.Project.PropertyGroup.Version
$payload = Join-Path $root "artifacts/App-$version"
if ($PreviousVersion -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid previous version' }
$previous = Join-Path $root "artifacts/App-$PreviousVersion"
if (-not (Test-Path -LiteralPath (Join-Path $payload 'APEX CameraD.exe'))) { throw 'Build release payload first: installer/build.ps1' }
if (-not (Test-Path -LiteralPath (Join-Path $previous 'APEX CameraD.exe'))) { throw 'Previous published payload is required' }
$testRoot = Join-Path $root ('artifacts/update-cycle-' + [guid]::NewGuid().ToString('N'))
$install = Join-Path $testRoot 'installation'
if (-not [IO.Path]::GetFullPath($install).StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe isolated directory' }
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
Copy-Item -LiteralPath $previous -Destination $install -Recurse
$compiler = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (-not $compiler) { $compiler = Join-Path $env:ProgramFiles 'Inno Setup 7/ISCC.exe' }
& $compiler "/DPayload=$payload" "/DReleaseVersion=$version" /DIsolatedUpdateTest "/O$testRoot" (Join-Path $root 'installer/APEXCameraD.iss') *> (Join-Path $testRoot 'compile.log')
if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $testRoot 'compile.log') -Tail 15; throw 'Isolated installer compilation failed' }
$setup = Join-Path $testRoot "APEX-CameraD-Setup-$version-x64.exe"
$app = Join-Path $install 'APEX CameraD.exe'
dotnet run --project (Join-Path $root 'tests/APEX.Camera.Tests.csproj') -c Release -p:EnableDirectUpdates=true -- --test-update-cycle $setup $app (Join-Path $testRoot 'profile')
if ($LASTEXITCODE -ne 0) { throw "Update cycle failed; diagnostics: $testRoot" }
$installedVersion = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $install 'APEX CameraD.dll')).Version.ToString(3)
if ($installedVersion -ne $version) { throw 'New application version was not installed' }
Write-Output "PASS isolated real installer upgraded $PreviousVersion to $installedVersion and restarted with test profile"
Write-Output "Diagnostics: $testRoot"
