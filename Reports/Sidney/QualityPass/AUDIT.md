# Sidney Harbour: quality pass audit (Phase A)

**Project:** Unity 6000.6.4f1, built-in deferred pipeline, Post Processing v2 (3.5.4), Windows/D3D11 (target GPU RX 580).

**Status:** everything below was audited on 15 October 2026 against the checkpoint `7cf518e` on branch `quality-overhaul`.

**How the world is made:** the town is procedurally assembled in the editor. Blender scripts in `Tools/art_scripts` export the assets. Then `SidneyGameBuilder.SceneOnly` builds the scene; `SidneyRebuild`, `SidneySurface`, `SidneyPolish` and `SidneyCozyTown` run inside it. `SidneyMeshyExpansion.Install` then adds the Meshy neighbours, the car, the boats and the cottage.

**Protected:** at the user's request, the three playable heroes (Leo `hero_boy`, Mia `hero_girl`, Alex `hero_explorer`) and the `player` body were left untouched.

**Severity:** C = Critical, H = High, M = Medium, L = Low.

## Rendering and lighting

| # | Sev | Asset / system | Symptom | Root cause | Fix | Validation |
|---|---|---|---|---|---|---|
| R1 | H | `SidneyLook.Profile()` (post profile), `SidneyDayCycle` | Whole image washed out with a white haze; neon-lime lawns; whites clip | Bloom threshold 1, intensity 1.05, diffusion 8; +0.1 EV; +24 saturation; sun intensity up to 1.75 with weak shadows (0.36–0.52) | Bloom 0.35 / 1.25 / 6; exposure 0; saturation +8; contrast +18; temperature +8; sun intensity 1.5; shadow strength 0.42–0.64 | Before/after inspection renders; runtime tour |
| R2 | M | Camera (`SidneyLook`, `SidneyGameBuilder`, `SidCamera`) | Distant thin layers flicker (glass, paint, kerbs) | Near/far 0.12/9000 (first person 0.05); D24 depth runs out of precision beyond ~150 m for 1–3 cm gaps | Near 0.2 (first person 0.1), far 4500 (farthest peaks are at ~3.8 km) | Inspection renders, runtime tour |
| R3 | M | `Sidney/Backdrop` | Distant hills and islands washed out to the fog colour | `nofog` is ignored on the deferred path, so the post-processing fog stacks on the shader's own haze | Forward-only, drawn just after the opaque queue (after the fog) | `after/backdrop.png` |
| R4 | M | Rain particles (`SidneyGameBuilder.MakeRain`) | Rain streaks draw as solid sticks | Particles/Standard Unlit left in Opaque mode | Alpha-blended, ZWrite off, queue 3000 | Runtime rain shots |
| R5 | M | `Sidney/Water` | Sparkles crawl and strobe in the distance | Hard sparkle threshold and gloss with no distance falloff | Sparkle and gloss fade out over 70 m; sparkle emission 0.9 → 0.6 | Runtime harbour shots |
| R6 | M | Boats (`SidneyMeshyExpansion`) | Boats look pasted on the water | `ShadowCastingMode.Off` | Shadows on; frame cost measured | Quality audit A/B |
| R7 | L | Meshy cars | Glossy cars reflect a day sky at night | `reflectionProbeUsage = Off` | `BlendProbes` | Inspection |
| R8 | M | `Sidney/Toy` | Character rims brighten under each street lamp | Rim term is added in every ForwardAdd pass | **Not changed:** the shader is shared with the protected heroes | — |
| R9 | M | `SidneyScenePolish` | Cull Off and two-sided shadows on all old architecture and ground | A blanket fix for thin geometry | **Not changed:** a whitelist needs a full visual sweep of thin parts; see the report | — |

## Geometry and environment

| # | Sev | Asset / system | Symptom | Root cause | Fix | Validation |
|---|---|---|---|---|---|---|
| G1 | H | `SidneySurface.LaneLines` | No lane lines anywhere in town (41 legs) | Quads were wound facing down, so back-face culling dropped them; and only 1.2 cm above the road | Winding reversed; raised to 2 cm | `after/lanes-far.png` |
| G2 | H | `SidneyRoundaboutPolish` | Brown ring of the old mound poking through the island grass | The old mound (0.55–0.59 m) was above the 0.45 m height test | Height test raised to 0.8 m | `after/roundabout-aerial.png` |
| G3 | H | `SidneyRebuild` | Old roof slabs (60–90 m²) cutting through new kit buildings downtown | Triangles were judged by centroid only | Triangles reaching into a lot are clipped (Sutherland–Hodgman) and only the outside pieces kept; 424 clipped | Build log; inspection |
| G4 | H | `SidneyPolish.ShopDoorOutside` | Closed-door panels on shop windows, half buried (3 new shops, 15 lobbies) | Panel placed at the facade centre; the kit doors are off-centre | Door positions recovered into `sidney_buildings_meta.json` (metadata-only Blender pass; all 50 buildings matched triangle for triangle); panel placed on the kit door | Runtime door shots |
| G5 | M | `SidneyPolish` closed rooms | Window light panel fights its frame | Both front faces sat at −hd + 0.08 | Panel moved to −hd + 0.088 | Inspection |
| G6 | M | `SidneyCozyTown.Far` | Seams of z-fighting at the town edge | Meadow quads at −0.06 overlapped the Land tiles | Lowered to −0.35, under the Land tiles | Inspection |
| G7 | M | Roundabout seam infill | Flicker beyond ~60 m | Quads padded 2.5 cm and raised 2 mm over the road | Exactly one cell, flush with the road | Inspection |
| G8 | M | Hazel's cottage | Blotchy roof and walls; near-black porch | Imported smoothed normals across hard edges; very dark flat colours | Normals recalculated (40° crease), no tangents, lighter warm palette, sits at lawn level | `after/hazel-cottage.png` |
| G9 | L | `bldkit` window glass at +2 cm; pavement layers 3 cm apart | Possible far-distance shimmer | Thin offsets | Mitigated by the near-plane change; offsets unchanged (would need all buildings re-exported) | — |
| G10 | L | Prop LODs without fade; meadow tuft tiles | Pops at the LOD distance | Design choice for performance | Not changed | — |

## Characters and NPCs (heroes excluded)

| # | Sev | Asset / system | Symptom | Root cause | Fix | Validation |
|---|---|---|---|---|---|---|
| C1 | C | Poppy, Hazel, Finn, Cedar (Meshy) | Elbows stuck out, shoulders raised, hands hovering at the hips | Fitted rig skinned the shirt sleeves half to the torso; shoulder joint 4–6 cm inside the chest; elbow and wrist at fixed fractions (Poppy's wrist mid-palm; Hazel's 5–8 cm off); neck weight on the shoulder tops | Joints measured per character (`ARM_JOINTS`); sleeves fully on the arm beyond the shoulder joint; hems below the armpit stay with the body; clavicle share on the shoulder tops; neck only at the collar. In Unity, the upper-arm down range on these four avatars widened from −60° to −80°, so the shared clips can let the arms hang (`pose-bc-front.png`) | Blender relaxed-pose renders before/after; Unity idle renders; animated runtime close-ups |
| C2 | M | Meshy skirts and aprons | Legs push through when walking or sitting | Everything below the hips was rigid on Hips | Up to 50% thigh follow below the hips | Runtime walking shot |
| C3 | L | Meshy skeleton | Ambiguous skeleton names | Armature and model root were both named after the character | Armature renamed `Armature` | Avatars valid |
| C4 | H | Townsfolk, cast NPCs, Meshy NPCs | Feet skate along the pavement | Raw m/s fed into blend thresholds made for full-size bodies; a storybook walk cycle covers only ~0.4 m/s | Per-body walk/jog ground speeds measured at build time (`SidneyStride`); `SidStride` sets cadence (up to 1.8×) and blends in jog stride | Runtime planted-foot slide metric, old vs new gait in the same run |
| C5 | M | `SidNPC` / `SidWalker` seating | Neighbours jump ~0.6 m and spin up to 180° in one frame | Root teleported to the seat | `SidSettle`: turn and back onto the seat over 0.2–0.8 s | Runtime |
| C6 | L | Townsfolk arms against the torso | Suspected clipping | — | Checked in the runtime close-up; see the report | `runtime/townsfolk-idle-front.png` |

## Vehicles and props

| # | Sev | Asset / system | Symptom | Root cause | Fix | Validation |
|---|---|---|---|---|---|---|
| V1 | H | Meshy road-trip car paint (4 colours), fishing boats (3 colours) | Camouflage blotches and muddy colours | Mask was one texel per mesh corner as a 0/1 vertex colour on a patchwork UV atlas; the green base was multiplied by the paint colour | Per-pixel panel key measured from the texture (clean histogram gap); luminance-preserving recolour; height band keeps the roof luggage, measured on the model's own up axis | `vehicles1-sheet.png`, `after/car*.png` |
| V2 | M | Car wheels | Inner tyre half is static (visible when steering) | The export welds tyre and arch into one surface (2 islands in 1.18M faces; no radial gap) | **Not fixed:** a wider cut drags the arch into the spinning wheel (rendered and rejected); needs hand modelling at source resolution | `wheels_compare` (scratch) |
| V3 | L | Traffic wheel spin | Wheels turn ~10% slow | Radius hard-coded at 0.37 against a real 0.335 | 0.335 | — |

## Validation tooling added

* `SidneyValidate.Run` (editor) checks for missing scripts, meshless renderers, empty material slots, unsupported shaders, extreme scales, odd transparent materials, broken colliders and invalid avatars, in the scene and in all prefabs.
* `SidneyInspect` now takes a shot list, an output folder, and an idle pose for humanoids.
* `SidQualityAudit` (player flag `-sidneyQualityAudit`) measures foot sliding, takes animated close-ups, and with `-sidneyUncapped` measures frame time.
