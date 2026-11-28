# APEX CameraD 1.3.14

- Source crop can fit into a standard landscape camera resolution. Input size is the default; recommendations apply only when requested. Portrait presets have been removed for OBS compatibility.
- OBS browser output is disabled by default and encodes PNG only for connected browser clients. Adaptive PNG compression reduces CPU bottlenecks; the FPS tooltip separates capture, rendering and encoding.
- Masks gain adjustable corner rounding and triangle, diamond and hexagon shapes.
- An outdated, previously installed virtual-camera component updates automatically at startup with UAC.
- Update notices wait until the application is visible and focused. Navigation icons align with their labels; the menu fits the default window without scrolling. Thanks to tester Krit.
- The installer uses a dark theme and offers to close running installed copies before replacing files.

Choose the x64 Setup installer or extract the entire Portable ZIP. The .NET runtime and recognition models are included. SHA-256 checksums and demonstration videos are attached.

Windows 10 2004 (19041) or newer is required. The optional virtual camera requires Windows 11 and administrator access to install/update its user-mode component.

Validation: functional tests, OBS page checks, bilingual UI smoke and local installer compilation. Real receiving-app behavior and UAC acceptance remain manual checks.

[README](https://github.com/Tor-del/APEX-CameraD#readme) · [Русский](https://github.com/Tor-del/APEX-CameraD/blob/main/README.ru.md)
