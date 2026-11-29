# Changelog

## 1.3.21 — 2026-11-29

- Reduce fixed-canvas source-crop copying and allocation without changing the WPF resize algorithm, pixel output, transparency, geometry or capture mode.
- Reuse full-resolution preview bitmaps in the main/detached preview and virtual-output preview; recreate storage only when dimensions change.
- Skip redundant GPU uploads for unchanged masks and repeated immutable video-background frames while preserving public mutable-array updates and invalidating cached backgrounds when necessary.
- Add deterministic crop/preview/GPU regression checks and a reproducible frame-processing benchmark.

Local RTX 5080 measurements: 1080p fixed-canvas crop 10.40 → 6.40 ms, preview bitmap update 1.46 → 0.29 ms, render with repeated mask/video data 3.09 → 2.40 ms (medians, 180 measured calls per case). Managed allocation for the fixed 1080p crop decreases from 22.35 to 8.30 MB per call. These are synthetic stage measurements, not end-to-end FPS claims. See [methodology and limitations](docs/FRAME-OPTIMIZATION.md).

## 1.3.20

- Add an optional, initially unchecked Windows startup task to the installer with English and Russian labels. Preserve the application's existing settings and active preset.
- Keep the splash visible for at least two seconds without blocking the dispatcher, and defer the welcome guide and startup update notice until it closes. Tray startup skips the splash.
