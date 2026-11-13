# NPC placeholder houses

Branch `implement-npc-houses`, 13 Nov 2026. The Design Team's two NPC house designs stand on every residential lot no
player lives on, online and solo. Player houses always win, and the NPC house comes back when the player leaves.

Design references: `C:\Users\kimbe\OneDrive\Desktop\Work\SidneyHarbour\npchouses` (`npc house1.png`, `npc house2.png`,
`npchouses.png`).

## 1. Decisions (user, 13 Nov 2026)

* The NPC designs apply **online and solo**: online towns, the solo neighbourhood after the first house, and older saves
  without a neighbourhood. On those lots the old storybook house stays in the scene but is hidden.
* **The showcase lots keep their own house.** House 1 (Bevan Ave 270, `R_-27000_-9537`), House 2 (Oakville corner,
  `R_-26102_-14576`) and House 3 (Bevan Ave 288, `R_-28820_-14499`) get no NPC design.
* My own defaults (not asked):
  * The NPC designs can't be built by players and have no interior. Like the town houses before them, they have no door.
  * The designs are spread systematically, not randomly, so the result is stable and the same on every screen.

## 2. The two designs

There were no 3D files, only the concept boards, so both designs are modelled from the boards in the town's Blender kit
(`Tools/art_scripts/art/make_buildings.py`), with the town's shared materials and style.

| | Model 1, Garden Cottage | Model 2, Harbour Townhouse |
|---|---|---|
| Id / model | `npc_garden` / `Town/Cozy/cozy_npc_0.fbx` | `npc_harbour` / `Town/Cozy/cozy_npc_1.fbx` |
| Built by | `npc_garden_cottage` | `npc_harbour_townhouse` |
| Size (walls) | 8.8 × 7.6 m, one storey, ridge 6.2 m | 8.0 × 7.6 m, one storey, hip roof |
| Whole model | 10.10 × 11.34 m | 10.09 × 11.30 m |
| Triangles | 7,590 | 7,860 |
| Front | Front-gable living-room wing with a louvred vent, a white climbing rose and a shuttered three-light window with a pink flower box. An entry under its own lower gable, with a round arch between two stout rust posts and a hanging lantern. A four-light timber door, topiaries in terracotta pots, and a small window on the other side. Plain rust barge boards with no finials | A cream portico with columns, an arch, a pediment and a hanging lantern. Navy glazed double doors with brass handles between two wall lanterns. Wide cream steps between cheek blocks, potted topiaries, and two cream-framed windows with boxes of pink flowers |
| Back / sides | Two small windows and a wide one, a trellis with white roses. Two windows on the wing side; a shuttered window, a vent and a trellis on the other side | Three windows on the back, one window on each side |
| Materials | Cream clapboard, rust-orange trim, dark slate roof, grey stone foundation, cream stone-block chimney | Steel-blue lap siding, cream pilasters, frieze and bracketed cornice, navy roof, cream brick chimney |
| Garden | Pink and white hydrangeas, round shrubs, boulders | A paved terrace with navy bollards and gold ropes at the corners, a round yellow-green tree on each side, cream and pink hydrangeas, clipped shrubs |

Both designs keep the buildable cottages' porch: a 1.95 m deck at 0.5 m and three 0.32 m steps, so the front is at 2.92 m.
The porch is centred on the walls. Both designs stay inside the buildable cottages' envelope (x within ±5.1 m, back
within 8.42 m), so they share the cottages' scale and fit wherever those were checked. Collision is the measured walls,
deck, steps and posts, plus extra boxes for Model 1's wing and Model 2's columns, cheek blocks, tree trunks, bollard
ropes and terrace (`sidney_plots.json` `npcTypes[].extra`).

Screenshots from the game: `shots/` (see §6).

## 3. Placement logic

* **Data, not coordinates.** `sidney_plots.json` gains `"npcTypes"` (the two designs). `SidneyHousing.InstallNpcHouses`
  measures them from their meshes (`MeasureType`). It then offers a design on a lot only where the design fits
  (`SidHousePlot.Fits`) and stands wholly inside the ground (house box and front path) of a house type the lot already
  offers. Those types passed the full scene checks (`Inside`, the same rule House 1 used). The result is
  `SidHousePlot.npcTypes`. Nothing is placed in `Sidney.unity`, and no positions are stored.
* **Result:** 128 of 141 lots take both designs. 121 of the 124 lots players can use online have one; the other three
  are the showcases. The other 10 lots keep their own town house: 3 showcases, P7 (9.5 m wide, too narrow), and 7 narrow
  lots (only the narrowest cottage fits there, so the designs stand inside no house they offer). Every reason is in
  `install.txt`.
* **Which design goes where** (`SidHousing.NpcType`, `PlanNpcHouses`): the lots are taken row by row. A row is one side
  of a street, meaning the same street and facing, split where the front line jumps more than 4 m. Within each row the
  lots are ordered along the street and the two designs alternate. Each row starts with the other design from the row
  before. The result is 64 + 64 lots, and 57 of 57 next-door pairs differ. A lot that took only one design would get that
  one.
* **What stands** (`SidHousing.ShowResident`, used by `RestoreNeighborhood` for solo and `RestoreTown` for online): a lot
  with a resident and no player's house shows its planned design as a resident's house (`Spawn(..., resident: true)`,
  named `NPC house (<design>, <lot>)`). The lot's own storybook house and its yard pieces stay hidden. Each NPC house has
  terrain foundations, box colliders, a carved navmesh obstacle and the stepping-stone path. A lot without an NPC design
  behaves exactly as before.
* **Ground:** the installer measures each design's ground per lot once (`SidHousePlot.npcGround`), so a whole town of NPC
  houses goes up without measuring the lawn ~700 times per house. The exception is where a raised garden bed lies under
  or beside the house: the game removes those beds when it starts (`SidYardClear.ClearBakedBeds`), so those lots are
  measured in the game and then cached.

## 4. Player priority, replacement and restoring

* **Solo:** a new life's lots stand open while it chooses, with no NPC house and no town house. When the first house is
  built, every other lot gets its resident (`Populate`, unchanged) and shows its NPC design. The save still records
  `"existing"` / the kit type per neighbour; **no NPC id is ever written to a save**, and the design is worked out from the
  lot when shown.
* **Online:** while you choose, the lots players can use stand open on your screen only. When a player's house is
  published on a lot (`SidHouseSecurity.HasOtherHouse`), that lot's NPC house is despawned on every screen, and
  `SidHouseSession` draws the player's house. When the player leaves, `RestoreTown` puts the same NPC design back. Your
  own lot works the same way (`sessionPlot`). Two-lot houses (House 2/3) also remove the NPC house on their partner lot
  (`ApplyCover`).
* Ownership, saved houses, plot ids, interiors, prices and the claim flow are unchanged. The NPC designs are not in
  `SidHousing.types`, so they never appear in the chooser, the Houses view, prices, `Migrate` or the host's house checks
  (`ReadHouse` rejects them).

## 5. Multiplayer synchronisation

* The plan depends only on the plot data every build carries, never on who is in town, so every client shows the same
  design on the same lot. Players coming and going never reshuffle the other lots: the audit checks 0 to all 128 lots
  taken.
* The protocol goes up to `SidneyOnline/12`. The connection data also carries the NPC plan digest
  (`SidHousing.NpcSignature`, currently `128-040294a9`), and the host turns away a game whose plan differs ("…its
  neighbours' houses differ from yours… Update both games.").
* No duplicates: a lot shows either its NPC house, a player's house or (only to a player who is choosing) nothing. The
  town house never shows on an NPC lot.

## 6. Tests

All runs used the rebuilt player (`PlayerOnly`) on this PC (Intel Iris Xe, D3D11).

**Install** (`install.txt`): both designs were measured from their meshes (deck ±1.37 / ±1.47 m, 3 steps, front 2.92 m).
128 lots take an NPC house. The ground under 26 design/lot pairs is measured in the game because a raised bed there
goes at start. **BLD-4 overlap check:** I checked all 256 possible NPC houses against each other and against the 21
town houses that stay (showcases, lots without a design, backdrop homes). There are **0** overlaps beyond 0.05 m.

**Solo audit** `LocalToolData/NpcHouses/npc-run.ps1` (`-sidneyNpcHousesAudit`): **42 / 42 PASS, 0 errors**
(`audit-checks.txt`). It covers:
* Both designs are installed and measured, inside the buildable envelope, and not buildable.
* The plan: 128 lots (64 + 64); every planned design fits its lot; the showcases are kept; every online lot except the
  showcases has a design; 57 of 57 next-door pairs alternate. The plan stays the same when 0, 1, 2, 3, 8, 16, 32, half,
  all but one and all of the NPC lots are taken by players.
* A new life's lots stand open while it chooses.
* After the first house: 127 of 127 free NPC lots show their planned design; no town house shows on an NPC lot; our lot
  shows only our house; there is one NPC house per lot; the showcases stand; no lot looks empty.
* Every NPC house is inside its lot (worst corner 0.00 m past the edge), on its measured ground with full foundations,
  solid (box colliders) and carved out of the navmesh, and overlaps no other house.
* The same after a reload, and the save never records an NPC design.
* An older save without a neighbourhood shows the NPC designs on all 123 lots that had a town house, and keeps the
  showcases.

Screenshots (1600 × 900, kept out of git): `LocalToolData/NpcHouses/Audit/`: `01-street.png`,
`02-street-other-way.png`, `10–13-<design>-front / three-quarter / back / side.png`, `20-our-lot.png`,
`21-overview.png`. Blender previews: `LocalToolData/NpcHouses/preview-npc0/1-*.png`.

**Performance** (`metrics.txt` against `metrics-baseline.txt`, from the same views, the same new life and the same first
house, `-Baseline` = `-sidneyNoNpcHouses`):

| View | NPC houses: mean / p95 | Before (town houses): mean / p95 |
|---|---|---|
| Street | 54.8 / 66.7 ms | 53.1 / 66.6 ms |
| Overview | 46.0 / 58.3 ms | 42.5 / 50.0 ms |
| Eye level | 55.7 / 66.7 ms | 55.0 / 66.7 ms |

The frame cost is the same within noise: the NPC houses are two instanced meshes on instancing-enabled shared
materials. Filling the town when the first house is built takes one ~1.3–2.0 s frame (before: 0.7 s). That frame is
behind the build cutscene's fade. Without the installer's stored ground it took 5.6 s.

**Online, three players** `Tools/test_online_on_d.ps1 -Scenario npchomes`: host, visitor and third player **all PASS**
(`LocalToolData/Online/test/npchomes-20261113-095248`). All three ran the same plan `128-040294a9`.
* While the host chooses, 121 lots are open on its screen and the 7 lots players can't use show their NPC house.
* Each player built on a lot that had shown an NPC house. With all three in town, 125 NPC houses stood, plus 3 player
  houses.
* The visitor's lot and the third player's lot each got their Harbour Townhouse back as they left.
* In 397 watched frames, no NPC house ever stood on another player's lot.

**Online, the existing `homes` scenario** (host + visitor, with new NPC lines): **PASS**
(`LocalToolData/Online/test/homes-20261113-095446`).

**Regression:**
* House 1 audit (96 PASS), House 2 audit (131 PASS) and House 3 audit (131 PASS): all **RESULT PASS**.
* Neighbourhood acceptance tour (`-sidneyNeighborhoodAudit`): 93 PASS and 2 FAIL. Both failures are about the player's
  car on a vacant lot *before* the first house is built ("player car is parked on a different vacant lot before
  confirmation" and "…returns to its safe cottage parking…"). They fail the same way with the NPC houses switched off
  (`-sidneyNoNpcHouses`), so they are **pre-existing and not caused by this change** (both runs are in
  `LocalToolData/NpcHouses/neighborhood-checks-*.txt`). The audit's own report files under
  `Reports/Sidney/TownOverhaul/housing` were restored to the committed version.

## 7. Missing assets and design deviations

* **No 3D models, materials or textures were supplied**, only the three concept boards, so both designs were modelled
  from the images in the town's own kit and colours. The town's shared materials are used (siding, trim, stone, paint,
  glass, lamp glow, leaves); there are no new textures.
* The boards show the side views inconsistently (porch and chimney swap sides between views). I followed the front and
  rear views.
* Model 1 (revised 13 Nov after the user's review, which said the first version looked odd): there were three similar
  gables with block finials and a thin arched header. Now the steep, wide wing gable is clearly the largest, the entry
  has its own lower gable with a cream face cut by a round arch on stout rust posts (as on the board), the barge boards
  are plain, and the trim is a browner rust. The board's small second gable peeking behind the wing is left out: at
  the town's scale it made a third peak that crowded the front. The entry gets the cottages' standard
  three steps, centred, and the stepping stones to the pavement are the game's runtime path (`SidHousing.GardenPath`)
  rather than modelled ones.
  A second pass the same day fixed two flaws the user spotted. The wing's roof ran out to the side wall, so its eave
  stuck out of the side gable as a dark shelf; the wing now stops 0.35 m short of the side wall, with its own corner
  board. Under the arch, the rust band and the cream face shared a surface and flickered as the camera moved; the band
  now sits 3 cm inside the opening and the porch ceiling sits behind the arch. Model 1 is 7,678 triangles.
* Model 2: the trees are part of the model and smaller than on the board, so the house stays inside the lot envelope
  (±5.1 m). The paved terrace is 10 cm high and walkable.
* Both: the steps are the town's standard 3 × 0.32 m, so they match every other house. Window glass is the town's
  interior-mapped glass (warm at night), not painted curtains.
* The town map image (`sidney_map.png`) is rendered by the scene build from the storybook roofs. It still shows those
  until the next full `BuildScene`.
* Showcase lots and the 10 lots listed above keep their storybook or showcase house.

## 8. Files

New:
* `Assets/Sidney/Town/Cozy/cozy_npc_0.fbx`, `cozy_npc_1.fbx` (+ `.meta`): the two NPC designs.
* `Assets/Sidney/Editor/SidneyHousingNpcHouses.cs`: `InstallNpcHouses`, `OfferNpcHouses`, showcase detection, the
  BLD-4 overlap check.
* `Assets/Sidney/Scripts/Game/SidNpcHousesAudit.cs`: `-sidneyNpcHousesAudit` (and the `-sidneyNoNpcHouses` baseline).
* `Assets/Sidney/Scripts/Game/Online/SidOnlineTestNpc.cs`: `npchost` / `npcthird` routines and the NPC checks shared with
  `homes`.
* `Reports/Sidney/NpcHouses/`: this README, `install.txt`, `audit-checks.txt`, `metrics.txt`, `metrics-baseline.txt`.
* `LocalToolData/NpcHouses/` (not in git): `npc-run.ps1`, `prev_npc.py`, `tris_npc.py`, previews, audits, the scene
  backup.

Changed:
* `Tools/art_scripts/art/make_buildings.py`: `npc_garden_cottage`, `npc_harbour_townhouse` and helpers; jobs `cozy_npc_0/1`.
* `Assets/Sidney/Resources/sidney_buildings_meta.json`: `cozy_npc_0/1` (`named`, `npc`); the other entries are unchanged.
* `Assets/Sidney/Resources/sidney_plots.json`: `"npcTypes"` (two designs, with collider boxes); the other entries are
  unchanged.
* `Assets/Sidney/Scripts/Game/SidHousePlot.cs`: `npcTypes`, `npcGround`, `SidNpcGround`.
* `Assets/Sidney/Scripts/Game/SidHousing.cs`: `npcTypes`, `NpcType` / `NpcPlan` / `NpcSignature` / `NpcStanding` /
  `NpcDesign`, `ShowResident` (now used by `RestoreNeighborhood` and `RestoreTown`), the ground cache, NPC-aware
  `ClearBuildingFootprints` and `Spawn`.
* `Assets/Sidney/Scripts/Game/SidHouseGrounding.cs`: `Support` is `[Serializable]`.
* `Assets/Sidney/Scripts/Game/Online/SidOnline.cs`: protocol 12, the NPC plan in the connection data, the host's check.
* `Assets/Sidney/Scripts/Game/Online/SidOnlineTest.cs`, `SidOnlineTestHomes.cs`: routing and NPC checks.
* `Assets/Sidney/Scripts/Game/SidNeighborhoodAudit.cs`: the older-save check accepts an NPC design in place of the town
  house.
* `Assets/Sidney/Editor/SidneyHousing.cs`: `Install` and `InstallHouseTypes` re-offer the NPC designs.
* `Assets/Sidney/Editor/SidneyRebuild.cs`: `RemapToShared` is `internal` (the NPC models use the shared materials).
* `Assets/Sidney/Scenes/Sidney.unity`: the installer's data on the `SidHousing` component (`npcTypes`, each plot's
  `npcTypes` / `npcGround`). Nothing is placed in the town.
* `Tools/test_online_on_d.ps1`: scenario `npchomes`.
* `TOWN_RULES.md` (§4 ownership row, §9.2 pipeline), `Docs/ONLINE.md` (homes, protocol 12, tests).

`Reports/Sidney/player-build.txt` and `Assets/Sidney/Resources/StableFurniture` were reverted after each build, as
usual.

## 9. Re-run

* Models: `"C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup -P Tools/art_scripts/art/make_buildings.py -- <repo root> cozy_npc`
  (this rewrites `sidney_buildings_meta.json` sorted, so keep the original key order).
  Preview: `LocalToolData/NpcHouses/prev_npc.py`.
* Saved scene: `SidneyHarbor.EditorTools.SidneyHousing.InstallNpcHouses`, then `PlayerOnly`. `Install` and
  `InstallHouseTypes` also re-offer the designs.
* Checks: `LocalToolData/NpcHouses/npc-run.ps1 [-Install] [-Build] [-Baseline]` and
  `Tools/test_online_on_d.ps1 -Scenario npchomes` (or `homes`).
* Scene backup from before this work: `LocalToolData/NpcHouses/Sidney.unity.before`.
