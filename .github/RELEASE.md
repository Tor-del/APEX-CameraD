# APEX CameraD 1.3.23

## New effects

- **Pencil drawing**: graphite and colored pencils with stroke width, detail, contrast, stable hatching/texture and intensity controls.
- **Stained glass**: irregular polygonal panes with adjustable size, lead width/color, saturation and color levels.
- **ASCII characters**: colored or monochrome characters, adjustable character height and contrast, and light/dark backgrounds. Glyphs are built in; no font installation or new recognition model is required.
- **3D frame transform**: perspective rotation around X/Y/Z, depth, independent scale, offsets and flips. Compact axis groups preserve old presets and output dimensions.

## Leaving and returning

- Independent **Return delay** from 0 to 60 seconds, followed by the existing effect-removal animation. Old profiles default to zero delay.
- **Last frame without a person** in the replacement menu holds the saved empty scene through return delay and effect removal. Optional particle assembly starts afterwards. **Keep camera** continues to show the ordinary live stream. The former clean-camera checkbox is migrated automatically.
- **Frame update interval** from 1 to 60 seconds, default 2. Each candidate snapshot waits for one second of further empty-scene confirmation; early unsmoothed foreground, unknown/stale recognition or capture gaps cancel it while the previous confirmed image remains visible.
- Fix empty snapshots being rejected because of isolated segmentation noise; show snapshot availability in presence status.

All new effects support frame/person/background scopes and the independent away-effect group while preserving alpha. See [controls, behavior and verification](https://github.com/Tor-del/APEX-CameraD/blob/main/docs/ART-EFFECTS.md).

Validation includes 906 functional checks with Direct3D WARP, OBS page logic, exact ASCII glyphs, independent 3D projection comparisons, CPU/GPU mask alignment, snapshot timing and raw-versus-smoothed recognition, plus Russian/English UI checks and settings migration/persistence.

The real silent-installer upgrade from 1.3.22 to 1.3.23 was verified in an isolated installation folder and test profile, including helper handoff, restart, language, startup preference and user-data preservation. The working installation was not touched.

**Limits:** empty-frame selection depends on segmentation and is not an infallible privacy guarantee. Until an empty image is confirmed, that mode uses transparent output. Real camera/OBS appearance and performance remain hardware-dependent; no physical camera or live OBS session was used for these checks.

Choose the x64 Setup installer or extract the entire Portable ZIP. The .NET runtime and all recognition models are included. SHA-256 checksums accompany both packages. Version 1.3.22 can use **Download and install**; portable users who want to stay portable should replace the ZIP contents manually, because direct updates use Setup.

Windows 10 2004 (19041) or newer, x64, is required. The optional virtual camera requires Windows 11 and administrator access for component installation/update. Updates do not automatically reboot Windows.

[README](https://github.com/Tor-del/APEX-CameraD#readme) · [Русский](https://github.com/Tor-del/APEX-CameraD/blob/main/README.ru.md)
