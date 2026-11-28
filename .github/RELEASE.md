# APEX CameraD 1.3.12

## Source crop and camera controls

- Add real source cropping below Framing in Camera. Pixel margins reduce the frame before recognition, framing and effects, without stretching or changing the physical capture mode.
- Show the resulting output size. Cropped dimensions remain even for NV12; virtual-camera format changes are debounced before device restart. Receiving applications may need to reconnect after a size change.
- Collapse Framing and Source crop controls by default. A checkbox before each title enables processing independently of expansion and retains saved parameters while disabled.

## Leaving and returning

- Rename Presence to Leaving and returning and place the away effect list inside its own visual block.
- Give the away group independent effect parameters, enabled states and target scopes, using the same effect types as ordinary postprocessing. Set separate durations for applying and removing the group.
- Add Keep camera to apply the group on top of the normal live stream. It stays active while away and is removed on return.
- Add one separate checkbox to assemble the returning person from particles. Optional assembly settings are collapsed and independent of the away group. When available, the last ordinary absent frame supplies the clean background behind the appearing person.
- Migrate former presence selections once into the independent settings.

## Postprocessing

- Replace animated disintegration/reintegration cards with one static Particle disintegration effect. Its amount slider selects the current dispersion stage without a clock or replay.
- Simplify Crop and Line jitter names. The Crop post-effect still preserves its output canvas, independently of the new source crop.

## Validation

Release builds, the complete functional suite, focused live-pipeline checks, OBS page logic and Russian/English UI smoke checks passed locally. Synthetic capture verifies crop/reset without reopening the physical source and independent away effects without OBS. Native NV12/RGB32 probes cover cropped 1600x900 and 900x1600 formats. Real receiving-app format renegotiation remains a manual check.

## Downloads

Choose the x64 Setup installer or extract the entire Portable ZIP. The .NET runtime and recognition models are included. SHA-256 checksums and demonstration videos are attached.

Windows 10 2004 (19041) or newer is required. The optional virtual camera requires Windows 11 and administrator access for installing/updating its user-mode component.

[README](https://github.com/Tor-del/APEX-CameraD#readme) · [Русский](https://github.com/Tor-del/APEX-CameraD/blob/main/README.ru.md) · [API](https://github.com/Tor-del/APEX-CameraD/blob/main/docs/API.md)
