# APEX CameraD 1.3.20

- Setup now offers **Add to Windows startup**, unchecked by default, with English and Russian labels. Selecting it enables the application's existing startup setting and registers the tray-only `--startup` command. Other settings and the active preset are preserved.
- The splash screen remains visible for at least two seconds during ordinary visible launches. Waiting is asynchronous, so the interface stays responsive; the welcome guide and automatic update check wait until the splash closes. Startup into the tray continues to skip the splash.

Validation: Release build without warnings, 476 functional checks, OBS page tests, isolated UI smoke including the two-second splash check, and successful local installer compilation. The local installer was tested manually before publication. Automated autostart checks substitute registry calls; actual Windows login startup remains a manual acceptance check.

Choose the x64 Setup installer or extract the entire Portable ZIP. The .NET runtime and recognition models are included. SHA-256 checksums and demonstration videos are attached.

Windows 10 2004 (19041) or newer is required. The optional virtual camera requires Windows 11 and administrator access to install/update its user-mode component.

[README](https://github.com/Tor-del/APEX-CameraD#readme) · [Русский](https://github.com/Tor-del/APEX-CameraD/blob/main/README.ru.md)
