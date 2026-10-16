# Sidney Harbour 3D — what's left (13 Oct 2026, v0.6 "Cozy" pass)

## Project setup
- Unity project: `D:\WORK\VIDEOGAMES\SidneyHarbor\SidneyHarbor` (Unity 6000.6, built-in pipeline, PostProcessing v2, legacy uGUI and Input).
- Builds go through `Tools\sidney_build_helper.cmd`, which watches `Reports\Sidney\request.txt`. Keep only one helper window open.
  - Full build: `unity SidneyHarbor.EditorTools.SidneyGameBuilder.BuildAll` → result in `Reports\Sidney\game-build.txt`.
  - Test run with screenshots: `play -sidneyShots -force-d3d11` → `Reports\Sidney\play\` (27 screenshots + `play-log.txt`).
- Art drops: zips at `Reports\Sidney\deploy*.zip` (paths under `Assets/`) are unpacked at the start of a build. Code changes go straight into `Assets` (they must compile before the build runs).
- Every MonoBehaviour must be in its own file with the same name.

## 1. Check the last fixes (built with 0 errors, not yet tested)
- [x] Conversation camera: was still broken (camera beside the player, Nora seen side-on and hidden by the player's head). Now a three-quarter two-shot from the clearer side (`SidCamera.Cam2Shot/Clear`), and `SidDialogue.Begin` steps the player back to 1.2 m. Verified in `05-dialogue.png`.
- [x] Portrait lighting: OK, no longer washed out.
- [x] Ground check for cars: OK, cars stay on the road in `04h-driving.png`.
- [x] All 27 screenshots reviewed. Also fixed: after leaving the car every hairstyle mesh showed at once (`SidPlayer.ExitVehicle` now re-applies `SidLooks`); camera slipping through a wall beside the player (shoulder offset clamped in `SidCamera`). Not fixed: 19/20 test framings (camera ignores cars on layer 2; it can sit in a shop facade when the player is inside a shop).

## 2. Update the project doc
- [ ] Replace `claude/sidney-harbour-3d-overview.md` in the Claude project with the v0.6 draft: `Tools\art_scripts\overview_v0.6_draft.md`. Draft updated 13 Oct; Claude can't edit Project files, so upload it by hand.

## 3. Smaller polish noticed
- [x] Ponytail: the tail swings out and hangs below the nape, with a chunky dark scrunchie. (Most of the oddness was the hairstyle-after-driving bug above.)
- [x] "Soft curls": now a perm of small round curls. Re-exported player, rosa, bea, priya, folk_7 and folk_8.
- [x] Arbutus bark: palette × vertex colour was making brick red; now a pale palette colour + `_Sat` .55 gives cinnamon brown. Checked in `16-park-evening.png`.
- [x] Camera under canopies: checked 02/17; the crown only frames the top of the shot, so left as is.
- [ ] Tree fade (`SidFoliageFade.cs`) only catches materials whose names contain "Leaf" or use the Sidney/Foliage shader. (The cozy trees use `M_LeafBlob`, so they are covered; only matters for new foliage materials.)

## 4. Next steps (bigger)
- [ ] Use the free KayKit CC0 packs (City Builder, Furniture, Restaurant Bits) for shop interiors and props.
- [ ] Blinking and lip-sync on faces.
- [ ] Online co-op relay (now LAN only, untested between two PCs).
- [ ] Content: seasons, a Sidney Days festival, more outfits and hairstyles, a ferry.

## Art and audio generator scripts (`Tools\art_scripts\`)
These were written in a Claude cloud workspace; paths inside them still point to `/home/claude/...` (change them before running).
- `art/` — Blender 5.2 Python (`pip install bpy==5.2.2`):
  - Run with `D:\WORK\VIDEOGAMES\SidneyHarbor\Toolchainpy-venv\Scripts\python.exe <script> -- <out dir> [ids…]` (Python 3.13 + bpy 5.2.2, set up 13 Oct). `make_characters.py` paths are fixed; the others still default to `/home/claude`, so always pass the out dir.
  - `cozylib.py` mesh builder; `make_nature.py` trees/shrubs/flowers; `make_vehicles.py` cars, taxi, van, taxi stand; `make_buildings.py` shops/cottages/far buildings; `make_characters.py` toy characters + player hairstyles; `plan_town.py` town layout, traffic graph, places → `Assets/Sidney/Resources/sidney_cozy.json`.
  - `prev_*.py` / `render_lib.py` render preview PNGs; `fbxinfo.py` prints an FBX's contents. Never name a script `inspect.py` (it breaks bpy).
  - Export rules: props/buildings face +Y, `axis_forward='-Z', axis_up='Y', bake_space_transform=True`, `FBX_SCALE_UNITS`, `colors_type='SRGB'`; characters the same without bake. Colour is in the vertex-colour layer "Col".
  - Outputs go in `export/Assets/Sidney/...`; zip that `Assets` folder as `Reports\Sidney\deploy_<name>.zip` and run a full build.
- `audio/` — `compose.py` (music; needs fluidsynth, the FluidR3_GM soundfont, `mido`, ffmpeg), `sfx.py` (footsteps and car sounds; numpy + ffmpeg), `amb.py` (birds).
