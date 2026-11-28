$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$package=Join-Path $root 'native/packages/wil'
if(-not(Test-Path -LiteralPath (Join-Path $package 'include/wil/result.h'))){
  New-Item -ItemType Directory -Path $package -Force | Out-Null
  $zip=Join-Path $root 'native/packages/wil.zip'
  Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/microsoft.windows.implementationlibrary/1.0.260126.7/microsoft.windows.implementationlibrary.1.0.260126.7.nupkg' -OutFile $zip
  if((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne '7D67BC71DD0EDC342DB44EA0334AC9B6A1776514F81694B0B5B3C7AC9D608E42'){throw 'WIL package integrity mismatch'}
  [IO.Compression.ZipFile]::ExtractToDirectory($zip,$package,$true)
}
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vsVersion=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationVersion
if(-not $vsVersion){throw 'Visual Studio C++ build tools are required'}
$vsMajor=([version]$vsVersion).Major
$generator=switch($vsMajor){17 {'Visual Studio 17 2022'} 18 {'Visual Studio 18 2026'} default {throw "Unsupported Visual Studio version: $vsMajor"}}
cmake --fresh -S (Join-Path $root 'native/VirtualCamera') -B (Join-Path $root 'native/VirtualCamera/build') -G $generator -A x64 '-DCMAKE_SYSTEM_VERSION=10.0.26100.0'
if($LASTEXITCODE -ne 0){throw 'Native configure failed'}
cmake --build (Join-Path $root 'native/VirtualCamera/build') --config Release --parallel 4
if($LASTEXITCODE -ne 0){throw 'Native build failed'}
