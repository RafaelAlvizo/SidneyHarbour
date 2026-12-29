# Narrower streets

Goal: make every street in Sidney Harbour narrower between its kerbs, so the town feels like a cosy small coastal town. The pavements keep their width and look. Where a pavement had to move, it moves in whole, with its kerb. Player cars, traffic and taxis must still drive everywhere.

## What changed on the street

| | Before | After |
|---|---|---|
| Residential avenues and cross streets, kerb to kerb | 10.5 m | **9.5 m** (each kerb 0.5 m further in) |
| Beacon Avenue, kerb to kerb | 15.5 m | **12.5 m** (each kerb 1.5 m further in) |
| Kerb | 0.25 m | 0.25 m (unchanged) |
| Residential pavement | 2.25 m | 2.25 m (unchanged), moved 0.5 m in towards the street |
| Behind a residential pavement | the lot | a **0.5 m grass verge**, then the lot. The verge is paved wherever a front path, driveway or plaza meets it, so every path still reaches the pavement |
| Downtown and Beacon Avenue pavement | ran from the kerb to the shopfronts | the same, starting at the new kerb (the shopfronts did not move, so this walk is wider) |
| Junction corners | square | square (the kerbs move along x and z separately) |
| Traffic lane centre | 1.9 m from the centreline (Beacon 2.6 m) | **1.35 m** (Beacon 2.6 m) |

Why 0.5 m and not more on the residential streets: a car parked at the kerb has to leave the lane beside it clear (parking needs 2.1 m between the parked car's centre and the lane, and `SidVehiclePlacement.ParkingClear` keeps your car's bay out of the traffic corridor). At 9.5 m with 1.35 m lanes, both sides can still park. At 9.0 m, no car fits at a residential kerb, so the parked cars and your car's kerb bays would disappear from every residential street. To go narrower later, change `kerbInset` (and `lane`) in the data and re-run the install below.

## How it works (producers, not scene patches)

- **The widths are data.** `Assets/Sidney/Resources/sidney_cozy.json` `traffic` now has `kerbInset` (0.5) and `beaconKerbInset` (1.5), and `lane` is 1.35. The same values are in `Tools/art_scripts/art/plan_town.py`, which writes that file. `SidTraffic.HalfWidth` is the scanned half-width less the inset (5.3 → 4.8 m, Beacon 7.6 → 6.1 m), so everything that reads it follows: crossings, signal poles, the navmesh road blockers, the car-call bays, the walker spots and the audits.
- **The street surface is narrowed when it is loaded.** `surface_plan.bytes` keeps the scanned (old) widths. `SidneySurface.Load` runs `SidneySurface.Narrow`, so every editor pass that asks "what surface is here?" (`ClassAt`, `IsRoad`, `Top`) gets the narrow streets: the surface meshes, the parking producer, the street lights, the named houses' paths, `SidTrafficCheck`, the roundabout seam and the housing checks. Narrowing (generic, no coordinates):
  1. Each road cell within the street's inset of the raised edge (pavement, or ground next to a kerb) becomes free. A road that just ends at the edge of the scan has no kerb, so it doesn't move.
  2. The new road's edge cells become the kerb.
  3. The 2.25 m pavement is laid from the new kerb.
  4. The strip the pavement left behind (its old outer 0.5 m, or 1.5 m on Beacon Avenue) becomes **verge** (class 5, grass, 0.165 m). It stays paved where paving carries on behind it: a plaza, a shop forecourt, or a front path or driveway of the old ground.
  5. Small pockets (up to four cells) of scan seam next to the old kerb are paved.
- **Front paths and driveways.** `Tools/art_scripts/town/plan_frontage.py` writes `Generated/frontage_plan.bytes` (gzip, 10 KB): the old ground's walkable paving (pavers or concrete, 0.08–0.45 m high, so never a garden wall). A named house's own path and driveway (`SidneyRebuild.Approach`) run on to the pavement across the verge. A house built in the game (`SidHousing.GardenPath`, including NPC houses) does the same through `SidHousing.AcrossVerge`, which finds the verge by its ground (`Surface_5_*`, as the road's is `Surface_1_*`).
- **Parked cars** (`SidneyTownEnvironment.Parking`, the one producer) now measure the kerb on the street surface (ST-2), stand 0.3 m from it (CAR-1), and keep clear of your car's bay outside home. Before, one parked car stood in that bay.
- **Signal poles** stand where the shared `SidneyStreets.SignalPose` puts them. `PlaceSignals` moves the existing poles on the saved scene, and the signals keep their state.
- **Your car** starts at the new kerb (`playerCar` (-121.5, -83.7)). The Beacon Avenue taxi waiting spot was on the cross street's road and is now on the pavement (-101, -11). Both are in `plan_town.py` and `sidney_cozy.json`.

## The saved scene

`SidneyHarbor.EditorTools.SidneyStreetWidth.Install` brings `Sidney.unity` up to date without a full rebuild. It re-runs each producer that depends on the width, in this order:

1. The street surface and verges.
2. The roundabout (part of the street surface since 29 Dec 2026; before that, a separate seam patch).
3. The zebra crossings and signal poles.
4. Your car's bay, then the parked cars.
5. The named houses' front paths and driveways.
6. The street lights (`SidneyStreetLights.Place`).
7. The navmesh.
8. The map.

Every step is idempotent. Run it with `-Graphics`, because the map is rendered. A full `BuildScene` lays the same streets by itself.

- `SidneyStreetWidth.Check`: the whole town. Writes `check.txt`.
- `SidneyStreetWidth.Preview`: the narrowed plan and its cross-sections, without the scene. Writes `preview.txt`.
- `SidneyStreetWidth.Shots -streetShots <name>`: the same cameras before and after (`before/`, `after/`).
- `LocalToolData/street-run.ps1 [-Install] [-Shots] [-Build] -Name X`: runs all of the above, rebuilds the player, and runs the traffic, taxi, car-call and vehicle-spawn audits.

## Results

**Editor checks on the saved scene, whole town** (`check.txt`): **RESULT PASS**.

| Check | Result |
|---|---|
| ST-5: 123 cross-sections (every street, three points, both sides) against the scanned plan | Residential 9.50 m on all 108; Beacon Avenue 12.50 m on all 15. Kerbs 0.25 m. 138 residential pavement bands keep their 2.25 m, and pavement + verge = old pavement + inset |
| ST-5: road mesh in the scene matches the narrowed plan | 0 of 50 sampled quads off |
| LANE: lane centre + half a car + 0.25 m inside the kerb | all pass |
| XW-2: crossing spans the road kerb to kerb, on every junction leg | 0 of 72 bad (72 crossings, 672 stripes) |
| CAR-1: parked cars wholly on the road | 0 of 64 bad (64 bays, the same as before) |
| CAR-1: your car wholly on the road | pass |
| CAR-3: your car's bay clear of parked cars | pass (before, one parked car stood in it) |
| FUR-1: town props on the road or kerb | 0 of 574 |
| FUR-1: signal poles on the pavement | 72 of 72 |
| FUR-6: taxi stand signs, and taxi waiting spots, off the road | 8 of 8, and 8 of 8 |
| Street lights (`SidneyStreetLights.Check`) | FUR-2, XW-4, FUR-5 and FUR-4 pass. LGT-1: 2 of 2,047 samples dark, the same known B22 spot as before |
| `SidTrafficCheck.Run` (routes, lanes fit, dead-end turnarounds on the narrowed plan) | 2,460 routes, 0 failures |
| Idempotent | A second `Install` moved nothing: your car stayed put, and the same 64 bays were used |

Narrowing (cells of 0.25 m): road 582,380 → 525,170; 26,667 verge cells; 27,061 cells of the left-behind strip kept paved (path, driveway or plaza behind).

**Driving audits in the player** (`LocalToolData/street-run.ps1`, isolated saves; "before" is the same audits on the build from before this change):

| Audit | Before | After |
|---|---|---|
| Traffic soak, 240 s (`-sidneyTrafficAudit`) | PASS, 82 of 82 directed streets driven, 0 recoveries | **PASS**, 82 of 82, 0 recoveries |
| Taxi (`-sidneyTaxiAudit`: call, board, full trips, hop out, blocked cab, teleport, call/cancel) | PASS | **PASS** |
| Vehicle spawn (`-sidneyVehicleSpawnAudit`: home parking, street replacement, blocked spots) | PASS | **PASS** |
| Call car (`-sidneyCarCallAudit`: 6 destinations, drive, park, get in and drive) | 106 PASS, 1 FAIL | 106 PASS, 1 FAIL (2 of 3 runs) |

The one call-car FAIL in every run, before and after, is unrelated: "Actions window shows Stretch · 8", a text-encoding check in the UI. In one of the three runs after the change, the car called to the Bandshell swerved as it left the roundabout for its bay on Beacon Avenue (-50, 5). It was stopped by the plaza taxi bench and ended up partly on the kerb, so "it is parked fully on asphalt" failed. The other two runs passed that check. Keep an eye on it.

**Same cameras before and after** (`before/`, `after/`, 1400 × 900, from the saved scene):

- `street-above`, `street-eye`: a narrower residential street. The verge sits between the pavement and the low garden walls, the gate path is paved across it, and the lamps are on the new kerb edge.
- `junction-top`, `junction-above`: square corners, shorter crossings, the signal poles moved in.
- `beacon-eye`, `beacon-junction`: Beacon Avenue 3 m narrower, a wider walk, parked cars on both sides.
- `roundabout`: the narrower approach still joins the ring.
- `frontage-cozy_house_13` (House 2), `frontage-cozy_house_14` (House 3), `frontage-cozy_house_12` (House 1): the driveway and stepping stones reach the moved pavement.
- `home-car`: your car at the new kerb, with its bay clear.

The map (`Resources/sidney_map.png`) is rendered again from the saved scene, so it also shows the buildings and venues added since the last full build.

## The kerb at the roundabout (29 Dec 2026)

**What was wrong.** Where Beacon Avenue runs into the roundabout, about 2.4 m of kerb was missing on each side, north (in front of The Star Theater, around (-36, 6)) and south (-36, -6). The pavement ended in a bare edge and the grass-coloured ground showed under it. These are the only two corners: no other street meets the ring, and the rest of its kerb was whole.

**Why.** `SidneySurface.Roundabout` opened the ring for the avenue in whole 3.75° sectors and drew no kerb along the cut. Before the streets were narrowed, the cut fell close to the avenue's kerb, and a coordinate patch (`SidneyRoundaboutPolish.RepairApproachSeam`) closed the south corner only. Narrowing moved the avenue's kerb in by 1.5 m. The cut moved with it, the patch no longer applied, and a wedge of pavement was left sticking about 1 m into the carriageway.

**The fix, in the producer.** `SidneySurface.Mouths` reads the kerb lines of each street that meets the ring from the narrowed plan. The street's road and kerbs run straight on until they meet the ring road and the ring's kerb, and the mesh and `ClassAt` share that outline. `Narrow` paves the three leftover seam cells at each corner. The coordinate patch, its mesh and its scene object are gone (TOWN_RULES B25).

**Saved scene.** `SidneyStreetWidth.InstallRoundabout` lays only the ring and the surface tiles round it again. `sidney_cozy.json` (nodes, edges, lanes, widths), the lane lines, crossings, cars, lights and navmesh are unchanged.

**Check.** `SidneyStreetWidth.Check` now also looks at the scene's own meshes round the ring every 5 cm:

| | Before | After |
|---|---|---|
| Road edge with no kerb | 100 samples (50 at each corner) | **0 of 2,396** |
| Kerb with no face down to the road | 16 samples | **0 of 2,396** |

The check also compares widths with the plan before narrowing including the streets added since the scan. It used to compare Needle Street (added after the check was last run, on 25 Nov 2026) with the scan, where that street does not exist, and reported 31 false failures.

**Pictures from the built game** (`roundabout/`, taken with `-sidneyRoundaboutShots <dir>`): `theater-front` (the same view as `Theater/01-street-day.png`), `ring-above`, `north-from-road`, `south-from-road`.

## Known limits

- **Beacon Avenue's kerbside furniture didn't move** (TOWN_RULES B24). The lamps, benches, planters, bins, street trees and bunting poles from `sidney_layout.json` now stand about 1.5 m further from the kerb, on a wider walk. None of it is on the road.
- **The last 4 m of Oakville Avenue's east end are still dark** (B22, pre-existing). This is unchanged.
- **Old saves.** A car the player left parked at the old kerb is moved by the game's own placement (`SidVehiclePlacement`) the next time the save loads, the same as for any blocked spot.
- `Docs/TOWN_RULES.md` is an older, diverged copy and was not edited. The root `TOWN_RULES.md` has the new ST-5 rule, the cross-section table (§1), the ownership rows, the CAR-1 note, the §9.2 install step and B24–B25.
