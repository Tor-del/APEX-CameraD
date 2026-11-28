# APEX CameraD

Native Windows camera effects and local recognition for OBS.

[Download for Windows x64](https://github.com/Tor-del/APEX-CameraD/releases/latest) · [Русский](README.ru.md) · [API](docs/API.md)

APEX CameraD captures your webcam, processes the image with Direct3D 11, and sends it to an OBS Browser Source. Face, hand and upper-body recognition run locally through ONNX Runtime / DirectML. The desktop interface uses C# and WPF; no WebView2 installation is needed.

## Install and connect OBS

Download the x64 installer from Releases, or extract the **entire** portable ZIP and run `APEX CameraD.exe`. The .NET runtime and all recognition models are included. Windows 10 version 2004 (19041) or newer, x64, a Direct3D 11 GPU and desktop camera permission are required.

1. Select a camera, format, resolution and frame rate. Supported modes load automatically. Resolution, FPS and format share one row. Changing the device or capture mode while running briefly stops and restarts capture.
2. Start the camera. Preview can be detached into an always-on-top window.
3. Open **OBS output**, copy the Browser Source URL and paste it into OBS. Keep the URL private: it contains your output key.
4. Enable background transparency in OBS as needed. Opacity and the optional absence placeholder are configured on the OBS page.

Camera and recognition are off on first launch. Each recognition module has its own Auto / CPU / GPU setting, result rate and confidence threshold. Segmentation starts only when a background or effect needs it. Preview landmark lines are diagnostic and do not appear in OBS; media attached to landmarks appears in both preview and OBS.

## Effects and media

Add collapsible effect cards and use their eye buttons to toggle them: chromatic aberration, glitch, scanlines, vignette, black and white, color correction (gamma, contrast, brightness, hue), letterbox, sepia, selective color, film grain, posterization, pixelation, outlines, cartoon fill and person aura. Most effects can target the person, background or whole frame. Letterbox covers the whole frame. Effects use a fixed processing order. Cartoon fill uses edge-aware smoothing and hue-preserving tonal quantization; outlines add adjustable colored edges after the fill. Both respect the selected segmentation region and preserve alpha. Aura adds a soft colored halo around the person, with radius, intensity, pulse frequency and pulse amount. It automatically enables segmentation and adds alpha outside the silhouette on transparent backgrounds. Media attachments are composited afterwards.

Background modes include original, transparent, blur, solid color, image and video. Add multiple images or silent looping videos to face landmarks, hands or body bones, with offset, scale and rotation. Missing or stale tracking hides the corresponding attachment.

## Virtual camera (experimental)

On Windows 11, open **Virtual camera**, install the native component once (administrator prompt), then enable it and start camera capture. Select **APEX CameraD Windows Virtual Camera** in a receiving application. Output is 1280 × 720 at 30 FPS, NV12 / RGB32; aspect ratio is retained and transparency becomes black. No kernel driver, test-signing mode or certificate installation is used. The component can be removed from the same page. The virtual device exists only while enabled in this app.

The unsigned component can be blocked by Windows or organization security policy. Native format conversion and the frame channel are tested without registration; installation, camera enumeration and receiving-app compatibility still require manual acceptance. This output is experimental.

When no OBS page is connected, PNG encoding and browser-only absence segmentation stop. Virtual camera output consumes native BGRA frames independently of browser FPS. Native copies occur only while a receiving application requests frames. Capture, recognition and effects still run when another active output requires them; the local API server remains available.

## Gestures and integrations

Face, hand and body pages contain named rules for supported gestures. Add, rename, disable or delete rules, choose the side and adjust threshold, hold time and cooldown. A brief highlight confirms a trigger. Creating a rule reuses an existing recognizer; it does not train a new model. Smile detection is experimental geometry estimation.

An integration requests local API access and may propose up to 16 named gesture rules in that request. A consent dialog lists its permissions and proposed rules before any are installed. Approved apps receive their own token and rule IDs. Camera and recognition are not enabled by approval. Revoking access removes that app's rules and disconnects its API sessions. See [the API contract](docs/API.md) and [examples](examples).

## Settings and updates

Settings include language, theme, start minimized, start with Windows and close confirmation. Both startup options are off by default. Closing asks for confirmation with a **Don't ask again** checkbox; the confirmation can be restored in Settings. Closing to the tray is optional; its confirmation also offers Exit.

**About** shows the installed version and checks GitHub Releases for updates. The same update dialog is used at launch and for manual checks: download installer, not now, or skip this release. Downloads open directly from GitHub in your browser; installation remains under your control. Local camera processing works offline.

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
