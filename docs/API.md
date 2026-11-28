# Local API

Base URL: `http://127.0.0.1:17381`. All endpoints are loopback-only. Non-local Host and foreign browser Origin headers are rejected. Start pairing from the integration's explicit Connect action. The name is self-reported; users should compare the displayed code before approving.

## Pairing and proposed gestures

The two pairing endpoints below are public **on this computer**, not on the Internet. All other `/api` endpoints require an individually approved token. HTTP requests use `Authorization: Bearer <token>`; WebSocket connections use the `token` query parameter.

```http
POST /api/v1/access/requests
Content-Type: application/json

{
  "appName": "My streaming app",
  "scope": "read",
  "gestures": [
    {
      "key": "myapp.like",
      "name": "Like for my streaming app",
      "module": "hands",
      "gesture": "thumbs_up",
      "side": "right",
      "threshold": 0.8,
      "minDuration": 300,
      "cooldown": 1500
    }
  ]
}
```

`scope` is `read` or `control`. The optional `gestures` array contains at most 16 rules. These are named rules for built-in recognizers, not uploaded models, scripts or learned gestures. Names accept up to 80 characters without control characters. `key` starts with a Latin letter and accepts letters, digits, `_ . : -`, up to 64 characters; it must be unique within the request. Side is `any`, `left` or `right` where applicable. Threshold: 0.1–0.95, hold: 0–5000 ms, cooldown: 100–30000 ms. There are at most 256 configured rules in total.

A `202` response contains `requestId`, `requestSecret`, `userCode`, `expiresIn` (120 seconds) and polling `interval` (1 second). Do not log secrets. The consent dialog lists requested permissions and every proposed gesture. Until approved, no rule is installed. Approval never starts the camera or enables recognition.

```http
POST /api/v1/access/token
Content-Type: application/json

{"requestId":"...","requestSecret":"..."}
```

Poll no faster than the stated interval. `202` means pending; `429` means slow down, `403` declined, `410` expired, `404` unknown/consumed request. Successful `200` returns the token **once**:

```json
{
  "state": "approved",
  "accessToken": "...",
  "scope": "read",
  "clientId": "...",
  "gestures": [{"key":"myapp.like","ruleId":"...","name":"Like for my streaming app"}]
}
```

Keep the token in secure application storage. Only hashes are stored by APEX CameraD. Read scope can subscribe to tracking and events; control additionally permits the effect and preset operations below. Rule registration is available to both scopes, but only as part of the consent request. There is no silent gesture-creation endpoint.

Each rule has a generated `id` and `ownerAppId`; its human name and event key may be edited by the user. Use returned **rule IDs** for reliable subscriptions: different integrations may use the same names. An integration cannot replace another application's rules or recreate a deleted rule without a new consent request. Revoking an application's access disconnects its WebSockets and removes its owned rules. Local user rules remain. Pairing is limited to 6 requests/minute, 3 pending requests and 64 approved applications.

## Recognizers

| Module | Gesture IDs |
| --- | --- |
| `face` | `smile`, `mouth_open`, `blink`, `wink` |
| `hands` | `thumbs_up`, `open_palm`, `fist`, `victory` |
| `pose` | `arm_raised` |

Hands, raised arms and winks support side selection. Smile is an experimental geometric score. Rules apply a confidence threshold, minimum hold duration and cooldown; holding a gesture produces one event until released. A long tracking gap resets the hold. Deleting a rule persists across restarts.

## Read endpoints

- `GET /api/v1/status`: capture, processing, module and connection status.
- `GET /api/v1/capabilities`: effects, recognizers, supported transport and presets. `presetDetails` provides `{id,name}` entries and `activePresetId` identifies the current preset.
- `GET /api/v1/tracking/latest`: 17 body points with confidence and timestamps.
- `GET /api/v1/tracking/face/latest`: 478 face landmarks, contour indices, measurements and head orientation.
- `GET /api/v1/tracking/hands/latest`: up to two hands, side, 21 landmarks, confidence and recognized gesture.
- `GET /api/v1/recognition/rules`: configured rules, names and ownership.

## Events

```text
ws://127.0.0.1:17381/api/v1/events?token=...&types=recognition&ruleIds=RULE_ID
```

`types`: comma-separated `tracking,face,hands,presence,recognition,status`. `hz` limits continuous messages (1–30, default 15); trigger events are queued independently. Optional `names` filters event keys, `ruleIds` filters exact rule IDs, and `side=left|right|any` filters recognized sides. Multiple filters are combined. Omitting filters subscribes to all authorized data.

```json
{
  "type": "recognition",
  "name": "myapp.like",
  "displayName": "Like for my streaming app",
  "ruleId": "...",
  "ownerAppId": "...",
  "module": "hands",
  "gesture": "thumbs_up",
  "side": "right",
  "matchedSides": ["right"],
  "score": 0.93,
  "sessionId": "...",
  "frameNumber": 123,
  "capturedMs": 4567
}
```

All read grants can read recognition rules and events, including ownership labels; this is not an isolation boundary between approved readers. Owner metadata prevents naming ambiguity and controls lifecycle. Points refer to original unmirrored input coordinates; `outputTransform` describes the configured display transform. Stopped/disabled modules clear results instead of retaining stale coordinates.

## Control endpoints

- `POST /api/v1/effects/glitch/trigger`: trigger a configured glitch.
- `PATCH /api/v1/effects/{id}`: update supported fields of an existing effect, without changing its ID.
- `POST /api/v1/presets/{id}/activate`: activate a saved preset; the previous active preset is saved first, the selected ID is persisted, and UI preferences are retained. Camera parameters changing during capture trigger stop/change/start. A busy reconfiguration can return 409.

Effect IDs: `chromatic`, `glitch`, `scanlines`, `vignette`, `monochrome`, `color_adjust`, `letterbox`, `sepia`, `selective_color`, `film_grain`, `posterize`, `pixelate`, `outline`, `cartoon`, `aura`, `vhs`, `mask`, `disintegrate`, `crop`, `transform`. Common fields: `enabled`, `target` (`frame`, `person`, `background`), `intensity` (0–100). Letterbox always uses the whole frame. Main extra fields:

| Effect | Fields |
| --- | --- |
| color_adjust | gamma 0.1–3, contrast / brightness -100–100, hue -180–180° |
| vignette | vignetteRadius 0–1.4, vignetteSoftness 0.01–1.4 |
| letterbox | barHeight 0–45, percentage of each bar |
| selective_color | keyColor #RRGGBB, colorTolerance 0–180°, colorSoftness 0.1–90°, minSaturation 0–100 |
| film_grain | grainSize 1–8 pixels, grainSpeed 0–300 px/s, grainDirection 0–360°, grainEvolution 0–60 Hz |
| posterize | colorLevels 2–32 per channel |
| pixelate | pixelSize 2–100 pixels |
| outline | outlineWidth 0.5–32 pixels, outlineSensitivity 0–100, outlineSoftness 1–100, outlineColor #RRGGBB |
| cartoon | cartoonRadius 1–8 pixels, cartoonSmoothness 0–100, colorLevels 2–32 per channel |

Cartoon fill and outlines run as separate native GPU passes after primary color grading and before media overlays. Cartoon fill runs before outlines, regardless of card order. Intensity 0 bypasses the effect. Person/background targets use transformed segmentation masks; filtering excludes pixels outside the selected region and blends at soft mask edges. Output alpha is retained.

## OBS

`/obs#OUTPUT_KEY` is the Browser Source page; it uses `/video` (PNG WebSocket), `/obs/state` and `/obs/media`. Its output key is separate from integration tokens and does not grant API access. Opacity is applied by page CSS. The absence placeholder is delayed, and errors do not reveal a stale source frame. Output supports up to 8 video and 16 API WebSocket clients.

Additional effect fields: auraColor #RRGGBB, auraRadius 1–160 px, auraPulseSpeed 0–4 Hz, auraPulseAmount 0–100; vhsShift 0–80 px, vhsBandHeight 1–40 px, vhsSpeed 0–5; maskShape circle/square/rounded/star/image, maskImage local path, maskChannel auto/alpha/brightness, maskScale 0.05–2, maskX/maskY -1–1, maskRotation -180–180°, maskFeather 0–40 px, maskInvert boolean.

Leaving/returning settings are shared by preview, OBS and virtual output. They retain the serialized `obs` location:
- `awayEnabled`, `absenceDelay` (0–60000 ms), `awayMode` (`camera`, `transparent`, `color`, `image`, `video`), `color`, `media`.
- `awayEffects`: independent array of ordinary effect options, unique IDs per group, independent parameters/enabled states/target scopes.
- `awayDuration`, `returnDuration` (0–10000 ms): fade the group in/out; zero switches immediately. The group remains active throughout absence. `camera` overlays it on the ordinary processed live stream.
- `returnAssembly`: `enabled` (default false), `duration` (200–10000 ms), `particleSize` (2–32 px), `particleTravel` (20–600 px). Only the returning person is assembled; background stays visible. Independent of group removal and ordinary effects.

Legacy `awayEffect` selections are snapshotted once into `awayEffects`, including former ordinary-card parameters, and enabled. `returnEffect: reintegrate` migrates to the separate checkbox. The old selectors are then cleared; other return selections are superseded by group removal. `transitionDuration` supplies initial migrated durations.

`disintegrate` uses `particleAmount` (0–100 percent), a static stage with no clock/replay. `particleSize` and `particleTravel` remain supported; legacy `particleDuration` is ignored. `reintegrate` is removed from the general catalog.

`image.enabled` and `sourceCrop.enabled` independently bypass source framing/crop while retaining their stored parameters (default true for compatibility). Expanding or collapsing camera controls does not affect either flag.

`sourceCrop` contains integer `left`, `top`, `right`, `bottom` pixel margins in the unmirrored image (0–3838), bounded to actual dimensions with a minimum 2x2 cropped rectangle. Cropped sizes are rounded down to even values for NV12. Preprocessing precedes recognition and rendering; the driver mode stays unchanged. PNG/native output follows crop and subsequent rotation. Updates invalidate old tracking/output generations. Virtual format changes are debounced before device restart.

`virtualOutput`: `chromaKeyEnabled` (default false), `chromaKeyColor` (#RRGGBB, default #00FF00). Affects native publication and its preview. `/obs/state` retains `composited: true` so consumers display the shared PNG stream.

Whole-frame geometry effects:
- `crop`: `cropLeft`, `cropRight`, `cropTop`, `cropBottom` (0–99 percent); opposing margins are proportionally constrained to a combined 99 percent. `cropResize` (default false) stretches the retained rectangle to the fixed output canvas; otherwise cropped pixels become transparent.
- `transform`: `transformScaleX`, `transformScaleY` (10–400 percent, defaults 100); `transformX`, `transformY` (-100–100 percent of output width/height); `transformRotation` (-180–180 degrees, clockwise); `transformFlipX`, `transformFlipY` (boolean).

Both force `target: frame`, support `enabled` and `intensity`, and do not request segmentation. Intensity interpolates crop margins and transform scale/position/angle from neutral; flip toggles apply when intensity is nonzero. They run after attachments, output masks and standalone particles, in crop-then-transform order, before presence transition compositing. Output dimensions stay fixed. Resampling uses premultiplied linear RGBA and transparent borders. These controls also appear in the independent away group.

`sourceCrop.keepOutputSize` (default false) uses the canvas selected by `sourceCrop.outputResolution` after trimming (`source` retains the original capture size). The retained rectangle is aspect-fitted with native image resampling, centered and padded transparently before recognition/effects. Output/native dimensions stay equal to that canvas (plus existing quarter-turn framing) across margin changes. The option persists independently of `enabled` and is retained by Reset source crop. Native camera alpha is ignored inside the fitted image; padding alpha is preserved by rendering and flattened only for virtual output as configured.

Performance diagnostics in status: `renderer.captureFps` / `outputFps` measure capture and rendering; `renderer.renderAttempts` / `cadenceSkips` count candidates and intentional cadence drops; `output.encodedFps` / `framesEncoded` measure PNG publication. `diagnostics.renderMs` / `pngEncodeMs` are the latest stage durations, and `pngCompression` is `fastest` or `none`. Encoded FPS does not measure OBS display FPS.

Browser video requires `browserOutputEnabled=true` (default false). A disabled authenticated video socket stays connected without waking capture or sending PNGs; enabling resumes it. `/obs/state.running` is false while browser output is disabled. Source crop accepts `outputResolution` (`source` by default or a whitelisted `WIDTHxHEIGHT` preset), applied when `keepOutputSize` and source processing are enabled. Mask options add `maskCornerRadius` (0–1, default 0.2) and shapes `triangle`, `diamond`, `hexagon`.

Standard output presets and recommendations contain landscape sizes only. A removed portrait preset falls back to the input-size default.
