# APEX CameraD 1.3.21

- Source cropping with a fixed output canvas avoids intermediate pixel buffers while preserving the existing resize, alpha, padding and geometry.
- Main, detached and virtual-output previews reuse their bitmap storage instead of recreating a full-resolution image for every update.
- Rendering skips redundant GPU uploads for unchanged segmentation masks and repeated immutable video-background frames. Mutable arrays passed through the public background setter remain supported.

Local Release measurements on RTX 5080: median 1080p fixed-canvas crop time fell from **10.40 to 6.40 ms**, preview bitmap update from **1.46 to 0.29 ms**, and rendering with repeated mask/video data from **3.09 to 2.40 ms**. Managed allocation for the 1080p crop fell from **22.35 to 8.30 MB per frame**. These are individual-stage synthetic measurements, not camera/OBS FPS or end-to-end latency guarantees. See [measurement details](https://github.com/Tor-del/APEX-CameraD/blob/main/docs/FRAME-OPTIMIZATION.md).

Regression coverage includes byte-for-byte crop comparisons, preview alpha and size changes, and GPU texture replacement, resize and mutable-array invalidation. Real camera/OBS stability, Windows login startup and an actual installer upgrade remain manual acceptance checks.

Local validation: successful native build and self-contained publish, 705 functional checks each with Direct3D WARP and hardware Direct3D, OBS page tests, full UI smoke and close smoke from the extracted Portable executable, matching application/installer versions, all six packaged model hashes, SHA-256 checksums, and byte-for-byte verification of all 707 Portable files against the published payload. The available independent unpacker does not support Inno Setup 7.1.1, so an independent installer extraction check is unavailable; the installer compiled successfully.

Choose the x64 Setup installer or extract the entire Portable ZIP. The .NET runtime, recognition models and changelog are included. SHA-256 checksums accompany the release artifacts.

Windows 10 2004 (19041) or newer is required. The optional virtual camera requires Windows 11 and administrator access to install/update its user-mode component.

[README](https://github.com/Tor-del/APEX-CameraD#readme) · [Русский](https://github.com/Tor-del/APEX-CameraD/blob/main/README.ru.md)
