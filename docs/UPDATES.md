# Direct updates

The desktop app uses WPF / .NET 10. `ReleaseUpdates` checks the repository's
`releases/latest` endpoint and excludes drafts, prereleases and installed/older
versions. The notification waits for a visible, active main window. Downloads
start only after **Download and install** (the default Enter action). The latest
stable release is checked again on click, so a deferred notification does not
install a superseded release.

`DirectUpdates` downloads the exact versioned x64 Setup asset and
`APEX-CameraD-{version}-SHA256SUMS.txt` from the same release. A missing, duplicate
or mismatched installer checksum prevents installation. Manual download remains
available when automatic preparation fails. Cancel and closing the notification
cancel preparation; the application keeps running. Only one operation may run,
including helper preparation. Cancel is unavailable after installation handoff.

## Disable for Steam or Microsoft Store

The shared `BuildFeatures.EnableDirectUpdates` flag defaults to true. It is a
build property, not a user setting:

```powershell
dotnet publish APEX.Camera.csproj -c Release -r win-x64 --self-contained true -p:EnableDirectUpdates=false
./installer/build.ps1 -EnableDirectUpdates:$false
```

Both download buttons are collapsed in disabled builds. Download, helper launch
and commit entry points reject requests before any network or filesystem work.
Release checking, release notes, Not now and Skip version remain available.
Store/Steam update integration itself is not included. Use separate output
directories when producing different distribution builds.

## Download boundaries and handoff

- HTTPS only, no custom ports, credentials or fragments. Initial URLs must match
  the repository, release tag and expected filenames exactly. Every redirect is
  inspected, with at most five redirects. Only `github.com`,
  `release-assets.githubusercontent.com` and `objects.githubusercontent.com`
  are accepted. Automatic HTTP redirects are disabled.
- Release metadata: 12-second deadline, 2 MB cap. Downloads: 30-second idle
  timeout, 30-minute total preparation deadline, 64 KB checksum cap, 1.5 GB
  installer cap. Streaming caps apply even without Content-Length. A declared
  length mismatch also fails. Partial files are removed on failure/cancellation.
- Staging is under the profile's `Updates/pending-{random GUID}` directory; the
  normal profile has a current-user/SYSTEM ACL. The embedded PowerShell helper
  is copied there, outside the install directory. It runs with system Windows
  PowerShell 5.1, without a profile or visible console; enterprise policy can
  block script execution, in which case the app stays open and offers retry.
- The helper captures the parent process handle, rehashes the installer and
  holds it open against modification before signalling readiness. The app
  waits up to 20 seconds for readiness, saves settings, commits the handoff and
  uses the existing asynchronous shutdown to stop capture, virtual output and
  the local server. Preparation/save failure leaves the app open.
- The helper waits up to 120 seconds for that process to exit and requires the
  commit marker before launching Setup. It never forcibly kills the app.
- Setup receives `/DIRECTUPDATE /SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
  /RESTARTEXITCODE=3010 /NOCLOSEAPPLICATIONS /NORESTARTAPPLICATIONS`, the exact
  current app directory, and an explicit log path. These switches follow the
  [Inno Setup command-line documentation](https://jrsoftware.org/ishelp/topic_setupcmdline.htm).
  A new app process is launched only after Setup exits successfully (0 or 3010).
  Code 3010 reports a restart requirement; no reboot is scheduled.

## Preservation, failure and cleanup

The installer retains its AppId, previous language and task choices. Direct
updates skip the startup-enabling and first-time virtual-camera setup actions,
so unchecked or changed startup preferences are not reapplied. An existing
desktop shortcut is refreshed without creating a new one. Start-menu settings
are retained through Inno Setup's previous installation data. The profile,
presets, integration credentials, UI language and user media are outside the
installation payload. Normal app startup continues to synchronize Windows
startup registration with the saved preference. A separately installed virtual
camera component can still require its existing UAC update flow after restart.

Portable builds use Setup to update the current executable directory and become
a registered per-user installation. Users who want to stay portable should use
the portable ZIP manually. Updates must run from the published apphost, not
`dotnet APEX CameraD.dll`; an unavailable/unwritable installation fails safely.

`helper.log` and `installer.log` remain under the staging directory after an
installation attempt. Failure displays the log location and attempts to start
the available application. This is recovery, not a complete backup/rollback
system; disk failure or severe partial installation can require manual repair.
If Setup exceeds 30 minutes, the helper reports the timeout, keeps its files and
does not terminate Setup or start an app while it is still replacing files.
Finished attempts remove the downloaded installer and helper/request/handshake
files. Completed log directories older than 30 days are pruned on a later update;
interrupted directories containing a request are retained for diagnosis and may
be removed manually once no helper/Setup process is running.

SHA-256 detects corruption and disagreement with published release metadata.
Because the checksum comes from the same release, it does not independently
authenticate a compromised GitHub account. No Authenticode signing is added.

## Validation

```powershell
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release -p:EnableDirectUpdates=true -- --test-direct-updates
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release -p:EnableDirectUpdates=false -- --test-direct-updates
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release -- --ci
```

Published apphosts accept `--update-ui-smoke <absolute-output-prefix>`. This uses
an isolated `ui-smoke-data` profile, synthetic transport, and no real downloads
or installation. It checks both languages, button visibility/default action,
stable layout, repeat clicks, cancellation, offline and SHA-256 failures.

`scripts/Test-UpdateCycle.ps1` compiles the real installer with
`IsolatedUpdateTest`: distinct AppId, no uninstall registry, shortcuts, startup
or virtual-camera actions, and no previous-install directory discovery. It
copies an old published version into a unique workspace folder, uses the real
downloader/verifier/helper with a synthetic release transport, runs the new
installer, and starts the actual updated app in `--update-restart-smoke` with a test
profile. It checks parent-exit ordering, Setup success, relaunch, cleanup and
profile preservation. The test does not modify the normal installation or user
profile. Live GitHub availability, enterprise policies, machine-specific locked
files and Windows login startup remain environment-dependent checks.
