# Town overhaul — October 19, 2026

Work stays on the existing `update-2.0` branch. No branch was created, no merge was made, and existing work was preserved. The initial checkout was clean. The rollback copy is at `D:\WORK\VIDEOGAMES\SidneyHarbor\Backups\town-overhaul-2026-10-19`; it includes the original scene, editor/runtime scripts, and starting commit hash.

Open `Play.cmd` at the project root to play the rebuilt Windows version. The older release ZIP was not repackaged.

## Visual evidence

[Open the six-view comparison](comparison.html). The original `before` screenshots were captured from a baseline build before the behavior and environment passes. Both sets use identical camera positions, look targets, 55-degree field of view, 1600 × 900 resolution, sunny 13:00 lighting, and random seed 1979. Traffic, residents, and animated water are not pixel deterministic. After views show the neighborhood after choosing a home.

| View | Position | Look target |
| --- | --- | --- |
| Beacon Avenue | -150, 3.2, 9.5 | -110, 2, 9.5 |
| South residential | -158, 13, -72 | -130, 1, -103 |
| North residential | -285, 15, 79 | -260, 1, 112 |
| Marina | -10, 8, 147 | 45, -1, 178 |
| Shoreline | -26, 7, -50 | 12, -1, -99 |
| Shell park | 8, 4.5, 48 | -4, 2, 30 |

Camera manifests live in [before](before/cameras.json) and [after](after/cameras.json). The comparison generator rejects mismatched cameras, light settings, seed, or image dimensions. Separate housing captures in `housing/` show an empty plot and three confirmed home locations.

## Audit and causes

The town combines imported, merged terrain/detail meshes with editor-generated buildings, street furniture, colliders, and runtime gameplay. Rebuilding the whole town would have discarded established detail. The implementation therefore updates the saved scene through repeatable editor passes, repairs the relevant producers, and reuses existing art assets.

| Finding | Actual cause | Correction |
| --- | --- | --- |
| Only a small set of lawns could become homes | Ordinary residential models were outside the plot registry | Discover and validate authored residential footprints, register fitting plots, and retain constrained homes as deferred scenery |
| Fresh adventures began with static neighbors | Housing ownership controlled only the player's generated house | Add an opt-in solo neighborhood state and deterministic saved resident assignments |
| Tall residential fences | Wood boundary geometry was merged into terrain chunks | Extract only residential boundary triangles, lower and recolor them, rebuild matching collision, and preserve existing front pickets |
| A tree obstructed a home's straight entry path | The narrow gate ray missed a nearby trunk that reduced usable player clearance | Relocate that one tree within its lawn and validate the approach using the player's full capsule width |
| Converted player properties displayed two mailboxes | The housing spawner always added a post despite the authored gate mailbox remaining | Reuse that property's authored mailbox for the player's interaction; add a new post only when the plot has none |
| Crowded parked cars | Repeated placement was denser than usable curb space | Validate sparse bays against roads, junctions, existing solids, and other cars |
| Inappropriate crossing strips | Crossings were generated at road ends and projected onto arbitrary geometry | Limit to actual multi-leg intersections and surface-only ground support |
| Marina walking problems | Visible dock faces lacked matching collision; approach collision was tilted on the wrong axis; two fingers met the breakwater | Extract collision from actual deck faces, replace the bad ramp box, shorten only the affected boards |
| Boats past pier ends | Mooring positions did not account for full model dimensions and available fingers | Fit real render bounds to wet berths and relocate beyond-pier boats into available berths |
| Yellow shoreline remained after sand changes | The visible upper strip used paving, while sand occupied a different terrain section; an initial margin missed the near-camera reach | Add a grounded grey-shingle shore margin and sloped wet/dry transition, preserving the main promenade and six-metre paved pier access |
| Marina traffic stopped permanently | Taxi bench and detached collider occupied a driving/turning corridor | Move the stand to adjacent pavement and parent collision to the visual stand; fix the producer |
| Junction queues deadlocked | A follower could reserve a junction while blocked by its leader; earlier traffic also bypassed reservations at lights | Require a clear path to the stop line, exclusive admission at all junctions, exit space, and tail-clear release |
| Cars could intersect scenery or spawn into traffic | Obstacle checks omitted static solids and spawn footprints | Use physical sweeps with a hard travel cap, measured vehicle extents, and occupancy-checked lane spawns |
| Cars reached curbs or an apartment at road ends | Seven traffic endpoints did not leave enough paved space for the full turning vehicle | Move only the graph endpoints inside the existing road footprint, preserve stable IDs, and update the planning producer |

## District changes and design rules

- **Beacon Avenue:** preserve its current commercial layout, facades, and architecture. All 52 tracked building transforms match the baseline exactly. Changes are limited to crossings, parking, and collision/traffic correctness.
- **Residential streets:** retain authored house variety and street orientation. Use low white boundaries, retain existing front pickets, keep gates clear, and avoid adding a second fence through gardens. Only the five originally vacant P plots need newly generated fencing. Four confirmed tree trunks move 1.4 metres into their lawns to clear pickets; one additional pink tree moves aside within its lawn to clear a home's straight entrance. House types must fit the validated lot footprint. Existing named residences and the original cottage/workshop remain available.
- **Marina:** retain the main dock arrangement and waterline. Fit 28 boats to nonoverlapping berths; maintain a continuous walkable ramp and deck; keep piles vertical and finger ends clear of the breakwater. The marina taxi stop sits on pavement outside the vehicle corridor.
- **Waterfront:** reuse stylized gravel, rocks, and driftwood with grey dry/wet shingle and a muted blue-green water palette. Keep the promenade continuous; reserve rocks and shore dressing for the seaward margin. This is a stylized coastal interpretation, not a surveyed recreation.
- **Shell park:** preserve the shell and its setting. A continuous path ribbon removes rectangular joins; seven benches face the shell or sea; an obstructing planter is moved clear. No blanket increase in decorative clutter.
- **Town-wide placement:** crossing strips belong at actual junction legs; parking stays clear of junctions; seating faces a destination; props require valid ground and clearance. Intentional architectural trim and planted beds are retained. Validation distinguishes structural wall overlaps from intentional detailing.

The coastal direction follows the Town of Sidney's [Beacon Wharf study and Glass Beach habitat survey](https://www.sidney.ca/wp-content/uploads/Beacon-Wharf-Surveys-and-Feasibility-Study-2019.pdf), which describes gravel, cobble, and boulder shore zones. The town's [flood and coastal assessment](https://www.sidney.ca/wp-content/uploads/Report_Enhanced-Flood-Inundation-Modelling-and-Mapping.pdf) and [Downtown Waterfront Vision](https://www.sidney.ca/wp-content/uploads/Downtown-Waterfront-Vision-final-report.pdf) informed the restrained shoreline materials and accessible waterfront seating.

## Housing behavior and persistence

There are **141 validated selectable plots**: five original vacant plots and 136 converted authored properties. Nine constrained ordinary homes are hidden before selection and restored afterward at their existing positions; their footprints are not advertised as selectable. Buildings in Beacon's commercial district and named story locations are excluded.

New single-player saves opt into `neighborhoodVersion = 1`. All managed ordinary houses begin hidden, while roads, grass, paths, and boundaries remain. Green plot feedback, E interaction, and map pins identify available lots. The existing selector previews a fitting cottage and supports cancel. Each plot's cheapest fitting house is covered by the welcome deed, so a new player can actually choose every valid plot.

Confirmation fixes the chosen home for that adventure, connects its mailbox and interior, and populates all other plots. A matching authored gate mailbox is reused; plots without one receive a new post. Existing authored models are restored for neighbors; other vacant lots choose house types deterministically. Plot/type/owner assignments, active home, and furniture are stored in the existing save. Loading restores those assignments without reselection or duplicate houses. Walking NPCs and parked player vehicles inside newly occupied footprints are moved clear before population.

Older saves lack the opt-in field and retain their established homes, inventory, furniture, and original moving behavior. Fresh multiplayer behavior remains on the existing flow; this milestone targets solo play.

## Traffic behavior

The road graph retains its 41 edges / 82 directed edges and stable node IDs. The marina endpoint moves from x=-40 to -55, the southeast endpoint from x=-40 to -48, and five western endpoints from x=-372 to -370. These corrections keep turns inside existing pavement without moving apartments or rebuilding roads. Ambient traffic is capped at 18 cars and also limited by usable road length. Cars spawn on lane positions only when their surrounding space is clear. Real model dimensions drive spacing; static-solid sweeps and hard movement limits prevent overshooting a blocking object.

Junctions use eligible-arrival queues, including at signals. A blocked following car cannot reserve ahead of its leader. Admission requires a reachable stop line, a permissive signal, and room in the exit lane. Ownership lasts until the tail clears the junction; it is not stolen after a timer. Invisible off-duty pedestrians and hidden ambient walkers no longer obstruct traffic. Taxi stopping points are kept farther from junctions, and a normal signal wait no longer triggers early rescue.

A last-resort ambient recovery is retained only for an unseen, distant car with no progress for 120 seconds; taxis are excluded. It reduces density instead of forcing a new spawn into a blocked lane. Normal-flow acceptance requires zero such recoveries.

## Validation results

| Check | Result and evidence |
| --- | --- |
| Beacon preservation | PASS: 52 building transforms identical — [comparison](beacon-preservation.txt) |
| Parking and boats | PASS: 64 validated parked cars, zero junction intrusions; 28 marina boats, zero overlapping bounds or boats beyond finger ends — [environment checks](environment.txt) |
| Walking surfaces | PASS: 1,042 ground rays across marina approach/decks/fingers and shell path, zero unsupported samples, maximum height step 0.039 m — [environment checks](environment.txt) |
| Corrected home entrance | PASS: 45 player-width capsule samples across the 0.9 m street-to-lawn corridor, zero non-steppable obstructions after moving the pink tree — [environment checks](environment.txt) |
| Structural spacing | PASS: 249 primary wall boxes, including dormant houses, no structural overlap over 0.12 m; separate whole-scene check found no building overlap over 0.05 m |
| Scene and prefabs | PASS: 18,873 scene objects, 9,553 renderers, 89 prefabs, 165 rooms; no missing scripts/meshes/materials, unsupported shaders, or invalid colliders — [scene validation](../QualityPass/validation.txt) |
| Mesh integrity | PASS: 128 town/kit/cottage meshes checked; no coincident duplicate faces. Existing open architectural sheets retain their back faces |
| Navigation and fences | PASS: bake completed with ordinary homes hidden; converted properties retain authored boundaries without duplicate generated garden fences (136 removed during the initial cleanup) — [navigation log](navigation-build.log) |
| Road graph and reservations | PASS: 2,460 origin/destination routes plus red-light, blocked-follower, ownership, and release regressions — [graph checks](traffic/graph-checks.txt) |
| Road-end turn clearance | PASS: all 10 turnarounds, 708 full-body samples, zero unpaved footprint corners or solid contacts — [graph checks](traffic/graph-checks.txt) |
| Authored road surfaces | PASS: 1,612 samples covering both directions of all 41 edges, excluding junction ends — [surface check](traffic/surface-plan-check.txt) |
| Windows player | PASS: Unity 6000.6.4f1, Windows build succeeded, 1,158 MB, zero build errors — [build result](../player-build.txt) |
| Fixed visual baseline | PASS: all six before/after pairs match camera/FOV, resolution, seed, time, and weather — [camera verification](camera-comparison.json), [comparison gallery](comparison.html) |
| Housing acceptance | PASS: three fresh adventures on P1, R_-20000_9363, and R_-13300_21060; every valid plot empty and affordable; actual preview/cancel/confirm; 140 resident assignments plus player home; parked-car/NPC evacuation; player-width gate access; authored mailbox reuse without duplicate posts, including reload; interiors; deterministic reload and legacy inventory/moving — [housing checks](housing/checks.txt) |
| Extended traffic simulation | PASS: 600 simulated seconds at 3× speed, all 82 directed edges visited, 18 cars retained, zero vehicle overlaps, static contacts, invalid routes, off-road samples, or recovery despawns. Each car travelled 2,577–3,342 m; longest stationary interval during the soak was 24.1 s. Static checks sampled 42,642 car bodies — [traffic checks](traffic/checks.txt) |
| Taxi pickup and ride | PASS: the same dispatched taxi reached pickup, accepted boarding, and completed a 215 m trip to the marina without rescue, teleport, collision, or traffic recovery — [traffic checks](traffic/checks.txt) |
| Gameplay regression | PASS: 125 assertions, zero failures or runtime errors. Includes home entry/exit, decorating and reload, weather, NPC feet, wardrobe rig animation, shop entry/exit, conversation, and pause — [regression checks](../Update2Audit/checks.txt) |
| NPC motion measurement | PASS: 3.1% distance-weighted planted-foot slip over 33.28 m from four walkers, below the unchanged 8% aggregate limit; adequate sample coverage and ground contact also pass — [regression checks](../Update2Audit/checks.txt) |
| Camera visibility | PASS: 42 buildings and 794 camera samples, with 214 invalid samples skipped; no hidden building parts, camera penetration, or emergency camera correction — [regression checks](../Update2Audit/checks.txt) |
| Performance spot check | 16.7 ms/frame over 180 capped street frames on this machine. This is a short single-view observation, not a hardware benchmark — [regression checks](../Update2Audit/checks.txt) |

Acceptance covers the after screenshots, housing, 600-second traffic/taxi, and gameplay regression. Each stage used a separate test-save directory; normal player saves were not used. The delivered build passed the housing/interaction and gameplay regression checks after the final mailbox correction, and its six screenshots were recaptured. Traffic behavior and road geometry remain unchanged from the extended soak. All final result files report PASS.

Earlier findings are retained in [first smoke failures](traffic/first-smoke-failures.txt), [second smoke findings](traffic/second-smoke-findings.txt), and [initial regression findings](regression/first-findings.txt). These record the bench obstruction, road-end contacts, and invalid test fixtures before correction. The obstruction and duplicate-spawn fixtures now use a safe straight-road probe rather than a moving car's clamped junction projection. The runner normalizes single-item PowerShell flag arrays. Arrival-clearance checks exclude only the player's own collider; wearable rig checks isolate controller input and pose evaluation from normal player updates and hidden-window culling. No unconditional passing assertion remains.

The final entrance review replaced a narrow ray with full player-width capsule checks. Its [first editor findings](entry-clearance-first-findings.txt) also detected concrete paving steps only 0.14–0.17 m above adjacent ground. Mesh inspection confirmed these are below the existing controller's 0.35 m step capability. The corrected check measures the non-steppable body clearance while retaining merged-ground fence collisions; it does not ignore the ground meshes wholesale.

A [repeat NPC-motion measurement](regression/stride-sample-findings.txt) exposed an averaging error: a 65-frame walker received the same weight as walkers sampled for over 1,000 frames, although the assertion described a percentage of distance. The audit now weights slip ratios by actual measured distance, retains the original 8% aggregate limit, rejects insufficient samples, and preserves individual measurements. This changes reporting, not NPC animation behavior; individual characters can still exhibit more slip than the aggregate.

## Important files

| Area | Files |
| --- | --- |
| Saved world | `Assets/Sidney/Scenes/Sidney.unity`, `SidneyNavMesh.asset` |
| Repeatable environment pass | `Assets/Sidney/Editor/SidneyTownEnvironment.cs`, `SidneyTownOverhaul.cs` |
| Placement producers | `Assets/Sidney/Editor/SidneyStreets.cs`, `SidneyPolish.cs`, `SidneyHousing.cs` |
| Housing runtime | `Assets/Sidney/Scripts/Game/SidHousing.cs`, `SidHousePlot.cs`, `SidHousingClaim.cs`, `SidData.cs` |
| Housing guidance | `SidGame.cs`, `SidQuests.cs`, `SidPhone.cs` |
| Traffic and taxis | `SidTraffic.cs`, `SidTrafficCar.cs`, `SidTaxi.cs` |
| Road-end source data | `Assets/Sidney/Resources/sidney_cozy.json`, `Tools/art_scripts/art/plan_town.py` |
| Generated assets | `Assets/Sidney/Town/Generated/Environment/`, `Housing/`, `HousingGates/`, `Crosswalks.asset` |
| Acceptance tools | `SidTownBaseline.cs`, `SidNeighborhoodAudit.cs`, `SidTrafficAudit.cs`, `SidUpdate2Audit.cs`, editor `SidTrafficCheck.cs` |
| Motion diagnostics | `SidNpcMotor.cs` exposes measured walking distance for the audit; animation behavior is unchanged |
| Build and evidence | `Tools/build_town_overhaul.ps1`, `Tools/test_town_overhaul.ps1`, `Tools/render_town_comparison.py` |

## Reproducing checks

Run from the Unity project root. These commands use the existing local Unity installation and isolated test save directories.

```powershell
powershell -NoProfile -File Tools/build_town_overhaul.ps1 -Step finalize
powershell -NoProfile -File Tools/test_town_overhaul.ps1 -Stage acceptance -TrafficSeconds 600
python Tools/render_town_comparison.py
```

Keep the original `before/` captures; do not overwrite them with a modified build. `finalize` reapplies targeted environment corrections, cleans generated duplicate garden fences, bakes navigation with initially vacant lots accessible, validates routes/scene, and builds the player. The housing installer is separate because it rebuilds the plot registry and interiors. `acceptance` runs the after captures, housing tour, traffic soak/taxi trip, and gameplay regression sequentially; individual `-Stage after`, `housing`, `traffic`, or `regression` selections are also available.

## Scope and remaining verification

Automated spatial checks and representative captures cannot prove that every decorative triangle is perfect. Distant hillside silhouettes and far-shore scenery retain their existing simplified geometry. The grey shingle margin follows the existing promenade's straight geometry; a fully organic shoreline reconstruction was not undertaken. Hardware profiling across machines, multi-hour sessions, all legacy save variants, and multiplayer are outside the completed acceptance scope. Unity API deprecation and future mesh-collision preprocessing warnings are recorded in build logs. No external packages or new art dependencies were introduced. The low-memory build reuses shared meshes instead of allocating large static combined copies; no cross-hardware frame-rate improvement is claimed.
