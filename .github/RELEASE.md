# APEX CameraD 1.3.22

- **Download and install** in stable release notifications: progress, cancellation, retry and manual download.
- SHA-256 verification against the same release's checksum file, checked again by the separate installer helper before Setup starts.
- Save settings and shut down normally, install silently, then restart. Preserve profile, language, shortcuts and startup preferences. Never automatically reboot Windows.
- HTTPS redirect validation, download limits/timeouts, temporary-file cleanup, installation logs and recovery launch on failure.
- Default-on EnableDirectUpdates build flag; disabling it hides both download buttons and blocks direct download/install entry points for future distribution builds.

See [architecture, build flag and validation](https://github.com/Tor-del/APEX-CameraD/blob/main/docs/UPDATES.md). Portable users who want to stay portable should update the ZIP manually; direct updates use Setup.

Validated both feature-flag configurations, network/corruption/size-limit errors, cancellation and repeat clicks, Russian/English UI states, and a real isolated 1.3.21 to 1.3.22 installer upgrade with restart and test-profile preservation. Production registry/shortcut combinations and disk-failure recovery remain environment-dependent acceptance checks.

Local validation also passed 737 functional checks with Direct3D WARP and the OBS page logic tests; no physical camera or live OBS session was used.

Choose the x64 Setup installer or extract the entire Portable ZIP. The .NET runtime and recognition models are included. SHA-256 checksums accompany the artifacts. Older versions need a manual update to this release to gain the new updater.

Windows 10 2004 (19041) or newer is required. The optional virtual camera requires Windows 11 and administrator access for component installation/update. Installer recovery is best effort; no complete rollback system is included. SHA-256 from the same release detects corruption but is not independent publisher authentication.

[README](https://github.com/Tor-del/APEX-CameraD#readme) · [Русский](https://github.com/Tor-del/APEX-CameraD/blob/main/README.ru.md)
