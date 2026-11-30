# Verification

Pencil drawing, stained-glass, ASCII, return-delay, clean-frame hold and 3D frame-transform checks
are documented in [ART-EFFECTS.md](ART-EFFECTS.md), including GPU/CPU mask agreement,
independent perspective projection, exact glyphs, continuous-presence timing,
legacy preset compatibility and isolated UI smoke.

## Direct updates (1.3.22)

Both EnableDirectUpdates configurations are checked. Synthetic HTTP tests cover
trusted/untrusted redirects, redirect loops, network failure, declared and
streamed size limits, truncated/corrupt downloads, missing/duplicate SHA-256,
cancellation, retry and concurrent-operation rejection. The published apphost's
update UI smoke covers Russian and English, stable dimensions through loading
and errors, primary/default action, both hidden buttons in disabled builds,
repeat clicks and retry/manual-action availability.

The real Inno Setup installer was run in an isolated workspace folder to upgrade
a published 1.3.21 copy to 1.3.22 and restart the actual app with a test profile.
That installer test uses a distinct AppId and excludes uninstall registry,
shortcuts, startup registration and virtual-camera setup. It confirms helper
readiness, parent-exit ordering, rehash rejection after file tampering, abort
after readiness, success/restart logs, installer cleanup, and preservation of
profile language, startup preference and user data. It does not establish
clean-machine installation, all production registry/shortcut permutations, or
recovery from disk failure. See [update details and reproduction](UPDATES.md).

The release checks use public NASA / MediaPipe image fixtures and synthetic pixels and media. They do not access a physical camera, launch OBS, modify Windows startup registration or benchmark performance.

Functional checks cover settings and deletion persistence, gesture confidence/hold/cooldown/side filtering, face/hand/upper-body ONNX inference, segmentation, hardware Direct3D rendering and all seventeen effects, alpha and scoped composition, media attachment geometry, API authorization and WebSockets, consent-only integration registration, owner lifecycle, duplicate names, denied/failed requests, output credentials, reset preservation and restart argument handling. GitHub CI runs the renderer tests with Direct3D WARP.

The OBS page has a Node.js DOM/WebSocket/fetch test harness for CSS opacity, absence replacement, media changes and credential failures. This validates page logic without claiming OBS/CEF hardware acceptance.

WPF smoke checks use a separate test profile. They visit all pages and themes, render effect previews, validate conditional controls, gesture names/deletion and transient activity, inspect consent/update/close dialogs and exercise native synthetic video overlays. Reset and parent-process restart handoff use the isolated profile.

Physical camera/device-profile compatibility, an actual OBS scene, codec coverage for arbitrary user files, clean-machine installation and a long streaming session still require manual acceptance. No independent accuracy claim is made for experimental smile detection or upper-body poses outside the supplied fixtures. A build passing automated checks does not establish those hardware results.

Stylization checks cover selected ink color and width, flat regions, detail smoothing, large edges, zero-intensity bypass, person/background isolation, soft alpha, prevention of cross-region color bleed and combined fill/outline rendering. The hide confirmation offers a direct Exit choice; UI smoke checks equal button heights and the selected close action.

Preset checks cover active autosave, selection/name persistence across restart, duplication, deletion guards and reset without overwriting saved presets. Camera reconfiguration ordering is tested through injected operations; physical stop/reopen behavior requires manual hardware testing. UI smoke checks the read-only OBS URL with two icon actions, read-only gesture types in all modules, the camera quality row, preset selection and timer-driven autosave. Virtual camera source activation, format enumeration, RGB32/NV12 conversion, bounded shared frame transport, stale-frame black fallback and idle consumer behavior are tested without COM registration or creating a system camera. Actual component installation and external clients require manual acceptance.

Aura checks cover exterior color/alpha, unchanged person interior, radius, zero-intensity bypass, missing mask, pulse limits and letterbox. Cartoon checks also ensure tonal simplification retains RGB ratios. UI checks cover explicit preset activation and the four-action row menu.

Virtual-camera helper lifecycle tests use synthetic child processes: graceful stop, native-stop stall, native-start stall, startup error forwarding and restart after forced stop. They neither register a camera nor access hardware. Stack-only inspection of a running installed copy identified an outstanding VirtualCameraDevice.Stop native call; full memory dumps were not collected.

Physical capture tests use synthetic backend processes for shared access metadata, latest-frame IPC, ownership loss, open/start/stop stalls, cleared output and bounded demand-aware reconnection and explicit cancellation. Native virtual-source probes now start the real in-process source, request a sample, verify black fallback and stop for both formats; each probe has a process deadline to detect lock recursion. Discord and physical-camera conflict acceptance still require a manual check.

Output lifecycle tests cover two cascaded cadence gates on jittered 30-FPS synthetic arrivals, 60-to-30 limiting without catch-up bursts, repeated cached output during reader contention, explicit clear, and locked-file cleanup with an injected deferred-delete recorder. No real pending-reboot registry entries, COM removal, installer execution or driver/service changes are performed by these tests. The installer script is compiled; actual UAC uninstall and Discord frame-rate acceptance remain manual checks.

Loaded-image deletion is additionally tested by loading a copy of the native DLL from the private test directory, verifying deferred cleanup on the Windows access-denied image lock, then unloading and removing that copy. The deferred-delete callback is recorded rather than applied to the system.

Resume checks cover global persistence, source-before-virtual ordering, virtual-only restore and disabled restore. VHS checks cover horizontal movement, row/alpha preservation, zero-displacement bypass and region isolation. Grain checks cover static noise, configured right/down drift and independent refresh. Native probes cover 720p30, 1080p60 and portrait 720×1280/30 in NV12/RGB32, including sample duration. Discord reconnection after format changes remains manual acceptance.

Demand tests verify hidden startup and profile queries launch no physical capture helper, native/OBS/preview demand resumes an armed synthetic source, final disconnect pauses it and explicit stop remains off. Slate tests decode the text-free opaque icon PNG without camera access. Mask tests cover shape center/corners, inversion, zero intensity, custom alpha images and attachment clipping. UI smoke validates equal-width selectors filling the available row, split Interface / Startup and closing cards and real window close workflows, including cancellation followed by confirmed close and a no-confirmation close request. No real device startup, Windows autostart reboot or Discord hardware test is performed.

Retry checks exercise deadlines, consumer/intent gates, exhaustion, recovery with a synthetic helper and explicit stop. UI smoke also checks bottom action notices, rounded splash clipping and version, and a virtual-output slate preview without registering or opening the virtual device. Preview uses the existing processed frame rather than a MediaCapture client; receiving applications remain independent.

First-run checks cover installer precedence, supported Windows UI languages and English fallback, preserving saved preferences across reinstall, and welcome completion across restart/reset. Guide UI smoke decodes all eight Russian/English H.264 clips through WPF MediaElement, checks muted playback and Back navigation, captures every page, and verifies the menu opens a modal without replacing the active section. Recordings use the private image-only helper and assert that the background step obtains a real segmentation mask. No physical device is opened; videos do not modify the clipboard. Installer compilation validates both language-specific hint files; first-install execution remains manual acceptance.

Recognition recording verifies real 478-point face inference, all four hand gestures, 17-point upper-body pose and authenticated WebSocket events after actual consent. No physical capture or user configuration is used. Workflow smoke checks red error-action backgrounds. README videos are complete MP4s with repository preview links; automation attaches them and removes old releases only after successful publication, scoped to the explicit current-version plan.

Streaming PNG checks decode randomized BGRA frames through the independent Windows PNG decoder, verify exact RGB/alpha values across changing dimensions, validate every chunk CRC with a separate bitwise implementation, reject incomplete buffers and verify that buffer reuse cannot modify earlier messages. Live browser output uses a reusable Sub-filter encoder with adaptive fastest/uncompressed zlib; the wire format remains PNG. Compression favors encoding latency over file size.

Run `dotnet run --project tests/APEX.Camera.Tests.csproj -c Release -- --benchmark-png` for an opt-in comparison with the previous WPF encoder. It uses the public astronaut fixture resized to 720p/1080p with deterministic RGB noise and varying alpha, five warmup iterations and twenty measured iterations. It reports median/p95 encode time and average message size. One local run measured 94.90 → 24.27 ms at 720p and 208.36 → 51.99 ms at 1080p, with messages about 1.6 times larger. These are encoder measurements on a synthetic workload, not physical-camera or end-to-end OBS FPS results; transport, browser decode and composition must be measured separately.

For 1.3.10, the nine-frame Liquid Glass ICO was rebuilt and previewed at 16–128 pixels on light/dark backgrounds. UI smoke rendered the startup splash from the same PNG asset and verified its rounded clipping; the resulting screenshot was visually inspected. The installer and portable archive compiled successfully. Installer shortcuts explicitly use a versioned ICO path, preserve/update an existing desktop shortcut when its optional task is unchecked, and request an Explorer refresh. Compilation validates the Pascal script; a real upgrade installation and pinned-taskbar icon acceptance remain manual checks.

Leaving/returning and crop: `--test-presence` checks static amount invariance, alpha endpoints, person-only assembly, independent persistence/migration, fade/assembly durations and interruption. SourceCropChecks validates exact row copies, immutable buffers, neutral allocation bypass, bounded/even sizes and rotation-aware formats. A continuous synthetic camera verifies live crop/reset and an away monochrome group without OBS or a physical capture restart. UI smoke edits away controls without changing ordinary effects and captures crop/assembly in Russian/English. Native fallback streams cover ordinary, rotated and cropped sizes. Real receiving-app renegotiation remains manual.

Output geometry: `--test-geometry` verifies bounded settings and roundtrip, neutral bypass, all crop margins, crop stretch without border leakage, exact flips, 180-degree rotation, shifts/scales, attachment clipping, chroma key on exposed areas and alpha-safe resampling. The full suite includes these checks. UI smoke edits and resets crop/transform cards in Russian and English and verifies that source-image transforms remain independent.

Camera UI smoke verifies both cards start collapsed, toggling processing retains parameters/expansion, and closing a spoiler does not change enabled state. Away group containment and collapsed return settings are asserted. GPU checks verify disabled framing bypass and clean-plate compositing behind return particles.

Fixed-size crop checks cover canvas dimensions, transparent aspect-fit padding, ignored camera alpha, stable native formats across margins/aspects, persistence and GPU alpha preservation/resampling. Continuous synthetic capture verifies no native format change or 1x1 clear message during fixed-size margin changes. UI smoke tests the new checkbox in both languages and queues synthetic update notices while minimized/hidden, ensuring the window stays hidden and the notice waits. Real OBS hang/recovery acceptance remains manual.

`--probe-output-fps` is an opt-in synthetic capture → hardware render → PNG → local WebSocket measurement (30/60 FPS sources, 30/60 FPS output, 320×180/1080p and the saved effect profile). It uses an isolated server/settings store and never opens a physical camera or changes user settings. One 1080p run improved PNG/WebSocket throughput from 18.7 to 28.2 FPS at a 30 FPS source and from 18.5 to 29.5 FPS at a 60 FPS source capped at 30. This increases loopback traffic to roughly 234–244 MB/s. The saved cropped profile reached about 28–30 FPS. These measurements do not include OBS bitmap decode/composition and do not reproduce the reported 30 → 15 render rate on the other computer. Pixel tests independently decode both compressed and uncompressed PNGs, including varying alpha and frame dimensions.

Standard-canvas checks cover input-size defaults, non-mutating recommendations, no-upscale eligibility, bounded presets, disabled bypass, no-margin resizing, rotation, persistence and live physical-capture continuity. Demand integration connects a real local WebSocket while output is off, enables/disables it, disconnects the client and asserts capture/render/PNG inactivity. GPU tests cover new mask shapes/inversion and rounded-radius endpoints. Startup callback tests cover update-before-capture ordering, no first installation and UAC cancellation. Real UAC/component replacement and receiving-app format acceptance remain manual checks.

Installer uses Inno Setup 6.6+ native dark styling including the title bar. AppMutex was removed because it stops Setup before Restart Manager can offer to close running applications on Preparing to Install; CloseApplications=yes retains the standard confirmation and RestartApplications=no leaves launch to the final user choice. An uninstall-only mutex check retains the prior protection against removing a running app. Compilation validates the directives and Pascal callbacks. Real upgrade closing/replacement remains a manual acceptance check.

Installer startup and splash: functional checks verify that enabling autostart persists the global preference across restart, preserves other settings and the active preset, and does not save an enabled preference when registration fails. Registry calls are substituted in these tests. UI smoke verifies that splash closure waits for the two-second minimum while the dispatcher continues processing work. Installer compilation validates the unchecked localized task and its --enable-startup action; actual Windows login startup remains a manual acceptance check.
