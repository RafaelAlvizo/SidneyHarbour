# Night lighting pass

Goal: make the town easy to find your way around after dark without making it look like daytime. The streets, paths and public spaces should be lit, and the night should feel cosy and pretty.

## What was wrong

- **Most streets had no lights.** The town had 56 street lamps, all on Beacon Avenue, the waterfront walkway, the marina, the fishing pier and four in the park. The four residential avenues (Mount Baker, Sidney, Bevan, Oakville) and the four cross streets (First to Fourth) had none. That left 0 to 11 % of each street within reach of a lamp, with dark stretches up to 400 m long.
- **Nights were a flat violet wash.** The town grade's magenta lift and a violet ambient and fog turned every night purple. The clouds glowed pale lavender against the sky. Lit lawns turned acid yellow-green under the amber lamps.
- **Far lamps looked switched off.** Only the 24 lamps nearest the camera were lit. Beyond that, a lamp's glass dimmed to 15 %, so a street never read as a line of lights. Every lamp also snapped on at once at one moment of dusk.

## What changed

| | Where |
|---|---|
| **147 new street lamps.** They use the same heritage lamp as the layout's. They stand on the kerb edge of every street in the street graph (dead-end stubs included), alternate sides about every 22 m, and keep 12 m from junctions (clear of the zebra landings). Spots within 10 m of an existing lamp are skipped, so Beacon Avenue keeps its own lamps. The park paths get a lamp every ~20 m. Taken spots (trees, parked cars, signs, awnings) move to the other side of the street or slide along it. | Producer `Assets/Sidney/Editor/SidneyStreetLights.cs` (`Place`), under `Props/Lamps/Street lighting`. It runs inside `BuildScene` before the navmesh bake. `Install` re-runs it on the saved scene (idempotent). |
| **Lamps come on through dusk** and their real lights ease in and out instead of popping. Every lamp's glass glows from dusk, wherever it is. Street lamps reach 16 m in a warm white (1, .83, .63). Door, porch and sign lights keep their authored colour. | `SidneyLamp`, `SidneyDayCycle.LampGlow / UpdateLamps / TickLamps`, `SidWorld.Update` |
| **A far glow on every street lamp.** A soft, camera-facing halo fades in beyond ~12 m and fogs out in the distance, so a street is a line of lamps all the way down. It uses one instanced material. | `Assets/Sidney/Shaders/SidneyLampHalo.shader`, `Resources/Fx/M_LampHalo.mat` (made by `SidneyStreetLights.EnsureHaloMaterial`) |
| **The real-light budget follows graphics quality:** 16, 26 or 34 nearest lamps (it was 24). The farthest lights in the budget fade out as you walk away, and none cast shadows. | `SidneyDayCycle.LightBudget`, set in `SidGame` |
| **A moonlit-blue night.** Ambient, fog and sky are blue instead of violet. The moon is a little brighter, with softer shadows. The clouds are dark slate with a cool rim near the moon. | `SidneyDayCycle.Apply`, `SidneySky.shader`, `Materials/SidneySky.mat`, `SidneyPipelineTest` (sky colours for a rebuild) |
| **A night grade.** It fades in with the lamps and is off indoors. Shadows lean blue and highlights lean warm, exposure goes up +0.18 EV for readability, the bloom is softer and stronger (halos round lamps and lit windows), and the vignette is navy. | `SidWeather.SetupNightGrade` |
| **Night audit:** street and walk coverage, 33 captures from fixed cameras (dusk, 10 pm, 1 am, day, from above, a venue front, a room indoors), budget, far-glow and indoor checks, and day-vs-night frame time. | `Assets/Sidney/Scripts/Game/SidNightAudit.cs` (`-sidneyNightAudit <dir>`), `LocalToolData/night-run.ps1` |
| **Rules LGT-1 to LGT-4, an ownership row and the build step.** | `TOWN_RULES.md` §4, §5.14, §9.2 |

## Results

Same cameras, same build pipeline, 1600 × 900. "Before" is the build from `4b535d7`.

**Coverage** (`SidNightAudit`; street centrelines and layout walks sampled every 2 m)

| | Before | After |
|---|---|---|
| Within a lamp's reach (16 m) | 23 % | **100 %** |
| Within a lamp's bright core (11 m) | 19 % | 79 % |
| Residential avenues and cross streets, reach | 0–11 % | 100 % |

Editor check (`install.txt`): **2 of 2,047** sample points are more than 16 m from a lamp. They are the last 4 m of Oakville Avenue, where it ends against `cozy_apartment_2` at the waterfront. The building's collider covers the pavement there, and the nearest lamp (on the promenade) is about 20 m away. FUR-2, FUR-4, FUR-5 and XW-4 pass with 0 violations.

**Ground brightness** (bottom 45 % of each frame, mean luminance; near-black = luminance below 0.08)

| View | Before | After | Change | Near-black before | Near-black after |
|---|---|---|---|---|---|
| Bevan Ave | 0.130 | 0.243 | +87 % | 22 % | 11 % |
| Second St | 0.175 | 0.360 | +105 % | 5 % | 2 % |
| Mount Baker Ave | 0.156 | 0.323 | +107 % | 7 % | 5 % |
| Oakville Ave | 0.136 | 0.210 | +55 % | 12 % | 16 % |
| Fourth St | 0.171 | 0.282 | +65 % | 6 % | 3 % |
| Beacon Ave | 0.160 | 0.274 | +71 % | 7 % | 7 % |
| Second St, 1 am | 0.180 | 0.361 | +101 % | 5 % | 2 % |
| Park paths | 0.451 | 0.401 | −11 % | 3 % | 4 % |
| Waterfront walkway | 0.396 | 0.355 | −10 % | 1 % | 1 % |
| Marina | 0.423 | 0.365 | −14 % | 3 % | 5 % |
| Fishing pier | 0.204 | 0.155 | −24 % | 5 % | 10 % |
| Town from 95 m up | 0.131 | 0.099 | −24 % | 16 % | 54 % |
| Bevan Ave by day | 0.684 | 0.678 | −1 % | 0 % | 0 % |

The streets you walk are roughly twice as bright, and they are lit by warm pools of light, not by a brighter sky. The places that were already lit (the park, the promenade, the marina) are 10–14 % darker, on purpose. Before, their lawns and paving looked close to daylight under the lamps. Water, hills and sky are darker everywhere, which is what keeps it night. From high above, the town is a dark grid traced by lines of lamp glows. Daytime is unchanged.

**Cost** (`-sidneyUncapped`, this machine; same view by day and at 10 pm with 34 real lights on)

| View | Day | Night |
|---|---|---|
| Bevan Ave | 49.7 ms | 43.9 ms |
| Beacon Ave | 51.5 ms | 50.6 ms |
| Park | 36.9 ms | 37.0 ms |

Night costs no more than day, within run-to-run noise. The lights are deferred and unshadowed, and the halos use one instanced material.

## Checks

- Saved scene: `Reports/Sidney/NightLighting/install.txt` (LGT-1, FUR-2, FUR-4, FUR-5, XW-4).
- Player: `after-checks.txt`. All pass:
  - by day no real light is on
  - at night the lights stay within the budget (34 of 34)
  - all 203 street lamps have their far glow
  - the night grade is off indoors and on outdoors
  - 0 errors in the player log
- Screenshots: `before/` and `after/`, from the same cameras. `after/cafe-front` uses the coffee shop audit's own night camera, and `after/indoors-cafe-night` shows that rooms keep their own warm light.

## Re-running

```powershell
# re-place the street lighting on the saved scene, rebuild the player, run the night audit
.\LocalToolData\night-run.ps1 -Install -Build -Name NightAudit -Extra '-sidneyUncapped'
```

`-Install` runs `SidneyHarbor.EditorTools.SidneyStreetLights.Install`. A full `BuildScene` places the same lamps on its own. Re-run `Install` after the housing step (TOWN_RULES §9.2).

## Known gaps

- The east end of Oakville Avenue (the last 4 m before `cozy_apartment_2`) is 16–20 m from a lamp (see above). The fix belongs to the building's collider overlapping the pavement, not to the lamps.
- The night audit's view list uses fixed camera positions, the same way the other audits do. These are the cameras for the evidence images, not placement rules.
