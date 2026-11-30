# APEX CameraD

[![CI](https://github.com/Tor-del/APEX-CameraD/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Tor-del/APEX-CameraD/actions/workflows/ci.yml)
[![Latest stable release](https://img.shields.io/github/v/release/Tor-del/APEX-CameraD)](https://github.com/Tor-del/APEX-CameraD/releases/latest)
[![Windows 10 2004+ x64](https://img.shields.io/badge/Windows-10%202004%2B%20x64-0078D4)](APEX.Camera.csproj)
[![.NET 10 / WPF](https://img.shields.io/badge/.NET-10%20%2F%20WPF-512BD4)](APEX.Camera.csproj)

Native Windows camera effects and local recognition for OBS.

[Download for Windows x64](https://github.com/Tor-del/APEX-CameraD/releases/latest) · [Русский](README.ru.md) · [API](docs/API.md)

APEX CameraD captures your webcam, processes the image with Direct3D 11, and sends it to an OBS Browser Source. Face, hand and upper-body recognition run locally through ONNX Runtime / DirectML. The desktop interface uses C# and WPF; no WebView2 installation is needed.

## Video walkthrough

Camera → post-effects → transparent background → OBS Browser Source. Click the preview to play the complete English walkthrough on GitHub.

[![Watch the full walkthrough](docs/media/overview-en.png)](https://github.com/Tor-del/APEX-CameraD/blob/main/docs/media/overview-en.mp4)

https://github.com/user-attachments/assets/6af234f5-1a65-4267-ae43-e9dd5f800f8a



## Install and connect OBS

Download the x64 installer from Releases, or extract the **entire** portable ZIP and run `APEX CameraD.exe`. The .NET runtime and all recognition models are included. Windows 10 version 2004 (19041) or newer, x64, a Direct3D 11 GPU and desktop camera permission are required.

1. Select a camera, format, resolution and frame rate. Supported modes load automatically. Resolution, FPS and format share one row. Changing the device or capture mode while running briefly stops and restarts capture.
2. Choosing a camera starts capture automatically. Use Start camera to resume after an explicit stop. Preview can be detached into an always-on-top window.
3. Open **OBS output**, copy the Browser Source URL and paste it into OBS. Keep the URL private: it contains your output key.
4. Enable background transparency in OBS as needed. Opacity is configured on the OBS page. **Leaving and returning** configures absence replacement and an independent away effect group for both outputs.

If another app takes camera control or frames stop arriving, capture stops with an error; close that app's physical-camera preview or select APEX CameraD there, then retry capture. Up to three automatic retries use 5/10/20-second backoff while there is a consumer; Retry remains available. Known ownership conflicts can fall back to shared read-only capture, using the mode controlled by the other app. Capture runs in a bounded helper process so a stalled driver cannot leave the desktop waiting indefinitely.

Camera and recognition are off on first launch. Each recognition module has its own Auto / CPU / GPU setting, result rate and confidence threshold. Segmentation starts only when a background or effect needs it. Preview landmark lines are diagnostic and do not appear in OBS; media attached to landmarks appears in both preview and OBS.

**Add source to OBS…** detects running OBS windows and lets you choose a window by title and PID, then a scene (the first is selected initially). When OBS is stopped, a separate launch dialog enables its control server with password authentication, starts the process and waits for a usable scene list. It then closes and automatically opens the import dialog with the launched window and first scene selected, returning focus to the app. Launch and Add source remain separate actions in separate dialogs. Running OBS with control disabled offers a normal restart; it is never force-killed, and streaming or recording is not automatically resumed. The original config is backed up as config.json.apex-backup and unrelated settings are preserved. Other OBS copies sharing that config must be closed first. Port and password are read automatically, never saved in APEX CameraD, and port ownership is checked against the selected PID. Manual connection settings remain under Advanced. Browser sources can also be exported to JSON for Scene Collection → Import without WebSocket. Successful setup closes the dialog and shows an eight-second green confirmation distinguishing Add from Update; failures keep the dialog open for retry. Repeated setup updates existing sources without duplicates; successful browser setup enables browser output, which is initially off.

Adding a virtual camera source also creates or updates a matching OBS Chroma Key filter and enables the same color in the app’s virtual output. Repeated setup reuses renamed chroma filters and preserves their threshold and softness settings.

The installer selects **Install virtual camera** by default. On Windows 11 it requests administrator access to install the component; the installed camera is enabled when the application starts. Portable users can install it from Virtual camera settings.

Run with `--startup` to launch directly into the tray without the splash screen. **Start with Windows** registers this command automatically and leaves ordinary startup preferences unchanged.

Setup offers **Add to Windows startup**, unchecked by default. Selecting it enables the same setting in the application. Ordinary visible launches show the splash for at least two seconds without blocking the interface; the welcome guide and update check wait until it closes.

The main Camera page keeps only enable and Edit controls for Framing and Source crop. Their dialogs contain a handle-based preview, a row of exact numeric inputs, Reset and separated Cancel/Apply actions. Source crop has four pixel margins and output size; framing has zoom, position, mirror and rotation. Numeric editing also works with capture stopped. Reset affects only the draft until Apply. Optional labeled standard-size outlines support Magnetic resizing. Magnetic is off by default and only snaps corner resizing; moving the region is always free. Snapping is disabled while the outlines are hidden. Guides never appear in video output.

## Effects and media

Add collapsible effect cards and use their eye buttons to toggle them: chromatic aberration, glitch, scanlines, vignette, black and white, color correction (gamma, contrast, brightness, hue), letterbox, sepia, selective color, film grain, posterization, pixelation, outlines, cartoon fill, person aura, VHS line jitter, output masks, static particle disintegration, crop and frame transforms. Film grain has independent drift speed, direction and pattern refresh controls. VHS shifts horizontal bands with adjustable displacement, band height and animation speed. Most effects can target the person, background or whole frame. Letterbox covers the whole frame. Effects use a fixed processing order. Cartoon fill uses edge-aware smoothing and hue-preserving tonal quantization; outlines add adjustable colored edges after the fill. Both respect the selected segmentation region and preserve alpha. Aura adds a soft colored halo around the person, with radius, intensity, pulse frequency and pulse amount. It automatically enables segmentation and adds alpha outside the silhouette on transparent backgrounds. Media attachments are composited afterwards.

CROP trims left/right/top/bottom margins, leaving transparent areas or stretching the selected region to the canvas. **3D frame transform** rotates the finished image as a perspective plane around X/Y/Z, with independent X/Y scale, X/Y offsets, Z depth and horizontal/vertical flips. Axis controls are grouped by scale, position and rotation. Existing presets retain their original 2D result. Both effects process attachments and standalone particles without changing source settings or output resolution. Crop runs before frame transform; presence transitions follow both. Empty areas remain transparent for OBS and use the selected virtual chroma key color when enabled.

**Pencil drawing** offers graphite and colored pencils, with stroke width, detail, contrast, hatching/texture and intensity controls. It can affect the frame, person or background, including the separate away-effect group, and preserves transparency. Its texture stays stable between frames. See [controls, projection and tests](docs/ART-EFFECTS.md).

**Stained glass** builds stable irregular panes with adjustable pane size, lead width/color, saturation and color levels. **ASCII characters** builds the picture from ` .:-=+*#%@`, with colored/monochrome characters, character size, contrast and light/dark paper. Both support frame/person/background scopes and the away-effect group, preserve source alpha, and require no font installation or extra model.

Particle disintegration is static: the amount slider selects a dispersion stage without animation. **Leaving and returning** has an independent list of the same effect types, with separate apply/remove durations. **Keep camera** overlays it on the normal live video. The independent **Return delay** (0–60 seconds, initially 0) requires continuous presence before normal output begins to return. Disappearing again, unknown detection or a capture gap resets that countdown. Removal of away effects and optional return assembly start after this delay; their animation durations remain separate. A separate checkbox assembles only the returning person, with its own duration, particle size and travel. Away parameters never read ordinary effect cards; old selections are migrated once.

In **Show instead**, select **Last frame without a person** to retain the latest image detected as empty throughout the return delay and effect removal. The live person is not blended in early. If a verified empty image is unavailable, output stays transparent; presence status shows whether the image has been saved. This is a frozen snapshot, not live person removal; empty-scene verification depends on segmentation. Particle assembly starts after removal finishes in this mode. **Keep camera** remains the ordinary live stream. The former enabled clean-camera checkbox is migrated automatically to the new menu item. This applies to OBS and virtual-camera output.

This mode has **Frame update interval, seconds** (1–60, default 2). New snapshots wait for one second of further empty-scene confirmation before replacing the previous image. Raw foreground evidence cancels a pending snapshot before smoothed presence switches to present; unknown or stale detection cancels it too. Recognition frequency is unchanged. The timing reduces entry leakage but cannot correct persistent segmentation errors.

**Camera / Source crop** trims pixel margins before recognition, framing and effects without changing physical capture mode. Automatic output chooses the smallest standard canvas containing the selected region: 630 × 450 becomes 640 × 480. If no preset fits, the exact even crop size is retained. Exact crop, original source size and manual standard canvases remain available. Resolution outlines follow the selection center but stop at the image edges, including Full HD. Selections are also constrained to the source image. A red portrait warning is shown only in Exact crop mode when width is smaller than height. Connected virtual-camera formats are retained while consumers are active; native rendering fits new frames into the existing stream. After all consumers disconnect, the device format updates following a debounce. A separate notice appears after Apply only when source cropping really changed the output dimensions; unchanged dimensions, Cancel and Framing do not show it. The separate Crop post-effect preserves its output canvas.

Background modes include original, transparent, blur, solid color, image and video. Add multiple images or silent looping videos to face landmarks, hands or body bones, with offset, scale and rotation. Missing or stale tracking hides the corresponding attachment.

## Virtual camera (experimental)

On Windows 11, open **Virtual camera**, install the native component once (administrator prompt), then enable it and start camera capture. Select **APEX CameraD Windows Virtual Camera** in a receiving application. Virtual output resolution and frame rate follow the camera source, including output rotation, in NV12 / RGB32; transparency becomes black by default. Enable **Chroma Key** in Virtual camera and choose a palette color to replace transparent areas, including soft edges, on that output. Changing the source format restarts the virtual device, and receiving apps may need to reconnect. Browser output also transmits source-sized frames; OBS scales them to its configured Browser Source size. The browser FPS limit remains independent. No kernel driver, test-signing mode or certificate installation is used. The component remains installed across app exits and only needs updating when its bundled version changes. One Enable virtual camera checkbox installs/starts the component; clearing it stops output and removes the component. An outdated registered component updates automatically at startup with UAC; an Update action remains available for retry. Removal unregisters it immediately; files still held by receiving applications are cleaned up after a Windows restart. The application uninstaller also removes this optional component with an administrator prompt; canceling that cleanup cancels uninstallation. Deleting a portable folder does not run cleanup: remove the component from the app first. The virtual device exists only while enabled in this app. Its state is remembered: if enabled, it is restored at launch. A remembered source is armed for demand: it opens only for visible preview, an OBS page, a virtual-camera reader or an active recognition subscription. When minimized/hidden with no consumers, physical capture stays off, including at Windows startup. Disconnecting the last consumer pauses capture; reconnecting resumes it. An explicit source stop remains respected. First-time component installation remains explicit.

The unsigned component can be blocked by Windows or organization security policy. Native format conversion and the frame channel are tested without registration; installation, camera enumeration and receiving-app compatibility still require manual acceptance. This output is experimental.

When no OBS page is connected, PNG encoding stops. Presence segmentation stays active for visible preview or a virtual-camera consumer. Virtual camera output consumes native BGRA frames independently of browser FPS. Native copies occur only while a receiving application requests frames. Capture, recognition and effects still run when another active output requires them; the local API server remains available.

## Recognition and app integrations

Recognition runs locally. Enable each module separately and choose Automatic, CPU or GPU / DirectML processing.

| Module | Landmarks and supported events |
| --- | --- |
| Face | 478 landmarks around the eyes, iris, lips, nose and face outline; face position and roll. Smile (experimental), mouth open, both eyes closed and wink. |
| Hands | Up to two hands, 21 landmarks each, left/right side and confidence. Thumbs up, open palm, fist and victory / V. |
| Body | 17 body landmarks, including head, shoulders, elbows and wrists; upper-body input without visible legs. Arm-raised rules for either, left or right arm. |
| Person / background | Automatic segmentation when a background mode or a person/background effect needs it. |

[![Watch the English recognition and API demonstration](docs/media/recognition-en.png)](https://github.com/Tor-del/APEX-CameraD/blob/main/docs/media/recognition-en.mp4)

**[Watch recognition and the API in action — English](https://github.com/Tor-del/APEX-CameraD/blob/main/docs/media/recognition-en.mp4).** The recording uses public test images, real model inference and an approved client receiving actual WebSocket events. It shows face landmarks, all four hand gestures, upper-body tracking, rule settings and integration consent. Diagnostic landmark lines stay out of the OBS / virtual-camera output. Landmark-attached images and videos can appear in the processed output.

Name, add, rename, disable or delete gesture rules; adjust the side, threshold, hold time and cooldown. A brief highlight confirms a trigger. Custom rules reuse a supported gesture; they do not train a new model. Smile and body-pose rules use geometric estimates and may need adjustment for your framing; this is not general emotion or gaze recognition.

Other applications can request local REST / WebSocket API access. A consent dialog lists permissions and any proposed named gesture rules before approving the integration. Approved apps receive individual tokens; approval never enables the camera or a recognizer. Integrations can subscribe to landmark data or named gesture events, filter by left/right hand, and—with control permission—change effects or activate presets. Revoking access disconnects the app and removes its owned rules.

For example, after pairing, subscribe to a right-hand thumbs-up:

```javascript
const events = new WebSocket(
  `ws://127.0.0.1:17381/api/v1/events?token=${encodeURIComponent(token)}` +
  "&types=recognition&names=hands_thumbs_up&side=right"
);
events.onmessage = ({ data }) => console.log(JSON.parse(data));
```

See the [API contract and pairing protocol](docs/API.md) and [integration examples](examples).

## Settings and updates

Settings include language, theme, start minimized, start with Windows and close confirmation. Both startup options are off by default. Closing asks for confirmation with a **Don't ask again** checkbox; the confirmation can be restored in Settings. Closing to the tray is optional; its confirmation also offers Exit.

**About** checks stable GitHub Releases. Notifications wait for a visible, active main window. **Download and install** (Enter) downloads with progress and cancellation, verifies SHA-256, saves your data and restarts through a separate installer helper. Network or verification errors leave the app running with retry and manual download available. Settings, language, shortcuts and startup choices are preserved; Windows is never automatically restarted. Distribution builds can hide both download buttons and disable the mechanism with `-p:EnableDirectUpdates=false`. See [update architecture, build flag, logs and tests](docs/UPDATES.md). Local camera processing works offline.

The Presets page highlights the active preset and saves its changes automatically. Use the checkbox before a preset name to switch; unchecking it keeps working settings without preset autosave. Clicking the name does not activate it; its three-dot menu contains Duplicate, Rename, Export and Delete. New and Import create inactive entries. Switching saves the previous preset first; UI preferences and credentials remain global. At least one saved preset is retained. Reset creates a fresh active preset while preserving the saved ones.

Configuration is stored in `%LOCALAPPDATA%\APEX CameraD`. Resetting current settings restarts the app and disables Windows startup; saved presets and API/OBS credentials are retained. Media files are never deleted. There are no global hotkeys.

## Build

Install the .NET 10 SDK, Visual Studio 2022 or 2026 C++ build tools, CMake (4.2+ for VS 2026) and Windows SDK 10.0.26100, then run in PowerShell:

```powershell
./scripts/Install-Models.ps1
./scripts/Build-VirtualCamera.ps1
dotnet build -c Release
dotnet run --project tests/APEX.Camera.Tests.csproj -c Release
node tests/obs-page.test.cjs
./installer/build.ps1
```

Packaging requires Inno Setup 6 (`ISCC.exe` on PATH, or pass `-Compiler`). The build script produces a self-contained installer, portable ZIP and SHA-256 checksums in `artifacts`. Models download from pinned upstream revisions and are checked against `models/manifest.json`.

GitHub Actions builds and checks Windows packages; pushing a `vX.Y.Z` tag matching the project version publishes the installer, ZIP and checksums as a GitHub release. CI uses the Direct3D WARP renderer for deterministic GPU-shader tests without a physical GPU or camera. See [architecture](docs/ARCHITECTURE.md) and [verification](docs/VERIFICATION.md).

## Credits

Created by [Tor-del](https://github.com/Tor-del) with support from **OpenAI Codex**. [Source on GitHub](https://github.com/Tor-del/APEX-CameraD).

Third-party component and model licenses are included in [licenses](licenses) and [third-party notices](docs/THIRD-PARTY-NOTICES.md). Bundled upstream components retain their own licenses.

Output masks clip the final image and attached media using a circle, square, rounded square, star, triangle, diamond, hexagon or image mask, with scale, position, rotation, feathering and inversion. Image masks use alpha automatically when transparency exists, otherwise brightness; the channel can be selected explicitly. Cropped areas are transparent in preview/OBS and black in the virtual camera.

A generated blue-camera brand splash with rounded corners and a version label appears during visible startup. Consumers receive a text-free camera-off icon slate when capture is off, without opening the physical device. The virtual-camera page previews processed output without opening or reserving the virtual device. Camera access failures show a red notice at the bottom with Retry; up to three automatic attempts use 5/10/20-second backoff and require consumer demand. Component-update notices provide a retry action if automatic updating was canceled or failed.

## Getting started guide

How to use (between Settings and About) opens a modal guide without changing the active section. It also appears once at first visible launch. Welcome, Camera, Effects, Background and OBS steps use Russian or English text and offline looping H.264 demonstrations with a public NASA test image. Playback is muted, can be paused and stops when the guide closes. Double-click the demonstration to maximize the window. The OBS step shows the app's copy control and explains adding a Browser Source; its displayed URL is a redacted example.

On a fresh installation, the app uses the Inno Setup language. Portable builds use the Windows UI language if supported (Russian or English), otherwise English. There is no language dialog; an existing saved choice always wins. Interface selectors share the available row width equally.

OBS browser output is disabled by default. Enable it in OBS output; PNG encoding runs only with connected browser clients. A visible preview, native camera reader or recognition subscriber can still demand the shared capture pipeline. Mask shapes include triangle, diamond and hexagon; rounded squares have a 0–100% corner-radius control. An already registered virtual-camera component is automatically updated at startup when its bundled DLL changes, requesting UAC; first-time component installation remains explicit.

Standard output presets and recommendations contain landscape sizes only. A removed portrait preset falls back to the input-size default.

Editor previews are prepared in the background and bounded to 960 × 540 display pixels while numeric values retain original source resolution. Dragging coalesces field updates, guide text is cached, and ordinary main-window preview updates pause while editing to reduce interface stalls.
