# APEX CameraD 1.3.11

## Chroma key and shared presence replacement

- Choose a Chroma Key color from the palette in Virtual camera to replace transparent and translucent areas on that output. OBS keeps its alpha channel.
- Move absence replacement into the new Presence section. Transparent output, a color, an image or a silent looping video now works for both OBS and the virtual camera, independently of an OBS connection.
- Select separate post-effects for absence and return, with an adjustable transition duration. Effects fire once per state change and reuse saved effect settings; interrupted transitions resume from the last displayed frame.

## New post-effects

- Particle disintegration and reintegration, with intensity, duration, particle size, travel and replay controls.
- CROP with four independent margins, transparent removal or stretching the selected area to the fixed output canvas.
- Frame transform with separate X/Y scaling, offsets, arbitrary rotation and horizontal/vertical flips.
- Crop and transforms process the finished stream, including attached media and standalone particles. Transparent exposed areas support the virtual chroma key color. Existing presets remain compatible.
- Preserve processed-frame alpha during event postprocessing and use premultiplied resampling for soft transparent edges.

There are now 21 post-effects. Russian and English controls include reset actions for crop and transforms.

## Validation

Local Release builds, the complete functional suite with Direct3D WARP, OBS page logic tests and Russian/English UI smoke checks passed. Checks cover alpha handling, geometry, particles, event transitions, settings roundtrip and presence demand without OBS. Screenshots and intermediate particle frames were visually inspected. Real camera/OBS/receiving-app acceptance and performance remain manual checks.

## Downloads

Choose the x64 **Setup** installer or extract the entire **Portable** ZIP. The .NET runtime and recognition models are included. SHA-256 checksums and three demonstration videos are attached.

Windows 10 2004 (19041) or newer is required. The optional virtual camera requires Windows 11; installing or updating its user-mode component requests administrator access.

[README](https://github.com/Tor-del/APEX-CameraD#readme) · [Русский](https://github.com/Tor-del/APEX-CameraD/blob/main/README.ru.md) · [API](https://github.com/Tor-del/APEX-CameraD/blob/main/docs/API.md)
