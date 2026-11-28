# Verification

The release checks use public NASA / MediaPipe image fixtures and synthetic pixels and media. They do not access a physical camera, launch OBS, modify Windows startup registration or benchmark performance.

Functional checks cover settings and deletion persistence, gesture confidence/hold/cooldown/side filtering, face/hand/upper-body ONNX inference, segmentation, hardware Direct3D rendering and all fifteen effects, alpha and scoped composition, media attachment geometry, API authorization and WebSockets, consent-only integration registration, owner lifecycle, duplicate names, denied/failed requests, output credentials, reset preservation and restart argument handling. GitHub CI runs the renderer tests with Direct3D WARP.

The OBS page has a Node.js DOM/WebSocket/fetch test harness for CSS opacity, absence replacement, media changes and credential failures. This validates page logic without claiming OBS/CEF hardware acceptance.

WPF smoke checks use a separate test profile. They visit all pages and themes, render effect previews, validate conditional controls, gesture names/deletion and transient activity, inspect consent/update/close dialogs and exercise native synthetic video overlays. Reset and parent-process restart handoff use the isolated profile.

Physical camera/device-profile compatibility, an actual OBS scene, codec coverage for arbitrary user files, clean-machine installation and a long streaming session still require manual acceptance. No independent accuracy claim is made for experimental smile detection or upper-body poses outside the supplied fixtures. A build passing automated checks does not establish those hardware results.

Stylization checks cover selected ink color and width, flat regions, detail smoothing, large edges, zero-intensity bypass, person/background isolation, soft alpha, prevention of cross-region color bleed and combined fill/outline rendering. The hide confirmation offers a direct Exit choice; UI smoke checks equal button heights and the selected close action.

Preset checks cover active autosave, selection/name persistence across restart, duplication, deletion guards and reset without overwriting saved presets. Camera reconfiguration ordering is tested through injected operations; physical stop/reopen behavior requires manual hardware testing. UI smoke checks the read-only OBS URL with two icon actions, read-only gesture types in all modules, the camera quality row, preset selection and timer-driven autosave. Virtual camera source activation, format enumeration, RGB32/NV12 conversion, bounded shared frame transport, stale-frame black fallback and idle consumer behavior are tested without COM registration or creating a system camera. Actual component installation and external clients require manual acceptance.

Aura checks cover exterior color/alpha, unchanged person interior, radius, zero-intensity bypass, missing mask, pulse limits and letterbox. Cartoon checks also ensure tonal simplification retains RGB ratios. UI checks cover explicit preset activation and the four-action row menu.

Virtual-camera helper lifecycle tests use synthetic child processes: graceful stop, native-stop stall, native-start stall, startup error forwarding and restart after forced stop. They neither register a camera nor access hardware. Stack-only inspection of a running installed copy identified an outstanding VirtualCameraDevice.Stop native call; full memory dumps were not collected.
