# APEX CameraD 1.3.18

- Framing and source crop now have dedicated interactive editors with draggable handles, exact numeric fields, reset, Apply and Cancel. The main camera page keeps compact enable and Edit controls.
- Automatic crop output selects the smallest standard canvas containing the selected area: 630 × 450 becomes 640 × 480. Preset outlines and selections stay within the source, including Full HD. Magnetic resizing is off by default; moving the selection is always free.
- Editor previews are prepared in the background at a bounded display size while coordinates retain source-pixel precision. Cached guide labels and coalesced field updates reduce UI stalls during dragging.
- OBS setup detects running windows, supports selection by title/PID and loads destination scenes. Starting OBS and adding a source use separate dialogs with automatic readiness detection and focus return. Stopped OBS can be configured automatically; enabling control in a running instance offers a normal restart.
- OBS sources are added or updated without duplicates. Virtual-camera sources receive a matching Chroma Key filter; renamed filters are reused and existing tuning is preserved. Successful setup closes the dialog and shows an Added or Updated confirmation. Browser sources can also be exported for scene-collection import.
- Active virtual-camera consumers retain their negotiated format while the native component fits changed frames into it. The source-size notice appears after Apply only when output dimensions really changed; the portrait warning appears only for portrait Exact crop output.
- The installer selects virtual-camera installation by default on supported Windows. Browser output remains off by default. Windows autostart now uses the existing --startup switch to launch into the tray without a splash.
- The splash gains a gradient, soft window shadow and subtle icon motion that respects app and Windows animation preferences. The update dialog has a clearer layout.

Choose the x64 Setup installer or extract the entire Portable ZIP. The .NET runtime and recognition models are included. SHA-256 checksums and demonstration videos are attached.

Windows 10 2004 (19041) or newer is required. The optional virtual camera requires Windows 11 and administrator access to install/update its user-mode component.

Validation: functional tests, OBS page checks, UI smoke in both themes and local installer compilation. OBS integration and automatic configuration were checked with test servers/configs; real receiving-app behavior, foreground activation, OBS restart and UAC acceptance remain manual checks.

[README](https://github.com/Tor-del/APEX-CameraD#readme) · [Русский](https://github.com/Tor-del/APEX-CameraD/blob/main/README.ru.md)
