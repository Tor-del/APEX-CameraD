# APEX CameraD 1.3.0

- Rename the product to APEX CameraD with a fresh configuration directory.
- Add an experimental Windows 11 virtual camera: opt-in native component setup, 720p30 NV12/RGB32, no kernel driver or certificate installation. System installation and receiving-app compatibility still need manual acceptance.
- Stop browser encoding and browser-only absence tracking when no OBS page is connected; native output uses its own consumer demand.
- Add person aura with color, size, intensity and pulse controls. Preserve hues in cartoon fill; extend outline width to 32 pixels.
- Refine preset cards with exclusive checkboxes, autosave and per-row action menus. Border OBS icon buttons and move theme/language below General checkboxes.
- Show gesture types as labeled read-only fields. Reopen capture automatically when a running camera's device or quality changes.

Download **Setup x64 EXE** for installation or extract the **entire Portable x64 ZIP**. Both include .NET, recognition models and the optional native component. SHA256SUMS contains checksums.

Requires Windows 10 2004 (19041) or newer, x64 and a Direct3D 11 GPU. Virtual camera requires Windows 11; setup prompts for administrator rights. Unsigned components may be blocked by Windows security policy. Camera and recognition are off by default.

Created by Tor-del with support from OpenAI Codex.
