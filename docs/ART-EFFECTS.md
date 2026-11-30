# Art effects and 3D frame transform

## Pencil drawing

Add **Pencil drawing** on the Effects page, or in the separate Leaving and
returning effect group. Graphite is the default; **Colored pencils** retains
pigment color. Parameters are persisted in presets and JSON:

| Field | Control | Default | Range |
|---|---|---:|---|
| `pencilColor` | Colored pencils | false | false / true |
| `pencilWidth` | Stroke width, px | 1.5 | 0.5–4 |
| `pencilDetail` | Detail, % | 65 | 0–100 |
| `pencilContrast` | Contrast, % | 40 | 0–100 |
| `pencilTexture` | Hatching and texture, % | 35 | 0–100 |
| `intensity` | Intensity, % | 100 | 0–100 |

The GPU computes a bounded 5×5 luminance neighborhood, contour emphasis, tonal
shading, diagonal hatching and fine paper grain. Texture is anchored to output
pixels and does not animate. Neighborhood weights include alpha and the selected
segmentation region; pixels outside the selected region and existing alpha are
preserved. White paper is part of visible pixels only, not an opaque background
behind transparent areas. Zero intensity and disabling the effect are bypasses.

The fixed spatial-effect order is VHS, cartoon fill, pencil, stained glass, ASCII,
then outlines. Media
attachments are composited afterwards. This is a live raster stylization, not
vector tracing or AI image generation. No new model or download is required.

## Stained glass

The `stained_glass` effect creates a stable Voronoi mosaic of irregular panes.
Each pane samples a small neighborhood, excluding transparent pixels and other
segmentation regions, then simplifies and saturates the color. Antialiased lead
lines and a small edge highlight separate the panes.

| Field | Control | Default | Range |
|---|---|---:|---|
| `glassCellSize` | Pane size, px | 24 | 8–100 |
| `glassLeadWidth` | Lead width, px | 1.5 | 0.25–6 |
| `glassLeadColor` | Lead color | #18202A | RGB hex |
| `glassSaturation` | Saturation, % | 125 | 0–200 |
| `glassColorLevels` | Color levels | 8 | 2–32 |

Smaller panes preserve more detail. Geometry is deterministic and has no animated
random seed. This is a color mosaic, not an outline tracing of objects.

## ASCII characters

The `ascii` effect samples each character cell and selects a glyph by luminance
from the fixed ramp ` .:-=+*#%@`. Glyphs are built-in 5×7 bitmaps with a blank
column/row between cells; no font, text renderer, model or extra download is used.

| Field | Control | Default | Range |
|---|---|---:|---|
| `asciiCellSize` | Character height, px | 12 | 8–48 |
| `asciiContrast` | Contrast, % | 40 | 0–100 |
| `asciiColor` | Colored characters | true | false / true |
| `asciiLightBackground` | Light background | false | false / true |

Cells have a 3:4 width/height ratio. Colored glyphs use the sampled cell color;
monochrome glyphs use white on black or black on white. Light paper reverses the
luminance ramp. Larger characters produce a coarser image. The glyph set is fixed;
custom text or fonts are not supported. Source alpha is retained, including in
the paper between symbols; fully transparent source pixels stay transparent.

Both new effects share the intensity control and frame/person/background scope,
are available in the main and away-effect groups, and preserve output dimensions.
Full-frame bypass at zero intensity or when disabled is exact.

## Return detection delay

In Leaving and returning, **Absence delay** confirms a continuous absence before
activating away output. The separate **Return delay** now confirms continuous
presence before deactivating it. `ObsOptions.ReturnDelay` is stored in JSON as
`obs.returnDelay`, in milliseconds, normalized to 0–60000; the UI shows seconds
in 0.25-second steps. Old profiles default to 0 and return immediately as before.

The normal stream does not start returning during the hold. Once the delay is
satisfied, away-effect removal (`returnDuration`) and optional return assembly
begin, retaining their existing independent animation durations. Initial person
presence when away mode has never activated incurs no delay. A new absence,
unknown detection, capture-time gap over two seconds, or clock rewind resets the
return countdown while retaining away output. Disabling away mode or stopping the
pipeline resets both detection timers. Editing the delay uses the current
continuous-presence interval, so lowering it can make the return immediate.

### Last frame without a person

In **Show instead**, **Last frame without a person** stores
`obs.awayMode = "last_empty_frame"`. It saves the latest verified empty image
while the scene is empty, then freezes it during return detection delay and
effect removal. Both the base and away-effect layers use the snapshot,
so a partial crossfade cannot introduce the current person before completion.
Background-scoped away effects receive an empty mask, not the live person's mask.
Output sequence numbers and capture timestamps continue advancing normally.

The snapshot is rendered from the exact source input attached to its segmentation
result, not a newer live frame with an older absence classification. It requires
matching frame number/time/crop/dimensions, a negative presence result and finite
mask values of the declared shape. The mask uses the same absence classifier as
the presence gate (fewer than 2% of pixels at confidence 0.6 or higher), so isolated
segmentation noise does not veto an otherwise empty scene. Images are learned
during absence confirmation, before away mode starts, and retained at activation.
Newer eligible images replace older ones during absence; older results cannot
roll the snapshot back. Invalid, person-positive or missing results cannot seed
it. Snapshot availability is shown in the presence status. Without a verified image,
transparent output is used, including during the final fraction of the removal
fade. Virtual chroma-key output composites that transparency as usual. Resizing
invalidates an incompatible image; capture/presence resets clear saved images.

**Frame update interval, seconds** sets `obs.emptyFrameCaptureInterval` in
milliseconds, bounded to 1000–60000 (default 2000). Only this replacement mode
shows the control. Detection keeps running at its existing rate; the setting
limits saved-image updates, not recognition frequency.

A new candidate is held back for one second of subsequent independent empty
segmentation results before publication. Until then the previous confirmed image
remains visible. The first image is confirmed after that safety window even if
the configured update interval is long. A person/unknown result, stale mask,
inference gap over one second, changed geometry or capture-time rewind cancels
the candidate. An interval change restarts pending confirmation. Re-reading the
same mask cannot confirm itself. Pending memory is bounded to one source/mask.

Snapshot protection also uses foreground evidence computed before temporal
smoothing. It rejects small coherent high-confidence regions (at confidence 0.6,
a connected region of at least 0.02% of the mask, minimum four pixels) and total
foreground of 0.2%, earlier than the ordinary presence detector's 2% area test.
Isolated pixel noise is tolerated. This prevents the normal smoothing delay from
immediately publishing a partially entered person. A delayed historical snapshot
is rendered with its exact historical mask; only render-time age checks are
rebased, so scoped effects and source alpha still work after confirmation.
Persistent errors by the segmentation model can still misclassify an image;
the interval and confirmation window are not an infallible privacy guarantee.

This is a frozen image, not live background reconstruction, and segmentation can
misclassify a scene. The compositing guarantee is that no current live camera
pixels are blended in during the hold; it is not infallible person recognition.
Main media attachments are excluded from the verification render. One inference
source is retained in memory only for Last frame without a person;
source pixels are excluded from mask JSON and are never saved to the profile.

When removal completes, the normal stream returns. If particle assembly is on,
it starts at that boundary against the saved empty background, with its existing
duration. Interrupting the return cancels the queued assembly. **Keep camera**
retains original live-camera crossfades and parallel assembly. Its default is
unchanged. Older profiles with `awayMode: "camera"` and
`holdCleanFrameUntilReturn: true` migrate once to `last_empty_frame`; the old flag
is cleared and omitted from subsequent saves. There is no separate checkbox.

## 3D frame transform

The existing `transform` effect now treats the finished image as a two-sided
plane in a perspective camera. It preserves output dimensions and applies to
the whole finished frame, including attached media and standalone particles.
The control groups are Scale, Position and Rotation:

| Field | Meaning | Default | Range |
|---|---|---:|---|
| `transformScaleX`, `transformScaleY` | Independent scale, % | 100 | 10–400 |
| `transformX`, `transformY` | Screen offset, % of output width/height | 0 | −100–100 |
| `transformZ` | Depth, % of camera distance | 0 | −50–300 |
| `transformRotationX` | Tilt about horizontal axis, degrees | 0 | −180–180 |
| `transformRotationY` | Turn about vertical axis, degrees | 0 | −180–180 |
| `transformRotation` | Rotation about Z / image plane, degrees | 0 | −180–180 |

Negative Z brings the plane closer; positive Z moves it away. Rotation order is
X → Y → Z. Scaling/flips happen in the plane before rotation; X/Y screen offsets
are applied after perspective projection. Intensity interpolates angles, depth,
scale and offsets toward neutral, using the existing flip behavior. Reset restores
all transform defaults while preserving the enabled checkbox.

The fixed camera distance is twice the larger output dimension. GPU inverse ray
projection avoids holes from forward pixel mapping and samples straight alpha
through premultiplied interpolation. The CPU uses the same plane basis for the
projected person mask used by the away-effect group. A near plane at 2% of camera
distance clips points too close to or behind the camera. Exactly edge-on planes
are transparent; the back side remains visible with the expected reversed
orientation. Empty areas stay transparent for OBS and use the virtual output's
configured chroma key when enabled. At large scales or near the camera, parts of
the plane can leave the fixed output canvas or be clipped.

Old presets require no migration: the serialized `transformRotation` remains the
Z angle, and the new fields default to zero. With neutral X/Y angles and depth,
the original 2D shader path is retained. Source framing/crop settings are separate.
This effect does not reconstruct depth or turn the person into a 3D model.

## Verification

```powershell
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release -- --test-art-effects
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release -- --test-glass-ascii-return
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release -- --test-clean-frame-hold
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release -- --ci
```

The focused check accepts an optional absolute output directory to save the
public NASA astronaut fixture before/after graphite, colored-pencil and 3D
processing. Tests cover each pencil parameter, stable texture, grayscale/color,
region isolation, soft alpha, bypass, JSON compatibility and invalid bounds.
3D results are checked against independent forward matrices, including combined
rotation/scale/flip/intensity/offsets, edge-on and back-side views, depth and
perspective foreshortening. CPU mask alignment is compared with GPU alpha, both
with and without a stretched crop. Existing 2D geometry regression tests remain.

The apphost's `--art-ui-smoke <absolute-output-prefix>` uses an isolated smoke
profile. It verifies parameter bindings, reset and source-setting preservation,
main/away pencil controls, and Russian/English layouts. These checks do not
access the physical camera, install a component or modify Windows startup.
Performance and appearance on a live camera/OBS session remain hardware-dependent.

The glass/ASCII focused check also accepts an optional absolute output directory
for fixture previews. It checks lead color/width, pane size/saturation/levels,
exact glyph bits, color/monochrome/light-paper modes, alpha, deterministic output,
contrast, bypass and prevention of cross-region color sampling. Capture-time
tests cover delayed return, interruptions, unknown detections, gaps, clock rewind,
disable/reset, legacy defaults and transition/assembly ordering. The same isolated
UI smoke verifies both new effects in main/away groups and return-delay binding
and persistence in Russian and English.

Clean-hold checks exercise the production GPU compositor with synthetic detection
states, exact mask/source pairing, stale-result rejection, hold/fade boundaries,
unknown detection, transparent fallback, uncertain masks, resizing, scoped effects,
deferred assembly, other modes and legacy behavior. A real segmentation inference
checks optional source retention and JSON exclusion. Isolated UI smoke verifies
menu binding/persistence, legacy migration and all replacement choices in both
languages. No physical camera or live OBS session is used.

Regression checks reproduce an isolated high-confidence noise pixel which the
original absence detector classifies as empty, verify that it no longer produces
a transparent fallback, and check snapshot collection before activation. The
synthetic capture-host integration also enables hold during an active absence
and requires an opaque frame through the real capture/inference/render pipeline.

Interval tests cover rate limiting, delayed publication, early raw foreground,
person/unknown cancellation, repeated and stale masks, capture gaps, interval
changes, clock rewind, defaults and persistence. Real inference on the public
astronaut fixture verifies that raw foreground blocks a candidate while strong
temporal smoothing still reports absence. UI smoke checks second/millisecond
conversion and visibility/value preservation across modes in both languages.
