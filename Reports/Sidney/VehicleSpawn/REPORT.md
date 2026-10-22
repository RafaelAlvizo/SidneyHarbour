# Vehicle placement

Player cars now require an owned house. Starting a new life or loading a save without a house hides the car, cancels pending placement, clears saved availability, and hides map markers. Claiming a house automatically parks the car on asphalt near that property. Startup, reload and daily parking resolve the actual owned plot instead of the legacy fixed Bevan Avenue position. The search anchors to the closest street point on the property's side, with a 20 m search limit around that anchor. Outlying plots without a street immediately in front use the nearest available street. If nearby bays are full, retries retain the same distance limit; they cannot send the car across town. Ambient vehicles and taxis remain independent of house ownership.

The player car previously teleported to a fixed parking position without checking occupancy. Ground-following rays could then accept the roof of a scenery car as ground. Traffic admission also omitted Ignore Raycast vehicle bodies and used a fixed clearance box. Traffic body measurements used rotated world bounds, producing incorrect local dimensions.

`SidVehiclePlacement` now provides the default policy for authored parking, player staging/parking, ambient traffic, and taxis. It measures local geometry and collider bounds, applies scale and yaw, checks support beneath the center and corners, rejects solid obstacles on all non-water layers, and checks registered vehicle footprints independently of collider state. Known multiplayer visitor positions reserve space before their avatar is created. Spawns also avoid players and pedestrians.

Ground-following accepts terrain and the project's authored ground/paving surfaces, never another vehicle or an arbitrary prop roof. Player parking searches nearby validated positions. Parking also reserves the moving lanes and roundabout using the traffic graph, lane widths and measured prefab dimensions: an empty route is not a parking bay. When no safe parking position is available, the vehicle remains inactive and retries; traffic/taxi admission returns failure to its existing caller rather than forcing an overlapping spawn. Reservations use current transforms and are registered synchronously, so consecutive calls before a physics step cannot claim the same location. Static registries reset at application startup.

Street admission additionally requires asphalt beneath the entire measured footprint, including a small edge margin. It checks the highest support surface, rejecting pavement/kerb even where an asphalt collider exists underneath. The search samples both length and width of curbside bays, so a narrow street's discretized edge does not cause a fallback onto the sidewalk. The title-screen display set explicitly retains its existing presentation-ground behavior; gameplay parking and traffic use the street requirement by default.

Spawn clearance is larger than movement clearance. Existing traffic may pass through smaller positive gaps while the movement guard continues to reject vehicle overlap. Controls, routes, density limits, taxi interaction, save format, housing, menus, and the general non-vehicle ground helper retain their existing behavior.

## Verification

Unity version: **6000.6.4f1**. Build and live checks use isolated saves; the installed player's save/settings hashes are checked before and after deployment.

The opt-in `SidVehicleSpawnAudit` runs with `-sidneyVehicleSpawnAudit <report-folder> -sidneySaveDir <isolated-save-folder>`. It checks the reported roof-stacking reproduction, same-frame arrivals, rotated/scaled/differently sized vehicles, disabled layer-2 bodies, missing ground, invalid numeric variables, occupied-space deferral and retry, visitor admission, all traffic/taxi variants, repeated parking, driving/steering/exit, save/reload, and a second new player. Running a second process against the same isolated save checks restart behavior. It also verifies that the 64 active authored parked cars remain available, moving lanes remain clear, and the 41 intentionally hidden cars remain hidden.

The existing `SidTrafficAudit`, run with `-sidneyTrafficAudit -sidneyTrafficSeconds 60 -sidneySaveDir <another-isolated-save-folder>`, checks obstacle stopping/resumption, normal traffic progress, overlaps, scenery penetration, road corridors, junction ownership, and a complete taxi pickup/ride/drop-off. Join admission is tested through the actual peer table without opening network sockets; this is not a multi-computer network test.

The sidewalk regression also checks pavement laid over road, a vehicle with its center on road but one edge over pavement, and the previously accepted sidewalk fallback position. Every active authored parked vehicle and each player parking/reload scenario must now pass the full-footprint asphalt check. A manually rendered review capture shows [home parking on the street](home-street.png).

Final results (2026-10-22):

- Unity build succeeded with zero errors.
- [Fresh session](spawn-fresh.txt) and [separate process restart](spawn-restart.txt): PASS, zero failures/errors.
- Ownership checks cover no-house startup, automatic availability after claiming, a distant house, save/reload, and a new life removing the previous house's car. Parking remains on asphalt near the selected property's closest street.
- [Traffic/taxi regression](traffic.txt): PASS, zero failures/errors. All 18 ambient cars progressed through 60 simulated seconds; 4,158 sampled bodies had zero static penetrations. The taxi completed pickup and a 215 m ride/drop-off without teleport or recovery.
- All 64 active authored parked cars remain available on asphalt. All 41 originally hidden scenery cars remain hidden.
- The installed build matches all 160 staged files by SHA256. The existing save, backup save and settings files remain byte-for-byte unchanged.

Detailed local build logs and installed-file/save integrity checks for house-dependent parking are recorded in `LocalToolData/HomeCarFix` on the test machine.
