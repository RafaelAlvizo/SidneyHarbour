# House 2 on the Oakville Avenue corner: implementation report

Ticket: *Implement House 2 Design in Unity*. Revision 1 (stairwell, back door, garage door, flicker, old paths, fences between paired lots) is in §7. Town Planner proposal `town-plan` (export saved 2026-11-10 13:48 UTC, 5 removals), kept here as `Reports/Sidney/TownPlanner/Proposals/house2-oakville-corner.townplan.json` (and `Exports/house2-oakville-corner.townplan.md`). Design files: `House2-implementation` (12 concept images, `tv.png`, the two planner files; no 3D files).

## Decisions (asked before editing, 2026-11-10)

| Question | Decision |
|---|---|
| Baseline mismatch (3 of 4 data files) | Proceed. The export was made on the project as it was just before House 1; all 5 changes still resolve. |
| House 2 (about 13 m wide) is wider than the lot | It takes **two lots**: this one and the lot to its west. |
| Where it stands on the two lots | **Centred on both lots** (option A). The pivot moves about 9.2 m west, so the plot id changes; saves are migrated. |
| Driveway | Remove the front hedge that blocks it. |
| Upstairs | A real second floor, reached with E at the stairs. |
| Other lots | Buildable elsewhere, only where a lot **and its neighbour lot** are both free. |
| Garage | Players can go inside it. |
| Starter furniture | TV (House 1's fixture), bed and dresser. |

## 1. Town Planner validation

FNV-1a 64 of the four data files before any edit:

| File | Export | Project | |
|---|---|---|---|
| `sidney_layout.json` | `31fc41d156d6f7c9` | `b12e98a1b92bb89e` | differs (House 1, PR #62) |
| `sidney_cozy.json` | `4b94c1c806676f0c` | `4b94c1c806676f0c` | match |
| `sidney_plots.json` | `864cb6baa19aa811` | `6af1290509075f06` | differs (House 1) |
| `sidney_buildings_meta.json` | `7274666ce6b6bc24` | `58a02fdf4d5bfdbd` | differs (House 1) |

Every change resolved by id and original position. `props[250]` of the export is now `props[247]` (House 1 removed three entries before it).

Note: `Reports/Sidney/TownPlanner/Proposals/town-plan.townplan.json` in the repo is a later revision of the same proposal (saved 13:52, 13 removals, including a second house at x −288.2). It was **not** used; the export handed over with the ticket was.

**Reload in dev mode** (`LocalToolData/House2/planner-load.ps1`, after the rebuild):

```
TOWN_PLANNER ready: 3135 objects, 142 groups, data eb7340c8fd3849db, scene b946f30e1c3a3e36, state settled:P1
TOWN_PLANNER loaded ...house2-oakville-corner.townplan.json: Baseline differs: data CHANGED, scene objects CHANGED. ... 0 change(s) applied, 0 reserved area(s). 4 missing, 1 conflicting
```

The 4 *missing* are the removed flowerbed, garden tree, mailbox and street tree. The 1 *conflicting* is the lot's house: the planner now lists House 2 as `storybook/collider@-251.80,-140.18` standing at its new pivot (−261.02, −145.76). Discard that change in the planner, or don't load this proposal again.

## 2. Placement, plot and footprint

| | Before | After |
|---|---|---|
| Plot | `R_-25180_-14576` and `R_-27000_-14639` | **`R_-26102_-14576`** (one plot; label "Bevan Avenue · 261", the existing street-name bug ST-3: it is on Oakville Avenue) |
| House pivot (centre of the front wall, ground) | (−251.80, −145.76) and (−270.00, −146.39) | **(−261.024, 0.150, −145.757)** |
| Yaw | 180 | **180**, front door faces south (−z, Oakville Avenue), body runs north |
| Plot frame | 11.4 × 13.2 m and 11.57 × 13.2 m | centre (−260.94, −143.18), **29.69 × 13.2 m** (both old frames), `boundaryAdjustments` |

The new id comes from the new pivot (`ResidentialPlot`). `sidney_plots.json` `"renamedPlots"` maps both old ids to the new one, and `SidHousing.Migrate` moves saved houses, the active home and neighbours.

| Footprint | Size |
|---|---|
| Main body (2 storeys) | 9.20 × 9.40 m, walls to 6.3 m |
| Garage (east side) | 3.90 × 7.00 m, set back 0.3 m |
| Whole model | 13.96 m wide with eaves (x −7.01…6.95), 9.81 m behind the front wall, porch 2.92 m, ridge 9.08 m, chimney 10.02 m |
| In the world | walls x −267.57…−254.47, z −145.76…−136.36; porch to −148.68 |
| Old collision boxes | `colliders[61]` x −256.37…−247.23 and `colliders[59]` x −274.81…−265.19 (both cut out; the house overlaps 1.9 m and 2.4 m into them) |
| Clearances | west neighbour's house 16 m away, Third Street pavement 11 m away |

## 3. Implementation (TOWN_RULES §6: producers and data only)

- **Model.** `make_buildings.py` → `house_two()` builds `Town/Cozy/cozy_house_13.fbx`. Its meta has `named`, `design: House 2`, `lots: 2` and `drive` (the garage door).
- **Placement.** `sidney_layout.json` `colliders[61]` gets `"kit": "cozy_house_13", "joins": [-270.0, -140.596]` (the west lot's box). `SidneyRebuild.Buildings` (full build) and `InstallNamedKits` (saved scene) place the kit in the middle of both lots on this lot's front line, and remove the joined lot's house. They also lay its own front path and driveway to the pavement (`Approach`). No coordinates in code.
- **Removals.** The export's five, deleted from `sidney_layout.json`. Plus, needed by the two-lot decision:
  - hedge `props[224]`, which blocked the driveway (`props[225]` no longer does and stays);
  - the west lot's mailbox `props[223]`;
  - the west lot's house (`cozy_cottage_6`) and its unlisted yard pieces (a garden bench and a shrub);
  - a garden-dressing cherry tree that stood inside the new porch;
  - the old white divider between the two lots, from inside the house to the back fence. This is an `approvedBoundaryCuts` entry, cut in the saved scene by `ApplyApprovedCuts`.
- **Two lots everywhere.**
  - `SidHousePlot.partner`, `pairCenter`/`pairSize`, `pairYard`; `Site()`, `Takes()`, `Pairs()`. `SidHouseType.lots` and `drive`.
  - `SidneyHousing.TwoLotHouses` pairs neighbouring lots that pass the scene checks together (`CheckPair`: ground, roads, eaves, solids, old garden dividers).
  - `SidHousing` offers House 2 only while the partner lot is free (`TypesFor`, `PartnerFree`).
  - The lot it takes shows no house, garden or resident of its own (`CoveredBy`, `ApplyCover`).
  - Residents never get it.
- **Interior** (`SidneyHousingHouseTwo.cs`, `HouseTwo`).
  - Rooms: living room, kitchen, gallery with the staircase, garage, bedroom, stitching room, upstairs hall.
  - Room by room, as House 1. E at each inner door, "Go upstairs" and "Go downstairs" at the stairs.
  - The two floors lie side by side in the interior frame; only the room you are in is drawn.
  - Openings match the facade.
  - Starts with the bed and the dresser; the TV is a fixture on a console in the living room. Kitchen and stitching-room spots for essentials brought from another house.
  - House 2 rooms are built only under the 18 lots that offer it.
- **Multiplayer.**
  - A two-lot claim asks the host for `lot+partner`. The host refuses either lot to anyone else (`SidNetPlayerHouse`).
  - Visitors see the house, its driveway and the second lot taken (`SidHouseSession`, `SidHouseSecurity.OtherHouseType`).
  - Online lots stay **124**: two-lot types are left out of "every type fits".
- **Planner.** `SidPlannerCatalog` recognises a joined storybook kit.

## 4. Verification

| Check | Result |
|---|---|
| `-sidneyHouse2Audit` (`house2-run.ps1`) | **111/111 PASS**, 0 errors (`audit-checks.txt`). Covers: plot, pivot, frame, removals; buildable type; build on the corner; every door and the stairs (only the room you are in drawn, no prompts leaking from other rooms); front door in and out; reload; save migration from an old id; House 2 on an ordinary pair of lots; screenshots in `LocalToolData/House2/Audit/` |
| `-sidneyHouse1Audit` (regression) | PASS |
| `test_online_on_d.ps1 -Scenario homes` (regression) | host PASS, visitor PASS |
| `test_online_on_d.ps1 -Scenario homes2` (new) | host PASS, visitor PASS: each player's House 2 takes two lots on both screens; the host refuses the second lot to the visitor |
| Install idempotent | second run: 0 swapped, nothing removed or cut, same pairs |
| Compile | runtime and editor scripts compile; PlayerOnly build OK |

Cost: the saved scene grew from 83.8 MB to 90.7 MB.

## 5. Deviations and open points

1. **No 3D files were supplied.** House 2 is modelled from the concept images in the town's kit style.
2. **No back deck.** `rear.png`'s deck and steps don't fit the 13.2 m lot depth every buildable house must fit. The French doors stand on a stone step and stay shut.
3. **Garage access.** It is entered through a door from the gallery, which the floor plan doesn't show. The garage door and the floor plan's garage back door stay shut.
4. **Stairs.** A straight flight; the floor plan has winders at the top. Upstairs is reached with E at the stairs.
5. **Windows.** Placed so outside and inside match (WIN-3). The floor plan and the front view disagree slightly for the bedroom; the front view was followed.
6. **Name and price** are placeholders: "Hydrangea House", 900 coins (`types[house2]`).
7. **Mailboxes.** Both old lots' posts are gone. The town's House 2 shows none; a player living there gets their own, as with House 1.
8. **Old front paths.** The two old houses' front paths are part of the merged ground meshes and still show on the lawn. Removing them means cutting chunk triangles, which TOWN_RULES §6.2 forbids without approval.
9. **Where else House 2 can be built.** 17 lots pair with a neighbour (plus the corner). About 50 more neighbour pairs are blocked by old white garden dividers baked into the ground meshes between the lots or across the driveway. Offering it there needs one `approvedBoundaryCuts` entry per pair.

## 6. Rule report (TOWN_RULES §9.1)

```
Rules: BLD-1, BLD-4, BLD-5, MBX-3, FEN-1 (approved divider cut), LOT-1, LOT-4, WIN-3, GATE-2
Root cause: RC1 (storybook kit on old merged buildings), RC7 (props removed in data)
Producer changed: SidneyRebuild.Buildings / InstallNamedKits ("joins", Approach); SidneyHousing (HouseTwo, TwoLotHouses, ReplotMovedHouses, ApplyApprovedCuts); SidHousing / SidHousePlot / SidHouseSession / SidNetPlayerHouse (two-lot houses)
Town-wide check: 141 lots; House 2 offered on 18; online lots 124 → 124
Idempotent: yes (second install: nothing changed)
Regression: House 2 audit 111/111, House 1 audit PASS, online homes + homes2 PASS
Debt added: old front paths of the two retired houses remain in Ground_* (see 5.8)
```

## 7. Revision 1 (2026-11-10, after the user's play test)

Requests: the stairwell looked like a black hole; a patch of floor beside the garage flickered; the back door didn't work; the garage door should open so the car can be parked inside. Decisions on the open points: (1) remove the old front paths: **approved**; (2) old fences between paired lots: **remove them only while House 2 stands there**; (3) name and price stay for now.

| Change | Where |
|---|---|
| **Stairwell.** Upstairs, the whole flight goes down into its well: 14 steps (warm treads, cream risers), peach walls with skirting, the gallery floor at the bottom. The hall's backdrop ground has a hole there, so the flight shows all the way down. | `SidneyHousingHouseTwo.cs` (`HouseTwo.Build`, `Ground` with a hole) |
| **Flicker beside the garage.** The foundation under the walls was one box over the whole footprint. Its top lay level with the lawn in the corner behind the garage, and the two surfaces flickered. Houses can now list their walls as several boxes (`bodyParts`), and each box gets its own foundation. The town's House 2 uses its own type data for this too (`AuthoredType`). | `SidHouseGrounding.Measure`, `SidHousePlot` (`parts`), `SidneyHousing.MeasureType` / `Colliders` / `AuthoredType`, `sidney_plots.json` |
| **Back door.** The French doors work both ways. Outside, E ("Enter house") brings you in by the French doors, in the gallery. Inside, E ("Go out the back") leads to the garden behind. Online, the owner and visitors go through the same welcome as at the front door. | `SidHousing.Spawn` (`backDoor`), `SidPlotInterior.backArrive/backExit`, `BuildFrame`, `SidHouseSession`, `SidHouseSecurity.Intercept`, `sidney_plots.json` `backDoor` |
| **Garage door.** The garage is hollow, with a concrete floor, inner walls and a panel light. Its sectional door is a separate object hinged at its top edge. On your own house, E ("Open garage" / "Close garage") swings it up under the ceiling, and a collider across the opening is on only while it is shut. Neighbours' and visitors' copies stay shut. | `make_buildings.py` (`house_two`, `Garage door` object), `SidGarageDoor.cs` (new), `SidKind.Garage`, `SidHousing.OnGarage`, `sidney_plots.json` (`garageDoor`, garage walls in `extra`, hollow `bodyParts`) |
| **Old front paths** of the two retired houses are cut out of `Ground_-3_-2` (`M_Pavers`, `M_Concrete`). The lawn below is intact: a raycast at each finds the ground at 0.15. | `sidney_plots.json` `approvedBoundaryCuts` (applied by `ApplyApprovedCuts`) |
| **Old fences between paired lots.** Instead of ruling a pair out, the fence triangles where House 2 or its driveway would stand are taken out of the merged mesh into an object of their own ("Two-lot divider A+B · mesh"). That object is part of the pair's yard, so it hides only while a two-lot house stands there, for everyone in an online town too. 25 fence pieces were made. | `SidneyHousing.PairDividers`, `CheckPair`, `SidHousing.ApplyCover` (a piece shared by two lots shows only when neither has a two-lot house) |

**Result:** House 2 is now offered on **63 lots** (62 paired, plus the corner), up from 18. Online lots: still 124.

**Verification:**

| Check | Result |
|---|---|
| House 2 audit (`-sidneyHouse2Audit`) | **124/124 PASS**. New: back door in and out; garage door opens and shuts, and a car-sized box passes 6 m into the open garage; no foundation behind the garage; the fence between a pair hides when House 2 is built there |
| House 1 audit | PASS. Its interior-plan check now allows the extra House 2 plan |
| Online `homes` and `homes2` | all PASS |
| Install run twice | the second run changes nothing |
| Planner reload | unchanged (4 missing, 1 conflicting) |

**Cost:** the saved scene is now 116 MB (it was 90.7 MB), because each of the 63 lots that offer House 2 carries its rooms.

**Not synced online:** whether a garage door is open or shut is local to the owner; other players always see it shut.

## 8. Revision 2 (2026-11-10, garage from the inside)

Requests: the garage couldn't be opened from inside; after parking and closing the garage there was no door from the garage into the house; the garage couldn't be opened while driving.

| Change | Where |
|---|---|
| **Garage door from inside.** The door has its "Open garage" / "Close garage" prompt on the inside too. | `SidGarageDoor.cs` (`useInside`) |
| **Door from the garage into the house.** A door on the house wall inside the garage ("Enter house") takes you into the house's garage room. In that room, "Open garage" raises the real garage door and puts you out in the garage by the car. | `make_buildings.py` (door on the main wall), `sidney_plots.json` `garageHouseDoor`, `SidHousing.Spawn` / `OnGarage`, `SidPlotInterior.garageUse/garageExit/garageArrive`, `SidneyHousing.BuildFrame`, `SidHouseSecurity` |
| **Car remote.** Driving your car up the driveway opens your garage by itself ("Garage open"). | `SidGarageDoor.CarAtDoor` |

**Verification:**

| Check | Result |
|---|---|
| House 2 audit | **134/134 PASS**. New: inside prompt opens and shuts the door; "Enter house" from the garage lands in the garage room; "Open garage" from that room lands you in the garage with the door up; driving up opens it |
| House 1 audit | PASS |
| Online `homes` and `homes2` | all PASS |

Still local only: other players always see the garage door shut.

## 9. Revision 3 (2026-11-11, porch flicker; the garage a room of its own)

Requests: (1) a pale "floor" beside the porch steps appeared and disappeared with the camera angle; (2) the garage should be a room of its own: no door between it and the house, seen from the front, its door opening as you come and shutting as you go.

| Change | Where |
|---|---|
| **Porch flicker.** The patch was the stone foundation under the porch: one box over the deck and the narrower steps, its top level with the lawn, so beside the steps the two surfaces drew in the same plane and flickered. Foundations now stop 2 cm under the lawn (`SidHouseGrounding.Sunk`), and the porch gets one per deck and step box. Every house type shares this code, so all 146 town houses' foundations were made again (`RefreshResidentialElevation`, now part of `InstallHouse2`; the shape hash carries `sunk2`). | `SidHouseGrounding.Measure`, `SidneyHousing.AlignResidentialBuilding`, `SidneyHousingHouseTwo.InstallHouse2` |
| **No garage room inside.** House 2's rooms are living room, kitchen, gallery, bedroom, stitching room, upstairs hall; the gallery's wall to the garage is whole. Gone: the garage room, its "Open garage" prompt, the door from the real garage into the house (also from the model), `garageHouseDoor` in the data. | `SidneyHousingHouseTwo.cs` (`HouseTwo`), `make_buildings.py` (`house_two`), `sidney_plots.json`, `SidHousing`, `SidHousePlot`, `SidHouseSession`, `SidHouseSecurity`, `SidneyHousing.BuildFrame` |
| **Automatic garage door.** No E prompt. It opens when you walk up to it (2.6 m) or drive up the driveway, stays open while you are in the garage, and shuts 0.6 s after you have gone (walked away, driven off, or gone indoors). It never comes down on a car standing in the doorway. | `SidGarageDoor` |
| **Seen from the front.** In the garage (on foot or in the car) the camera stands out on the driveway a little above the door's top and looks in, drifting sideways with you; it eases back to the usual orbit when you come out. First person is unchanged. | `SidGarageDoor.Frame`, `SidCamera` (`GarageView`) |

**Verification:**

| Check | Result |
|---|---|
| House 2 audit | **130/130 PASS**. New: plan without a garage room; no way into the garage from the house; door shut while away, opens walking up, stays open inside, shuts walking away and when you go indoors; the camera looks in from the driveway; the car opens it, parked inside it shuts, half in the doorway it stays open; foundation tops under the lawn and none beside the steps (your house and the town's) |
| Install | `SIDNEY_ELEVATION_APPLY houses=146 changed=146 repeated=0` |
| House 1 audit | PASS |
| Online `homes` and `homes2` | host PASS, visitor PASS |

Still local only: other players always see the garage door shut.
