The startup splash in 1.3.16 uses native WPF layers: a dark diagonal gradient, subtle blue lighting, a rounded card with a soft window shadow, the unchanged app icon and the product title. While open, the icon gently scales and floats on a 1.4-second auto-reversing loop. Windows reduced-animation/high-contrast settings and the app animation preference disable motion; animation clocks are removed when the splash closes. Startup is never delayed for the animation. SourceSlate.Brand() remains the static guide artwork.

# APEX CameraD splash artwork (1.3.10)

The guide welcome screen is composed by `SourceSlate.Brand()` from the exact current `Assets/app-icon.png`, with a flat dark background and native Segoe UI product title. No glow or halo is drawn behind the camera. This keeps the Liquid Glass icon identical across the application and splash instead of using a separately redrawn camera. The rounded window and runtime version remain in `StartupBrand.Show()`.

The previous separately generated `Assets/brand-splash.png` has been removed. Historical generation notes follow for provenance only.

## Previous splash

Generated with the built-in image_gen tool. Reference: `Assets/app-icon.png`.
Project asset: `Assets/brand-splash.png`. Used by the desktop splash and the guide welcome page. Streamed standby frames use the separate text-free app icon.

Final prompt:

Create one polished Windows application splash brand image, landscape 16:9, for the webcam application APEX CameraD. The attached image is a STYLE REFERENCE, not an edit target: keep the recognizable glossy cyan-blue camera body and aperture, with tasteful Fluent Windows 11 lighting, clean modern 3D material. Very dark charcoal background #202020 with a restrained blue/cyan glow, no decorative noise, no extra symbols. Center a balanced composition: modest camera emblem above or beside exact crisp white product wordmark "APEX CameraD". Plenty of negative space, readable at 640x360. No subtitle, no fake UI, no watermark, no additional text. This will be used at startup and as a source-off video slate with status text rendered separately by the app. Make the emblem and wordmark fit within the central 65% of width and upper-middle 65% of height, leave clear dark lower area for localized runtime status.

Current revision: edited with the built-in image_gen tool, using the prior splash as edit target. Final edit prompt:

Use case: precise-object-edit. Edit target: the attached APEX CameraD startup splash image. Preserve the camera icon exactly in its existing position, size, glossy cyan blue style; preserve dark charcoal background, lighting, all typography style and canvas landscape aspect. Change only the vertical position of the existing white title 'APEX CameraD': move it DOWN approximately 85 pixels on this 1672x941 reference, so that there is visibly more breathing room between the icon and text. Keep title horizontal center and same exact spelling, font and size. Do not add any other text, version or elements. Production desktop app splash asset. Maintain crisp high quality.

Final spacing adjustment with built-in image_gen, using the current splash as edit target:

Use case: precise-object-edit. Edit target: current attached APEX CameraD splash. Preserve canvas 1672x941 landscape, existing glossy cyan blue camera icon, its size and position, charcoal background and glow, and the exact white title 'APEX CameraD' typography, size and horizontal centering. Change ONLY title vertical position: move it a further 45 pixels downward from its CURRENT location, increasing icon-to-title spacing slightly. Leave adequate bottom margin. Do not move or redraw the icon. No extra text, no version, no watermark. Maintain crisp desktop splash quality.
