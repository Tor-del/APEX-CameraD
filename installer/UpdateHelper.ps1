# Runs with Windows PowerShell 5.1 outside the installation directory.
$ErrorActionPreference = 'Stop'
$work = $PSScriptRoot
$log = Join-Path $work 'helper.log'
$installerLock = $null
$started = $false
$request = $null
try {
    $request = Get-Content -LiteralPath (Join-Path $work 'request.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $parentProcess = [Diagnostics.Process]::GetProcessById([int]$request.parentPid)
    # Capture the process handle before signalling readiness, avoiding PID reuse.
    $null = $parentProcess.Handle
    $installerLock = [IO.File]::Open($request.installer, 'Open', 'Read', 'Read')
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = [BitConverter]::ToString($sha.ComputeHash($installerLock)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
    if ($hash -cne $request.hash) { throw 'Installer SHA-256 mismatch at handoff.' }
    if (-not (Test-Path -LiteralPath $request.executable -PathType Leaf)) { throw 'Application executable missing.' }
    [IO.File]::WriteAllText((Join-Path $work 'ready'), 'ready')
    if (-not $parentProcess.WaitForExit(120000)) { throw 'Application did not exit; installation canceled.' }
    if (-not (Test-Path -LiteralPath (Join-Path $work 'commit'))) { throw 'Update handoff was not committed.' }
    $started = $true
    $installDirectory = [IO.Path]::GetDirectoryName($request.executable)
    $installLog = Join-Path $work 'installer.log'
    $arguments = '/DIRECTUPDATE /SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /RESTARTEXITCODE=3010 /NOCLOSEAPPLICATIONS /NORESTARTAPPLICATIONS /DIR="' + $installDirectory + '" /LOG="' + $installLog + '"'
    $setup = Start-Process -FilePath $request.installer -ArgumentList $arguments -WindowStyle Hidden -PassThru
    # Do not kill Setup partway through replacing files. Its logs remain available.
    if (-not $setup.WaitForExit(1800000)) { throw 'Installer exceeded 30 minutes. Inspect installer.log before retrying.' }
    $setup.Refresh()
    $code = $setup.ExitCode
    [IO.File]::AppendAllText($log, "Installer exit code: $code`r`n")
    if ($code -ne 0 -and $code -ne 3010) { throw "Installer failed (exit code $code)." }
    $restart = @{ FilePath = $request.executable; WorkingDirectory = $installDirectory; WindowStyle = 'Normal'; PassThru = $true }
    if (@($request.restartArguments).Count -gt 0) { $restart.ArgumentList = @($request.restartArguments) }
    $appProcess = Start-Process @restart
    [IO.File]::AppendAllText($log, "Restarted PID: $($appProcess.Id)`r`n")
    if ($code -eq 3010) {
        Add-Type -AssemblyName PresentationFramework
        [System.Windows.MessageBox]::Show('Update installed. Windows may need a restart later; no restart has been scheduled.', 'APEX CameraD') | Out-Null
    }
} catch {
    [IO.File]::AppendAllText($log, "$_`r`n$($_.ScriptStackTrace)`r`n")
    if ($started) {
        # If Setup is still running, avoid starting an application with mixed files.
        if (-not $setup -or $setup.HasExited) {
            try {
                if ($request -and (Test-Path -LiteralPath $request.executable)) {
                    $restart = @{ FilePath = $request.executable; WorkingDirectory = [IO.Path]::GetDirectoryName($request.executable); WindowStyle = 'Normal' }
                    if (@($request.restartArguments).Count -gt 0) { $restart.ArgumentList = @($request.restartArguments) }
                    Start-Process @restart | Out-Null
                }
            } catch { [IO.File]::AppendAllText($log, "Recovery: $_`r`n") }
        }
        Add-Type -AssemblyName PresentationFramework
        $message = 'Update failed. The available version was restarted if possible. Logs: ' + $work
        if ($request.language -eq 'ru') { $message = '\u041e\u0448\u0438\u0431\u043a\u0430 \u043e\u0431\u043d\u043e\u0432\u043b\u0435\u043d\u0438\u044f. \u0416\u0443\u0440\u043d\u0430\u043b: ' + $work; $message = [regex]::Replace($message, '\\u([0-9a-fA-F]{4})', { param($m) [char][Convert]::ToInt32($m.Groups[1].Value, 16) }) }
        [System.Windows.MessageBox]::Show($message, 'APEX CameraD') | Out-Null
    }
    exit 1
} finally {
    if ($installerLock) { $installerLock.Dispose() }
    # Keep only diagnostics; no executables or handoff data survive the operation.
    foreach ($file in @('helper.ps1', 'request.json', 'ready', 'commit')) {
        Remove-Item -LiteralPath (Join-Path $work $file) -Force -ErrorAction SilentlyContinue
    }
    if ($request -and (-not $setup -or $setup.HasExited)) {
        Remove-Item -LiteralPath $request.installer -Force -ErrorAction SilentlyContinue
    }
}
