# Sidney Harbour 3D: design and build overview (v0.6 "Cozy")

Sidney Harbour is a cozy third-person life game set in Sidney-by-the-Sea, BC, aimed at women 40+. Core loop: quilting and commissions, decorating the cottage, gardening, fishing, small shop jobs, and friendship with twelve neighbours.

Unity project: `D:\WORK\VIDEOGAMES\SidneyHarbor\SidneyHarbor` — Unity 6000.6, built-in deferred pipeline + PostProcessing v2, legacy uGUI and Input.

## Status (13 Oct 2026)
* **Build:** full Windows build works (`Builds/Windows/SidneyHarbor.exe`, about 600 MB, 0 errors).
* **Automated play-through:** 27 screens, 0 runtime errors, 100–144 fps on an RX 580. Traffic 18 cars, 26 townsfolk, 12 neighbours all on the navmesh (about 15k triangles), 343 interactables.

## v0.6 "Cozy" art direction (what changed)
The target look is Animal Crossing / Party Animals / Peak: soft toy shapes, bright candy palette, warm light — not realistic textures.

| Area | Change |
| --- | --- |
| Lighting | Brighter sun (up to 1.65), soft lilac shadows, trilight ambient, light sky fog. Post: Neutral tonemap, +12 saturation, gentle bloom, coloured AO, light vignette. |
| Materials | `Sidney/Lit` is now a "cozy" shader: texture average colour + a little detail, palette override (`_CozyColor`), lift, saturation, sky fill and warm rim. The palette lives in `SidneyAssets.cs`. |
| Sky / water | Storybook sky with puffy clouds and candy sunsets; turquoise water with crisp foam and sparkles. Night windows glow warm (shops and ~70% of homes). |
| Town | 131 new cozy buildings (12 shop and 10 cottage designs), pocket gardens, 270 props, bunting along Beacon Ave, 585 string-light bulbs, blob trees (cherry, arbutus, oak), flower beds and planters. A far skyline, meadows and 21 fir-covered hills make it read as a bigger town. |
| Life | 18 traffic cars on right-hand lanes with junction reservation and a roundabout lap, two taxis and a delivery van; 26 townsfolk who stroll between shop fronts in daylight and wave; six boats sailing the bay. |
| Driving | Player car parked on Bevan: walk up and press E. Arcade handling, horn (H), stops for people, camera follows. Car position is saved. |
| Getting around | Taxi stands and "Take a taxi to…" in the phone map: a short animated ride card, then you arrive (+6 minutes). |
| Characters | Toy-style humanoids (bigger heads, shorter limbs) on the `Sidney/Toy` toon shader; 12 neighbours, 10 townsfolk, player with 6 sculpted hairstyles (smooth shells with lock grooves; Soft curls is a perm of small round curls; the ponytail has a dark scrunchie and hangs below the nape so it reads from behind). |
| UI | New palette (cream paper, sage, coral, sea, gold), Nunito ExtraBold titles, chunky two-tone buttons, cream title sign. |
| Audio | Seven orchestral-ish pieces (title, morning, afternoon, evening, night, minigame, drive) rendered with the FluidR3 soundfont; footsteps per surface (stone, wood, grass, sand) with four variations and pitch wobble; car engine, horn, door, bump; bird ambience. |
| Camera | Trees near the camera turn shadows-only so you never look through a canopy; conversations use a three-quarter two-shot from the clearer side (the partner's face centred and seen from the front, the player at the frame edge) and the player steps back to 1.2 m if standing closer; the shoulder offset is clamped against walls so the camera can't slip through one. |

## How to build and test
| What | How |
| --- | --- |
| Everything | Unity menu **Sidney Harbor ▸ Build game**, or batchmode `SidneyHarbor.EditorTools.SidneyGameBuilder.BuildAll` (characters → portraits/icons → scene → cozy town → navmesh → map → player). |
| Automated tour | `SidneyHarbor.exe -sidneyShots -force-d3d11` → screenshots and `play-log.txt` in `Reports/Sidney/play/`. |
| Helper | `Tools/sidney_build_helper.cmd` watches `Reports/Sidney/request.txt` (`unity <Method>` or `play <args>`). **Run only one helper window** — two will both take the same request. |
| Art drops | `Reports/Sidney/deploy*.zip` (paths under `Assets/`) are unpacked by `SidneyDeploy` at the start of a build. Code must be committed directly, not zipped, because it has to compile first. |

## Content pipeline (generated outside Unity)
* **Blender 5.2 (bpy) scripts** in `art/` (run with `Toolchainpy-venv\Scripts\python.exe make_x.py -- <out dir> [ids…]`; bpy 5.2.2 needs Python 3.13): `cozylib.py` (mesh builder), `make_nature.py`, `make_vehicles.py`, `make_buildings.py`, `make_characters.py`, `plan_town.py` (lot planner, traffic graph, places → `Resources/sidney_cozy.json`).
* Export conventions: props/buildings face +Y, `axis_forward='-Z', axis_up='Y', bake_space_transform=True`; characters the same without bake. Colour is in the vertex-colour layer "Col" (sRGB); material names map to the shared Unity materials (`sidney_materials.json`) or to toy materials (`Characters/characters.json`).
* Humanoid bones use Unity's exact humanoid names; `SidneyCharacters.FixAvatars` rebuilds stale avatars.
* **Audio** (`audio/`): `compose.py` (music via fluidsynth + loudnorm), `sfx.py`, `amb.py`.
* Don't name a helper script `inspect.py` — it shadows the stdlib and breaks bpy.

## Gameplay code (`Assets/Sidney/Scripts/Game`, namespace `SidneyHarbor.Game`)
| Area | Scripts |
| --- | --- |
| Flow / world | `SidGame`, `SidWorld`, `SidInteractable`, `SidCozyData` |
| Player, camera | `SidPlayer`, `SidCamera`, `SidFoliageFade` |
| Driving, traffic, taxis | `SidVehicle`, `SidTraffic`, `SidTrafficCar`, `SidTravel`, `SidSailing` |
| Neighbours, townsfolk | `SidCast`, `SidNPC`, `SidDialogue`, `SidWalker`, `SidWalkerSpots` |
| Quests, home, garden | `SidQuests`, `SidHome`, `SidFurniture`, `SidGarden` |
| Minigames | `SidQuilt`, `SidFishing`, `SidCafe`, `SidFlowers`, `SidDishes` |
| UI | `SidUI`, `SidHUD`, `SidPhone`, `SidWindows`, `SidMenu`, `SidLooks` |
| Co-op | `SidNet` (LAN UDP, avatar sync, chat, push-to-talk voice) |
| Audio, tour | `SidAudio`, `SidShots` |

**Rule:** every MonoBehaviour lives in a file with the same name, or the built player crashes at launch.

## Known issues / next steps
* KayKit CC0 packs (City Builder, Furniture, Restaurant Bits) are downloaded but not used yet — good source for more shop interiors and props.
* Faces would benefit from blink and lip-sync blendshapes.
* Co-op and voice are LAN-only; an online relay is the next step.
* Ideas: seasons, a Sidney Days festival, more outfits and hairstyles, more shop interiors, a ferry to the islands.
