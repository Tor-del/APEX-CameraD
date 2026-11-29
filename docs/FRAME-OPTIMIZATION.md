# Crop, preview and GPU upload optimization

Measured on 2026-11-29 with .NET 10.0.6, Release x64, NVIDIA GeForce RTX 5080.
Baseline source: `9be922b894d820d4b7155207529976725abb34d7` plus the existing
workspace changes to the application project and inference benchmark. The baseline
already used the extracted preview/video-upload helpers, with their original
implementations. No application settings, models or rendering effects changed.

## Implementation

- Fixed-canvas source crop uses WPF's original Bgr32 conversion and scaler. WPF
  copies the selected source rows from a bounds-checked pinned span, then writes
  the resized pixels directly into the centered output canvas. The intermediate
  managed crop and resized arrays are gone. Output buffers remain independently
  owned; neutral processing still shares the input buffer.
- Main/detached preview and virtual-output preview use separate UI-thread-owned
  `WriteableBitmap` instances, recreated only when dimensions change. Pixel format,
  resolution and DPI remain BGRA32, full source size and 96 DPI. No downscaling or
  change to frame cadence was introduced.
- GPU mask upload compares exact bits against a reusable shadow buffer, retaining
  support for edits to an existing mask array. The internal video-background path
  skips the same immutable decoder frame by identity. Public `SetBackground` still
  uploads every call and invalidates the video cache, including for mutable arrays.

## Before / after

Times are milliseconds per call. Each case has 20 warmups and three consecutive
rounds of 60 measured calls (180 samples). The table pools the samples; individual
round medians are in the JSON reports. Before and after ran in separate processes,
without concurrent benchmark workers. Background system load and power state were
not locked, so these results describe this local run.

| Case | Median before | Median after | Time reduction | P95 before | P95 after |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1080p crop, original canvas | 10.3955 | 6.3965 | 38.5% | 14.4029 | 10.0453 |
| 1080p crop, 720p canvas | 6.6170 | 4.2574 | 35.7% | 8.3299 | 5.1138 |
| 1080p preview bitmap update | 1.4562 | 0.2943 | 79.8% | 1.7416 | 0.3209 |
| 1080p render, repeated mask/video | 3.0925 | 2.4035 | 22.3% | 3.8334 | 3.3860 |
| 1080p render, new video frame every fourth call | 2.9378 | 2.2791 | 22.4% | 3.6222 | 3.0105 |

Managed allocation per call decreased from 22.35 to 8.30 MB for the original-size
crop canvas, and from 13.14 to 3.69 MB for 720p. Preview update decreased from about
5,134 to 64 managed bytes, but its image storage is native WPF memory and is **not**
included in those allocation figures. GPU output still allocates an independently
owned 1080p readback buffer; that was outside the requested changes.

Input is deterministic random BGRA at 1920x1080. Crop margins are left/top/right/
bottom = 161/91/159/89 (1600x900 retained area). GPU cases include source upload,
render, synchronous readback and result allocation, plus background upload when
required; their masks are 256x256. The preview case measures bitmap update only,
excluding dispatcher scheduling, screen composition and display latency. GPU cases
measure the combined mask/video optimization, not each cache independently. They
do not establish physical-camera FPS, OBS decode performance or end-to-end latency.

Raw local reports: `artifacts/frame-optimizations/before.json` and `after.json`.
These generated artifacts are ignored by Git.

## Reproduction and regression checks

```powershell
dotnet build tests/APEX.Camera.Tests.csproj -c Release --no-restore
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release --no-build
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release --no-build -- --test-frame-optimizations
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release --no-build -- --benchmark-frame-optimizations artifacts/frame-optimizations/run.json
dotnet 'bin/Release/net10.0-windows10.0.22621.0/APEX CameraD.dll' --ui-smoke artifacts/frame-optimizations/ui.png
```

The full functional suite passed before and after the production changes. Added
checks compare 100 randomized crop configurations and three larger resize cases
against the frozen pre-optimization implementation, including alpha, padding,
rounding, metadata, input immutability and output ownership. WPF checks compare
copied and rendered preview pixels across changed frames and dimensions. GPU
checks use fresh WARP renderers as uncached references, covering repeated/replaced
backgrounds, texture dimensions, in-place mask edits, mutable public background
arrays, cache invalidation and output resize. No physical camera or system virtual
camera installation is needed.

The built-in UI smoke test also exited successfully. Generated crop-editor and
virtual-output-preview screenshots were visually inspected. Build output retains
the two pre-existing nullable warnings in `tests/PresetChecks.cs`.
