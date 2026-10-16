## 1. Files examined

**Runtime code:** `Assets/Sidney/Scripts/Game/SidHome.cs`, `SidFurniture.cs`, `SidData.cs`, `SidCozyData.cs`, `SidGame.cs`, `SidCamera.cs`, `SidPlayer.cs`, `SidWorld.cs`, `SidUI.cs`, `SidHUD.cs`, `SidWindows.cs`, `SidModalLayout.cs`, `SidRoom.cs`, `SidStore.cs`, `SidShops.cs`, `SidInteractable.cs`, `SidQuests.cs` (story table), `SidPhone.cs` (Actions), `SidShots.cs` (tour), `SidCharacter.cs` (seat IK). Also `Assets/Sidney/Shaders/SidneyLit.shader` and `Assets/Harbor/Scripts/HarborGame.cs`, `HarborState.cs` (the older placement code).

**Editor and tools:** `Assets/Sidney/Editor/SidneyGameBuilder.cs`, `SidneyPolish.cs` (`Home`, `Room`/`Shell`/`ClosedRoom`, `SeatHeights`), `SidneyTownBuilder.cs`, `SidneyMeshyExpansion.cs`, `Tools/build_cozy_interiors.py`, `Tools/build_cozy_architecture.py`, `Tools/fetch_models.py`, `Tools/art_scripts/**`.

**Data:** `Assets/Sidney/Resources/sidney_catalog.json`, `sidney_layout.json` (home POIs and colliders), `Reports/Sidney/QualityPass/TestSave/sidney_save.json`, `Reports/Sidney/QualityPass/dump/cars-bevan.txt`, and the screenshots `Reports/Sidney/play/10-home-cutaway.png`, `11-decorate.png`, `11b-decorate-view.png`, `inspect/home_inside.png`. I read these screenshots straight from `.git/lfs/objects`, because the working copy only has pointer files (see the blocker below).

**Assets:** `Assets/Sidney/Props/furn_*.fbx` (37, with their `.meta`), `Assets/Sidney/Resources/Icons/furn_*.png`, `Assets/Harbor/Resources/Models/*`, `Assets/Harbor/Resources/City/*`, `Assets/Sidney/Expansion/*`, `Assets/Sidney/Prefabs`, `Assets/Sidney/Town/Sidney_Home.fbx.meta`.

**Blocker (proven).** Every LFS file in the working tree is a 130-byte pointer: all `*.fbx`, all `*.png` (including the furniture icons and `sidney_map.png`), dated Oct 16 11:02. The real objects are in `.git/lfs/objects`; for example the sofa object is 100,508 bytes. Run `git lfs checkout` before opening Unity, or Unity will reimport broken furniture, icons and town meshes over a Library that was last written at 10:51.

## 2. How it works now

**Seeding and spawning**
- `SidGame.Begin` (`SidGame.cs:93`) calls `SidHome.LoadFurniture` (`SidHome.cs:36-53`). This destroys `live`. If `home` is empty and the `home_seeded` flag is not set, it copies the 23 `home_item` POIs from `sidney_layout.json` into `SidState.home`, then calls `Spawn` for each entry.
- The save format is `SidPlaced {uid, item, x, y, z, yaw}` in **world coordinates** (`SidData.cs:10`), inside `SidState` version 2 (`:38`). `Load` rejects any other version (`:142`), and `Continue` then starts a new game (`SidGame.cs:82`).
- `Spawn` (`SidHome.cs:55-71`):
  - instantiates the raw FBX model prefab (`prefabs` = every `Props/furn_*.fbx`, `SidneyGameBuilder.cs:237`), parented under "Sidney Game";
  - adds `SidFurniture {uid, item, box}` and a BoxCollider sized from the world AABB through `InverseTransformVector` (`:62-66`);
  - makes rugs and wall art triggers;
  - `Functional()` (`:73-100`) adds `SidInteractable` children (Bed, Sewing, Sink, Kitchen, Wardrobe, Piano, and seats with heights baked by `SidneyPolish.SeatHeights`, `SidneyPolish.cs:1941-1960`).

**Cottage geometry and room data**
- From `sidney_layout.json`: `homeCenter` (-111.8, 0.15, -100.7), size 10.04×10.64, floor at y 0.7, `homeYaw` 0 (`SidWorld.cs:67-72`).
- Wall colliders are layout boxes 2.9 m high:
  - front wall at z -95.29, with a door gap at x -114.55..-113.45;
  - back wall at z -106.11;
  - side walls at x -116.91 and -106.69;
  - partition at z -100.7 with a bedroom door gap at x -114.2..-113.3 and an open span to the kitchen at x -112.4..-106.78;
  - bedroom/kitchen wall at x -112.4.
- `home_room` POIs exist (living, bedroom and kitchen rectangles, relative to (center.x, front z)) but no code reads them.
- Meshes: `Sidney_Home` chunk with `Home_Floor` (0.15–3.6 m tall), `Home_Roof`, `Home_Wall_Front`, `Home_Wall_Left` and `Home_Wall_Right` (from the dump). There is no `Home_Wall_Back` and no partition renderer.
- `SidneyPolish.Home` (`SidneyPolish.cs:443-528`) adds 3 pendant point lights at fixed offsets from the centre, 6 static "Picture" meshes placed by raycast, and the porch furniture. Its ceiling raycast found nothing, so it fell back to 2.7 m (log: "ceiling at 2.7 m").

**Entering and leaving decorate mode**
- Entry: only `H` while in `Play` with `player.Indoors` (`SidGame.cs:152`; `InHome` is an AABB test, `SidWorld.cs:168`).
- `Enter` (`SidHome.cs:113-124`) sets `GameMode.Decorate`, unlocks the cursor, sets `SidCamera.mode = Shot` and calls `BuildBar()`.
- `Exit` (`:125-134`) cancels any held piece, destroys the bar, sets the camera to Follow, sets `Play` and saves.
- The HUD stays visible in Decorate (`SidGame.cs:42`). The clock keeps running in Decorate (`:15`). The player is not frozen, but has no control because `control` requires `Play` (`SidPlayer.cs:107`).

**Camera** (`SidHome.Update`, `:337-358` → `SidCamera.Shot`)
- WASD pans a pivot that is clamped to the home rectangle at floor height.
- Q/E step the view 90°, keys 1–4 jump to a corner, Tab toggles pitch 58/84, right-drag orbits, the wheel zooms (4–14).
- `SidCamera` Shot mode smooths position with a 2.5/s lerp and rotation with a 3/s slerp (`SidCamera.cs:105-113`). `ApplyCutaway` hides `Home_Roof*` plus `Home_Wall*` renderers whose outward normal faces the camera (`:195-202`).
- `CamMode.Decorate` (`:15`) is declared and never used.

**Placement**
- The ghost is the real instance (its box is disabled) and follows the mouse ray hit on the floor plane.
- Snapping is to a world-space grid: 0.25 m, or 0.05 m with Alt. Rotation is 45° steps, or 15° with Ctrl; the wheel or R rotates, Shift+R reverses.
- Pieces with `surface=="wall"` snap to the nearest of the four outer walls (`SnapToWall`, `:421-434`).
- `Valid` (`:436-452`): the AABB **centre** must be in `InHome`, then an axis-aligned `OverlapBox` at floor+0.2..0.8 m is checked against other `SidFurniture` or a CharacterController.
- Feedback is a footprint quad: green, red, or gold for hover (`:455-470`). Left-click places, Delete stores, Esc or a right-click release cancels.
- A placed piece is picked up by clicking it (`RaycastAll`, nearest `SidFurniture`).
- The tray has 11 room tabs and 150×180 tiles. Unowned items are bought straight from the tile (`Choose`, `:237-246`). There is also paint (MaterialPropertyBlock `_Color` on `M_Interior*`/`M_Floor*` materials of `Home_*` renderers) and the cozy score.

**Shop flow (Woods & Co.)**
- Counter interactable → keeper Priya must be working (`SidGame.cs:173-180`) → `SidWindows.Shop("furniture")`, which lists all priced furniture except plants (`SidData.cs:260`).
- Buy adds the item to inventory and shows the toast "Press H at home" (`SidWindows.cs:147-158`). Friends get a 10% discount (`:136`).

## 3. Defects and root causes

### Proven
1. **Core furniture can be destroyed permanently.** `Store` refunds only when `price > 0 || fromInventory` (`SidHome.cs:301`), and the tray hides price-0 items you don't own (`:184`). Putting away the seeded sewing table, counter, stove or fridge deletes it. That kills quilting (story step "Sew the quilt"), dishes and cooking.
2. **Esc exits the whole mode.** `SidGame.Update:142` calls `SidHome.Exit()` on Esc in Decorate, in the same frame as `SidHome:385`. There is no way to cancel only the held piece.
3. **A right-drag can cancel the held piece by accident.** `GetMouseButtonUp(1) && GetAxis("Mouse X")==0` (`:385`): ending an orbit drag with the mouse still drops the piece.
4. **The saved transform is not the snapped one.** Position and rotation lerp toward the target (`:377-378`), and `Drop` saves `held.transform` (`:277`). Saved coordinates and yaw are off-grid (e.g. 43.7°), and `Valid` tests the lagging position, not the target.
5. **The grid is world-aligned and snaps the pivot.** `Mathf.Round(p.x/grid)` (`:374`), while the inner wall faces are at -116.82, -106.78, -95.38 and -106.02. Pieces can never sit flush against a wall.
6. **No wall or door awareness.**
   - Only the centre is tested (`SidWorld.cs:168`), and wall colliders are ignored in `Valid`, so floor pieces can pass halfway through walls.
   - `SnapToWall` knows only the four outer walls: it can snap a bookshelf over the front door or a window, and can never return the starter wall art to the partition at z -100.62.
   - Nothing keeps doors or walkways clear.
7. **Collision boxes are wrong at non-axis yaws.** `InverseTransformVector(worldAABB.size)` (`:65-66`, same in `SidneyGameBuilder.cs:336`, `SidneyPolish.cs:184-185`) gives inflated or skewed boxes at those yaws (the starter armchair is at -110°; 45° rotation is the default step).
8. **No stacking or "surface" placement.** `surface` values "table", "any" and "rug" are never read; only "wall" is (`:376`). Table lamps and vases land on the floor.
9. **The cozy rating is maxed before you do anything.** The starter set scores about 658 (21 distinct items × 9 + 8 categories × 14 + about 357 value), which is above the top star at 480 (`:309-318`). `cozy_init` stores 5 stars, so no reward ever fires. The screenshot shows "★★★★★ perfectly cozy!" on day 1.
10. **UI layout problems.**
    - The help label overlaps and is clipped under the tiles (`:152`, visible in `11-decorate.png`).
    - The HUD clock, minimap and goal card stay on screen.
    - The wheel zooms the camera and rotates the held piece even over the tray (`:356`, `:368`; `overUI` is computed only at `:359`).
    - No hint mentions H: `SidHUD.cs:70` lacks it, there's no button, and it's not in the phone Actions panel.
11. **Prices differ by where you buy.** The tray buys at full price with no confirmation (`:242`); the shop applies the friend discount.
12. **The camera feels floaty.** The 0.4 s lag comes from Shot-mode smoothing (`SidCamera.cs:109-111`). Cutaway cannot hide the back wall or partitions, which live in `Home_Floor`: only `Home_Roof`/`Home_Wall*` are toggled (`:88-89`), and `Home_Floor` reaches 3.6 m. The partition block fills `11b-decorate-view.png`.
13. **Pendant lamps float.** They hang from a fallback 2.7 m (`SidneyPolish.cs:496-497`), and the cutaway hides the roof and ceiling, so cords end in mid-air (both decorate screenshots and the cutaway one).
14. **Starter-layout overlap.** The floor lamp at (-107.9, -99.8) stands on the wood-stove hearth (visible in `10-home-cutaway.png`).
15. **Sleeping and quest markers ignore the real furniture.** `SleepRoutine` uses the fixed `home_spot "bed"` (`SidGame.cs:234-235`) and `SidQuests` uses a fixed "sewing" spot. Moving the bed or table breaks them.
16. **Passing out mid-decorate leaves the mode half open.** The clock runs in Decorate, so `PassOut` at 26:00 runs `SleepRoutine` without `SidHome.Exit`. The bar and held piece are orphaned and the camera is forced to Follow.
17. **Persistence is fragile.** Coordinates are in world space, with no room, variant or colour. Raising the save version would make Continue start a new game (`SidData.cs:142`).

### Suspected (need Play Mode)
- **Seated during decorate:** entering while seated, then moving or storing that seat, leaves the body pinned to a moved seat point (`SidCharacter.cs:170-177`). If the seat is destroyed, `IsSeated` becomes false while the CharacterController stays disabled, so the player can't move.
- **Seed items at floor height:** `furn_plant_small` is seeded inside the counter footprint at floor height. `furn_wall_art` is seeded at y 0.7, while shops hang it at +1.6 m (`SidneyPolish.cs:1315`).
- **Paint doesn't reach every wall:** `Home_Floor` materials don't include `M_Interior`, so the back wall and partitions probably aren't tinted. The colours differ in the screenshots.
- **Starter dining chairs can't be put back:** they overlap the table edge by about 0.12 m, so `Valid` would reject them where they started.
- **Cluttered entrance:** the sewing chair at x -114.3 sits in the front-door → bedroom path.

## 4. Verdict per sub-system

| Sub-system | Verdict | Reason |
|---|---|---|
| Persistence (`SidPlaced`, `LoadFurniture`) | Refactor | Keep uid and seeding; add local coordinates, variant, mount, migration, dedupe and an essentials guarantee. |
| `SidHome` decorate controller and input | Replace | Lerp-saving, the Esc/right-click conflicts, the world grid and the validity rules are structural. |
| `SidHome.Spawn`/`Functional`, paint | Reuse with fixes | Fix the colliders. |
| Cozy score | Refactor | Measure only additions, or rescale. |
| `SidFurniture` | Refactor | Add footprint, mount, variant and essential fields. |
| Catalog JSON / `SidItem` | Refactor | Add group, mount, height, variants, essential. |
| `SidUI` kit, `SidModalLayout` | Reuse | Fine for a grid catalog. |
| `SidCamera` decorate | Refactor | Implement the unused `CamMode.Decorate`. |
| Cutaway | Refactor | Needs separate wall and ceiling renderers. |
| Cottage interior (FBX + layout colliders + `SidneyPolish.Home`) | Replace the interior | Walls are merged into `Home_Floor`, there's no ceiling data, pendants float. `SidneyPolish.Room`/`Shell`/`ClosedRoom` (`:684-906`, `:1334`) are proven helpers. |
| Woods & Co. flow | Reuse | Unify pricing; "delivery" is fine. |
| `furn_*` assets | Reuse | Normalise pivots and make prefabs. |
| Harbor Poly Haven scans | Do not use | Photoreal style, needed runtime rescaling (`HarborGame.cs:230-234`). |

**Existing furniture-like assets** (all FBX model prefabs, `useFileScale` 1, Sidney/Lit, vertex-colour tint, no colliders, no prefab variants):

| Group | Assets (`Props/furn_*.fbx`, 18–100 KB each) |
|---|---|
| Beds | bed_double 78 KB, bed_single 72 |
| Seating | sofa 101, sofa_navy 89, armchair 57, armchair_mustard 57, rocking_chair 54, chair 42, chair_sage 42, bench 34 (storage), garden_bench 46 |
| Tables | coffee_table 36, dining_table 36, side_table 23, sewing_table 69 |
| Storage | bookshelf 48, dresser 40, nightstand 36, quilt_rack 28 |
| Lighting | floor_lamp 26, table_lamp 26, lantern 23 |
| Plants | plant_tall 27, plant_small 26, vase_flowers 33 |
| Wall decor | wall_art 25, wall_art_2 25, wall_quilt 22 |
| Rugs | rug_rect 19, rug_round 21 |
| Kitchen | kitchen_counter 41, stove 38, fridge 30 (no bath items at all, and the cottage has no bathroom) |
| Misc | wood_stove 36, piano 50, clock 36, birdbath 24 |

- Colour pairs (sofa/navy, chair/sage, armchair/mustard) share one material (`M_Upholstery`), so the colour is vertex colour. Variants are therefore separate FBX files; the `_Color` tint multiplies.
- Pivots look bottom-centre: shops put vases and ferns at +0.76 m on tables. Wall-art pivot is unclear.
- No generator script for `furn_*` is in the repo; only `ArtSource/SidneyHarbor_Props.blend`. `build_cozy_interiors.py` makes only shop fittings.
- `Harbor/Resources/Models`: sofa_03 308 KB, mid_century_lounge_chair 248 KB, potted_plant_02 1.1 MB, lavender_pot 528 KB, sewing_desk 218 KB, side_table 44 KB, floor_lamp 32 KB, patchwork_rug 124 KB.
- `Harbor/Resources/City`: cozy_bookcase 310 KB, cozy_bistro_set 176 KB, sidney_potted_flowers 1.2 MB, plus shop shelves and counters.
- Everything under `Harbor/Resources` ships in every build (jacaranda_tree is 14.5 MB).
- `Expansion/cottage` is Hazel's house, exterior only. No KayKit packs; Kenney is the car kit only.

## 5. Implementation recommendations

**0. Restore the binaries first.** Run `git lfs checkout`.

**1. Data**
- Extend `sidney_catalog.json` and `SidItem`: `group` (beds | seating | tables | storage | lighting | plants | wall | rugs | kitchen_bath | misc), `mount` (floor | wall | surface | rug), `footprint` [w, d], `height`, `wallY`, `surfaceTop` (for tables and dressers), `variants` [{id, prefab | tint}], `essential` (bed, sewing table, counter, stove).
- Add a hand-written `Resources/sidney_cottage.json`, not regenerated by the pipeline, holding:
  - wall segments with openings (doors from the colliders above; windows measured);
  - room rectangles;
  - keep-clear zones: 1.2 m in front of each door, plus a 0.9 m corridor from the front door to the bedroom door and to the kitchen span;
  - the starter layout in local coordinates, with fixed overlaps.

**2. Persistence**
- Add to `SidPlaced`: `int v; string room = "cottage"; float lx, ly, lz, lyaw; string variant, mount, parentUid` (keep x/y/z for old saves).
- Interior frame computed at runtime: origin (homeCenter.x, homeFloor, homeCenter.z), yaw `homeYaw`. No scene rebuild needed.
- In `LoadFurniture`:
  - migrate v<3 entries from world coordinates;
  - dedupe by uid with a HashSet;
  - clamp to the room;
  - re-add any missing essential at its starter spot.
- Keep `SidState.version` at 2, or change `SidData.cs:142` to accept older versions and migrate.

**3. New runtime components**

| Component | Job |
|---|---|
| `SidDecor` | State machine: Browse / Placing / Moving |
| `SidDecorCatalogUI` | `SidUI.Grid` tiles with group tabs, owned/buy badges, discount-aware prices, buy confirmation, pooled tiles instead of a rebuild in `RefreshTiles` |
| `SidPlacement` | Target pose = snapped (grid in interior-local space, edge-snapping footprint to walls); validate with an oriented `OverlapBox(center, footprint/2, rot)` against furniture **and wall colliders**, all four footprint corners inside a room rectangle, no keep-clear overlap; wall mount by raycasting the wall segments (height `wallY`, any segment including partitions, rejecting openings); surface mount by raycasting down onto `surfaceTop` |
| `SidGhost` | Instance with green/red transparent material swap (pattern from `HarborGame.cs:44,188`) plus a footprint quad |

**4. Controls**
- LMB place or pick (on placement, commit the snapped target, not the transform). R / Shift+R rotate ±90°. Hold Ctrl for fine mode (15° and 0.05 m). Delete puts away.
- Esc cancels the held piece first, then exits. Route it through a `SidHome.HandleEscape()` called from `SidGame.cs:138-143`.
- RMB drag only orbits. The wheel zooms only when not over UI.
- An instruction panel shows the controls for the current state.

**5. Entry point**
- A "Decorate · H" chip in `SidHUD.LateUpdate` while `player.Indoors && Mode == Play`.
- Add H to the hint at `SidHUD.cs:70` and a button in `SidPhone.Actions` (`:202-206`).
- On Enter: `player.Stand()`, cancel the taxi, hide the player body (renderer toggle only; heroes stay untouched), store the camera's yaw, pitch, distance and first-person state.
- In Decorate, hide the HUD panels except coins and toasts (`SidGame.cs:42`).

**6. Camera**
- Implement `CamMode.Decorate` in `SidCamera`: orbit a room-centred pivot, pitch 40–80°, exponential damping around 12/s, distance clamped so the camera stays inside the cutaway volume.
- Extend the cutaway to the new wall and ceiling renderers and hide the pendant cords with the ceiling.
- On Exit, restore the saved camera state, call `Snap`, and lock the cursor.
- Force-exit decorate in `SidGame.SetMode` whenever the mode leaves Decorate (fixes PassOut), or stop the clock in Decorate.

**7. Rules**
- `Store` always refunds to inventory and never removes essentials.
- `SleepRoutine` and the `SidQuests` "sewing" target read the live furniture transforms.

**8. Interior rebuild**
- Add an idempotent editor step `SidneyCottage.Install`, run after Meshy install, modelled on `SidneyMeshyExpansion.Install`, so `SceneOnly` doesn't need a rerun.
- It reuses `SidneyPolish.Room`/`Shell`: make them internal. It emits separate renderers per wall and partition, a ceiling at a measured height, skirting and wainscot, window panels, per-room pendants (kitchen included), warm lighting, and a door with keep-clear data.
- The recommended version is a `SidRoom` "behind the door", like the shops: isolated, cheap, and no town occluding the decorate camera. That requires making the front door a `SidKind.Door`, making `InHome` also true for `SidRoom.Current == cottage`, and moving the bed and garden spot logic off fixed POIs.
- The lower-risk alternative is to keep the cottage in place and only add per-wall and ceiling overlays. The geometry merged into `Home_Floor` would then stay un-hideable.

**9. Pitfalls**
- The scene is generated: any field on `SidHome` needs SceneOnly → Meshy install → PlayerOnly, so prefer runtime and JSON changes.
- Never touch the hero or player prefabs.
- On the memory-limited machine: prerender icons (`StudioRenders` already does this for `furn_*.fbx`; extend it for variants); no `FindObjectsByType` per frame; avoid adding `Harbor/Resources` assets.
- Add a `-sidneyDecorAudit` that writes its test save under `Reports/`.

## 6. Open questions / Play Mode checks

- Real pivots and heights of the `furn_*` models: is the starter wall art at floor level, and is the fern inside the counter?
- Are the back wall and partitions inside `Home_Floor`, and what material are they (does paint reach them)?
- Real ceiling mesh height, and the window positions on each wall.
- The seated-then-store-the-seat scenario; PassOut during decorate; whether one Esc both cancels and exits.
- Collider shapes for the armchair at -110° and for anything at 45°; whether the starter dining chairs can be put back.
- Whether the horizontal tile scroll, the camera zoom and piece rotation conflict on the wheel.
- Frame cost of `RefreshTiles` after each drop.
- If you choose the `SidRoom` approach: sleeping, weather and audio behaviour while `Indoors` comes from the room instead of the AABB.