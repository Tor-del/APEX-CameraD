# Changelog

## 1.3.23 — 2026-11-30

- Add an empty-frame update interval (1–60 s, default 2 s) and one-second confirmation before publishing a candidate snapshot. Detect raw unsmoothed foreground and small coherent entry regions early; cancel pending images on foreground, unknown/stale inference or capture gaps while retaining the previously confirmed image.
- Fix clean-camera hold rejecting empty scenes because of isolated segmentation noise. Match the existing absence classifier, learn a snapshot during absence confirmation and retain it when away mode starts. Show snapshot availability in presence status.
- Add Last frame without a person to the replacement menu. It holds the latest verified empty snapshot throughout return detection delay and effect removal; both fade layers use that snapshot. Missing/invalid images fall back to transparency. Optional return assembly starts afterwards. Migrate the former enabled clean-camera checkbox to this menu mode; Keep camera remains the ordinary live stream.
- Add stained glass with stable polygonal panes, lead width/color, saturation and color-level controls; add colored/monochrome ASCII with character size, contrast and light/dark backgrounds.
- Add independent 0–60 second return detection delay. Keep away output until continuous presence is confirmed; reset the return timer on absence, unknown detection, capture gaps or clock rewind. Existing profiles default to immediate return.
- Add Pencil drawing with graphite/colored-pencil modes, stroke width, detail, contrast, stable hatching/texture and intensity; supports frame/person/background and away-effect groups while preserving alpha.
- Extend Frame transform to a perspective 3D plane with X/Y/Z rotation and depth, compact axis controls and matching CPU segmentation projection. Existing Z rotation, scale, offsets, flips, presets and output dimensions are preserved.
- Add independent matrix projection, edge-on/back-face/depth, pencil scope/alpha/control, persistence and Russian/English UI regression checks. See [art effects](docs/ART-EFFECTS.md).

## 1.3.22 — 2026-11-30

- Add Download and install to stable release notifications, with progress, cancellation, retry and manual download.
- Verify the installer against the same release's SHA256SUMS before saving settings and handing off to a separate, readiness-confirmed helper.
- Wait for application shutdown, run Inno Setup silently without automatic reboot, then restart the application; retain diagnostic logs and attempt recovery on failure.
- Preserve the installation directory, profile, language, shortcuts and startup choices; skip initial component/startup configuration during direct updates.
- Add the default-on EnableDirectUpdates build flag for distribution-platform builds, plus service, UI and isolated installation checks. See docs/UPDATES.md.

## 1.3.21 — 2026-11-29

- Reduce fixed-canvas source-crop copying and allocation without changing the WPF resize algorithm, pixel output, transparency, geometry or capture mode.
- Reuse full-resolution preview bitmaps in the main/detached preview and virtual-output preview; recreate storage only when dimensions change.
- Skip redundant GPU uploads for unchanged masks and repeated immutable video-background frames while preserving public mutable-array updates and invalidating cached backgrounds when necessary.
- Add deterministic crop/preview/GPU regression checks and a reproducible frame-processing benchmark.

Local RTX 5080 measurements: 1080p fixed-canvas crop 10.40 → 6.40 ms, preview bitmap update 1.46 → 0.29 ms, render with repeated mask/video data 3.09 → 2.40 ms (medians, 180 measured calls per case). Managed allocation for the fixed 1080p crop decreases from 22.35 to 8.30 MB per call. These are synthetic stage measurements, not end-to-end FPS claims. See [methodology and limitations](docs/FRAME-OPTIMIZATION.md).

## 1.3.20

- Add an optional, initially unchecked Windows startup task to the installer with English and Russian labels. Preserve the application's existing settings and active preset.
- Keep the splash visible for at least two seconds without blocking the dispatcher, and defer the welcome guide and startup update notice until it closes. Tray startup skips the splash.
