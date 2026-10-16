## 1. Files examined
- **Runtime:** `Assets/Sidney/Scripts/Game/` SidHome, SidRoom, SidStore, SidDoorMarker, SidInteractable, SidKnock, SidShops, SidExpansionNeighbors, SidPlayer, SidData, SidGame, SidWorld, SidNavMesh, SidFurniture, SidCozyData, SidCamera, SidHUD (parts), SidPhone (map pins), SidNPC (work/home), SidPerf, SidAudio.Tick, SidWindows.Confirm, SidPolishAudit (door checks).
- **Editor:** SidneyGameBuilder, SidneyPolish (Run, Home, Shops, ClosedRoom, Shell, Entrance, Marker, HomeAndCounterMarkers, NewShops, Apartments, SeatHeights), SidneyTownBuilder, SidneyCozyTown (Buildings), SidneyRebuild (Buildings), SidneyMeshyExpansion, SidneyStorefrontPolish, SidneySurface (Load, IsRoad).
- **Data:** `Resources/sidney_layout.json` (POIs, colliders, lots), `sidney_cozy.json`, `sidney_buildings_meta.json`, `Town/Generated/surface_plan.bytes`, `Reports/Sidney/QualityPass/TestSave/sidney_save.json`, `Reports/Sidney/QualityPass/AUDIT.md`, README.
- **Blender:** `Tools/art_scripts/art/plan_town.py`, `make_buildings.py` (residence, door placement).
- **Scene:** `Scenes/Sidney.unity`, searched with grep only.

## 2. How it works now

**Store door, end to end** (built in the editor by `SidneyPolish.Shops` (SidneyPolish.cs:708-748), `NewShops` (1513-1550) and `Apartments` (1732-1819)):
- **Interior room.** `ClosedRoom` (1334-1342) creates a `Room` object with a `SidRoom` component. Its origin is `(above.x, -32 - 7*(roomSlot++ % 4), above.z)`, so floors sit at -32/-39/-46/-53 under the shop. The four walls, floor colliders and ceiling come from `Shell` (842-906). The arrival point is a Spot called `Arrive` at `room.L(doorX, 0.05, hd-3.6)` facing `Yaw(180)`, into the room.
- **Street side.** `Entrance` (1393-1418) builds:
  - an `outside` Spot at `front + f*1.7 + 0.05 up`, facing the street;
  - a Door interactable (`SidKind.Door`) at `front + f*0.55 + 1 up`, radius 2.2, `target = Arrive`, `interior = true`, verb "Go inside" or "Enter the lobby", label = shop name;
  - a doormat, two lanterns and a `SidDoorMarker` badge 3.15 m up.
- **Inside the room.** The exit is `Door(roomRoot, room.L(doorX,1,hd-0.35), "Back out to the street", "Leave", outside, false, 1.8)` (743). A `SidStore` holds `{id, label, kind, outside, keeperSpot, room}` (744-745).
- **Old shopfronts.** A 2.3×2.9×0.45 "Door blocker" collider closes the old open doorway (733).
- **Trigger.** There is no physics trigger. Each frame `SidPlayer.FindTarget` (SidPlayer.cs:321-337) picks the nearest `SidInteractable.All` entry within its radius, with vertical distance counted at ×0.5 and objects behind the player excluded. Pressing E or F calls `SidGame.Interact` (179).
- **Prompt.** `SidHUD` (60-68, 243-247) shows a sage "E" key badge plus `Prompt => verb + " · " + label` (SidInteractable.cs:23). The result reads, for example, "Go inside · Beacon Bakery" and "Leave · Back out to the street".
- **Transition.** `SidGame.GoThrough` (SidGame.cs:205-221) runs: Cutscene mode, stand up, "pop" sound, `Fade(1, 0.3)`, `room.Load()`, `player.Teleport(to.position, to.yaw)`, `SidRoom.Current = room`, `InInterior = door.interior`, camera yaw = target yaw with pitch 22 indoors or 12 outdoors, wait 0.15 s, Play mode, `Fade(0, 0.45)`.
- **Teleport** (SidPlayer.cs:70-82) also clears `InInterior` and calls `SidRoom.LeaveCurrent()`, which unloads the room the player was in.
- **Rooms.** `SidRoom.Start` turns every room off unless it is `Current` (SidRoom.cs:12), so a room's interactables leave `All` while it is off.
- **While inside** (`InInterior` true): rain particles stop (SidWorld.cs:116-127), swimming is off (SidPlayer.cs:148), door markers hide, Buddy waits outside, and `SidPerf` measures sleep distance from the player.

**Current home (the walk-in cottage):**
- It is fixed by POI `home/player_home`: door (-114, 0.7, -94.3), centre (-111.8, 0.15, -100.7), size 10.04×10.64, floor 0.7, yaw 180, so `homeYaw = 0` and the front faces +Z toward Bevan Ave (SidWorld.cs:67-72).
- The geometry is `Home_*` meshes inside a Blender town chunk FBX, kept non-static so the camera can cut it away (SidneyTownBuilder.cs:113-118). Walls and floor are thin collider entries in the layout. The doorway is an open 1.1 m gap at x -114.55..-113.45.
- It is **not** a room below town and has **no Door interactable**. `HomeAndCounterMarkers` (SidneyPolish.cs:1496-1501) only adds a coral marker and a `SidStore{id="home", kind=Home, outside=(-114, 0.7, -92.5)}`.
- "Indoors" is a box test, `InHome` (SidWorld.cs:168-172), read in SidPlayer.cs:108. Pressing H opens Decorate mode only while indoors (SidGame.cs:152).
- "Cottage 16" appears only in the README and the packaging text, left over from an earlier version. No code uses it.

**Furniture:**
- `SidState.home` is a list of `SidPlaced{uid, item, x, y, z, yaw}` in **world** coordinates. It is seeded once from the `home_item` POIs (SidHome.cs:36-53). `Spawn` parents pieces to the SidHome root, adds a bounds BoxCollider and adds functional interactables (bed, sewing table, seats).
- Decorate mode (113-470) does: dollhouse camera, ghost placement on a 0.25 m grid, wall snapping, a green/red footprint quad (Sprites/Default) and a cozy rating.
- Paint is global: every renderer named `Home_*` with materials `M_Interior*` or `M_Floor*` (218-235).

**Save** (SidData.cs):
- `SidState.version = 2`, written with JsonUtility to `<project or exe>/UserData/sidney_save.json`.
- `Load` rejects anything where `version != 2` (142).
- `Save` writes a .tmp file, deletes the save, then moves the .tmp into place (147-157).
- `SaveNow` sets `hasPosition = false` while seated, in a vehicle or `InInterior` (SidGame.cs:128). `Begin` then respawns the player at the mailbox + (0, 0.05, 2.2), yaw 180 (97-104).

**Navmesh:**
- Baked in the editor by `BakeNavMesh` (SidneyGameBuilder.cs:414-437) from physics colliders. Bounds are centre (-100, 12, -20), size 560×44×560, so y runs from -10 to 34 and rooms below town are excluded. Agent radius 0.3, voxel 0.15, tile 128, plus road blockers.
- Loaded at runtime with `NavMesh.AddNavMeshData` (SidNavMesh.cs).
- There is a precedent for adding houses later: Hazel's cottage got a BoxCollider and a carving `NavMeshObstacle` (SidneyMeshyExpansion.cs:379-381).

**Layout conventions:**
- A cozy building's `pos` is the **centre of its front wall**. The footprint runs back along -Z by `d`, and the porch sits in front of the wall (plan_town.py:128-140; collider centre `(0, h/2, -d/2)` in SidneyCozyTown.cs:107).
- Avenues at z = 160/80/0/-80/-160 (Beacon is wider). Streets at x = -305/-235/-165/-95. Residential rows at z ±(92..152) and ±(168..214).
- `lots` (83 entries) are front positions of the old houses and are used as NPC `homeDoor`.

**House models:**
- `Town/Cozy/cozy_cottage_0..9`: width 8-10, depth 8-9, porch 2.91, about 5.4-7.3k triangles.
- `cozy_house_0..11`: width 7.5-13, 1-2.5 storeys.
- Neither kind has `doors` in the metadata. The door's x position depends on the window bays (make_buildings.py:174-182, 331).
- The Meshy `Expansion/Prefabs/cottage.prefab` (Hazel's) is about 68k triangles with no UVs and no interior, so it is not a good player house.

## 3. Defects and root causes
- **D0. Critical environment problem (proven).** All 2,268 Git LFS files are pointer stubs in the working tree, including every FBX and PNG (for example `cozy_cottage_0.fbx` is 131 bytes and `sidney_map.png` is 132 bytes). They date from the 11:02 checkout to `update-2.0`, and `git lfs ls-files` marks them all "-". The real objects are present in `.git/lfs/objects` (checked for 4 samples). Opening Unity now would reimport broken assets. Run `git lfs checkout` before any Unity or Blender run.
- **D1. Save versioning causes data loss (proven).** `Load` requires `version == 2` (SidData.cs:142). Any version bump, or a parse failure, makes `Continue` call `NewGame` (SidGame.cs:82), and the old save is overwritten at the first 90 s autosave. There is no backup, despite the packaging text claiming one. Delete-then-move is not atomic, and `Load` never reads the `.tmp` file.
- **D2. One hard-wired home (proven).** The cottage's centre, size, yaw and floor come from a single POI and are read by many systems:
  - SidHome (camera pivot, placement, paint, `Valid`, wall snapping);
  - SidCamera cut-away;
  - `SidPlayer.Indoors`;
  - `SleepRoutine` and `ResetToHome`, which use fixed POIs;
  - the map pin (SidPhone.cs:97);
  - the quest markers (SidQuests.cs:57-59).
- **D3. Furniture placement checks are too weak (proven).** `SidHome.Valid` (436-452) tests only the piece's centre against `InHome`, and only rejects overlaps with other furniture or the player. Wall colliders are ignored, so pieces can stick through walls. There is no doorway reservation and no 30-piece cap, although the README claims both. A piece can block the 1.1 m doorway.
- **D4. Sleeping uses a fixed bed spot (proven).** `SleepRoutine` teleports the player to the `home_spot bed` POI + 1.6 m (SidGame.cs:234-235) even if the bed has been moved, which can land the player inside other furniture. Because `Teleport` unloads rooms, sleeping in a house built inside a room would wake the player at the cottage.
- **D5. Shop interiors aren't treated as indoors for sound (proven).** SidWorld.cs:238 passes `Indoors`, which is true only inside the cottage, to `SidAudio.Tick`. In shop and lobby rooms the rain and sea ambience play at outdoor volume.
- **D6. Nothing supports houses spawned at runtime (proven):**
  - `SidCamera.FindHome` caches its wall and roof renderers once (82-97, 107/116).
  - Minimap pins are built once when the HUD is created (SidHUD.cs:100).
  - `ApplyPaint` affects every `Home_*` renderer at once.
  - `Begin` creates the HUD (line 88) before any house could be spawned.
- **D7. Room positions depend on build order (proven).** Rooms are placed by a static `roomSlot` counter (SidneyPolish.cs:1337), so anything stored in world space inside a room can drift between rebuilds.
- **D8. Prompt format (proven).** The text is always `verb · label`, so "Enter House" on its own would need an empty-label case.
- **D9. No door data for houses (proven).** The building metadata has no door positions for cottages or houses.
- **D10. Missing hooks (proven):**
  - The class name `SidPlot` is already taken by garden beds (SidData.cs:13).
  - `SidWindows.Confirm` has no cancel callback.
  - `SidKind` (SidWorld.cs:8) and `SidStore.Kind` are serialized as integers, so new values must go at the end.
- **D11 (suspected).** Adding a runtime MeshCollider on kit meshes with Read/Write off probably works only because `bakeCollisionMeshes` is on and the same meshes are already used by MeshColliders in the scene.
- **D12 (suspected).** `SidneyScenePolish.SettleProps` moves props after placement, so positions in the JSON are approximate.

## 4. Verdict per sub-system

| Sub-system | Verdict | Why |
|---|---|---|
| Doors: `SidInteractable` Door + `GoThrough` + `SidRoom` + `SidStore` + `SidDoorMarker` | **Reuse** | Small additions only: empty-label prompt, a safe-spawn check, and a marker material loaded at runtime from `Resources/Fx/M_Marker_Home`. |
| Interior rooms (`ClosedRoom` / `Shell` / `MB`) | **Reuse in the editor only** | Build interior prefabs per house type from them. They depend on `AssetDatabase`, so they can't run in the game. |
| `SidHome` decorating | **Refactor** | The placement logic and UI are good, but it needs a "home context" instead of the `SidWorld.home*` fields. Fix D3 at the same time. |
| `SidWorld` home fields and `InHome` | **Refactor** | Keep them for the cottage and add an "active home" abstraction. |
| `SidSave` / `SidState` | **Refactor** | Needs migration, a backup and validation. |
| Walk-in cottage | **Keep** as the starter home | Quests, garden and mailbox depend on it. Don't convert it. |
| Navmesh | **Reuse** | Baked data plus a carving obstacle per house, following the Hazel precedent. |
| `SidShops` "realestate" | **Reuse** | Harbour Homes Realty (door (-54.66, 1.18, 11.81)) is the natural place to buy a plot. |
| `SidKnock`, `SidExpansionNeighbors` | **Leave as is** | Unrelated. The four neighbours' home positions must stay outside plots. |

## 5. Recommendations for Update 2.0

**Plot data**
- Add `Resources/sidney_plots.json` (versioned), with plot entries `{id, label, center[x,z], size[w,d], yaw, price, types[]}` and house types `{id: "cozy_cottage_3", interior, price, doorX}`.
- Candidate plots, computed offline from the layout, cozy buildings, meta, colliders and surface plan (none overlap roads, buildings, NPC lots, Hazel's cottage, the car or the cottage). "Yaw" is the direction the front faces. Each still needs designer approval and an in-game check:

| Plot | Centre (x, z) | Size w×d (m) | Yaw | Front edge | Faces | Clear first | Notes |
|---|---|---|---|---|---|---|---|
| P1 | (-151, -116) | 11×12.5 | 270 | (-157.2, -116) | Second St | picnic table at (-148.6, -115.4) | 41 m from the cottage, across the street from Hazel's |
| P2 | (-81, -129) | 9.5×11.5 | 270 | (-86.8, -129) | First St | picnic table at (-77.2, -125.5) | |
| P3 | (-57, -146) | 13×14 | 180 | (-57, -152.2) | Oakville Ave | nothing | |
| P4 | (-56, -175) | 11×12.5 | 0 | (-56, -168.8) | Oakville Ave | planter at (-52.7, -173.1) | |
| P5 | (-151, -192) | 11×12.5 | 270 | (-157.2, -192) | Second St | nothing | |
| P6 | (-109, -193) | 9.5×11.5 | 90 | (-102.8, -193) | First St | shrub at (-111.4, -190.8) | only 1.25 m gap to its neighbour |
| P7 | (-55, -97) | 9.5×11.5 | 0 | (-55, -91.25) | Bevan Ave | nothing | 3.5 m set back from the road |

- Ground there is about y 0.15.
- Place the house front wall at front edge − (porch + about 1 m), oriented to the plot yaw. Widths of 8-10 m fit 11 m plots; P2, P6 and P7 need 8-9 m wide cottages.

**Editor (`Editor/SidneyHousing.cs`, menu "Install housing")**
- Make it an idempotent step like `MeshyExpansion.Install`: open the saved scene, replace a "Housing" root, and run in the pipeline as SceneOnly → MeshyExpansion.Install → Housing.Install → PlayerOnly. Don't rebuild the town, don't rebake the navmesh, and don't call `SidneyCharacters` (the heroes stay untouched).
- Check each plot with `Physics.OverlapBox` (ignoring Ground, Surface and Land), `SidneySurface.IsRoad` and the NPC home positions. Remove soft props inside plots and write a report plus SidneyInspect screenshots.
- Make `ClosedRoom` and `Shell` internal and use them to build interior prefabs per house type. Name the wall and ceiling renderers for a per-house cut-away, add a floor collider, an `Arrive` spot and an exit Door to a spot outside.
- Recover the door x for each residence with a metadata-only Blender pass (the same fix as audit G4), or measure it.
- Assign the kit FBX house prefabs and the interior prefabs to the `SidHousing` component.

**Runtime**
- **`SidHousing` (on the Sidney Game root).**
  - Show plot highlights only within about 40 m. Each highlight is a mesh of 0.5 m cells, ray-cast down onto the ground filter, raised about 3 cm, with a pulsing edge band via a MaterialPropertyBlock. Use a material in Resources (Sprites/Default is always included in builds; a new shader must be referenced from Resources).
  - Append `SidKind.Plot` to the enum. Handle it in `SidGame.Interact` with the prompt "Choose plot · <label>".
  - The preview is a ghost copy of the house prefab with no colliders and a transparent material. It uses Window mode plus `Confirm` with a new cancel callback.
  - On confirm: spend the coins, spawn the house with a scale-up and sparkle animation (like `SidHome.Boing`), then add the BoxCollider, kit MeshColliders and a `NavMeshObstacle` (box, carving, `carveOnlyStationary`).
  - Build the entrance from the existing pieces: a Door "Enter House" pointing at the interior `Arrive` with `interior = true`, a `SidStore` of kind Home, a marker and a minimap pin (make `StorePin` public).
  - Put interiors under the plot at y about -46. They must stay above -60, the fall reset (SidPlayer.cs:151), and below -10, the navmesh bounds.
  - Check both spawn spots with `Physics.CheckCapsule` and search a small ring for a free spot if blocked.
- **Context-based home.** Replace the `SidWorld.home*` uses in SidHome (lines 119, 252, 346-348, 361, 419-433, 441, 466) with a context that holds centre, size, yaw, floor, item list, paint and parent. Parent furniture to the interior room so it switches off with it.
- **Other changes:**
  - `SidPlayer.Indoors`: also true inside your own house.
  - SidWorld.cs:238: use `Indoors || InInterior` (fixes D5).
  - H key: also allowed inside your own house.
  - `SleepRoutine`: take the bed that was used and stay in that room.
  - `ResetToHome` and `Begin`: spawn at the active home's outside spot.
  - `SidCamera`: add a `SetHome(...)` method so the cut-away can be re-pointed.
  - `Prompt`: omit " · " when the label is empty.
  - `Begin`: despawn and respawn houses on every start, so QuitToMenu → New Game doesn't keep the old house.
- **Save format.**
  - `version = 3`.
  - `List<SidHouseSave> houses`, each `{plotId, type, interior, x, y, z, yaw, List<SidPlaced> items (stored relative to the interior), wallTint, floorTint, claimedDay, primary}`.
  - `string activeHome`.
  - **Load:** accept versions 2-3 and migrate 2 → 3 (no houses), using `File.Replace` with a `.bak`. Never start a new game automatically after a failed load; try the backup first.
  - **Validation:**
    - unknown plot → refund;
    - unknown type → default type;
    - position or rotation off by more than 0.5 m → recompute from the plot;
    - unknown or out-of-bounds items → back to inventory;
    - duplicate plots or NaN values → drop.

**Pitfalls**
- The scene is generated, so never hand-edit `Sidney.unity`.
- Memory is limited: reuse kit meshes, keep interiors inactive until entered, and avoid rebaking the navmesh.
- The E key also turns the view in Decorate mode, so keep plot selection out of that mode.
- Any furniture in rooms must be stored in room-relative coordinates (D7).

## 6. Open questions and Play Mode checks
1. Does the working tree restore cleanly with `git lfs checkout`? Was Unity opened after 11:02, which could have polluted the Library cache?
2. Actual prop and ground positions at P1-P7 after SettleProps; the slope at each plot; the true door x for each kit cottage.
3. Do runtime MeshColliders on kit meshes work in a player build? What does carving cost, and do NPCs re-route around new houses smoothly?
4. Do interiors below the town get sunlight leaking in? Which camera behaviour suits a small interior: cut-away or the shop follow camera?
5. Design decisions:
   - Does the plot house replace the cottage as the sleep and respawn point?
   - Should quest markers that point at cottage spots move with it?
   - What are the prices?
   - Can a player own more than one house?
6. Does JsonUtility keep field initializers for lists missing from older saves? Check this with a real v2 save.