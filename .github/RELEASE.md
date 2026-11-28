# APEX CameraD 1.3.10

Native Windows camera effects, local recognition and streaming output, built with C# / WPF and Direct3D 11. No embedded WebView2.

## Faster browser output and refreshed icon

- Replace the WPF live-output PNG encoder with a reusable streaming encoder that favors low latency while preserving exact colors and transparency. The existing browser URL and PNG transport stay compatible.
- A local synthetic benchmark measured approximately four times faster encoding: 94.90 to 24.27 ms at 720p and 208.36 to 51.99 ms at 1080p. PNG messages were about 1.6 times larger. These figures measure encoding only, not end-to-end OBS FPS.
- Add exact-pixel, transparency, chunk-integrity and buffer-reuse checks, plus an opt-in encoder benchmark.
- Refresh the existing blue camera icon with translucent layered glass, polished edges and Liquid Glass inspired highlights. Include all nine Windows icon sizes.
- Render the startup splash and guide welcome screen from the same icon asset. The installer refreshes Start menu and existing desktop shortcuts using a versioned icon path and asks Explorer to refresh its cached information.

The FPS improvement has not been measured with a physical camera in OBS.

## Features

- Process camera video with 17 effects, background removal/replacement, output masks and landmark-attached images or videos.
- Send processed video to an OBS Browser Source with transparency, or use the optional Windows 11 virtual camera.
- Recognize 478 face landmarks, up to two 21-point hands and 17 body landmarks. Configure named gesture rules and integrate other apps through an approved local REST / WebSocket API.
- Use demand-driven capture, bounded camera recovery, clear red error actions and a rounded versioned startup splash.
- Follow the offline Russian/English Getting started guide. New installations inherit the installer language; portable builds use a supported Windows UI language or English.

## Downloads

Choose the x64 **Setup** installer or extract the entire **Portable** ZIP. The runtime and models are included. SHA-256 checksums and three demonstration videos are attached.

Windows 10 2004 (19041) or newer is required. The optional virtual camera needs Windows 11 and an administrator prompt for installing/updating/removing its user-mode component. If offered, update an existing component in the Virtual camera page. Camera access and compatibility with receiving applications depend on the device and Windows permissions.

See the [README and videos](https://github.com/Tor-del/APEX-CameraD#video-walkthrough), [recognition / API overview](https://github.com/Tor-del/APEX-CameraD#recognition-and-app-integrations) and [API documentation](https://github.com/Tor-del/APEX-CameraD/blob/main/docs/API.md).

Automated functional, native-stream and UI checks use public fixtures and synthetic capture; no physical-camera performance benchmark was run.
