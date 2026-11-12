# House 3 on Bevan Avenue 288: implementation report

Ticket: *Implement House 3 design in Unity*. Town Planner proposal `town-plan` (saved 2026-11-10 13:52 UTC, 13 removals), kept here as `Reports/Sidney/TownPlanner/Proposals/house3-bevan288.townplan.json` (and `Exports/house3-bevan288.townplan.md`). It is byte-identical to the Design Team's copy and to the repo's existing `town-plan.townplan.json`. Design files: `House3-implementation` (13 images + the two planner files; no 3D files). The OneDrive "Design Team/House3" copies were cloud-only and could not be downloaded here.

## Decisions (asked before editing, 2026-11-12)

| Question | Decision |
|---|---|
| Baseline mismatch (3 of 4 data files) | Proceed. The export predates Houses 1 and 2; all 8 House 3 changes still resolve, and the other 5 were already done by House 2. |
| House 3 at the design's proportions (~14.6 m wide) is wider than the 11.45 m lot | "The same as House 2, two lots". There is no free second lot here (east is House 2's second lot, west is Fourth Street), so House 3 is a **two-lot type**: on Bevan Avenue 288 the corner lot is wide enough on its own once it is measured round the house (same pivot, same plot id); elsewhere it is built on two neighbouring lots, like House 2. |
| Driveway blocked by the front hedge `props[209]` (not in the export) | Remove it. |
| Behaviour | Same as House 2: room by room, real upstairs (E at the stairs), French doors usable as a back door, garage a room of its own with an automatic door. |
| Furniture | Same as Houses 1 and 2: empty but for the TV (fixture), bed and dresser. The kitchen is empty (`kitchenempty.png`). |
| Old rear eave left floating behind the house (found in testing) | **Approved**: cut it through a data rule (`"eaveCut"`), air triangles only. |

## 1. Town Planner validation

FNV-1a 64 of the four data files before any edit:

| File | Export | Project before | After this work |
|---|---|---|---|
| `sidney_layout.json` | `31fc41d156d6f7c9` | `9767a1cf80aa7d8a` (differs: Houses 1, 2) | `e24eb48b52cf4d84` |
| `sidney_cozy.json` | `4b94c1c806676f0c` | `4b94c1c806676f0c` (match) | unchanged |
| `sidney_plots.json` | `864cb6baa19aa811` | `40661e04651ab90b` (differs: Houses 1, 2) | `befbf0e10189d37d` |
| `sidney_buildings_meta.json` | `7274666ce6b6bc24` | `b7c0eb46d24d9594` (differs: Houses 1, 2) | `dd0111dba12d6288` |
| data hash | `03ccea86a3d943f1` | `4923d052375a2ec8` | `14f8d7c278c641a0` |

Every change resolved by id and original position:

| Export change | Resolved to | Status |
|---|---|---|
| `storybook/collider@-288.20,-139.20` (cozy_house_2) | `colliders[57]`, box centre (-288.20, -139.197), yaw 180 | **House 3** (`"kit": "cozy_house_14"`) |
| `layout.prop/flowerbed_long@-285.04,-145.89` | `props[210]` | removed |
| `layout.prop/flowerbed_long@-291.36,-145.89` | `props[212]` | removed |
| `layout.prop/garden_tree@-282.52,-148.65` | `props[214]` | removed |
| `layout.prop/mailbox_post@-286.90,-151.90` | `props[215]` | removed |
| `layout.prop/street_tree@-291.30,-151.50` | `props[240]` (was 248 in the export) | removed |
| `scene/props/shrub@-285.82,-148.85` | `props[211]` (same yaw 235.2; moved 4.6 m by a planting pass) | removed |
| `scene/props/shrub@-292.52,-148.25` | `props[213]` (same yaw 235.3; moved 3.1 m) | removed |
| 5 changes on `plot/R_-25180_-14576` (x ≈ -252) | House 2's lot | already done by House 2 |
| (approved extra) hedge across the driveway | `props[209]` | removed |

**Reload in dev mode:** see §4.

## 2. Placement, plot and footprint

| | Before | After |
|---|---|---|
| Plot | `R_-28820_-14499` "Bevan Avenue · 288" | **`R_-28820_-14499`** (unchanged: no save moves) |
| House pivot (centre of the front wall, ground) | (-288.20, -144.99), cozy_house_2 scaled 0.95 × 1.07 × 1.18 | **(-288.200, 0.320, -144.992)**, cozy_house_14 unscaled |
| Yaw | 180 | **180**: the door faces south (-z, the street), the body runs north |
| Plot frame | centre (-288.20, -142.41), 11.45 × 13.2 m | centre (-288.20, -142.41), **16.41 × 13.2 m** (x -296.40…-280.00) |

| Footprint | Size |
|---|---|
| Main body | 10.80 × 8.50 m (x -3.5…7.3 in the model); two storeys over 7.9 m of it, the 2.9 m living-room wing one storey |
| Garage (east side) | 3.80 × 6.60 m, set back 0.2 m |
| Whole model | 14.60 m walls, 15.60 m with eaves (model x -7.72…7.88), 9.02 m behind the front wall (rear lean-to), porch and steps 2.92 m in front, ridge 8.76 m, chimney 9.31 m |
| In the world | walls x -295.50…-280.90, z -144.99…-136.49; eaves x -296.08…-280.48; steps to z -147.91 |
| Old collision box `colliders[57]` | 9.52 × 11.59 m (x -292.96…-283.44, z -144.99…-133.40): cut out with the old building, as for every storybook lot |
| Fences | the old white garden fences at x -297.0 (Fourth Street side) and x -279.0 (the divider with House 2's lot) are untouched; the eaves stay 0.9 m and 1.5 m inside them |
| Rear | the frame ends 9.18 m behind the front wall; the house's back reaches 9.02 m (0.16 m to spare) |
| Neighbours | House 2's frame starts at x -275.79 (4.2 m away); its walls 13.3 m away. Fourth Street's pavement at x -297.25 |

## 3. Implementation (TOWN_RULES §6: producers and data only)

- **Model.** `make_buildings.py` → `house_three()` builds `Town/Cozy/cozy_house_14.fbx` (7,993 triangles at its export detail level, inside the 8,000 house budget). Meta: `named`, `design: House 3`, `lots: 2`, `drive`. White board-and-batten, navy shingle roofs, a timber-trussed front gable, the arched navy double door between two lanterns on a covered stone porch (timber posts, knee braces, standing-seam lean-to), the living-room wing with shutters, a flower box and the white chimney, the blue carriage garage door with lites and carriage lamps, lavender, white hydrangeas and boulders. Back: French doors under a little lean-to, trellises with climbing roses over a raised stone bed, the stitching room's five-light window under the rear gable.
- **Placement.** `sidney_layout.json` `colliders[57]` gets `"kit": "cozy_house_14"` and the approved `"eaveCut": 1.2`. `SidneyRebuild.Buildings` (full build) and `InstallNamedKits` (saved scene) put the kit on the lot's own front centre (the old pivot), with its own front path and driveway to the pavement (`Approach`).
- **Removals.** The 7 export entries above and the hedge, deleted from `sidney_layout.json`. On the saved scene `InstallNamedKits` removes the lot's yard pieces and mailbox the data no longer lists, and, for a design with its own driveway (`Replanned`), the unlisted props on its footprint, front path, driveway and front garden (the street tree). No coordinates in code.
- **Old rear eave** (approved). The old merged building's rear fascia (6 `M_Wood` + 2 `M_RoofAsphalt` triangles, 11 m long, 6.4 m up, 0.5–0.9 m past its collision box) was hidden by the old house and floated behind House 3. `"eaveCut"` widens a lot's cut by that much at the sides and back for triangles wholly in the air (every corner ≥ 1.35 m up), never inside a building that stays: `SidneyRebuild.InEave` in the full build, `CutEaves` on the saved scene (8 triangles cut; a second run cuts none).
- **The lot.** `InstallHouseTypes` → `ReplotMovedHouses` now also measures a lot again when its house changed on the same pivot (same id, new frame from `ResidentialPlot`: the house's width + 0.8 m), with the full scene checks (`CheckPlot`). Exactly one lot changed.
- **Two-lot designs, plural.** `TwoLotHouses` takes every two-lot design's rooms (`TwoLotPlans`: House 2, House 3); a pair offers the designs that passed its checks, and the old fences that make way are those of all of them (before, only the first design's were kept and every two-lot type was added to the pair).
- **Interior** (`SidneyHousingHouseThree.cs`, `HouseThree`): living room, kitchen and gallery downstairs; bedroom, stitching room and upstairs hall. A curved half-turn staircase round a white column in the gallery's back corner, its well upstairs showing the flight going down, railing round its open sides. White wainscot in the gallery, sage window wall in the bedroom, sage boards in the stitching room, crown moulding and tray-ceiling rims, drum pendants with brass rims. Openings match the facade (WIN-3). The TV is a fixture on a console in the living room. The kitchen and stitching room keep spots for essentials brought from another house.
- **Foundations.** `AlignResidentialBuilding` also rebuilds a house's foundations when its number of foundation or step boxes changed (not only its heights).
- **Multiplayer.** Nothing House-3-specific was needed: the two-lot claim (`lot+partner`), the host's refusal, visitors' copies and the online lot list (`lots < 2` types only) are generic. Online lots stay **124**.

## 4. Verification

| Check | Result |
|---|---|
| `-sidneyHouse3Audit` (`LocalToolData/House3/house3-run.ps1`) | **130/130 PASS**, 0 errors. Covers: plot id kept, pivot (-288.200, -144.992) yaw 180, body north of the front wall, old house gone, frame 16.41 × 13.2 between the old fences, all 8 removals, House 2 untouched, buildable two-lot type; build on the lot (centred, facing south), empty but for bed and dresser, TV fixture, six pendants, spots free, door and mailbox on the lot, path and driveway; every inner door and the stairs with E (only the room you are in is drawn, no prompts leak from other rooms); front door in and out; back door in and out; garage opens walking up, by car, shuts after; foundations under the lawn; reload; a save on this id stays; House 3 on an ordinary pair of lots. Screenshots in `LocalToolData/House3/Audit/` |
| `-sidneyHouse2Audit` (regression, the two-lot code was generalised) | **130/130 PASS** |
| `-sidneyHouse1Audit` (regression) | PASS |
| `test_online_on_d.ps1 -Scenario homes3` (new) | host PASS, visitor PASS: each player's House 3 takes its lot and the one next door on both screens; the host refuses the second lot to the visitor; the visitor's house leaves with them and a neighbour's house comes back |
| `-Scenario homes2` and `-Scenario homes` (regression) | host PASS, visitor PASS |
| Install (`InstallHouse3`) | 1 kit swapped; exactly 1 lot measured again (R_-28820_-14499, 11.45 → 16.41 m, same centre and id); House 3 offered on 63 lots (its own + 62 pairs), House 2 on 64; online lots **124 → 124**; no starter warnings; 8 old-eave triangles cut. Re-runs: nothing swapped, removed or re-measured; only House 3's foundations ever rebuilt (1 of 146) |
| Saved scene | exactly 7 fewer prop instances than before (the 7 planned removals); scene backup `LocalToolData/House3/Sidney.unity.before` |
| Player build | `PlayerOnly` OK (`Builds/Windows/SidneyHarbor.exe`) |

**Reload in dev mode** (`LocalToolData/House3/planner-load.ps1`, after the final build):

```
TOWN_PLANNER ready: 2545 objects, 142 groups, data 14f8d7c278c641a0, scene e3ab88bd1736d375, state settled:P1
TOWN_PLANNER loaded ...house3-bevan288.townplan.json: Baseline differs: data CHANGED, scene objects CHANGED. Every change was checked one by one. | 1 change(s) applied, 0 reserved area(s). 11 missing, 1 conflicting
```

- The 11 *missing* are the 7 House 3 removals and House 2's 4: all gone from the town.
- The 1 *applied* is the lot's storybook house. The planner identifies it by the old building's collider box (`storybook/collider@-288.20,-139.20`), which now holds House 3 on the same pivot, so the proposal's "remove cozy_house_2" applies to House 3 in the planner's view. It is a replacement, not an object left behind. Don't save the proposal from this view.
- The 1 *conflicting* is House 2's lot (`collider@-251.80`), as House 2's own report noted.
- The planner now catalogues 2,545 objects (3,135 at House 2's reload on 11-10). This is not from House 3: the saved scene has exactly 7 fewer prop instances than before this work.

## 5. Deviations from the design and open points

1. **No 3D files were supplied.** House 3 is modelled from the concept images in the town's kit style.
2. **Size.** Narrower than the concept proportions would give for the garage side: 14.6 m walls (the plan suggests ~15.8 m). The upper storey covers 7.9 m of the 10.8 m main body; the living-room wing is one storey with its own roof (as `fv.png` shows), so the upstairs rooms are narrower than the ground floor.
3. **Back porch.** `rearview.png`'s deep porch with curved steps does not fit the 13.2 m lot depth every buildable house must fit. The French doors have a stone step and a shallow lean-to on brackets. The back door lets you out on the lawn 1.3 m behind the wall, which on Bevan Avenue 288 is 0.6 m past the lot's rear frame line (the frame keeps 0.68 m behind the wall); House 2's back door does the same.
4. **Front door.** The plan shows it on the living room / gallery line; it opens into the gallery. The living room is reached through a door from the gallery 3 m inside (the "Exit house" prompt takes over within 1.8 m of the front door).
5. **Stairs.** A half-turn curved stair round a column; `g.png` has a wider sweep. Upstairs is reached with E at the stairs, as in House 2.
6. **Kitchen.** Empty, as requested (`kitchenempty.png`); `kitchencabinets.png` was not built. The bedroom's built-in window seat (`b.png`) is left out too (no furniture).
7. **Windows.** Placed so outside and inside match (WIN-3). The front gallery window beside the door follows the floor plan (`fv.png` shows none there).
8. **Name and price** are placeholders: "Lavender House", 1,100 coins (`types[house3]`).
9. **Mailbox.** The old post is gone (planner removal). The town's House 3 shows none; a player living there gets their own on the lot, as with Houses 1 and 2.
10. **Scene size.** 111.2 MB → 140.8 MB: House 3's rooms under the 63 lots that offer it (House 2 cost about the same).
11. **Build environment.** The repo lives in the OneDrive-synced desktop. OneDrive once held `Library/PlayerDataCache/.../sharedassets0.assets.resS` open for about 20 minutes, and `PlayerOnly` failed ("Failed to write file: sharedassets0.assets") until it let go. Excluding `Library/` from OneDrive sync would avoid it.

## 6. Rule report (TOWN_RULES §9.1)

```
Rules: BLD-1, BLD-4, BLD-5, ARC-1 (approved eave cut), MBX-3, GATE-1/2 (door on the pivot, gate gap kept), WIN-3, LOT-4, FEN-4 (no fence crossed)
Root cause: RC1 (storybook kit on an old merged building; its eaves stuck out past its box), RC7 (props removed in data)
Producer changed: SidneyRebuild.Buildings / InstallNamedKits (eaveCut: InEave, CutEaves; Replanned frontage); SidneyHousing (HouseThree, TwoLotPlans, TwoLotHouses for several designs, ReplotMovedHouses re-measures a same-id lot, foundations rebuilt on a step-count change)
Town-wide check: 141 lots; House 3 offered on 63, House 2 on 64; online lots 124 -> 124
Idempotent: yes (re-runs: nothing swapped, removed, cut or re-measured)
Regression: House 3 audit 130/130, House 2 audit 130/130, House 1 audit PASS, online homes / homes2 / homes3 PASS
Debt added: none
```

## 7. Files

New: `Assets/Sidney/Editor/SidneyHousingHouseThree.cs`, `Assets/Sidney/Scripts/Game/SidHouse3Audit.cs`, `Assets/Sidney/Town/Cozy/cozy_house_14.fbx`, `Assets/Sidney/Town/Generated/Housing/House3/` (room meshes), `Assets/Sidney/Town/Generated/Approach/cozy_house_14_-28820_-14499.asset`, `Assets/Sidney/Town/Generated/Repaired/Collision/cozy_house_14_collision.asset`, this report, `Reports/Sidney/TownPlanner/{Proposals,Exports}/house3-bevan288.townplan.*`.

Changed: `sidney_layout.json`, `sidney_plots.json`, `sidney_buildings_meta.json`, `Sidney.unity`, `SidneyHousing.cs`, `SidneyHousingHouseTwo.cs`, `SidneyRebuild.cs`, `SidOnlineTestHomes.cs`, `Tools/test_online_on_d.ps1`, `Tools/art_scripts/art/make_buildings.py`, `TOWN_RULES.md`, `Docs/TOWN_PLANNER.md`, `Generated/Cut/Buildings_-3_-2_cut.asset` (eave cut), and regenerated by the installer: House 2's room meshes (`Generated/Housing/House2/`), its approach and collision meshes, `Reports/Sidney/House1/named-kits.txt`, `Reports/Sidney/Update2/housing-house-types.txt`.
