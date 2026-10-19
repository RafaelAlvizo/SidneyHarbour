# Sidney Harbor — Update 2.0 report

Branch `update-2.0` (from `quality-overhaul`; `master` untouched). Unity 6000.6.4f1, **Built-in render pipeline**, Post-processing v2, legacy uGUI + Input Manager. Everything was built and tested on D: (Unity temp/cache/logs redirected to `LocalToolData/`).

Phase 1 audit (7 systems, root causes with evidence): `Reports/Sidney/Update2/audit/audit-*.md`. Prioritized plan + file ownership: `Reports/Sidney/Update2/PLAN.md`. Independent code review (6 reviewers, every finding adversarially verified): `review-confirmed.md` — 19 confirmed findings, all fixed.

---

## 1. Completed improvements

### Housing & plots
- **4 designer-approved plots** (P1 14 Second St, P3 8 Oakville Ave, P4 11 Oakville Ave, P7 5 Bevan Ave) from `Resources/sidney_plots.json`, each validated against the real scene by the installer (ground slope, roads, NPC doors, shop doors, walker spots, neighbours' roofs, Hazel's cottage, the car). Soft props and yard trees inside a lot are cleared and listed; plots that fail are dropped and reported (P2, P5, P6).
- **Plot highlight**: a mint-emerald translucent surface draped on the lawn (0.5 m ground-raycast grid, lifted 3 cm, depth offset, no z-fighting) with an animated glowing border; fades in within ~45 m, hidden once claimed, indoors, driving or decorating.
- **E — Choose this plot** → camera frames the lot, a see-through **preview of the house at its exact final pose**, a card with the cottages that fit (Primrose / Sagebrook / Rosehip), **Build here / Move here** and **Cancel** (Esc too). Your **first house is free** (the town's welcome deed); other styles and moving cost the difference.
- **Spawn**: the house rises with a short sparkle (~1 s), faces the street, sits on the measured lawn height, gets box colliders (walls, deck, steps, posts) and a carving navmesh obstacle, stepping stones, a door marker, minimap and phone-map pins, and is saved at once.
- **Garden gate**: where an old fence sealed a lot off from the pavement, the installer cuts a real opening in the town chunk mesh and its collider (exact clipping) and frames it with two posts.
- **Enter / Exit House**: reuses the store-door mechanic (Door interactable + fade + room below town). "Enter House" shows from the foot of the porch steps; "Exit House" inside; both spots are capsule-checked so you never land in a wall.
- **Designed interior** per plot (9.6 × 8.4 m, 2.8 m ceiling): living room with hearth, kitchen-diner, bedroom through a doorway, six framed windows with daylight panels and curtains, wainscot, skirting, oak beams, four warm pendants, a dollhouse garden for the cut-away view, and a 27-piece starter layout.
- **Ownership & persistence**: one active home (`activeHome`), starter cottage stays yours; plot, type, pose, furniture (interior-local), paint and cozy progress are saved; invalid saves are repaired (unknown plot → refund, unknown type → default, bad pose → recomputed, duplicates dropped). Sleeping in your house wakes you in your house.

### Decoration Mode
- Works identically in the cottage and in plot houses (`SidHomeContext`). Enter with **H** or the HUD chip, leave with **Done / H / Esc** (Esc first puts a held piece back).
- Catalog tray with 10 categories (Beds, Seating, Tables, Storage, Lighting, Plants, Wall decor, Rugs, Kitchen & bath, Misc) + Paint; owned counts, prices, buy confirmation; context help panel.
- Placement: snapped target pose in the interior frame (0.25 m / fine 5 cm with Ctrl, 90° / 15° rotation), green/red ghost + footprint outline, oriented-box checks against walls and furniture, all corners inside a room, keep-clear doorways/walkways, never blocking the only route out, wall mounting on any wall face (avoiding openings), table-top placement, lamps/beams overhead respected. Pick up, move, rotate, put away (always refunds; a home's last bed/sewing table can't be lost).
- Decorate camera: orbit/pitch around the room, cut-away of the ceiling and the walls facing the camera, exact restore of the play camera, cursor and player body on exit.
- Persistence: every piece stores uid, item, variant, mount and interior-local pose; old saves are migrated from world space; reload spawns each piece exactly once.

### NPC rigs, animation and behaviour
- **Meshy neighbours re-rigged** (joints from mesh landmarks, bones along the fitted arm axis, distance-based weights) and an **NPC-only animator controller** (`Animations/NPC/SidneyNPC.controller`): locomotion, turn-in-place, start/stop steps, sit sub-machine, talk/gesture upper-body layer, foot IK — assigned to 169 NPC instances and the NPC prefabs only.
- **Arms**: per-body fit measured on the hand and outer forearm; arms hang relaxed by the sides (the previous splayed, stiff-handed pose is gone) and are never raised past the original angle.
- **Grounding**: standing and walking grounded on the planted foot (worst measured 1 cm; Poppy had floated 15 cm while walking).
- **Gait**: stride-matched pace (~0.5 m/s instead of 3× the stride), smoothed cadence, braking, turning in place, head-first conversation facing, avoidance by distance; the motor measures each body's real stride in play and sets the cadence from it (closed loop).
- Gestures stay visible in rain / while eating.

### Weather
- One state machine (`SidWeather`): Clear → Gathering → Raining → Easing → Drying. **Rain only starts under a closed cloud deck**; clouds gather first, ambient/sun/shadows/fog/colour grade soften; afterwards rain stops, the deck thins, streets dry and puddles go last.
- **Rain volume** rebuilt: camera-following flat box above the ground (not a 40 m wall through the camera), falling velocity, lifetime fades, near-camera fade, light-tinted drops, World collision with small splash rings, prewarm on leaving a room, ahead of a moving car.
- **Overcast sky** deck in `Sidney/Sky`; **lagged wetness and small procedural puddles with ripples** in `Sidney/Lit`, only on road/pavement/path materials, never indoors.
- **Interiors**: no rain or wetness inside rooms or the cottage, fixed warm interior light, muffled rain audio; outdoor weather preserved and restored. Co-op weather sync.

### Environment & buildings
- **See-through buildings fixed at the root**: the foliage fader treated every kit building as foliage (each has a flower-box leaf material) and hid it when the camera came within 0.8 m. Foliage is now tagged explicitly (1,917 markers); 0 hidden-building frames in the sweep.
- Blanket double-sided materials replaced by **targeted back faces only on genuinely open sheets** whose other side isn't already modelled; coincident duplicate faces removed; balcony glass drawn once per side.
- Kit buildings sized from their real extents so eaves no longer cut into neighbours (54 narrowed, 0 overlaps left); protected neighbours keep their walls; grounding on ground-only raycasts; shop rooms got ceiling colliders.
- Camera can no longer sit inside a wall behind the player (pulls in to the head, hides the body like first person).
- Hazel's cottage re-oriented and on the town's material; the shared glass stays two-sided.

### Character selection & wardrobe
- **Alex** (`hero_explorer`, the most recently added hero — README entry "Imported Alex character (October 15, 2026)", prefab created 15 Oct vs 13 Oct for Leo/Mia) is the default everywhere; Leo and Mia are removed from the title stage, character creator, Player root and co-op prefabs (their assets are untouched). Old saves map to Alex.
- **Wardrobe** (dresser, Coastal Threads, phone): 37 wearable looks (Alex, 12 neighbours, 20 townsfolk, 4 Meshy neighbours) in groups with portraits/fallback tiles, a live **try-on preview**, Confirm/Cancel. Models are prefab variants under `Resources/PlayerModels` (originals untouched) validated for humanoid avatar, required bones, scale and bounds; incompatible models are listed with the reason (Leo/Mia retired, tintable base body, the dog, Generic rigs).
- Persistent Player root: wearing a look keeps position, rotation, camera, animation and interaction; the choice is saved immediately and synced in co-op.

### UX & consistency
- One controls table feeds the HUD hint, pause Controls and phone Actions; prompt key badges follow the action (E / Space / none); one Esc route for every surface (windows, decorate, title, lobby, chat, minigames); confirm dialogs with a real cancel path; sprite leaks fixed; title shows "Update 2.0".

### Robustness
- Saves: atomic replace with `.bak`, load falls back to the backup, unreadable saves are kept beside the new one instead of being overwritten, schema migration hook, double-click guards on New/Continue.

---

## 2. Root causes corrected (highlights)
| Symptom | Root cause | Fix |
|---|---|---|
| Buildings see-through from some angles | `SidFoliageFade` collected any renderer with a leaf material; every kit building has a flower-box slot, so whole buildings went shadows-only near the camera | explicit foliage tagging + safe fallback |
| Surfaces missing / wrong material | old open shells were made double-sided wholesale; the first repair also doubled sheets already modelled on their back | back faces only where the other side is truly empty |
| Neighbouring buildings intersecting | kit buildings sized to lot width ignoring roof overhang | sizing from real mesh extents, neighbour protection |
| NPC arms stretched out / detached | Meshy rigs had elbow/wrist joints inside the sleeve and arm bones off the mesh axis; the shared mannequin idle holds arms out on wide storybook bodies | re-rig from mesh landmarks; NPC-only clips with a hand-based arm fit |
| NPCs floating / foot sliding | hip lift taken from a toe-dip transient; pace 3× the stride; stride calibrated off-runtime | planted-foot grounding; stride-matched pace; in-play stride measurement drives the cadence |
| Rain in clusters / a box / huge drops / from a clear sky | emitter was a 40 m tall 1 m thick wall through the camera (box scaled before a 90° rotation); cloud target dropped as the shower began | new volume; rain gated on the overcast deck |
| Clumsy decorating | lerping transform saved instead of the snapped target, world grid, centre-only validity, Esc/right-click conflicts, no wall/door awareness | rebuilt placement and state machine on an interior layout |
| Sleeping in your house dropped you through the floor | teleport unloaded the room you were waking in | leave the old room before loading the destination |

---

## 3. Changed files (main)
- **New runtime**: `SidHousing`, `SidHousePlot`, `SidHousePlotView`, `SidHousingClaim`, `SidHousingMesh(Owner)`, `SidDecor`, `SidDecorUI`, `SidDecorPlacement`, `SidDecorCutaway`, `SidDecorCottage`, `SidDecorMesh`, `SidHomeContext`, `SidInteriorLayout`, `SidNpcMotor`, `SidWeather`, `SidRainFx`, `SidFoliage`, `SidEnvSweep`, `SidWardrobe`, `SidCharacterCatalog`, `SidControls`, `SidOnClose`, `SidUpdate2Audit`.
- **Changed runtime**: `SidGame`, `SidData`, `SidHome`, `SidFurniture`, `SidCamera`, `SidCharacter` (NPC-only branches), `SidNPC`, `SidWalker`, `SidStride`, `SidWorld`, `SidRoom`, `SidAudio`, `SidPerf`, `SidPlayer`, `SidLooks`, `SidMenu`, `SidMenuStage`, `SidWindows`, `SidHUD`, `SidUI`, `SidPhone`, `SidNet`, `SidQuests`, `SidInteractable`, `SidFoliageFade`, `SidneyDayCycle`, audits.
- **Editor**: new `SidneyHousing`, `SidneyNpcAnimation`, `SidneyWardrobe`, `SidneyMeshRepair`, `SidDecorCatalogCheck`; changed `SidneyRebuild`, `SidneyScenePolish`, `SidneyPolish`, `SidneyTownBuilder`, `SidneyMeshyExpansion`, `SidneyCharacters` (NPC ids only), `SidneyGameBuilder`, `SidneyCozyTown`, `SidneyHeroScene`, `SidneyAssets`, `SidneySurface`, `SidneyValidate`.
- **Shaders**: new `Sidney/PlotHighlight`, `Sidney/Ghost`, `Sidney/Rain`; changed `Sidney/Lit` (wetness, puddles), `Sidney/Sky` (overcast), `Sidney/Glass` (cull property).
- **Data**: `Resources/sidney_plots.json`, `sidney_cottage.json`, `sidney_catalog.json` (groups, mounts, footprints).
- **Generated**: scene `Scenes/Sidney.unity`, navmesh, `Town/Generated/{Housing,HousingGates,Repaired,...}`, `Animations/NPC/**`, `Resources/PlayerModels/**`, `Resources/SidCharacterCatalog.asset`, re-rigged `Expansion/{poppy,hazel,finn,cedar}`.
- **Tools (all D:-only)**: `compile_check.py`, `build_update2_on_d.ps1`, `test_update2_on_d.ps1`, `inspect_on_d.ps1`, `run_unity_on_d.ps1` (-LogDir/-ExtraArgs), `prepare_meshy_expansion.py`.
- **Protected**: Leo/Mia/Alex/player assets, `SidneyCharacter.controller`, Toy/Skin/Cloth/Hair shaders — **byte-identical** to before the update (git diff empty).

---

## 4. Validation evidence
All runs on the built Windows player (`Builds/Windows`), launched from D: with a separate test save.

| Check | Result |
|---|---|
| Compile (runtime, editor view, editor) — `Tools/compile_check.py` | **pass**, 0 errors |
| Unity pipeline town → meshy → npc → housing → wardrobe → validate → player | **pass** (each step its own process) |
| `SidneyValidate` (scene + 89 prefabs) | **RESULT PASS**: 0 missing scripts, 0 bad colliders, 0 building overlaps > 5 cm, 0 coincident duplicates, 28 rooms with ceilings, 1,917 foliage markers |
| **Update 2.0 play test** `-sidneyUpdate2Test` (`Reports/Sidney/Update2Audit/checks.txt`, 38 screenshots) | **120 pass / 1 fail, 0 runtime errors or exceptions** |
| Existing expansion audit `-sidneyExpansionAudit` (regression) | **88 pass / 0 fail** |
| Code review: 6 reviewers + adversarial verifiers | 19 confirmed findings, **all fixed** and re-tested |
| Protected heroes/player/controller/shaders | **byte-identical** (git diff empty) |

What the play test covers (all passing unless noted):
- Title & creator show only Alex; Player root carries only Alex.
- Plot highlights active near free plots; E prompt "Choose this plot · …"; claim window with preview; Cancel leaves the plot free; build → registered active home, 27 starter pieces, plot no longer selectable, house on the ground, colliders + navmesh obstacle, facing the street.
- "Enter House" prompt from the porch steps; enter/exit ×3 always back on the path; home spawn = house path; moving house keeps all furniture.
- Decorating: free spot found, place, refusal on overlap / into a wall / in the doorway, move + rotate (saved pose = snapped target), put away refunds, wall art on a wall, lamp on a table top, last bed protected, camera/cursor/body restored exactly, paint visible on the walls, **sleep in your bed and wake up inside your house on its floor**.
- Save → Quit → Continue: house on the same plot, active home kept, **29/29 pieces identical, each spawned once, no duplicates**, cottage furniture unchanged, still Alex.
- Cottage decorating context.
- Weather: sunny start; **rain begins only under a closed deck (overcast 0.75 at 7.5 s), clouds gather first**; heavy rain 3,135 drops/s, ~4,800 alive; wet streets + puddles; **no rain inside the house** while outdoor rain is preserved; rain resumes on leaving; rain stops, sky clears, streets and puddles dry; never rained under a clear sky.
- NPCs: 19 sampled, **feet on the ground (worst 0.9 cm)**; foot-planting check — see limitations.
- Wardrobe: 37 looks, Alex first, Leo/Mia/dog not offered, 37 tiles, try-on and cancel, wearing Poppy and a townsperson keeps position, facing, controller and a working humanoid walk; the choice is saved.
- Environment sweep: 42 buildings, 795 camera samples: **0 frames with a building hidden, 0 frames with the camera inside geometry**; the foliage fade never hides a building part.
- Regressions: Beacon Bakery door in/out, conversation opens and Esc closes it, Esc opens/closes the pause menu, 16.7 ms frame time at the 60 fps cap.

Not performed: co-op between two machines (code reviewed, not run live); gamepad (none in the game); a human play-through of feel (see the QA checklist).

---

## 5. Remaining limitations
1. **NPC foot planting is improved but not perfect.** The one failing automated check: across visible walkers the planted foot's net forward skate is **10% of distance** (target 8%; several bodies 0–1%, the jogger 0%, some 11–20%). Before: ~3× stride pace and ~41% slide. The cadence now follows each body's stride as measured in play. Fully pinned feet would need foot-locking IK (pinning the planted foot's IK goal to the ground until lift-off) — a next step if you see skating.
2. **Storybook townsfolk arms**: their hands can't be measured as clearing the body (bags, wide hips sit in the same space), so they keep the original arm angle (22°/9°) rather than being raised — no regression, and they read naturally in the previews. The Meshy neighbours, which had the stretched-out arms, are fixed by the re-rig.
3. **Plots**: 4 of 7 candidates are available. P5 is blocked by a full-size oak and P2/P6 by neighbours' roofs; more plots need new designer-approved lots.
4. **House styles**: three kit cottages share one coherent interior template (chosen over random layouts for reliability). More interior templates can be added in `SidneyHousing.Template`.
5. **Hazel's cottage** (Meshy export) has no UVs, so it uses flat town colours; a textured export would improve it.
6. **Catalog**: the coffee table and nightstand don't define a top surface yet, so table-top pieces go on side and dining tables only.
7. **Performance**: the targeted back faces on old open shells add triangles (also on `Ground_` terrain sheets); frame time stays at the 60 fps cap in the test, but it's measured capped.
8. **Not live-tested**: co-op weather/look sync between two PCs.
9. No models need Blender work for this update; the Meshy re-rig is scripted (`Tools/prepare_meshy_expansion.py`).

---

## 6. Manual QA checklist (Play Mode / the built game)
1. **Title**: Alex sits on the harbour wall; New Life shows only Alex; Continue loads your save as Alex (or your saved look).
2. **Plots**: walk to Second Street (west of your cottage). A translucent mint-green lot with a glowing edge is visible; at its edge the prompt reads "E · Choose this plot · 14 Second Street".
3. Press **E**: a ghost house appears on the lot; switch styles with the cards/arrow keys; **Cancel** (or Esc) — the lot is still free. Press E again, **Build here · free**: the house rises with a sparkle and faces the street; the gate in the fence lines up with the path.
4. Walk to the porch steps: "E · Enter House". Inside: furnished rooms, bedroom through the doorway. Walk to the door: "E · Exit House". Repeat a few times; you always land on the path, never in a wall.
5. Inside, press **H**: Decorating. Pick a category, place a plant (green), try placing it in the doorway or a wall (red with a reason), rotate with R, fine-place with Ctrl, hang a picture on a wall, put a lamp on the dining table, pick up and move a chair, Delete puts it in your bag. Paint the walls from the Paint tab. Press **H** — the camera returns exactly as before.
6. Sleep in your bed: you wake up in your house. Save & Quit to title, Continue: house, furniture and paint are all there, no duplicates.
7. Claim another plot with "Move here": the old lot frees up and your furniture comes along.
8. **Weather**: Esc → Weather → Heavy rain → Resume. Clouds gather for a few seconds before any drop; heavy rain fills the view evenly (no band/box/giant drops); streets darken and small puddles with ripples form. Enter a shop or your house — no rain inside, rain muffled. Leave — rain continues. Choose Sunny: rain stops, clouds clear, puddles dry over a couple of minutes.
9. **NPCs**: watch neighbours idle (arms relaxed by their sides), walk (feet planted, not floating), turn in place, wave back; talk to one (they face you).
10. **Wardrobe**: use the dresser in the cottage; try on a few looks (preview), Cancel returns to Alex; Confirm a look, walk, sit, drive — everything works; quit and continue — the look is kept.
11. **Buildings**: walk close along shopfronts and house corners, zoom the camera right in, back into walls: no building disappears; the camera never looks out from inside a wall.
12. **Regressions**: shop doors, shopping, conversations, fishing, the car, taxi, map (M), journal (J), Esc menus, autosave.
