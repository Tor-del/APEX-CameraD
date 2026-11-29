# APEX CameraD 1.3.19

This maintenance release improves source-code readability and organization while preserving application behavior and external contracts.

- Apply consistent C# and project-file formatting, expand compressed blocks and long calls, and add shared EditorConfig rules.
- Separate effect options, JSON serialization and settings storage into focused files.
- Split settings normalization into smaller methods while preserving defaults, validation order and preset compatibility.
- Clarify names in source cropping, camera-mode selection, frame cadence and capture retries.

Validation: Release build without warnings, the same 473 functional checks before and after refactoring, OBS page tests and isolated UI smoke. An additional 1,003 baseline/current settings comparisons match. Normalized Release IL is unchanged for 72 methods in the renamed code paths; public signatures remain unchanged. The local installer was tested manually before publication. Physical-camera and end-to-end OBS performance were not benchmarked as part of the refactoring.

Choose the x64 Setup installer or extract the entire Portable ZIP. The .NET runtime and recognition models are included. SHA-256 checksums and demonstration videos are attached.

Windows 10 2004 (19041) or newer is required. The optional virtual camera requires Windows 11 and administrator access to install/update its user-mode component.

[README](https://github.com/Tor-del/APEX-CameraD#readme) · [Русский](https://github.com/Tor-del/APEX-CameraD/blob/main/README.ru.md)
