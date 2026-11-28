# Verification

The release checks use public NASA / MediaPipe image fixtures and synthetic pixels and media. They do not access a physical camera, launch OBS, modify Windows startup registration or benchmark performance.

Functional checks cover settings and deletion persistence, gesture confidence/hold/cooldown/side filtering, face/hand/upper-body ONNX inference, segmentation, hardware Direct3D rendering and all fourteen effects, alpha and scoped composition, media attachment geometry, API authorization and WebSockets, consent-only integration registration, owner lifecycle, duplicate names, denied/failed requests, output credentials, reset preservation and restart argument handling. GitHub CI runs the renderer tests with Direct3D WARP.

The OBS page has a Node.js DOM/WebSocket/fetch test harness for CSS opacity, absence replacement, media changes and credential failures. This validates page logic without claiming OBS/CEF hardware acceptance.

WPF smoke checks use a separate test profile. They visit all pages and themes, render effect previews, validate conditional controls, gesture names/deletion and transient activity, inspect consent/update/close dialogs and exercise native synthetic video overlays. Reset and parent-process restart handoff use the isolated profile.

Physical camera/device-profile compatibility, an actual OBS scene, codec coverage for arbitrary user files, clean-machine installation and a long streaming session still require manual acceptance. No independent accuracy claim is made for experimental smile detection or upper-body poses outside the supplied fixtures. A build passing automated checks does not establish those hardware results.

Stylization checks cover selected ink color and width, flat regions, detail smoothing, large edges, zero-intensity bypass, person/background isolation, soft alpha, prevention of cross-region color bleed and combined fill/outline rendering. The hide confirmation offers a direct Exit choice; UI smoke checks equal button heights and the selected close action.
