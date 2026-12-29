# Sidney Harbour: town rules for AI editing

## Index: read this first

**Don't read the whole file by default.**
1. Always read **§0 TL;DR** and **§6 Forbidden actions**. They're short.
2. Find your request type in the table below and read only the sections it lists.
3. Read the full document only for a structural change, a pipeline or build change, or when the request touches several asset classes at once.

Each rule ID (for example `MBX-2`) is self-contained, so you can search for it directly.

| If the request is about… | Read these sections | Rule IDs |
|---|---|---|
| Any town change (always) | §0, §6, §9.1 | — |
| Fences, hedges, low walls, boundaries | §3 (RC1, RC4), §4 (fences row), §5.3, §5.4, §8 (B1–B4) | FEN-1…6, GATE-1…3 |
| Mailboxes | §3 (RC3, RC4), §4 (mailboxes row), §5.5, §5.13, §8 (B5–B7) | MBX-1…5, LOT-1 |
| Buildings in or near the street, facing, overlaps | §1 (cross-section), §3 (RC2), §5.1, §5.2, §8 (B8–B10) | ST-1…4, BLD-1…6 |
| Floating roofs, leftover walls, wall stubs, holes | §2.2, §3 (RC1), §5.11, §10 item 5 | ARC-1…3, BLD-5 |
| Windows, storefronts, fake interior previews, interiors | §3 (RC8), §4 (storefront and interiors rows), §5.10, §8 (B13–B14) | WIN-1…5 |
| Benches, lamps, bins, signs, planters, taxi stands | §3 (RC2, RC4), §4 (furniture rows), §5.6 | FUR-1…6 |
| Street lights, night lighting, how the town looks after dark, car headlights and rear lights | §4 (street lighting row), §5.6, §5.14 | LGT-1…5, FUR-1, FUR-2, FUR-5 |
| Crosswalks, road markings, signals | §4 (crosswalks row), §5.7 | XW-1…4 |
| Parked cars | §5.8 | CAR-1…4 |
| Trees, plants, flowerbeds | §4 (trees row), §5.9 | VEG-1…4 |
| Waterfront, marina, piers, promenade, rails; turning land into open water | §4 (marina and open water rows), §5.12, §8 (B12) | WTR-1…4 |
| A townsperson's home you can visit (Grace's House) | §4 (visitable homes row), §5.2, §5.10, §9.2 | BLD-1…5, WIN-3, LOT-4 |
| Plots, lots, house claiming, street names | §3 (RC3), §5.1 (ST-3), §5.13, §7, §8 (B7, B16, B17) | LOT-1…4, ST-3 |
| Where shops may stand, the four places off Beacon Avenue; the neighbour homes on the old storefront lots off Beacon Avenue | §4 (neighbour homes row), §5.1 (ST-6), §5.2, §5.3, §9.2 | ST-6, BLD-1…4, FEN-1, FEN-5, GATE-1…2 |
| Roads, street graph, road ends, traffic layout | §1, §3 (RC2), §5.1, §7 | ST-1…4 |
| Street widths, kerbs, pavements, verges, lanes | §1, §4 (road and street graph rows), §5.1, §5.8, §9.2 | ST-2, ST-5, CAR-1 |
| "It was fixed but came back" / rebuild problems | §2.3, §3 (RC6, RC7), §9.2 | — |
| Writing or running validation checks | §5 (the needed subsection), §9.3 | — |
| Big refactor or pipeline cleanup | Full document, especially §2, §4, §10 | — |
| Unknown data field, coordinate or naming oddity | §1, §7 | — |
| Implementing a Town Planner proposal (`dev.cmd` export, `*.townplan.json`) | `Docs/TOWN_PLANNER.md` (*Implementing a proposal*), then the rows above for each asset class it touches | — |

**Section map**

| § | Section | Purpose |
|---|---|---|
| 0 | TL;DR | The six core rules |
| 1 | Vocabulary | Terms, units, heights, cross-section |
| 2 | How the town is built | Layers, mesh lineage, rebuild trap |
| 3 | Root causes RC1–RC9 | Why bugs recur |
| 4 | Ownership table | Which script owns each asset class |
| 5 | Placement rules | All rule IDs with their checks |
| 6 | Forbidden actions | What never to do |
| 7 | Data quirks | Known traps in the data |
| 8 | Backlog B1–B20 | Current known violations |
| 9 | Workflow | Per-task steps, build order, rules validator |
| 10 | Structural fixes | The long-term cure |
| 11 | Prompt template | For the user |
| 12 | Maintaining this file | Keeping it up to date |

---

This file covers any change to the town: buildings, fences, walls, mailboxes, street furniture, crosswalks, parked cars, trees, windows, roofs and the waterfront. It applies to Claude, Cursor, Astra, Codex or any other assistant.

This file does three things:
1. It explains how the town is built.
2. It explains why past fixes kept coming back.
3. It sets the rules every change must follow.

If a request conflicts with this file, say so before you edit. Don't work around it quietly.

> Written 29 Oct 2026 from a read-through of `Assets/Sidney/Editor/*`, `Assets/Sidney/Resources/*.json`, the `Reports/Sidney/*` audits and the latest screenshots. Some numbers below are marked **(inferred)**. Confirm them against `SidTraffic.HalfWidth`, `SidHousePlot` and `Generated/surface_plan.bytes` before relying on them. When you confirm or correct one, update this file.

---

## 0. TL;DR for the assistant

1. **Fix the producer, not the scene.** Every visible object comes from a script and a data file. Find that producer (§4) and change it there.
2. **Never fix one spot by its coordinates.** No `new Vector3(-128.7f, .18f, -87.6f)`, no hand-written list of x/z boxes, no "the tree nearest (-132, -90)". A rule that only holds at one coordinate isn't a fix.
3. **Never delete or move triangles in merged chunk meshes (`Ground_*`, `Buildings_*`, `Details_*`) to fix a bug.** That's how 30 or more layered patches came about. Fix the source mesh or the placement data, or replace the merged geometry with a real object (§6).
4. **One owner per asset class.** Mailboxes, fences, benches and taxi stands are each placed and moved by 2–4 different passes today. Don't add another one. Remove or merge the extra owners.
5. **Every rule in §5 has a check.** A fix is done when the check passes for the **whole town** on a fresh rebuild. One nice screenshot of one spot doesn't count.
6. **A rebuild wipes the post-build passes** (§2.3). If your fix only exists in the saved `Sidney.unity`, it will disappear.

---

## 1. Vocabulary

| Term | Meaning |
|---|---|
| **Chunk** | One `Assets/Sidney/Town/Sidney_X_Y.fbx`. It holds the merged meshes `Ground_X_Y` (terrain, lawns, pavers, seawalls, stairs and **old fences in `M_Wood`**), `Buildings_X_Y` (merged old buildings), `Details_X_Y` (piers, rails, bandshell), plus `Water*`, `Land*` and `Backdrop*`. |
| **Kit building** | A separate prefab from `Town/Cozy/*.fbx` (`cozy_house_*`, `cozy_cottage_*`, `cozy_shop*`, `cozy_shoprow*`, `cozy_apartment_*`, `cozy_far*`). Its pivot is the centre of the front wall, and +z points out of the front. Dimensions are in `sidney_buildings_meta.json`. |
| **Storybook buildings** | Kit buildings that `SidneyRebuild.Buildings` places on top of old merged buildings after clipping those out of `Buildings_*`. |
| **Plot** | A lot the player or a neighbour can own. There are two kinds: `P*` from `sidney_plots.json`, and `R_<x*100>_<z*100>` generated by `SidneyHousing.ResidentialPlot`. |
| **Layout lot** | An entry in `sidney_layout.json` `lots` (83 of them, only on the east–west avenues). This is **a separate system from plots**, and the two never reference each other. |
| **Surface plan** | `Generated/surface_plan.bytes`. A raster with 0 None, 1 Road, 2 Kerb, 3 Pave and 4 Round, scanned from the old town ground at the old street widths. It is an **input** even though it sits in a Generated folder. `SidneySurface.Load` narrows it to the widths in `sidney_cozy.json` (`SidneySurface.Narrow`, Nov 2026), which adds class 5 Verge; every `ClassAt` caller gets the narrowed plan. |
| **Frontage plan** | `Generated/frontage_plan.bytes` (gzip, same grid; `Tools/art_scripts/town/plan_frontage.py`). The old ground's front paths and driveways: where one meets the strip a moved pavement left behind, that strip is paved instead of grass. |
| **Verge** | The grass strip between a pavement and the gardens behind it, left where the pavement moved in towards the narrower street. |
| **Street graph** | `sidney_cozy.json` → `traffic.nodes/edges` (30 nodes, 41 edges). It drives traffic, parking and `ClearRoads`. |
| **Frontage** | The band between the back of the pavement and a house's front wall, holding the fence line, gate, mailbox and front path. |

**Units and conventions.** Metres, with y up. Yaw 0 faces +z and yaw 90 faces +x (shop POIs use the opposite convention; see §7). Town bounds are x -402..170, z -275..255. Sea level y = -1.7.

**Surface heights (`SidneySurface`):**
- Road `RoadY` 0.06
- Kerb `KerbY` 0.19
- Pavement `PaveY` 0.18
- Verge `VergeY` 0.165
- Old ground ≈ 0.15

**Street cross-section (confirmed Nov 2026 by `SidneyStreetWidth.Check`, ST-5), measured from the street centreline:**

| | Scanned plan (before Nov 2026) | Now (narrowed) |
|---|---|---|
| Residential and cross streets: kerb face | 5.25 m (carriageway 10.5 m) | 4.75 m (carriageway 9.5 m), `traffic.kerbInset` 0.5 |
| Beacon Avenue: kerb face | 7.75 m (carriageway 15.5 m) | 6.25 m (carriageway 12.5 m), `traffic.beaconKerbInset` 1.5 |
| Kerb | 0.25 m | 0.25 m |
| Residential pavement | 2.25 m, out to 7.75 m | 2.25 m, out to 7.25 m, then a 0.5 m verge (paved in line with a front path or driveway) |
| Downtown and Beacon Avenue pavement | runs on to the shopfronts | the same, starting at the new kerb |
| Lane centre (traffic) | 1.9 m (Beacon 2.6 m) | 1.35 m (Beacon 2.6 m) |
| `SidTraffic.HalfWidth` | 5.3 m (Beacon 7.6 m) | 4.8 m (Beacon 6.1 m) |

Plot front edges still sit at 7.95–8.0 m: the verge lies between the pavement and the lot.

---

## 2. How the town is actually built

### 2.1 Layers, bottom to top
1. **Blender chunks** (`Sidney_*.fbx`). These are huge merged meshes. Fences, walls, trims, roofs and pavers are all baked in. **You cannot select one fence or one wall here. It is just a set of triangles in a shared mesh.**
2. **Data JSON:**
   - `sidney_layout.json`: 368 colliders, 2,597 props, POIs, lots and paths.
   - `sidney_cozy.json`: 131 kit buildings, 270 props, the street graph, a `remove` list and taxi `places`.
   - `sidney_plots.json`: plots P1–P8, house types and starter furniture.
   - `sidney_buildings_meta.json`: kit dimensions and doors.
3. **The scene build** (`SidneyGameBuilder.BuildScene`). It rebuilds the scene from scratch with `EditorSceneManager.NewScene`. In order:
   1. `SidneyTownBuilder.Build`, which runs chunks → `SidneySurface` → colliders → props → `SidneyCozyTown.Build` → `SidneyRebuild.Buildings` (clip old buildings, place the kit) → boundaries.
   2. Gameplay objects.
   3. `SidneyStreets` (`ClearRoads`, `Streets`/crosswalks, `Dress`).
   4. `SidneyRebuild.StreetFurniture`.
   5. **`SidneyPolish.Run`** (about 150 KB: shops, storefronts, window displays, benches, collisions and more).
   6. **`SidneyScenePolish.Run`** (`RepairArchitecture`, `RoundaboutPolish`, `SettleProps`, `SidneyLandscaping.FixPlants`).
   7. Navmesh, map render and save.
4. **Post-build passes on the saved scene.** None of these run in `BuildScene`:
   - `SidneyTownEnvironment.Apply`: crosswalks again, white residential boundaries, tree clearance, taxi stand, parking, marina, coast, park path.
   - `SidneyGeometryFix.Apply` and `ApplyPass2`.
   - `SidneyHousing.Install` (plots, gates, white fences, interiors).
   - `SidneyCottageLot.Apply`.
   - `SidneyMailboxCleanup.RemoveAndBuild`.
   - `SidneyLandscaping.Apply*`.
   - `SidneyRoundaboutPolish.Refresh`.
   - `SidneyTownOverhaul.Navigation`.
5. **Runtime.** `SidHousing` spawns houses and mailboxes when a plot is claimed, hides "backdrop" houses, and so on.

### 2.2 Mesh lineage: why a single wall is hard to fix
One chunk MeshFilter can pass through all of these stages:

`FBX → Generated/Cut (Rebuild) → Generated/Repaired (ScenePolish) → Generated/Polish storefront copy → Generated/Environment _low_boundaries → Generated/HousingGates _gate → Generated/GeometryFix variants → Generated/LotCleanup`

Several passes **edit the current mesh in place** if it is already under `Generated/`: `Commit`, `RepairMarinaApproach`, `RepairDisconnectedStairs`, `ReseatCoveStairs` and `ClearFloatingRemnants`. Some of them overwrite the copy that other passes treat as the pristine original. Fixes also undo earlier fixes. For example, `GeometryFix.RestoreOverbroadEdits` exists because earlier triangle deletions "punched marina holes".

### 2.3 The rebuild trap
`BuildAll`, `SceneOnly` and `TownOnly` start from `NewScene`. **Every post-build pass in §2.1 step 4 is lost on rebuild** and must be re-run by hand in the right order. No script records that order. Some of those passes are one-shot: they use "already applied" markers, delete triangles in place or destroy objects. Re-running them in a different order gives a different town.

In addition, `SidneyStreets.Dress` reads `Resources/sidney_map.png`, which the **previous** build rendered. So the result of a build depends on the build before it.

---

## 3. Root causes: why AI kept "fixing the symptom"

Every recurring bug you reported traces back to one of these causes. When you get a bug, name which cause applies **before** proposing a fix.

| # | Root cause | Symptoms it produces |
|---|---|---|
| **RC1** | **Fences, walls, trims and roofs are baked into merged chunk meshes.** No object exists per fence or wall, so fixes become triangle surgery. | Incomplete fences, fences floating in lawns, walls left behind, beams floating over empty lots (1,488 triangles were removed in one pass), walls that only half disappear. |
| **RC2** | **Three different definitions of "road"**: (a) street-graph centreline plus `SidTraffic.HalfWidth`, (b) the `surface_plan` raster, (c) the navmesh `RoadBlockers`. Four off-road sweeps (`ClearRoads`, `StreetFurniture`, `SettleProps`, `FixPlants`) each use a different one. | Props or mailboxes on the pavement or kerb, a lamp on roundabout asphalt, buildings straddling road ends, crosswalks at odd places. |
| **RC3** | **Two lot systems** (layout `lots` and plots, `P*`/`R_*`) that don't agree. `ResidentialPlot` ends the lot at the porch plus setback instead of at the pavement. | Mailboxes about 4 m outside "their" lot (the search radius was widened to 4.1 m instead of fixing the lot edge). Orphaned lots. Wrong street names ("Bevan" assigned to Oakville houses). |
| **RC4** | **Several owners per asset class.** Mailboxes have 3 sources: layout `mailbox_post`, the POI `home_spot` mailbox and runtime `SidHousing`. Fences have 3: baked, white boundaries and generated white fences. Benches are moved by 4 passes. Taxi stands are placed 3 times. | Duplicate mailboxes, a missing mailbox after a fix, benches that turn back around, a fix that "worked" until another pass ran. |
| **RC5** | **Hard-coded coordinates and one-off spot patches.** `SidneyPolish` has about 157 literal `new Vector3(...)` and `SidneyGeometryFix` about 29. Examples: wall tables by x, single trees moved by position, one mailbox deleted by position. | The bug comes back at the next similar spot, or after a rebuild. |
| **RC6** | **Post-build passes are not part of the build** (§2.3), and some are destructive or one-shot. | "It was fixed yesterday." |
| **RC7** | **Data isn't updated when the scene is fixed.** JSON still contains props that installs delete (a picnic table in P1, flowerbeds in P8), the retired cottage's 34 POIs, and parked cars that are later deactivated. | Things reappear on rebuild. |
| **RC8** | **Exteriors and interiors are separate worlds.** Shop rooms sit underground (y -32 to -53) and house interiors at y -38 to -58. Doors teleport the player. Shop windows show a fake 1.65 m "Window display" box. Room back walls show emissive "Window light" planes. | Windows show an interior that doesn't match the real room, or show a fake preview. Interior windows don't line up with exterior ones. |
| **RC9** | **Validators check the wrong things.** `SidneyValidate` checks missing scripts, shaders and kit overlaps. It does **not** check props on the road, floating or buried props, fence completeness, mailbox count or position, crosswalk placement, buildings on the road or building facing. `TownEnvironment.Validate` checks hard-coded routes and **one** gate. | Everything reports "PASS" while the bugs are visible. |

---

## 4. Ownership: one producer per asset class

When you fix something, edit **its producer**. If the table lists more than one, the extra owners are the bug: consolidate them, and don't add another.

| Asset class | Data source | Producer today (method) | Other passes that also touch it (**to consolidate**) |
|---|---|---|---|
| Road, kerb, pavement surface, verges | `surface_plan.bytes` (scanned widths) narrowed by `sidney_cozy.json` `traffic.kerbInset` / `beaconKerbInset`, `frontage_plan.bytes` | `SidneySurface.Build` (classes from `SidneySurface.Narrow`) | `SidneyRoundaboutPolish.Apply` (clips Ground in r 12.8 only; it draws no kerb). `SidneyStreetWidth.Install` re-runs `Build` on the saved scene; `SidneyStreetWidth.InstallRoundabout` lays only the roundabout and the tiles round it again |
| Street graph and traffic (nodes, edges, lanes, street widths) | `sidney_cozy.json traffic` (`lane`, `beaconLane`, `kerbInset`, `beaconKerbInset`) | `SidTraffic` (`HalfWidth` = scanned half-width − kerb inset) | `plan_town.py` must be updated whenever nodes, lanes or widths change |
| Kit buildings | `sidney_cozy.json buildings`, `sidney_buildings_meta.json` | `SidneyCozyTown.Buildings`, `SidneyRebuild.Buildings` | `GeometryFix.RepairKitRoofSpikes`, `ClearFloatingRemnants` |
| Named residential designs (House 1 on Bevan Avenue 270, plot `R_-27000_-9537`; House 2 on the Oakville corner, `R_-26102_-14576`; House 3 on Bevan Avenue 288, `R_-28820_-14499`, Nov 2026) | `sidney_layout.json` collider `"kit"` (`colliders[65]`: `"kit": "cozy_house_12"`; `colliders[61]`: `cozy_house_13` + `"joins"`; `colliders[57]`: `cozy_house_14` + `"eaveCut": 1.2`), meta `"named": true`, `make_buildings.py` `house_one` / `house_two` / `house_three` | `SidneyRebuild.Buildings` (a lot that names a kit gets it at scale 1, never stretched; named kits are never picked for other lots, and `Separate` treats them as fixed; `"eaveCut"` also cuts the old building's eaves that stick out past the lot's cut area, wholly in the air only, `InEave`) | none. `SidneyRebuild.InstallNamedKits` does the same on the saved scene (idempotent: swaps the storybook building on that lot, remaps its materials, keeps the housing plot pointing at it, removes the lot's yard pieces and mailbox the layout no longer lists, and for a design with its own driveway the unlisted props on its footprint, path, driveway and front garden; `CutEaves`). A wider house on the same pivot keeps its plot id; `SidneyHousing.InstallHouseTypes` measures the lot again around it (`ReplotMovedHouses`) |
| NPC placeholder houses: the Design Team's two NPC designs (Garden Cottage `cozy_npc_0`, Harbour Townhouse `cozy_npc_1`, Nov 2026) on every residential lot no player lives on | `sidney_plots.json` `"npcTypes"`, meta `"named": true, "npc": true`, `make_buildings.py` `npc_garden_cottage` / `npc_harbour_townhouse`; per lot `SidHousePlot.npcTypes` (set by the installer) | Runtime only: `SidHousing.ShowResident` (called by `RestoreNeighborhood` and `RestoreTown`) stands the lot's planned design (`SidHousing.NpcType`: the designs alternate along each side of a street) as a resident's house while no player's house stands there, and keeps the lot's own storybook house (`existingHouse`) hidden. Nothing is placed in `Sidney.unity`, and no coordinates are stored | none. `SidneyHousing.InstallNpcHouses` (also run by `Install` and `InstallHouseTypes`) measures the designs (`MeasureType`) and offers each one on a lot only where it fits and stands inside the ground of a house type the lot already offers (`Inside`); the showcase lots (a named kit that is not an NPC design: Houses 1-3) get none. It also checks every possible NPC house against its neighbours (BLD-4) in `Reports/Sidney/NpcHouses/install.txt` |
| Decorative storefronts and emptied lots (Beacon Avenue's smaller storefronts and the four open-space sites, Buildings Update 1.0, Nov 2026) | `sidney_layout.json` collider `"shopKit"` (the kit to stand there, at its own size, as scenery) or `"open": true` (clear the lot, build nothing) | `SidneyRebuild.Buildings` (BLD-7, BLD-8). A `"shopKit"` lot takes the named-kit path: own size, never stretched, pivot on the lot's front line, plus `SidDecorativeFacade`. An `"open"` lot is cut out and skipped in the placement loop | none. `SidneyPolish.NewShops` and `SidneyRestaurant` skip a building with `SidDecorativeFacade`, so a decorative storefront never becomes a real shop. `Separate` treats it as fixed, like a named design |
| Neighbour homes on the old storefront lots off Beacon Avenue (Beacon Avenue consolidation, Nov 2026: homes where the downtown shop-houses, the Harbor Arcade's former lot and the waterfront apartment blocks stood; 61 since SH-087, when four of those lots went to places) | `sidney_cozy.json` `"homes"` (kit, NPC design, position, facing, street, and the lot: centre, width × depth, facing), planned by `Tools/art_scripts/town/plan_neighbour_homes.py` (`plan_town.py` calls it, so a regenerated cozy town gets the same homes; a shop POI's `"lot"` takes the place of the home planned there, and a lot beside it gives way); the waterfront lots are `sidney_layout.json` colliders with `"open": true, "homes": true` | `SidneyNeighbourHomes.Build`, called by `SidneyCozyTown.Build`: the NPC design (`cozy_npc_0` Garden Cottage, `cozy_npc_1` Harbour Townhouse, alternating along each street side) at its own size under `Cozy buildings` with `SidNeighbourHome` (the lot, the gate, the steps), a lawn where the lot is paved ground, a paver front path to the pavement, and one hedge per lot line (shared lines once) open for a 1.4 m gate in line with the door, under `Neighbour home yards` (`SidNeighbourYard`). Not housing plots: nobody can buy, build on or enter them | none. `SidneyPolish`'s kit collision and `Entrances` (front path kept clear) treat them as homes. `SidneyNeighbourHomes.Install` does the same on the saved scene (idempotent): the waterfront apartment blocks through `SidneyRebuild.RunBuildingsUpdate`, every shop-house out, the pocket gardens and string lights drawn again from the data, their dressing moved with them (`Reports/Sidney/BeaconConsolidation/prop-moves.json`), town dressing on a lot or its path cleared, the homes built, the navmesh and the map made again. Check: `SidneyNeighbourHomes.Check` |
| Old merged buildings | Chunk FBX | Blender | `SidneyRebuild` (clip), `GeometryFix` (wall tables), `Polish.PrepareStorefronts`, `ScenePolish.RepairArchitecture` (blanket Cull Off) |
| Residential fences and boundaries | Chunk `Ground_*` `M_Wood` + `SidneyHousing.WhiteFence` | `TownEnvironment.ResidentialBoundaries` (**now called by `BuildScene`**, see §9.2 step 1), `SidneyHousing.WhiteFence` | `RemoveDuplicateResidentialFences`, `SidneyHousing.CutGate` |
| Hedges | `sidney_layout.json` `hedge` (53, with `length`) | `SidneyTownBuilder.Props` | `Housing.CheckPlot` (soft prop removal) |
| Gates and front paths | Plot | `SidneyHousing.CutGate` | `Polish.Entrances` (deletes planting on paths) |
| Mailboxes | layout `mailbox_post` (82) | `SidneyTownBuilder.Props` | GameBuilder POI mailbox, runtime `SidHousing` spawn, `SidneyMailboxCleanup`, `SidneyCottageLot` |
| Benches, lamps, bins, a-boards, planters | layout + cozy `props` | `SidneyTownBuilder.Props` | `ClearRoads`, `StreetFurniture`, `Polish.BenchViews`, `SettleProps`, `TownEnvironment.ParkAndPromenade` |
| Street lighting: the lamps along the residential avenues, cross streets, dead-end stubs and park paths (Nov 2026 night lighting pass) | Street graph (`sidney_cozy.json traffic`) + `surface_plan.bytes` (kerb edge) + layout `paths` (`park_inner`, `promenade_park`) | `SidneyStreetLights.Place` (same lamp and `SidneyTownBuilder.Configure` as the layout's), under `Props/Lamps/Street lighting`; called in `BuildScene` before the navmesh bake | none. It never moves the layout's lamps; it leaves out any spot within 10 m of one. `SidneyStreetLights.Install` re-runs it on the saved scene (idempotent: the root is rebuilt). Runtime look: `SidneyLamp`, `SidneyDayCycle.UpdateLamps` / `Apply`, `SidWeather.SetupNightGrade` |
| Crosswalks and signals | Street graph + surface plan | `SidneyStreets.Crosswalks` | `TownEnvironment` → `SidneyStreets.RebuildCrosswalks` |
| Parked cars | layout `parked_car` (177) + cozy `remove` | `TownEnvironment.Parking` (re-seats 64, deactivates the rest) | `SidneyTownBuilder.Props` |
| Trees, plants, flowerbeds | layout + cozy props | `SidneyLandscaping.FixPlants` (the strictest) | `Streets.Dress` (reads the last map), `Polish.Entrances`, `TownEnvironment.ResidentialTreeClearance` / `EntryTreeClearance` (hard-coded) |
| Taxi stands | cozy `places` | `SidneyCozyTown.TaxiStands` | `Polish.TaxiStands`, `TownEnvironment.TaxiStandClearance` |
| Storefront glass, window displays, signs | Shop POIs | `SidneyPolish.Shops` (`PrepareStorefronts`, `WindowDisplay`, `StorefrontSign`) | `ClearShopSignBunting` |
| Shop and house interiors | POIs, plots, `sidney_plots.json` `types[].interior` + `interiors[]` (per-type starter sets) | `SidneyPolish.ClosedRoom`, `SidneyHousing.BuildInterior` (every lot gets one frame per interior plan: `Frame` = the shared cottage plan, `Frame house1` = House 1's rooms, `SidneyHousing.HouseOne`; `SidHousing.Spawn` switches by house type). House 1 is shown room by room: its meshes are split per room and its inner doors stay shut, with an E prompt each side (`SidRoomView` on the frame draws and lights only the room the player is in) | `SidneyInteriorPolish` |
| Named venues (Harbor Arcade on Fourth Street, west side north of Beacon Avenue, since SH-087; on Beacon Avenue from Nov 2026, on First Street before that): kit building, street front, room, machines | `sidney_layout.json` shop POI `arcade` (`"venue": "cozy_arcade_0"`, `"front"`: the facade line, `"counter": false`), `sidney_buildings_meta.json` (`bays`, `sign_z`), `Assets/Sidney/Arcade/`. Its former lot on First Street (kit pivot (-103.1, -49.75), yaw 90, 10.5 × 10 m) holds a neighbour home since the Beacon Avenue consolidation (Nov 2026; `plan_town.py` `CLEARED` keeps the arcade off it, `sidney_cozy.json` `"homes"` puts the home there) | Old building cut: `SidneyRebuild.Buildings` (venue lots from the POI). Venue: `SidneyPolish.Arcade` (`SidneyArcade.cs`), run inside `SidneyPolish.Run` | none. `SidneyPolish.InstallArcade` does the same on the saved scene (idempotent): `CutVenueLots`, removes the storybook building and shell collider on the lot and the arcade's earlier building, rebuilds the venue, re-runs the parking pass (`RefreshParkingInScene`, CAR-2), bakes the navmesh and draws the map again. Check: `SidneyArcadeRelocation.Run` (`Reports/Sidney/ArcadeRelocation`) |
| Named venues (The Harbour Lights, the Restaurant & Bar on Beacon Avenue, in place of Golden Lantern Kitchen): kit building, street front, room, seats, zones | The storefront `SidneyPolish.NewShops` picks first (nearest the middle of the Beacon Avenue shops), `sidney_buildings_meta.json` `cozy_restaurant_0` (`bays`, `sign`), `Assets/Sidney/Restaurant/` | `SidneyPolish.Restaurant` (`SidneyRestaurant.cs`), called from `NewShops` inside `SidneyPolish.Run` | none. `SidneyPolish.InstallRestaurant` re-runs the same producer on the saved scene (idempotent; it removes Golden Lantern Kitchen, swaps in the venue kit, and re-places the bins and a-boards in front of it from `sidney_layout.json`) |
| Named venues (Morning Tide Coffee House, on Bevan Avenue by the Fishing Pier since SH-087; on Beacon Avenue in place of Beacon Bakery before that): kit building, street front, room, seats, zones | `sidney_layout.json` shop POI `cafe` (`"venue": "cozy_cafe_0"`, `"front"`: the facade line), `sidney_buildings_meta.json` `cozy_cafe_0` (`bays`, `sign`, `sign_y`), `Assets/Sidney/CoffeeShop/` | Old building cut: `SidneyRebuild.Buildings` (venue lots from the POI; the shop is no longer protected). Venue: `SidneyPolish.Cafe` (`SidneyCafe.cs`), run inside `SidneyPolish.Run` | none. `SidneyPolish.InstallCafe` does the same on the saved scene (idempotent): `SidneyRebuild.CutVenueLots` cuts the old building out of the current chunk meshes, Beacon Bakery's store, shell colliders and pavement chairs go, the venue is rebuilt. `SidneyPolish.Shops`, `PrepareStorefronts` and the GameBuilder pavement seating skip a venue POI |
| Places off Beacon Avenue (SH-087, Dec 2026: the Sidney Library on Sidney Avenue, the Coffee House on Bevan Avenue, The Stitchery on Third Street, the Harbor Arcade on Fourth Street) and the small gardens on the Beacon lots they left | `Tools/art_scripts/town/plan_places.py` (its `PLACES` and `GARDENS` tables) writes: the shop POI's `"street"` and `"lot"` (centre, width × depth, facing) with its `front`, `door`, `inside`, `pos`, `yaw`; the `beacon-garden-*` parks and their dressing; the emptied lots' colliders (`"open": true`, `"shopDoor"`: where the old door was, so `SidneyPolish.NewShops` keeps the storefronts beside it decorative); then runs the homes planner | the venues' own producers (rows above) read the POI; the parks, dressing and homes are their usual producers' | none. `SidneyPlaceDistribution.Install` does the same on the saved scene (idempotent): carries each venue whole (building, street front and the room below) to its POI, so later refits of a room are kept; homes, gardens, dressing, lamps, parked cars, walkers, navmesh and map again. Check: `SidneyPlaceDistribution.Check` (`Reports/Sidney/PlaceDistribution`) |
| Marina, shore, promenade | Chunks + layout `shore` | `SidneyTownEnvironment` (Marina, CoastalSurfaces) | `GeometryFix` (shore seams, under the same object name "Ground coastal transition"). **The Port Sidney Marina is gone (ticket 14J, Dec 2026)**: it lies in open water (next row); its passes (`TownEnvironment.Marina`, `RepairMarinaFingerEnds`, `MarinaCollision`, the marina walking routes of `ValidateWalking`, `GeometryFix.RepairMarinaApproach`, `RepairMarinaOverwaterSheet`, `CapBreakwaterRoot`) find nothing or skip, saying why. The taxi place, postcard and townsfolk spot keep the id `marina` and now name the **Harbour Promenade** |
| Open water by data (ticket 14J: the marina and the Pier Hotel's platform) | `sidney_layout.json` `"sea"`: areas of convex pieces (x, z, counter-clockwise) | `SidneySeaAreas.Apply`, run by `SidneyTownBuilder.Build` right after `SidneyRebuild.Buildings`: every `Ground*`, `Details_*` and `Buildings_*` mesh is clipped at the outline (what lies inside goes; a mesh left empty is removed) and a rock sea wall (`Sea areas/Sea wall`, M_Rock, collision) goes down wherever the outline runs along ground above the water. The props inside are data (removed from `props`) | none. `SidneyPolish.InstallGraceHouse` runs the same on the saved scene (idempotent: a second run cuts nothing and draws the same wall) |
| Townspeople's homes you may visit (Grace's House, Grace Mitchell's, Mount Baker Avenue east end, ticket 14J, Dec 2026) | `sidney_layout.json` POI `{"kind": "estate", "id": "grace"}` (kit, pivot, yaw, owner); the kit's meta `site` (the lot in the model's frame); `make_buildings.py` / `grace_house.py` `cozy_grace_0` (house, garage with María's flat, garden, fences, drive in one model). The storybook lot it replaced is `"open"` (BLD-8) | `SidneyPolish.GraceHouse` (`SidneyGraceHouse.cs`, rooms in `SidneyGraceHouseRooms.cs`), run inside `SidneyPolish.Run`: the model at its own size on the data's pivot with its collision; the old lots' dividers and low garden walls inside the site cut (west and back lines kept: they are the neighbours'); the rooms below the town (y -152, the upper floor 40 m east in the same frame) with doors in and out (front door and terrace doors, verb "Visit"), stairs (E), seats and look-at points (`SidKind.Visit`); a map place (`SidStore.Kind.Residence`); the owner's home door and her place inside (`SidNPC.homeInside`) | none. Not a housing plot: nobody can buy it. `SidneyPolish.InstallGraceHouse` does it all on the saved scene (removes the storybook house and its plot first, then `InstallHouseTypes`, `RunBuildingsUpdate`, the sea areas, the estate, the street lights, the navmesh and the map). Check: `-sidneyGraceHouseAudit` (`LocalToolData/GraceHouse/grace-run.ps1`), `Tools/test_online_on_d.ps1 -Scenario grace` |

**Rule OWN-1.** When you touch an asset class with more than one producer, first tell the user which passes conflict. Then propose merging them into the primary producer. Don't patch the last pass in line.

---

## 5. Placement rules

Each rule has an ID, a statement, a **measurable check**, and the producer that must enforce it. "Plot" means any `P*` or `R_*` plot. "Road" means the **surface-plan** classes Road (1) and Round (4). Until RC2 is fixed, also test the graph band, and treat a hit in either as a failure.

### 5.1 Streets and zoning (ST)
- **ST-1 Zones are exclusive.** Every ground point is exactly one of: road, kerb, pavement, frontage/lawn, building footprint, park, shore or water. Nothing solid stands on road or kerb except approved street fixtures in the kerb band: signal posts, lamps on the pavement edge, hydrants, a crosswalk post.
  - Check: sample each solid's footprint at 0.25 m against the surface plan.
- **ST-2 One road definition.** Any new code that asks "is this on the road?" must call a single shared function. Today that is `SidneySurface.IsRoad` / `ClassAt`. Don't write a new distance-to-centreline test.
- **ST-3 Street names come from data,** never from x/z bands in code (`ResidentialPlot` does this today and gets Oakville and Mount Baker wrong). There must be one spelling per street across `layout.lots`, `plots.json`, labels and code ("Oakville Avenue", not "Oakville Ave" or "OAKVILLE AVE").
- **ST-4 Road-end and graph changes go in the source.** If a node moves, update `plan_town.py` **and** `sidney_cozy.json`, and keep the node IDs truthful. Today key `"-40,160"` is at (-55, 160). Note the mapping in this file.
- **ST-5 Street widths come from data, and a sidewalk moves as one piece.** The carriageway between kerbs is the scanned width less twice the street's kerb inset (`sidney_cozy.json` `traffic.kerbInset`, `beaconKerbInset`; residential 9.5 m, Beacon Avenue 12.5 m). Kerbs stay 0.25 m. A residential pavement keeps its 2.25 m and moves in with its kerb; the strip it leaves is a grass verge, paved only in line with a front path, a driveway or a plaza. Corners stay square. A street that runs into the roundabout keeps its width and its kerbs up to the ring road: `SidneySurface.Mouths` reads its kerb lines from the plan, and the mesh and `ClassAt` both use them, so the kerb has no gap there. Never widen or narrow one street by coordinates: change the inset, or add a per-street inset to the data. Traffic keeps half a car plus 0.25 m from the kerb, and a car parked at a residential kerb leaves the lane clear (`lane` 1.35 m).
  - Check: `SidneyStreetWidth.Check` (`Reports/Sidney/StreetWidth/check.txt`): cross-sections of every street at three points both sides against the plan before narrowing (the scan plus the streets and parks added since), the kerb round the roundabout and into its streets (no road edge without a kerb, no kerb without a face, on the scene's meshes), kerb-to-kerb crossings (XW-2), parked cars and your car on the road (CAR-1), furniture and signal poles off the road (FUR-1), taxi stands (FUR-6), and that the scene's road mesh matches the plan. `SidTrafficCheck.Run` checks lanes and turnarounds on the narrowed plan.

- **ST-6 Shops stand on Beacon Avenue, unless the data names another street.** Every store, shop counter, shop prompt, shop door, apartment lobby and storefront building (shop, shop-row, mixed-use apartment and venue kits) opens onto Beacon Avenue: its door within 16 m of Beacon Avenue's centre line. Two exceptions. (1) Beacon Wharf, the pier at Beacon Avenue's seaward end past the roundabout (the Fish Market and The Wharf Cafe, approved 26 Nov 2026). (2) A shop whose POI has `"street"` stands on that street, on its POI's `"lot"`, its door within 16 m of that street's centre line. The project owner approved four on 24 Dec 2026 (SH-087, so that the places are not cramped together): the Sidney Library (Sidney Avenue), the Coffee House (Bevan Avenue), The Stitchery (Third Street) and the Harbor Arcade (Fourth Street). Moving another one needs the owner's approval. A lot a place leaves on Beacon Avenue becomes a small garden, and any other lot off Beacon Avenue that held a storefront holds a neighbour home (`sidney_cozy.json` `"homes"`, §4). Code and signs take the street from the data (`SidMapMarkers.ShopStreet` / `FullStreet`), never from a fixed name. The Pier Hotel by the park was a hotel, not a shop; it was removed with its platform in Dec 2026 (ticket 14J, open water). A townsperson's home you may visit (Grace's House, `SidStore.Kind.Residence`) is no shop: its door says "Visit".
  - Check: `SidneyNeighbourHomes.Check` (`Reports/Sidney/BeaconConsolidation/site-check-after.txt`) over every kit, store, prompt and shop POI in the saved scene; in the game, `-sidneyBeaconAudit` (`LocalToolData/beacon-run.ps1`).

### 5.2 Buildings (BLD)
- **BLD-1 Buildings stand beside streets, never in them.**
  - A building footprint, including porch, steps and ground-level parts, must not touch Road, Kerb or Pavement cells.
  - Awnings, balconies and signs may overhang the pavement only when their bottom edge is at least 2.4 m above it.
  - Check: footprint (oriented box from meta `w`/`d`/`porch`, plus yaw) against the surface plan.
- **BLD-2 Every building faces a street (or the sea or park for named landmarks).** A ray from the front door along +z must hit Road within 15 m. Back-row cottages must face their avenue, not away from it.
- **BLD-3 Front setback.** Residential front wall (porch front) sits 2.5–6 m behind the pavement edge. Shops may sit at the pavement edge.
- **BLD-4 No overlaps.** Footprints may not overlap by more than 0.05 m. That includes hidden or dormant houses that can become visible, and the Meshy/Hazel cottage.
- **BLD-5 Nothing floats or remains.** When a house is hidden or replaced, none of its roof, trim, eave or wall stays behind. Fix this by making old houses separate objects (§6), not by triangle deletion.
- **BLD-6 Kits are complete.** No missing walls, open backs, roof spikes, or back faces punched through. Fix the kit FBX in Blender; don't clip it in Unity.
- **BLD-7 A decorative storefront is scenery, and says so in the data.** A kit building put on a lot by `sidney_layout.json` `"shopKit"` is exterior and collision only: no room, no door, no POI, no `SidStore`, no `SidInteractable`, and no front path. It carries `SidDecorativeFacade`, and every pass that turns a kit into a real venue (`SidneyPolish.NewShops`, `SidneyRestaurant`) skips a building that has it. Decorative storefronts stand on Beacon Avenue only (Ticket #4, Buildings Update 1.0).
  - Check: for each `SidDecorativeFacade`, no `SidStore` / `SidInteractable` / `SidRoom` under it or within 6 m, no shop POI within 9 m, and |z| < 55.
- **BLD-8 An emptied lot is emptied in the data.** To take an old building away and leave open ground, give its `sidney_layout.json` collider `"open": true`. The lot is still cut out of the merged `Buildings_*` chunk mesh and its shell collider still goes, but no kit is placed. Never delete the collider entry instead: the lot is what drives the cut, so without it the old building's triangles stay in the chunk (RC1).
  - Check: nothing stands inside an `"open"` footprint after a rebuild, and the ground under it is continuous (FUR-4, WTR-1).
  - An old building whose canopy or porch stands further in front of its box than the town-wide pad (2.4 m for an open lot, 3.4 m for a house) gives `"frontPad"` (metres) on the same entry: the cut reaches that far in front (the Pier Hotel's entrance canopy, 5 m, ticket 14J).

### 5.3 Fences, hedges and boundaries (FEN)
- **FEN-1 No incomplete fences.** Every residential plot's boundary is a closed loop: front, left, right and back.
  - Each side is either a fence or hedge run, a neighbour's run (shared, never doubled), or a building wall.
  - The only allowed openings are tagged gates or driveways.
  - Check: walk the loop at 0.1 m steps. Any untagged gap over 0.15 m is a FAIL.
  - Today `SidneyHousing.WhiteFence` has **no back run**, so every generated fence is three-sided.
- **FEN-2 Runs end on posts.** A fence ends at a post, a wall or a gate post. It never stops in mid-air or partway along a low wall. Pickets on top of a low wall cover the wall's full length or none of it.
- **FEN-3 One style per frontage.** Height, colour and type stay the same along a street side, unless the change happens at a lot line. For example, white picket 0.76 m on a low wall; hedge 0.8–1.1 m. Don't mix a stone-wall-plus-picket section and a bare picket section within one lot.
- **FEN-4 Fences follow lot lines.** No fence runs across a lawn, a path, a door or a driveway, and none stands alone in an empty lot (seen on the vacant lot screenshot).
- **FEN-5 No double fences.** Never place a second fence or hedge parallel within 0.5 m of an existing one. Fences don't intersect trees, mailboxes or poles.
- **FEN-6 Collision matches the visuals.** The fence collider follows the fence and the gate opening is open in both. No invisible walls in gates, and no gaps in collision where the fence is visible.
- **FEN-7 No raw baked boundary runs.** A residential plot boundary is never the chunk's original `M_Wood` run at its
  authored height. In the residential belt (`x < -30`, `|z| > 35`, `0.09 m <= y < 2.6 m`) every such triangle belongs to
  the lowered `M_WhiteBoundary` geometry under `White residential boundaries`, one mesh per `Ground_*` chunk, and is gone
  from the chunk mesh and its collider. Producer: `SidneyTownEnvironment.ResidentialBoundaries`. Check: the `WOOD` lines of
  `SidneyTownEnvironment.Inspect` must report 0 triangles for every `Ground_-*` chunk (the pier deck wood east of `x = -30`
  and the marina decking in `Ground_0_*` / `Ground_1_*` are not boundaries and stay as they are). Symptom when broken:
  brown wooden fences around the house plots. Raised 26 Nov 2026 after a rebuild shipped exactly that; see
  `Reports/Sidney/BrownFences/README.md`.

### 5.4 Gates and front paths (GATE)
- **GATE-1 One gate per occupied plot.** It is 1.0–1.6 m wide for pedestrians, centred on the front path, and aligned to the door ±0.3 m.
- **GATE-2 A continuous path runs from the pavement to the door steps.** It is at least 0.9 m clear for the player capsule, with no tree, planter, mailbox or fence in it, and steps no higher than 0.35 m.
- **GATE-3 Gates open in both the visuals and the collision.** Never "fix" a blocked gate by changing the validation metric.

### 5.5 Mailboxes (MBX)
- **MBX-1 Never on the street.** A mailbox is never on Road, Kerb or Pavement cells.
- **MBX-2 It belongs to its plot.** It stands on its own plot's frontage, 0.3–1.0 m inside the front boundary, beside the gate (within 2 m of it, never in the gate opening), with the slot facing the pavement.
- **MBX-3 Exactly one per occupied plot,** and none on vacant plots unless the design asks for it. A neighbour's mailbox is never reused for another plot.
- **MBX-4 One producer.** The plot owns its mailbox: `SidneyHousing` or `SidHousing` places it from the plot frame. Layout `mailbox_post` entries must be either converted into plot data or removed, not "searched for" within a radius.
- **MBX-5 Clearances.** At least 0.5 m from trees, hedges and lamps (today 24 posts sit inside hedge spans and one is 0.42 m from a tree).
- Check: count per plot = 1; position in the plot frame meets MBX-2; surface class is lawn or frontage.

### 5.6 Street furniture (FUR): benches, lamps, bins, signs, planters, a-boards, taxi stands
- **FUR-1 Furniture stands on the pavement or park ground,** never on road or kerb, and never in a doorway (1.5 m clear in front of any door), a crosswalk landing (2 m), a gate or a front path.
- **FUR-2 Lamps stand on the pavement's outer or kerb edge, evenly spaced along a street side** (spacing within ±20 %). Never on carriageway asphalt. Today the lamp at layout props #653 (-31.7, -8.5) stands on the roundabout ring.
- **FUR-3 Benches face something:** the street, the sea, the park or the shell. Leave 1.2 m of clear ground in front and a 1.5 m walkway behind or beside. One pass sets the yaw, and nothing rotates it afterwards.
- **FUR-4 Everything is grounded.** Each object's base sits within 0.03 m of the ground under it. Nothing floats, and nothing sinks more than 0.05 m.
- **FUR-5 No duplicates.** No two props of any kind closer than their combined radii (and never closer than 0.5 m).
- **FUR-6 Taxi stands stand on the pavement outside every driving and turning corridor.** Their collider is parented to the visual.

### 5.7 Crosswalks and road markings (XW)
- **XW-1 Crosswalks only at the legs of real junctions** (degree 3 or more) or at a marked mid-block crossing listed in data. Never at dead ends, driveways or arbitrary road ends.
- **XW-2 Ends meet the kerb.** Each end lands on a kerb or pavement ramp, and stripes run perpendicular to the road (±5°). The crosswalk covers the full carriageway: no stripe ends in the lane, and none spill onto the pavement.
- **XW-3 Markings sit flush and don't z-fight.** Stripes at `RoadY + 0.025`, lane lines at `RoadY + 0.02`, each a single layer. Lane lines stop 1 m before a crosswalk.
- **XW-4 Nothing obstructs a crosswalk:** no car, bench, tree or lamp within 2 m of its ends.

### 5.8 Parked cars (CAR)
- **CAR-1** Parked cars sit fully on Road cells, parallel to the kerb (±3°), at 0.2–0.4 m from it. `TownEnvironment.Parking` measures that kerb on the surface plan (ST-2), not from the graph half-width.
- **CAR-2** Cars are at least 16 m from junction centres, and never across a crosswalk, a driveway, a gate or a taxi stop. No car parks within 9 m of a named venue's door (`SidneyTownEnvironment.FrontsVenue`).
- **CAR-3** At least 1.0 m between bumpers. No overlap with other cars or props.
- **CAR-4** Remove surplus cars from the **data**. Don't just deactivate them in the scene.

### 5.9 Trees and planting (VEG)
- **VEG-1 Trunks stand on continuous grass or soil** with a 0.6 m margin. Never in the pavement, on paving, inside hedges or fences, or in gates or paths. This is `SidneyLandscaping.FixPlants`, the reference implementation.
- **VEG-2** Street trees are at least 1.0 m from mailboxes, lamps and fence lines. Today 22 street trees stand inside hedge runs.
- **VEG-3** No tree canopy below 2.4 m over a walkway, and no canopy intersecting a building wall or roof.
- **VEG-4** Fix positions in the data, or through `FixPlants` rules. Never move "the tree nearest (x, z)".

### 5.10 Windows, storefronts and interiors (WIN)
- **WIN-1 No fake interior previews.**
  - Residential exterior windows must not show interior geometry that doesn't exist (a bookshelf, a room box, a painted interior plane).
  - Use opaque or frosted glass, curtains or blinds, or a warm reflective glass material.
  - Seen in `Update2Audit/05-house-built.png`, where a bookshelf shows behind the window of a newly claimed house. Before fixing, find out whether it comes from the kit FBX or a generated display.
- **WIN-2 Shop windows show merchandise only, never a room.** A shop window may show a shallow, lit window display (shelves, goods, a mannequin). It must not show a false room with walls, ceiling, lamps or doors.
- **WIN-3 Interiors match their exteriors.**
  - An interior's window count, positions and wall must match the facade of the building you entered from, or the interior uses no windows on that wall.
  - Emissive "Window light" planes must line up with real window openings in the room shell.
- **WIN-4 Glass is one layer, faces outward, and uses the shared material rules.**
  - `M_GlassClear` stays Cull Off.
  - Kit glass uses `M_GlassClear_Kit` (Cull Back).
  - No glass panes coplanar within 2 cm of each other (no z-fighting).
- **WIN-5 Doors you can enter look enterable** (door glass, a handle, a step). Doors you can't enter look closed. No door leads to a void.

### 5.11 Walls, roofs and old architecture (ARC)
- **ARC-1** No wall stub, floating eave, roof skin or trim stays where a building was removed or replaced.
- **ARC-2** No blanket Cull Off or back-face duplication to hide a hole. Today `ScenePolish.RepairArchitecture` adds about 78k back faces. Fix the hole at its source.
- **ARC-3** Buildings that share a party wall are flush (gap 0, overlap ≤ 0.05 m). Exposed side walls must be finished facades, with no blank grey slabs (an example is still open: the Coastal Threads side wall).

### 5.12 Waterfront and paths (WTR)
- **WTR-1** Walkable surfaces (promenade, pier, marina decks, park paths) are continuous. No step over 0.28 m, and no gap wider than 0.1 m. Collision matches the visible deck.
- **WTR-2** Rails and shore colliders never seal a real entrance. Today the promenade rail `[[-4.157,-78],[-4.3,-84]]` crosses the fishing-pier mouth.
- **WTR-3** Boats stay within their berths and never overlap a pier or another boat.
- **WTR-4 Open water is data.** Land, piers or a breakwater become sea only through `sidney_layout.json` `"sea"` (`SidneySeaAreas`), never by deleting chunk triangles by hand or by coordinates in code. No ground sheet is left open at the new shore: wherever the outline runs along ground above the water, the sea wall goes down from it. Nothing stays standing in the open water (props of the area are removed from the data; a moored boat, a lamp or a light goes with them).
  - Check: `-sidneyGraceHouseAudit` samples every 2.5 m of every sea area (1.8 m clear of the outline): nothing solid above the sea; no moored boat; the sea wall stands; the promenade beside it stays walkable.

### 5.13 Lots and plots (LOT)
- **LOT-1 The lot front edge equals the back of the pavement** (≈ 0.25 m behind it), never the porch line. The mailbox search radius exists only because of this.
- **LOT-2** Every plot has frontage on a street in the graph or the surface plan. Today P5 is about 32 m from any graph road, P8 starts 3.3 m behind the pavement, and layout lot #80 was orphaned when a road end moved.
- **LOT-3** One lot system. Layout `lots` and plots must be reconciled into one list (or one generated from the other).
- **LOT-4** Data that installs delete (props inside plots, retired cottage POIs) is removed from the JSON, not deleted on every build.

### 5.14 Night lighting (LGT)
- **LGT-1 Every street and walk is lit.** Every point of every street-graph edge (and its dead-end stub) is within 16 m of a street lamp (a `SidneyLamp` whose light reaches 9 m or more). Every point of the waterfront walkway, the park paths and the fishing pier is too. Check: `SidneyStreetLights.Check` (the LGT-1 line of `Reports/Sidney/NightLighting/install.txt`) and the coverage lines of the night audit (`-sidneyNightAudit`, `LocalToolData/night-run.ps1`).
- **LGT-2 Lamps stand on the kerb edge, alternating sides.** A street lamp stands on the pavement 0.45 m behind the kerb (never in the frontage, where the gates, front paths, mailboxes and fences are), faces the road, and alternates sides about every 22 m (so each side is evenly spaced at about 44 m, FUR-2). It stays 12 m from a junction centre, clear of the crosswalk landings (XW-4). A taken spot slides along the street by up to 20 % of a side's spacing. A park lamp stands on the lawn 0.8 m beyond the path edge. Check: FUR-2, XW-4, FUR-4 and FUR-5 lines of `SidneyStreetLights.Check`.
- **LGT-3 Night stays night, and lighting stays cheap.** Lamps come on through dusk (`SidneyDayCycle.LampGlow`). Only the nearest lamps have a real light: 16, 26 or 34 by graphics quality (`SidneyDayCycle.LightBudget`), unshadowed, fading out towards the edge of the budget. Every lamp's glass glows, and every street lamp shows a far glow (`Sidney/LampHalo`), whatever the budget. No real light by day. Check: the night audit's "by day", "within the budget" and "far glow" lines, and its day vs night frame times.
- **LGT-4 Warm light, cool night.** Lamps, windows and shopfronts are warm. The moonlit ambient, fog and sky are blue, not violet. The night grade (`SidWeather.SetupNightGrade`) fades in with the lamps and is off indoors. Check: the night audit's screenshots from the same cameras before and after (`LocalToolData/NightAudit*`).
- **LGT-5 Cars light their way.** Every drivable car (`SidVehicle`: your car, friends' cars online, the car Call car sends) has two headlights and two rear lamps (`SidCarLights`), each a lens laid over the model's own painted lamp (road-trip car: `SidCarLights.RoadTrip*`, measured on `roadtrip.fbx` with `LocalToolData/CarLights/ray.py` and `normals.py`; a new car model needs its own measured layout). Headlights come on by themselves after dusk and in heavy rain, and L switches them; the rear lamps glow with the headlights and brighten while braking or standing with a driver. A parked car is dark. The machine that drives a car decides its lights (`SidVehicle.LightBits`); online they travel with the car's pose (`DriveState.lights`, `CarState.lights`). Only the nearest 2 (low quality) or 4 lit cars get real lights (one unshadowed spot and a small red point light each), the car you sit in first. Check: `LocalToolData/carlights-run.ps1 [-Build] [-Extra -sidneyUncapped]` (`-sidneyCarLightsAudit`) and `Tools/test_online_on_d.ps1 -Scenario carlights`.

---

## 6. Forbidden actions

Ask the user first if you believe one of these is truly needed.

1. Adding a new method that targets a world coordinate, a coordinate box, or "the object nearest (x, z)".
2. Deleting, clipping or moving triangles or vertices in `Ground_*`, `Buildings_*`, `Details_*` or their `Generated/` derivatives to fix a visual bug.
3. Adding another pass that moves or rotates an asset class that already has an owner (§4).
4. Widening a search radius, tolerance or validation metric to make a check pass.
5. Hiding a problem by deactivating objects, setting shadows-only, culling, or moving the camera's near plane.
6. Editing only the saved `Sidney.unity` for something a rebuild regenerates.
7. Writing a check that can't fail ("unconditional PASS"), or one that only samples a hand-picked route or gate.
8. Changing Beacon Avenue facades or transforms (the transforms in `beacon-buildings-before.txt` are protected; SH-087 wrote the record again: 45) unless asked.
9. Creating new output folders or build paths. The build goes to `Builds/Windows/SidneyHarbor.exe` only.
10. Git operations (stash, reset, checkout, commit, push) unless the user asks.

**If the only practical fix today is a spot patch,** you may do it under two conditions: the user approves, and it's recorded in §8 "Known debt" with the producer-level fix that should replace it.

---

## 7. Known data quirks (don't trip on these)

- Shop POIs use the opposite yaw convention: `books` has yaw 180 with its door toward +z.
- Node IDs in `traffic.nodes` no longer match their coordinates (`"-40,160"` → (-55, 160), `"-40,-80"` → (-48, -80), every `"-372,*"` → x -370).
- `sidney_cozy.json` building `size[2]` isn't the meta height.
- `sidney_cozy.json` `cozy_cottage_9` at (-176.4, -114.83) shares a footprint with "Hazel's seaside cottage". It's presumably hidden at runtime, but no data says so.
- `layout.pois` still contains the retired cottage (`player_home` plus 34 home POIs). `SidneyCottageLot.Apply` deletes them after every build.
- `SidneyHousing` interior comments say 9.6 × 8.4 m, but the code is 10.8 × 9.6 m.
- Two objects share the name "Ground coastal transition" (`TownEnvironment.CoastalTransition` and `GeometryFix.RepairShorelineSeams`). Which one survives depends on run order.
- `SidneyMailboxCleanup.BuildUpdate` builds to `Build/Sidney Harbour.exe`, which is a second, unwanted output path.

---

## 8. Known violations backlog (as of 29 Oct 2026)

Fix these at the producer level. Each item lists the rule, the evidence, and the likely producer. Tick items off here as they're fixed, with a link to the report.

| ID | Rule | Evidence | Producer to fix |
|---|---|---|---|
| B1 | FEN-1 | Generated white fences have no back run, so every vacant plot is three-sided | `SidneyHousing.WhiteFence` |
| B2 | FEN-2/3 | Pickets on low white walls stop partway along the frontage (`Update2Audit/05-house-built.png`, `TownOverhaul/after/02-residential-south.png`) | `TownEnvironment.ResidentialBoundaries` (squashes baked `M_Wood`), `CutGate` |
| B3 | FEN-4 | Free-standing fence segment and grey stub on a vacant lot (`CottageLot/lots/after-R_-14820_-9548-low.png`) | Baked chunk fences plus `ClearFloatingRemnants` |
| B4 | FEN-1 | Hedge fronts have 1.2 m open gaps between adjacent lots | `sidney_layout.json` hedges |
| B5 | MBX-1/2 | Mailboxes on the pavement next to the kerb (`Landscaping/after/front-gardens.png`); 69 plots get a new post while layout posts still exist | Runtime `SidHousing` spawn + layout `mailbox_post` |
| B6 | MBX-5 | 24 posts inside hedge spans; post (-250.5, 88.1) is 0.42 m from a tree | `sidney_layout.json` |
| B7 | LOT-1 | `ResidentialPlot` lot front at the porch line, so posts land about 4 m outside the lot | `SidneyHousing.ResidentialPlot` |
| B8 | BLD-1 | **Fixed (26 Nov 2026).** `cozy_apartment_2` at (-36.1, -178), (-36.1, -142) and (-36.1, -70) straddle the ends of Oakville and Bevan. Measured against the surface plan: the box at (-37, -178) covers 6 % Road, 1 % Kerb and 6 % Pave. Buildings Update 1.0 gave `colliders[343]` (-37, -178) and `colliders[344]` (-37, -214) `"open": true`, so both are gone and their shell colliders with them. The Beacon Avenue consolidation gave (-37, -70), (-37, -106) and (-37, -142) `"open": true` too (with `"homes": true`): the apartment blocks are gone, and the neighbour homes there keep 8 m from the ends of Bevan and Oakville Avenue (`Reports/Sidney/BeaconConsolidation`). | `sidney_layout.json` colliders / `plan_town.py` |
| B9 | BLD-2 | 49 of 131 cozy buildings have no road ahead within 15 m. About 20 back-row cottages at z 210.6 / -208.6 face away from their avenue | `plan_town.py` |
| B10 | BLD-4 | "Hazel's seaside cottage" overlaps `cozy_cottage_9` by 8.5 × 8.1 m | `SidneyMeshyExpansion` + cozy data |
| B11 | FUR-2 | Lamp layout #653 at (-31.7, -8.5) on roundabout asphalt | `sidney_layout.json` |
| B12 | WTR-2 | Promenade rail seals the fishing-pier mouth at (-4, -78…-84) | `sidney_layout.json` colliders |
| B13 | WIN-1 | A newly claimed house shows a bookshelf through its front window | Kit FBX or a generated display. Investigate first |
| B14 | WIN-3 | Shop rooms and house interiors are generic shells unrelated to the facade. The Harbor Arcade room (17.2 × 13 m, no street windows) is bigger than its 10.5 × 10 m building, to fit the approved 20-cabinet plan. The Restaurant & Bar room (18 × 13.5 m) is bigger than its 8 × 14 m building, to fit the approved floor plan (seven tables, the bar, the dance floor and the stage); its only windows are the two on the front wall, either side of the door, where the facade has its display windows | `SidneyPolish.ClosedRoom`, `SidneyHousing.BuildInterior`, `SidneyPolish.Arcade`, `SidneyPolish.Restaurant` |
| B15 | ARC-3 | Coastal Threads blank grey side wall (Landscaping README, "pending") | Kit / old building |
| B16 | ST-3 | Street-name bands in `ResidentialPlot` mislabel Oakville and Mount Baker rows | `SidneyHousing.ResidentialPlot` |
| B17 | LOT-2 | P5 has no graph frontage; P8 sits 3.3 m back; layout lot #80 is orphaned | `sidney_plots.json`, layout lots |
| B18 | RC4 | Mailboxes, fences, benches and taxi stands have 2–4 owners each | See §4 |
| B19 | RC5 | Spot patches by coordinate: `GeometryFix` wall tables, `ResidentialTreeClearance`, `EntryTreeClearance`, `SidneyMailboxCleanup`, `CloseCoveSouthEdge`, `ReseatCoveStairs`, etc. | Replace with rules, then delete them |
| B20 | RC6 | Post-build passes are not in the build, and their order is unrecorded | `SidneyGameBuilder` (see §9.2) |
| B21 | RC1/RC5 | The residential placement correction first clips four approved dividers listed in `sidney_plots.json`. `SidneyResidentialAccessFix.ApplyOpenScene` then removes full white-boundary runs intersecting houses, clears remaining entrance caps, updates the matching mesh colliders, and repositions obstructing entrance props. The installer runs this pass by default; the saved scene and validation are in `Reports/Sidney/ResidentialAccess/validation.txt`. Three picnic tables still use `buildOnlyYard`. | Remove obsolete divider runs from the original Blender boundary source, export plot-owned fence objects, and retain the plot rectangles and build-only prop behavior in `SidneyHousing`. |
| B22 | LGT-1 / BLD | The last 4 m of Oakville Avenue (east end, at the waterfront) are 16–20 m from a street lamp: `cozy_apartment_2`'s collider covers the pavement at the road end on both sides, so `SidneyStreetLights` finds no free kerb-side spot there (2 of 2,047 LGT-1 samples). **Addressed 25 Nov 2026** by Buildings Update 1.0: `colliders[343]` (-37, -178) is now `"open": true`, so the building and its collider are gone and the kerb there is free. **Not yet verified** — needs a rebuild, then `SidneyStreetLights.Install` and the LGT-1 line of `Reports/Sidney/NightLighting/install.txt` | Re-run `SidneyStreetLights.Install` and confirm LGT-1 reaches 0 |
| B24 | RC6 / §6.8 | **RESOLVED 26 Nov 2026** — re-baselined deliberately, diff reviewed and recorded in `Reports/Sidney/TownOverhaul/beacon-rebaseline-2026-11-26.md`; the 20 Oct baseline is kept as `beacon-buildings-before-2026-10-20-superseded.txt`. Re-baselined again the same day after `InstallBuildingsUpdate` (`beacon-rebaseline-2026-11-26-buildings-update.md`). `Environment` then passed (`beacon-preservation.txt`: PASS 52) and saved the scene. **`Inspect()` still only writes the baseline `if (!File.Exists(path))`, so it will go stale again** at the next approved Beacon change — the open part of this entry. Original finding: **the Beacon tripwire is stale and blocks §9.2 step 2 for everyone.** `SidneyTownOverhaul.Environment` compares the 52 Beacon transforms against `Reports/Sidney/TownOverhaul/beacon-buildings-before.txt`, throws when they differ, and **does not save the scene**. That baseline is from 20 Oct 2026 (commit `fee0ee65`) and contains none of the seven named venues added since: Morning Tide (5 Nov), the Library (11 Nov), the Bank (12 Nov), the Department Store (16 Nov), the Stitchery, the Arcade and the Restaurant. So the gate has been failing since early November regardless of what is being changed, and the protection it is meant to give is not actually in force. `Inspect()` only writes the baseline `if (!File.Exists(path))`, so it never refreshes itself. Found 25 Nov 2026 while implementing Buildings Update 1.0. | Re-baseline deliberately (delete the file, re-run `SidneyTownOverhaul.Inspect`) with the diff reviewed and recorded, then decide whether `Inspect` should refresh it on demand |
| B25 | RC6 | **A headless rebuild silently damages source assets.** Running the §9.2 pipeline with `-nographics` re-renders the furniture icons, the character portraits and `sidney_map.png` with no GPU, writing blank images over them (`furn_armchair.png` 29,892 → 1,672 bytes), and `SidneyGameBuilder.StudioRenders` throws `Kernel 'MultiScaleVODownsample1' not found` 48 times from PostProcessing's ambient occlusion. The same run dropped 10 live material remappings from `Assets/Sidney/Characters/Imported/hero_explorer.fbx.meta` and rewrote `SidneyCharacter.controller` and `Materials/SidneyPost.asset`. In all, 157 source assets outside `Town/Generated/` were touched by a rebuild that should only have changed the town. Found 25 Nov 2026; everything was restored with `git restore --source=HEAD` (note: `git checkout --` does **not** restore the LFS images, it restores from the index). | Skip the studio/icon/portrait renders when `-nographics` is set, or require `-force-d3d11` for a rebuild. Until then, check `git status` after every rebuild and restore anything outside `Town/Generated/` |
| B23 | BLD-1 | **Suspected, inherited:** the surface plan marks the whole former lot of the Sidney Library (on Sidney Avenue since SH-087, a lot that is Pave too; x -113.55..-103.35, z -30.15..-12.55, Beacon Avenue south side, next to Morning Tide) as Pave. The same holds for the Harbor Arcade's lot on Beacon Avenue (x -195.05..-184.55, z 12.5..22.5: 1680 of 1680 samples) and for its former lot on First Street, both measured by `SidneyArcadeRelocation.Run` (Nov 2026); the downtown shop lots appear to be scanned as paving throughout. The corner building it replaced stood on the same cells; Morning Tide's lot is mostly None. Measured by `SidneyLibraryShots.Rules` (2870 of 2870 samples). The downtown blocks behind the Beacon Avenue shops read the same, so the neighbour homes there stand on 'pavement' cells too (`SidneyNeighbourHomes.Check`, an INFO line); they get a lawn of their own. Nothing is visibly wrong. | `plan_town.py` / `Generated/surface_plan.bytes` (see `Reports/Sidney/Library/README.md`) |
| B24 | ST-5 / FUR-2 | Narrower streets (Nov 2026): Beacon Avenue's kerb moved in 1.5 m, but its kerbside furniture in `sidney_layout.json` (lamps, benches, planters, bins, street trees, the bunting poles at z ±9.5) stayed where it stood, so it is now about 1.75–2.75 m behind the kerb instead of 0.25–1.25 m. Nothing stands on the road. Moving it means editing Beacon Avenue layout data, which was not asked for | `sidney_layout.json` props on Beacon Avenue (shift with `beaconKerbInset`, then rebuild) |
| ~~B25~~ | RC5 | **Fixed 29 Dec 2026** (`Reports/Sidney/StreetWidth/README.md`, "The kerb at the roundabout"). `SidneyRoundaboutPolish.RepairApproachSeam` was a coordinate patch, and since Beacon Avenue narrowed it left both approach corners with no kerb. It is deleted: `SidneySurface.Roundabout` draws the approach kerbs from the plan, and `Narrow` paves the seam cells | - |

---

## 9. Workflow for every town task

### 9.1 For each request (bug, polish, new content)
1. **Restate** the request as rule IDs from §5, for example "mailbox on the sidewalk → MBX-1, MBX-2". If no rule covers it, propose a new rule first, add it to §5, then fix.
2. **Name the root cause** (RC1–RC9) and the **producer** (§4). Quote the method.
3. **Measure the whole town.** Run or write the check for that rule over all instances, not just the reported spot. Report the count (for example "31 mailboxes violate MBX-2").
4. **Change the producer or the data.** Make the change generic (it applies to every instance). It must be idempotent: running it twice is a no-op. Remove any older spot patch your rule makes redundant.
5. **Rebuild from scratch** through the full pipeline (§9.2), not by patching the saved scene.
6. **Validate.** The rule's check must show 0 violations. `SidneyValidate` and the existing audits must still pass. Re-run twice to confirm idempotency.
7. **Show evidence.** Render before and after from the **same camera** for 2–3 representative spots, including one that wasn't reported.
8. **Report back** in this format:

```
Rules: MBX-1, MBX-2
Root cause: RC3 + RC4 (lot front at porch line; three mailbox owners)
Producer changed: SidneyHousing.ResidentialPlot, SidHousing.PlaceMailbox; removed layout mailbox_post handling in X
Town-wide check: before 31 violations / 141 plots → after 0
Idempotent: yes (second run: 0 changes)
Regression: SidneyValidate PASS, housing audit PASS
Screenshots: Reports/Sidney/<Task>/before|after/*.png
Debt added: none
```

### 9.2 Build pipeline: run these, in this order
Until the build is unified, a **full** town rebuild means:
1. `SidneyHarbor.EditorTools.SidneyGameBuilder.SceneOnly` (or `BuildAll`). Since 26 Nov 2026 `BuildScene` itself
   converts the baked brown `M_Wood` boundary fences to the low white boundaries
   (`SidneyTownEnvironment.ApplyResidentialBoundaries`, called after `SidneyScenePolish` and before the lamps and
   the navmesh bake), so a rebuild no longer ships the brown fences while it waits for step 2. It is idempotent,
   so step 2 re-running the same conversion is a no-op. **Do not add a third owner for this asset class (RC4).**
2. `Tools/build_town_overhaul.ps1 -Step finalize` (Environment → Navigation → traffic → validate → player)
3. `SidneyHousing.Install` (housing step)
4. `SidneyCottageLot.Apply`, then `SidneyTownOverhaul.Navigation`
5. `SidneyMailboxCleanup.RemoveAndBuild`. **Note:** it builds to a second output path, so check `Builds/Windows` afterwards.
6. `SidneyGeometryFix.Apply`, `ApplyPass2`, `SidneyLandscaping.ApplyAndReview`. Their exact position in the order was never recorded. **Confirm the order with the user and write it here.**
7. `PlayerOnly`

House 1 / house types only: `SidneyHarbor.EditorTools.SidneyHousing.InstallHouse1` (= `SidneyRebuild.InstallNamedKits`, then `SidneyHousing.InstallHouseTypes`: measures every type, adds each lot's other interior plans, offers a new type where it fits inside a type the lot already passed the scene checks with), then `PlayerOnly`. Check: `LocalToolData/House1/house1-run.ps1` (`-sidneyHouse1Audit`). Report: `Reports/Sidney/House1/README.md`.

House 3 (two-lot design on its own wide corner lot, same pivot and plot id): `SidneyHarbor.EditorTools.SidneyHousing.InstallHouse3` (= `InstallNamedKits` with the approved `"eaveCut"`, `RefreshResidentialElevation`, then `InstallHouseTypes`, which measures the lot again around the wider house and builds House 3's rooms under every lot that offers it, `TwoLotPlans`), then `PlayerOnly`. Check: `LocalToolData/House3/house3-run.ps1 [-Install] [-Build]` (`-sidneyHouse3Audit`) and `Tools/test_online_on_d.ps1 -Scenario homes3`. Report: `Reports/Sidney/House3/README.md`.

House 2 (two-lot house): `SidneyHarbor.EditorTools.SidneyHousing.InstallHouse2` (= `InstallNamedKits`, which also handles a collider's `"joins"`, then `InstallHouseTypes`, which re-plots lots whose house moved or went (`renamedPlots`), applies their approved divider cuts and pairs neighbouring lots for two-lot types), then `PlayerOnly`. Check: `LocalToolData/House2/house2-run.ps1 [-Install] [-Build]` (`-sidneyHouse2Audit`) and `Tools/test_online_on_d.ps1 -Scenario homes2`. Report: `Reports/Sidney/House2/README.md`.

NPC placeholder houses (data or model change): rebuild the models with Blender (`make_buildings.py -- <root> cozy_npc`), then `SidneyHarbor.EditorTools.SidneyHousing.InstallNpcHouses` (measures the designs and offers them per lot on the saved scene; `Install` and `InstallHouseTypes` do the same), then `PlayerOnly`. Check: `LocalToolData/NpcHouses/npc-run.ps1 [-Install] [-Build]` (`-sidneyNpcHousesAudit`) and `Tools/test_online_on_d.ps1 -Scenario npchomes` (three players). Report: `Reports/Sidney/NpcHouses/README.md`.

Street widths only (Nov 2026 narrower streets; a width, lane or inset changed in `sidney_cozy.json`, or a new `frontage_plan.bytes`): `SidneyHarbor.EditorTools.SidneyStreetWidth.Install` (on the saved scene: the street surface and verges, the roundabout, zebra crossings, signal poles, parked cars, your car's bay, the named houses' front paths and driveways, the street lights, the navmesh, then the map), `SidneyStreetWidth.Check`, then `PlayerOnly`. `LocalToolData/street-run.ps1 [-Install] [-Shots] [-Build] -Name X` does these and runs the traffic, taxi, car-call and vehicle-spawn audits. For the roundabout alone, `SidneyStreetWidth.InstallRoundabout` instead of `Install` (nothing else moves, no `-Graphics` needed). `SidneyStreetWidth.Preview` writes the narrowed plan and its cross-sections without touching the scene. Report: `Reports/Sidney/StreetWidth/README.md`. In a full rebuild `BuildScene` lays the same widths by itself (every producer reads them from the data).

Night lighting only: `SidneyHarbor.EditorTools.SidneyStreetLights.Install` (re-places the street lighting on the saved scene, writes `Reports/Sidney/NightLighting/install.txt` with the LGT checks), then `PlayerOnly`. `LocalToolData/night-run.ps1 -Install -Build` does both and runs `-sidneyNightAudit`. In a full rebuild, `BuildScene` places the same lamps before the navmesh bake. Run `Install` again after `SidneyHousing.Install` (step 3), so the free-spot test sees the plots' gates and fences.

Grace's House (ticket 14J; the estate POI, the kit, the sea areas, the storybook lot it replaced): `python Tools/art_scripts/town/plan_grace_house.py -- .` (idempotent; writes the data and `Reports/Sidney/GraceHouse/data-plan.txt`), the model with Blender (`make_buildings.py -- <root> cozy_grace`), then `SidneyHarbor.EditorTools.SidneyPolish.InstallGraceHouse` with `-Graphics` (the map) on the saved scene (idempotent), then `PlayerOnly`. Check: `LocalToolData/GraceHouse/grace-run.ps1 [-Install] [-Build]` (`-sidneyGraceHouseAudit`) and `Tools/test_online_on_d.ps1 -Scenario grace`. Review pictures: `SidneyGraceHouseShots.Run -graceShotTag before|after`. A full `BuildScene` makes the same: the sea areas in `SidneyTownBuilder.Build`, the estate in `SidneyPolish.Run`. Report: `Reports/Sidney/GraceHouse/README.md`.

Venue-only change (Restaurant & Bar): `SidneyHarbor.EditorTools.SidneyPolish.InstallRestaurant`, then `PlayerOnly`. Check it with `LocalToolData/restaurant-run.ps1` (`-sidneyRestaurantAudit`) and `Tools/test_online_on_d.ps1 -Scenario restaurant`.

Venue-only change (Morning Tide Coffee House): `SidneyHarbor.EditorTools.SidneyPolish.InstallCafe`, then `PlayerOnly` (`LocalToolData/cafe-run.ps1 -Install -Build` does both and runs `-sidneyCafeAudit`). Two players: `Tools/test_online_on_d.ps1 -Scenario cafe`.

Buildings Update 1.0 only (the layout colliders' `"open"` / `"shopKit"`): `SidneyHarbor.EditorTools.SidneyRebuild.InstallBuildingsUpdate` applies them to the saved scene without a full rebuild (the same lot plan as `Buildings`, `PlanLots`, and the same `Clipper`), then `SidneyTownOverhaul.Navigation`, then `PlayerOnly`. Run `PreviewBuildingsUpdate` first: it reports every lot without changing anything, and a lot with a venue or a plot on it is held for review. **An apartment kit on such a lot takes its apartment block (`SidneyPolish.Apartments`) with it**, as a rebuild does. The Beacon tripwire must be re-baselined after it. Report: `Reports/Sidney/BuildingsUpdate/README.md`.

Beacon Avenue consolidation (homes on the old storefront lots; data change in `sidney_cozy.json` `"homes"` or the waterfront colliders): `python Tools/art_scripts/town/plan_neighbour_homes.py -- .` (idempotent; writes `Reports/Sidney/BeaconConsolidation/plan.txt`), then `SidneyHarbor.EditorTools.SidneyNeighbourHomes.Install` (saved scene: the waterfront apartment blocks via `SidneyRebuild.RunBuildingsUpdate`, the shop-houses out, gardens, dressing, homes, navmesh, map), `SidneyNeighbourHomes.Check [-beaconShotTag before|after]` (needs `-Graphics` for the pictures), then `PlayerOnly`. In the game: `LocalToolData/beacon-run.ps1 [-Build]` (`-sidneyBeaconAudit`) and `Tools/test_online_on_d.ps1 -Scenario beacon`. A full `BuildScene` makes the same homes in `SidneyCozyTown.Build`. Report: `Reports/Sidney/BeaconConsolidation/README.md`.

Places off Beacon Avenue (which street a place stands on, its lot, the gardens on the lots left; SH-087): edit `PLACES` / `GARDENS` in `Tools/art_scripts/town/plan_places.py`, run `python Tools/art_scripts/town/plan_places.py -- . [--dry]` (idempotent; writes `Reports/Sidney/PlaceDistribution/plan.txt`, any `REVIEW` line needs a look), then `SidneyHarbor.EditorTools.SidneyPlaceDistribution.Install` and `.Check` (both `-Graphics`: the first draws the map, the second takes pictures), then `PlayerOnly`. The painted maps (`UI/Map/map.png`, `UI/Phone/img-minimap.png`): `Tools/art_scripts/art/make_map_places.py`. In the game: the `beacon`, `arcade`, `cafe`, `library` and `stitchery` audits and online scenarios. `Install` also writes the record of Beacon Avenue's buildings (§6.8) again, with the difference in `Reports/Sidney/PlaceDistribution/beacon-buildings-changes.txt`. Report: `Reports/Sidney/PlaceDistribution/README.md`.

Venue-only change (Harbor Arcade): `SidneyHarbor.EditorTools.SidneyPolish.InstallArcade` updates the saved scene without a full rebuild (it cuts the venue lot, places the venue kit on the arcade's shop POI lot, rebuilds the venue, then re-runs parking, the navmesh and the map), followed by `PlayerOnly`. A full `BuildScene` produces the same venue through `SidneyPolish.Run`. Site check and before/after shots: `SidneyArcadeRelocation.Run [-arcadeShotTag before|after]` (needs `-Graphics` for the pictures). Check it in the game with `LocalToolData/arcade-run.ps1` (`-sidneyArcadeAudit`) and `Tools/test_online_on_d.ps1 -Scenario arcade`.

**Goal (B20):** move all of these into one `SidneyGameBuilder` method, so that `BuildAll` alone produces the shipped town. Delete passes as their rules move into the producers.

### 9.3 Rules validator to build first
Before any big fix campaign, add an editor script `SidneyTownRules.cs`. It implements the §5 checks over the saved scene and writes `Reports/Sidney/TownRules/report.txt` in this format:

```
RULE   COUNT  WORST EXAMPLES (id, position, measured value)
MBX-1  3      mailbox_post#12 (-128.7, -87.6) on Pave
FEN-1  141    White garden fence P1: open back edge 11.4 m
...
RESULT FAIL 7 rules violated
```

- It exits with code 1 in batch mode on failure.
- It runs at the end of the build.
- Every future fix is measured with it.
- No hard-coded spots. It iterates over every plot, prop, building, crosswalk and fence.

---

## 10. Structural fixes: the long-term cure

In order of payoff. Each one deletes a whole family of recurring bugs.

1. **Rules validator** (§9.3). It turns "AI says it's fixed" into a number.
2. **One road definition** (RC2). Every placement queries `SidneySurface.ClassAt`. Make the graph half-width derive from the surface plan, or the other way round.
3. **Fences and walls become objects** (RC1).
   - Remove `M_Wood` fence triangles from the `Ground_*` exports in Blender.
   - Generate every fence from plot boundary data with a single `FenceBuilder` (posts, rails, gates, shared sides, closed loops).
   - Do the same for low walls.
4. **One lot system** (RC3). Make plots the single source, with the front edge at the pavement. Mailbox, gate, path and fence are all derived from the plot frame.
5. **Old merged buildings out of the chunks** (RC1, BLD-5). Export old houses as separate objects, or delete them from the chunk export where kit buildings replace them, so hiding a house hides all of it.
6. **One owner per asset class** (RC4). Merge the bench, mailbox, taxi stand and plant passes into their primary producers.
7. **Single build** (RC6, B20). Stop depending on the last map render (`Dress` reading `sidney_map.png`).
8. **Windows** (RC8). Residential: opaque or curtained glass material. Shops: shallow merchandise displays only. Interiors: generate the window layout from the facade's window positions.
9. **Clean the data** (RC7). Remove deleted props, the retired cottage POIs, surplus parked cars, and stale node IDs.

---

## 11. How to ask an assistant for a town change

Paste this, filling in the brackets:

```
Read the Index of Docs/TOWN_RULES.md, then only the sections it lists for this request, and follow them.
Task: [what you see / want], e.g. "fences on Oakville Avenue look unfinished".
Where I saw it: [screenshot path or approximate place].
Do: map it to rule IDs, name the root cause and producer, measure the whole town,
fix at the producer, rebuild with §9.2, validate, and report with the §9.1 template.
Don't: spot-patch by coordinates, delete chunk triangles, or add another pass.
If a structural fix from §10 is needed, stop and propose it before editing.
```

---

## 12. Maintaining this file
- When a rule changes, a quirk is found, or a backlog item is fixed, update this file **in the same change**.
- When you add a section, rule family or backlog range, add it to the **Index** tables too.
- Keep the rule IDs stable. Add new rules at the end of their section.
- Inferred numbers (§1) should be replaced with confirmed values from code, citing the method.
