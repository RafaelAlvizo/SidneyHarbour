## 1. Files examined

- `Assets/Sidney/Scripts/Game/SidWorld.cs` (all), `Assets/Sidney/Scripts/SidneyDayCycle.cs` (all), `SidAudio.cs`, `SidPerf.cs`, `SidRoom.cs`, `SidGame.cs` (all)
- `SidPlayer.cs` (1–125), `SidWindows.cs` (35–51, `Weather()`), `SidMenu.cs` (173–195), `SidTownLife.cs`, `SidShots.cs` (366–387), `SidData.cs` (38–55), `SidCamera.cs` (greps)
- Grep only: `SidNPC`, `SidWalker`, `SidHUD`, `SidPhone`, `SidGarden`, `SidFishing`, `SidNet`, `SidExpansionAudit`
- `Assets/Sidney/Editor/SidneyGameBuilder.cs` (150–450, including `MakeRain`), `SidneyPipelineTest.cs` (the `SidneyLook` class, 72–140), `SidneySurface.cs` (all), `SidneyPolish.cs` (`Emit` 152–164, `Shell` 842–906, `ClosedRoom` 1334–1342)
- Shaders: `SidneySky`, `SidneyLit`, `SidneyToy`, `SidneyDecal` (all). I also grepped all 21 `.shader` files for rain/wet/ripple.
- Materials: `M_RainFx.mat`, `SidneySky.mat`. I counted which materials and prop `.fbx.meta` remaps use each shader GUID.
- `Sidney.unity`: the RenderSettings header, the Rain GameObject/ParticleSystem/Renderer/Transform (lines 126540–128840), the PostProcessLayer fog block (290416), and the camera.
- `Town/Generated/surface_plan.bytes` (header decoded), `Reports/Sidney/**/play-log.txt`, `checks.txt`, `QualityPass/AUDIT.md`
- Screenshots `QualityPass/play-after/31-rain-heavy.png` and `ExpansionAudit/rain-in-game.png`. These were read from `.git/lfs/objects` because the working-tree PNGs are LFS pointers.

## 2. How it works now

**State.** `SidWorld` (`SidWorld.cs:22`) holds two public floats, `cloud` (0..1) and `rain` (0..1).
- Saved fields: `SidSave.State.weather` (0 clear, 1 cloudy, 2 rain; rolled in `StartDay` :191) and `weatherChoice` (0 Auto, 1 Sunny, 2 Light, 3 Heavy; `SidData.cs:51-52`).
- Many systems read `rain`/`cloud` directly: SidNPC (umbrella above 0.12, go to cafe above 0.5), SidWalker, SidTownLife, SidGarden, SidFishing, SidHUD:232, SidPhone:136, SidShots and SidExpansionAudit.

**Planning.** `PlanShowers()` (:81) is seeded by `day*7349+11`.
- It plans 0–4 showers starting between hour 8.5 and 21.
- Light showers last 0.4–1.5 game hours at strength 0.28–0.45; heavy ones last 0.5–1.2 h at 0.85–1.0.
- `minutesPerSecond = 1`, so one game hour is 60 real seconds. A shower is therefore 24–90 real seconds long.
- `ShowerAt` (:101) ramps each shower in and out over 0.15 h (9 s), adds a ×0.85–1.0 Perlin gust, and returns `soon`, which is only non-zero while `h < from` (0.5 h look-ahead).

**Target.** `WeatherTarget` (:42):
- Manual choices give fixed values: Sunny is cloud 0.15 / rain 0, Light is 0.7 / 0.4, Heavy is 0.95 / 0.95.
- Auto: `clouds = max(baseCloud, .5*soon + .45*max(target,rain) + (target>.6?.15:0))`.

**Update** (`SidWorld.Update` :209):
- `rain` moves toward its target at 0.06/s and `cloud` at 0.03/s.
- `Weather()` runs every frame. Every 0.1 s, `SidneyDayCycle.Apply(h, sun, cloud, rain)` runs, followed by `SidAudio.Tick(h, sea, rain, Indoors, busy)`.

**Menu.** Esc opens `SidMenu.ShowPause` :185, which calls `SidWindows.Weather` :35, which calls `SetWeatherChoice(i)` (:30). That method sets `rain` and `cloud` to the target instantly (no transition), then calls `Weather()` and `Apply`, and saves. Loading a game calls `SetWeatherChoice(s.weatherChoice, false)` (`SidGame.cs:105`).

**Rain particles.** The system is built at editor time by `SidneyGameBuilder.MakeRain` (:391, called at :234) and serialized in `Sidney.unity:126552`. Serialized values:
- Main: lifetime 1.1, speed 14, size 0.03, maxParticles 4000, World simulation, gravity 0, colour (0.75, 0.82, 0.9, 0.35).
- Shape: Box (type 5), scale **(40, 1, 40)**, shape rotation 0.
- Transform rotation **Euler(90, 0, 0)** (quaternion 0.7071, 0, 0, 0.7071).
- Renderer: Stretch, lengthScale 6, velocityScale 0.02, freeform stretching 0.
- Collision, Size, Color-over-lifetime, Noise and Velocity modules are all disabled.
- Material `M_RainFx.mat`: built-in "Particles/Standard Unlit" (fileID 211), `_Mode 2` Fade, colour alpha 0.4, **no `_MainTex`**, camera fading 0, soft particles 0.

`Weather()` (:114) overrides these every frame:
- Emission rate = `inside ? 0 : rain²·2600 + rain·400`.
- `startSpeed = 13 + 7·rain`, `startSize = 0.022`.
- `maxParticleSize = 0.0045` (a fraction of the viewport), `lengthScale = 3.5 + 1.5·rain`.
- Position = `Camera.main + up·8`, set in `Update`. The camera moves later, in `SidCamera.LateUpdate`, so this lags one frame.
- `inside` is `SidPlayer.InInterior` only.

**Splashes.** `MakeSplashes` (:144) is created at runtime:
- Box (26, 0.05, 26) with no rotation, placed at the player's feet + 0.05.
- Speed 0.4–0.9 along local +Z, gravity 1.2, size 0.05–0.11.
- Uses the untextured rain material. Emission is `(rain − 0.2)·900` when rain is at least 0.25.

**Sky** (`SidneySky.shader`, material `SidneySky.mat`, the scene skybox):
- Fixed blue zenith/horizon gradient (lines 81–83).
- Cumulus ring: 15 cells at 2–8° elevation, plus a second layer of 9 cells at 12.6–30°.
- Noise wisps from `_CloudTex` (`T_CloudNoise`). Coverage is `_Cover(0.42) + _SidneyCloud·0.8`.
- `_SidneyRain` only greys the cloud colour (:154).

**Lighting** (`SidneyDayCycle.Apply` :48):
- `clear = 1 − .4·cloud − .25·rain`. Sun intensity is multiplied by `clear`. `shadowStrength = lerp(.42, .64, clear)`.
- Ambient is Trilight; only the sky term is multiplied by `(1 − .15·rain)`.
- Fog is Exponential, density `lerp(.00045, .0016, max(rain, .4·cloud))`. Fog colour does not change with weather.
- Shader globals: `_SidneyNight`, `_SidneyCloud = cloud − .35`, `_SidneyRain`, `_SidneyWind`. No shader reads `_SidneyWind`.
- Camera is Deferred + HDR. PPv2 has one global profile (`SidneyLook.Profile`, PipelineTest.cs:116) and **fog `excludeSkybox: 1`** (scene:290418).
- `SidPerf` renders the sky reflection probe (skybox only, 128 px) every 4 s.

**Wetness.** Only `Sidney/Lit` reacts (:87–90): `wet = max(_Wetness, _SidneyRain·saturate(worldNormal.y))`, albedo ×0.75 and smoothness up to 0.8. There is no lag, no puddles and no ripples. Toy, Skin, Cloth, Hair, Foliage, Water and MeshyPaint ignore rain.

**Audio** (`SidAudio.Tick` :63): `amb_rain = rain·0.7·(indoors ? .5 : 1)` and `amb_wind = .12 + .3·rain`. `indoors` is `SidPlayer.Indoors`, which is `InHome` (the cottage) only.

**Interiors.**
- `SidGame.GoThrough` (:205) teleports the player and sets `player.InInterior = door.interior`. `Teleport` resets it to false (`SidPlayer.cs:77`).
- Rooms are built by `SidneyPolish.ClosedRoom` at **y = −32 − 7·(slot % 4)** (−32/−39/−46/−53), have Sidney/Toy shells, and are toggled by `SidRoom`.
- The player's cottage stands in the town (dollhouse cutaway in `SidCamera`). There `InInterior` stays false and only `Indoors` is true.

**Street data.** `surface_plan.bytes` format: `"SURF"`, then x0 = −420, z0 = −300, res = 0.25 m, nx = 2560, nz = 2240, followed by one byte per cell (0 none, 1 Road, 2 Kerb, 3 Pave, 4 Round). The file is 5,734,424 bytes.
- It is read only by the editor (`SidneySurface.Load/ClassAt/IsRoad/Top`, SidneySurface.cs:27–60; also SidneyRoundaboutPolish).
- Surface heights: RoadY 0.06, KerbY 0.19, PaveY 0.18. The roundabout is handled analytically (centre (−26, 0), road radius 4.6–10.6).
- Meshes are built in 64 m tiles with `M_StreetRoad`, `M_StreetKerb` and `M_StreetPave` (Sidney/Lit, MeshCollider, `reflectionProbeUsage = Off`).
- The plan is not in Resources, so it cannot be read at runtime.

## 3. Defects and root causes

**R1 — Emitter is a vertical sheet through the camera (proven).** This explains the strange clusters, the small "box", the view-dependent density and the huge drops.
- Box shapes emit along local +Z, and the transform's Euler(90,0,0) turns +Z downward. The shape scale is applied before that rotation, so local (40, **1**, 40) becomes **40 m in X × 40 m vertical × 1 m in Z**.
- The result is a 1 m-thick wall running along X. Because it is placed at `cam + 8 m`, it passes through the camera.
- Looking along X, rain shows as a narrow central band; looking along Z, as a sparse curtain; drops within 0.2–0.5 m of the lens become giant bars.
- `rain-in-game.png` ("Weather: Heavy rain") shows exactly one central vertical band. `31-rain-heavy.png` shows sparse, very long streaks close to the camera.
- The fix needs shape scale (40, 40, 1) or, better, no rotation trick at all.

**R2 — Drops appear and vanish in mid-air (proven).**
- The vertical span runs from cam − 12 to cam + 28 m. A drop falls 1.1 s × 13–20 m/s = 14–22 m.
- About 24% of drops spawn underground. Every visible drop is born mid-view, and the ones born above about cam + 19 m die before reaching the ground.
- Colour-over-lifetime and Size modules are off, so there is no fade.
- Camera fading is off (`_CameraFadingEnabled 0`), so near drops cut at the near plane.

**R3 — Clipping through geometry (proven).**
- The Collision module is disabled, so rain passes through roofs, awnings and the cottage.
- `Weather()` only checks `InInterior`, so rain falls inside the cottage while its roof is hidden (cutaway).
- Splashes spawn on a flat 26 × 26 m plane at the player's foot height. That ignores roofs, terrain slope and the sea, and every splash drifts along +Z because the box shape emits along local +Z.
- Splashes are untextured squares.

**R4 — Scale (likely).**
- Width is clamped to 0.0045 of the viewport (about 4 px at 900p) for every drop within about 5 m. That follows from size 0.022 and FOV 52 (screen height ≈ 0.975·d).
- Streak length is about `0.022·(3.5+1.5r) + v·0.02` ≈ 0.5 m in world space at heavy rain, about half the screen height at 1 m distance.
- Suspected: velocity-driven length is not limited by `maxParticleSize`. The screenshot shows ~4 px × 150–250 px bars, which is consistent with this.
- Far drops are 1 px wide with alpha 0.35 × 0.4 = 0.14, so they are effectively invisible. That leaves rain looking sparse except for the near bars.
- The unlit white colour does not darken at night (suspected glow at night).

**R5 — Density curve and caps (proven, minor).**
- Rate goes as rain², so Light (0.4) emits 576/s, about 21% of Heavy (2726/s, about 3000 alive under the 4000 cap).
- Particles are world-space with no look-ahead, so a fast-moving car leaves the sheet behind.
- `GetComponent<ParticleSystemRenderer>()` runs every frame.

**R6 — Abrupt transitions (proven).**
- `SetWeatherChoice` assigns `rain` and `cloud` instantly (:34–35).
- In Auto, ramps take 9–15 s and showers last 24–90 real seconds.
- Leaving a room re-enables full emission instantly, with no prewarm.

**R7 — Rain under a clear sky (proven).**
1. In Auto, `soon` is 0 once `h ≥ from` (:109), so the cloud target during a light shower is `max(baseCloud, .45·0.28–0.45)`, which equals baseCloud = 0.25 on sunny days. That gives `_SidneyCloud = −0.10` and coverage **0.34, less than the default 0.42**. Clouds thin out exactly when rain starts.
2. Even Heavy (cloud 0.95, coverage 0.90) only fills the horizon ring and partial wisps. The zenith/horizon gradient never changes (Sky :81–83), and no overcast deck exists.
3. Fog does not reach the sky (`excludeSkybox: 1`) and its colour stays pastel blue.
4. At Heavy, the sun drops to ×0.38 but `shadowStrength` only goes from 0.62 to 0.50, so crisp shadows remain (visible in `rain-in-game.png`). Ambient is not desaturated, and post grading (saturation +8, temperature +8) is fixed.

**R8 — Interiors are not isolated (proven).**
- `SidWorld.cs:238` passes `Indoors` (cottage) to audio, not `InInterior`. Inside shop rooms, rain, wind and birds play at full outdoor level.
- The `_SidneyRain` global keeps applying inside rooms. Furniture props remap to Sidney/Lit materials (M_Wood ×23, M_WoodWarm ×25, M_Upholstery ×12, M_Quilt ×8 and M_Rug ×2 prop metas), so table tops, beds and rugs go dark and glossy indoors, in the cottage and in shops.
- The global ambient and sun dimming also reach the rooms.
- Lawns (M_Grass/M_Terrain, Sidney/Lit) reach smoothness 0.8.

**R9 — Wetness tracks rain 1:1 (proven).** There is no drying lag and no puddles. Wetness only applies to Sidney/Lit, so Toy props such as benches and awnings never get wet.

**R10 — Audio fade is frame-rate dependent (proven).** `Set` (:82) steps by `unscaledDeltaTime·0.5`, but `Tick` runs only at 10 Hz. A 0→0.7 fade takes about 8 s at 60 fps and about 4 s at 30 fps.

**R11 — Co-op weather is not synced (proven).** Only `s.weather` is sent (`SidNet.cs:217/254/292`). `weatherChoice`, `rain` and `cloud` are not, so clients diverge whenever the host picks a manual weather.

**R12 — Working tree has LFS pointers (proven, environment).**
- `git lfs ls-files` shows all 2268 LFS files as "-" (not checked out). Examples: `amb_rain.ogg` and `T_CloudNoise.png` are 131-byte pointers; the objects themselves are present in `.git/lfs/objects`.
- If Unity reimports in this state, the rain audio, cloud noise, all textures and all FBX files break.

## 4. Verdict per sub-system

- **Rain ParticleSystem (MakeRain + `Weather()`): Replace.** The geometry, lifetime, renderer and material are all wrong. Keep the "Rain" object name, which `SidneyValidate:32` expects.
- **Splashes: Replace** with collision sub-emitter splashes or shader ripples.
- **Shower planner (`PlanShowers`/`ShowerAt`): Refactor.** The deterministic per-day seed is good. Lengthen the durations, have cloud lead and lag the rain, and remove the `soon` bug.
- **`SetWeatherChoice` and menu UI: Reuse the UI, refactor the method.** Transition instead of snapping; keep the snap path for loading and tests.
- **`SidneyDayCycle.Apply`: Refactor.** Add overcast and interior inputs, plus shadow, ambient and fog-colour desaturation. Keep the existing signature for editor callers (`SidneyLook.SetTime`).
- **Sidney/Sky: Refactor** (add an overcast deck and gradient desaturation).
- **Sidney/Lit wetness: Refactor** (lagged `_SidneyWet`, y/interior mask, per-material response, puddles).
- **SidAudio ambience: Refactor** (interior flag, fixed timestep, low-pass filter).
- **Post-processing: Extend** with a runtime weather volume.

## 5. Implementation recommendations

**New `SidWeather` component** (runtime, `Assets/Sidney/Scripts/Game/SidWeather.cs`). Add it from `SidWorld.Awake` (`if (!GetComponent<SidWeather>()) AddComponent`) so the 29 MB generated scene does not need regenerating.
- It owns smoothed parameters: `cloud`, `overcast`, `rain`, `wet` (rises about 1/40 s, dries about 1/150 s) and `puddle` (follows `wet` with more lag).
- It writes `SidWorld.rain` and `cloud` back for existing readers.
- Phases: Clear → Gathering (overcast to 1 over about 20–30 s) → Raining (starts only when overcast > 0.7, ramps over about 10 s) → Easing (rain off, then clouds thin) → Drying.
- Replace `SidWorld.Update` lines 217–222 and `Weather()` with `SidWeather.Tick`.
- `SetWeatherChoice(choice, save, snap=false)` only sets the target.
- `SidGame.Begin` (:105) and `StartDay` use `snap=true`, with wetness = 1 when it is raining.
- Update the `SidExpansionAudit` checks (lines 113–120 expect instant values) to call with snap. Keep the `weatherChoice` indices 0–3 for save compatibility.

**Rain volume.** Configure the existing `world.rainFx` at runtime in `SidWeather.Awake`, and fix `MakeRain` too so the next SceneOnly build matches.
- Transform identity, Box scale (36, 0.2, 36), shape position (0, 14, 0) relative to an anchor at `cam.xz + camVelocity·0.6 s`. Use `LateUpdate` with the camera's script order, or `[DefaultExecutionOrder]` after SidCamera.
- `startSpeed 0`, plus Velocity over Lifetime (World) y = −9..−11 with x/z wind.
- Lifetime about 2.0 s, so drops reach about 6 m below the anchor.
- Color over Lifetime: alpha 0→1 over 0–8% and 1→0 over 92–100%.
- maxParticles 6000. Rate linear in intensity: Light about 1000/s, Heavy about 3200/s.
- Collision: World, Low quality, voxel about 1 m, `collidesWith` = building, terrain and street layers, `lifetimeLoss 1`, and a collision sub-emitter for splashes (3–5 tiny ring particles).
- Renderer: Stretch, lengthScale about 2, velocityScale 0.025, size 0.012–0.016, `maxParticleSize` about 0.01.
- Material: camera fading 0.4–2 m, a soft streak texture generated in code (8×64 `Texture2D`, so no new LFS binary), and colour tinted each frame by ambient.
- Interiors: set emission 0 and `Clear()` while `InInterior || SidRoom.Current`. On exit, prewarm with `rainFx.Simulate(1.5f, true, true)` then `Play()`.
- Cottage: add a Trigger-module kill box around the cottage footprint (`homeCenter`/`homeSize`/`homeYaw`) so rain outside stays visible during the cutaway.

**Sky and light.**
- Add a `_SidneyOvercast` global. In `SidneySky.frag`, lerp the gradient toward grey (about zenith 0.55, 0.6, 0.68 and horizon 0.76, 0.79, 0.83), add a full-dome deck from `_CloudTex` with coverage driven by overcast, and fade the sun disc and halo by (1 − overcast).
- In `Apply`: `shadowStrength = lerp(.62, .12, overcast)`, sun intensity ×lerp(1, .35), ambient sky/equator lerped toward desaturated grey-blue, and fog colour toward grey.
- Add a runtime global `PostProcessVolume` on layer 0 (the camera's `volumeLayer` is 1 = Default), priority 1, weight = overcast, with ColorGrading saturation −15, temperature −6 and contrast −6.
- Call `probe.RenderProbe()` when overcast changes by more than 0.1. `SidPerf` currently refreshes only every 4 s.

**Wetness and puddles.**
- In `SidneyLit` (:87), replace `_SidneyRain` with `_SidneyWet`.
- Multiply wetness by `step(-20, worldPos.y)` (every room is below −28) and by a global dry-box array (`float4x4 _SidneyDryBox[4]`: the cottage and a few awnings).
- Add a material property `_WetResponse` (grass 0.3, streets and roofs 1, furniture materials M_Wood/M_WoodWarm/M_Upholstery/M_Quilt/M_Rug/M_Bread/M_Paper 0), set in `SidneyAssets` and `SidneySurface.Mat`.
- Puddles, inside Sidney/Lit:
  - Gating: `_PuddleMask` = 1 only on M_StreetRoad, M_StreetPave and the path materials (M_Gravel/M_Sand), and only where the normal is close to straight up.
  - Mask: a world-space noise from a global `_SidneyNoise`. Set it from `RenderSettings.skybox.GetTexture("_CloudTex")` so no new asset is needed. Use about 5–7 m scale and `smoothstep(1 − _SidneyPuddle·0.35, …)`, which keeps the puddles small and lets them grow and shrink.
  - Look: in the puddle, darken the albedo, raise smoothness to 0.95 and flatten the normal. Add procedural ring ripples (hashed 1 m cells and time) scaled by `_SidneyRain`.
  - Because both `_SidneyPuddle` and `_SidneyWet` are y-masked, puddles never appear indoors.
- Alternative for exact placement: an editor bake (`SidneyPuddlePlan`).
  - Sample Road/Pave cells from `surface_plan.bytes`.
  - Raycast up to skip covered spots and down for the height.
  - Write `Resources/sidney_puddles.json`.
  - Have a runtime `SidPuddles` build one combined mesh per 64 m tile at +0.008 m with `Offset -1,-1`.
  - Do not load the 5.7 MB plan at runtime.

**Audio.**
- At `SidWorld.cs:238`, pass `Indoors` and `InInterior` separately.
- In `Tick`: interior rain about 0.12 with an `AudioLowPassFilter` (about 900 Hz) on the `amb_rain` source, cottage about 0.4.
- Fade with a fixed dt of 0.1.
- Run `git lfs checkout` first.

**Co-op.** Broadcast `weatherChoice` plus the current rain and cloud targets in `Msg.Clock`.

**Pitfalls.**
- The scene is regenerated by SceneOnly, then MeshyExpansion.Install, then PlayerOnly, so manual scene edits are lost. Prefer runtime components.
- Do not touch the Skin, Cloth, Hair or Toy shaders. Heroes and the player body render through them and are protected.
- On this memory-limited machine: no new render textures or large textures, keep procedural ripples, and avoid World collision at High quality.
- Keep the object names "Rain" and "Splash" for `SidneyValidate`.

## 6. Open questions / Play Mode checks

1. Confirm the stretched-billboard length versus `maxParticleSize` behaviour for near drops (R4).
2. Measure the cost of World collision at Low quality with about 5000 particles on the target PC (Profiler: `ParticleSystem.Collision`).
3. In deferred rendering, do street renderers with `reflectionProbeUsage = Off` reflect the realtime sky probe or the stale baked default skybox when wet or overcast?
4. Which material the park and beach paths use (town FBX `M_Sand`/`M_Gravel`?), and whether any path data exists in `sidney_cozy.json` or the layout for puddle placement.
5. Whether the cottage floor and shell use Sidney/Lit (the dry-box needs) and the exact cottage bounds during the cutaway.
6. The look of a full overcast deck at golden hour and night, and the HUD/toast timing against the new phases.
7. That rooms (y −32 to −53) are still lit acceptably once outdoor ambient is overcast, or whether `SidRoom.Load`/`Unload` should apply and restore a fixed interior ambient.
8. Restore the LFS content (`git lfs checkout`) and re-run `SidShots` 31/32 for before/after rain captures.