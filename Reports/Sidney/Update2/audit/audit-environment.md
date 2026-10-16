# Environment and building geometry audit: Sidney Harbor (update-2.0)

**Bottom line:**
- The main reason buildings go see-through is a runtime script, not the shaders. `SidFoliageFade` treats every storybook building as foliage, because each building is one renderer with an `M_LeafBlob` (flower box) slot. Whenever the camera comes within 0.8 m of a building's bounding box, the whole building is switched to "shadows only".
- Smaller confirmed causes: neighbouring kit buildings run into each other by the roof overhang; the rebuild cut leaves one old building open at its end; and Hazel's cottage has about 1,200 faces wound inward.
- Before anyone opens Unity, all the binary art in the working tree must be restored from Git LFS (see 3.0).

## 1. Files examined (root `D:\WORK\VIDEOGAMES\SidneyHarbor\SidneyHarbor\`)
- **Runtime:** `Assets\Sidney\Scripts\Game\SidFoliageFade.cs`, `SidCamera.cs`, `SidPerf.cs`, `SidGame.cs` (lines 50-71, 178-217), `SidPlayer.cs` (`Indoors` / `InInterior`), `SidShots.cs` (lines 165-180)
- **Shaders:**
  - all 15 in `Assets\Sidney\Shaders\*.shader`
  - all 5 in `Assets\Harbor\Shaders\*.shader`
  - `Assets\Sidney\Expansion\MeshyPaint.shader`
- **Materials:** all `.mat` files in `Assets\Sidney\Materials` (73) and `Assets\Harbor\Materials` (139), parsed for shader, `_Cull`, `_Mode`, queue and keywords
- **Editor builders:** `SidneyTownBuilder.cs`, `SidneyRebuild.cs`, `SidneyScenePolish.cs`, `SidneyPolish.cs` (lines 1-450, 700-920, 1860-1888), `SidneyStorefrontPolish.cs`, `SidneyCozyTown.cs` (lines 20-220), `SidneyAssets.cs`, `SidneyBuildInstancing.cs`, `SidneyValidate.cs`, `SidneyMeshyExpansion.cs` (lines 55-133, 366-385), `SidneyPipelineTest.cs` (`SidneyLook`), `SidneyGameBuilder.cs` (lines 130-328), `SidneyRoundaboutPolish.cs` (skimmed)
- **Blender scripts:** `Tools\art_scripts\art\bldkit.py`, `cozylib.py`, `make_buildings.py` (outline)
- **Data:** `Assets\Sidney\Resources\sidney_layout.json`, `sidney_cozy.json`, `sidney_buildings_meta.json`; the `.meta` files for the town chunks, kit, cottage and picnic table; `Sidney.unity` (searched); `ProjectSettings\DynamicsManager.asset`
- **FBX content:** I read the binary FBX for all 72 town chunks, the 50 kit buildings and the cottage directly from `.git\lfs\objects`, and analysed open edges, duplicate faces and normal-versus-winding agreement.
- **Reports:**
  - `Reports\Sidney\placement-audit.txt`, `build-instancing.txt`
  - `Reports\Sidney\QualityPass\AUDIT.md`, `QUALITY-REPORT.md`, `validation.txt`, `scene-build.log`
- **Screenshots** (read from the LFS store): `play/04o-downtown`, `04n-houses-aerial`, `03-beacon`, `18-bevan-day`, `33-shop-door`, `30-street-life`, `04p-first-person`, `10-home-cutaway`; `inspect/downtown_aerial`, `roof`

## 2. How it works now
- **Build order:**
  1. `SidneyGameBuilder.BuildScene` (line 154) sets the camera's near clip to 0.2 (line 160). `SidneyLook.Setup` sets near 0.2, far 4500 and the deferred path.
  2. `SidneyTownBuilder.Build` (lines 38-73) runs `Town()`: it instantiates the `Sidney_x_z.fbx` chunks (`Buildings_`, `Ground_`, `Details_`, `Home_`). Each chunk is marked Batching/Occluder/Occludee static (line 125). It is rotated 180° only if the AxisProbe test says so; the log shows the probe passed, so no rotation.
  3. `Colliders()` creates boxes from `layout.colliders`.
  4. `SidneyCozyTown.Build` places 131 kit buildings from `sidney_cozy.json`, each with a box collider (lines 94-113).
  5. `SidneyRebuild.Buildings` (lines 44-163):
     - picks 119 old "lots" from the solid colliders (lines 56-68);
     - cuts their triangles out of every `Buildings_` mesh in 2D, with no height limit. The cut area is the footprint plus 0.6 m at the sides and back plus a front pad of 2.4-3.4 m (`InCut`, lines 70-78). A triangle whose centre falls inside is dropped whole (line 107); triangles that only reach in are clipped (lines 108-110, `Clipper`);
     - places the best-fitting kit building with scale `(sx, (sx+sz)/2, sz)`, each clamped to 0.82-1.18 (line 147);
     - sets its height from the first raycast hit, only if that hit is a `MeshCollider` (line 151);
     - adds a box collider sized from the metadata (line 155).
     The log reports 119 of 119 lots replaced, 207,906 triangles cut, 424 clipped and 22,504 kept.
  6. `SidneyPolish.Run`:
     - `Collision()` (lines 288-324) adds a full render-mesh `MeshCollider` to the 16 remaining `Buildings_` meshes and to all 250 kit buildings, and shrinks each kit box to 60% height;
     - shop rooms are built below the town (`Shell`, lines 842-920);
     - `Culling()` (lines 1864-1888) adds LODGroups to props only and puts small details on layer 9.
  7. `SidneyScenePolish.SealArchitecture` (lines 40-73) gives every `Sidney/Lit` material on `Buildings_`, `Details`* and `Ground_` renderers a `*_Solid` copy with `_Cull=0` (Cull Off) and two-sided shadows. That covers 54 renderers and 31 materials (`placement-audit.txt` line 1).
- **Shaders:**
  - `Sidney/Lit` is opaque with `Cull [_Cull]`, default 2 = Back (lines 30 and 36). Back faces get a flipped normal via VFACE (line 85). Every `Sidney\Materials` Lit material has `_Cull: 2`.
  - Thin or blended shaders: `Glass` is Cull Off, ZWrite Off, premultiplied alpha. Foliage and Hair are alpha-tested and Cull Off. Decal is alpha-tested with offset −1. SignText and Marker are transparent.
  - `Backdrop` sits in queue Transparent−499 and renders forward.
  - `MeshyPaint` and the `Harbor/*` surfaces are opaque with Cull Back.
  - Only the glass materials, `M_StorefrontClear`, `M_RainFx` and the fonts are transparent (the validator agrees).
- **Camera** (`SidCamera.LateUpdate`, lines 99-193):
  - It collides with a sphere cast of radius 0.22 against all layers except 2, 4 and 8 (lines 176-183). Collision is turned off during the home cutaway (`cutawayBlend >= .5`).
  - The only wall hiding is `ApplyCutaway`, which hides renderers whose names start with `Home_Roof` or `Home_Wall` (lines 195-202).
  - Near clip is 0.2 in third person and 0.1 in first person (lines 130-147).
  - `Awake` adds `SidFoliageFade` (line 77).
- **SidFoliageFade:**
  - Every 120 s it collects every non-skinned renderer with *any* material whose name contains "Leaf" or that uses `Sidney/Foliage` (line 24).
  - Every 3rd frame it checks each one: if the camera is inside the renderer's bounds expanded by 0.8 m and the bounds are under 30 m in x and z, the renderer is set to `ShadowsOnly` (lines 36-38).
- **SidPerf:** culls layer 9 beyond 85 m (lines 13-14 and 34-35). Only meadow tufts, butterflies, flower clumps and grass tufts are on layer 9.

## 3. Defects and root causes

**3.0 Git LFS working tree (proven; blocks any Unity run).** Every binary file in the working tree is a 131-byte Git LFS pointer, written Oct 16 at 11:02 by the checkout to `update-2.0`. This covers all `Town\*.fbx`, `Cozy\*.fbx`, Props, Textures, Characters, Audio and every Reports PNG. The real objects exist in `.git\lfs\objects` (2.6 GB). `Library` dates from 10:51, so opening Unity now would reimport broken assets.

**A. The kit buildings vanish when the camera gets close: the main "see-through" cause (proven).**
- All 50 `Town\Cozy\*.fbx.meta` files map an `M_LeafBlob` material.
- `make_buildings.py` exports each building as a single object (`kb.obj(name)`), so it becomes one MeshRenderer with about 12 submeshes.
- `SidFoliageFade` line 24 therefore adds about 240 of the 250 kit buildings to its leafy list. Only apartments whose bounds exceed 30 m are excluded.
- When the camera is within 0.8 m of a building's bounds, the whole building becomes `ShadowsOnly`, which means it is invisible but still casts a shadow.
- The mesh extents make this easy to trigger. Houses and cottages reach 2.47-2.92 m in front of their pivot (porch and garden), shops 1.5 m (awnings), and apartments 2.8 m.
- Examples:
  - walking along downtown shopfronts with the camera turned parallel to the facade;
  - zooming in at a door;
  - first person on a front path;
  - passing between houses.
- Other renderers with leaf slots also blink out: `car_6`, `taxi_stand`, `sidney_lamp_basket`.

**B. Neighbouring kit buildings interpenetrate (proven geometrically, matches the screenshot).**
- Mesh width exceeds the metadata width `w` by 0.53-0.62 m per side for shops and shoprows, and 0.72-1.24 m for apartments. This is the roof overhang (`og=0.4`) plus eaves.
- `SidneyRebuild` sizes each building to the old lot width. Downtown lots touch with 0.0 m gaps, for example at x = −360.5 and −352.5 in the z = −21.5 row, and through most of the z = +21.5 row.
- Roofs and gables therefore cut about 0.6 m or more into each neighbour. Different scales give different heights, which leaves visible intersections.
- `play/04o-downtown` (camera (−200, 18, −30)) shows a gable roof running into the neighbouring apartment's parapet.

**C. The rebuild cut leaves an open end (proven from layout data).**
- Lot (−1, 100) is 36×16 at yaw 180 and was replaced by `cozy_apartment_3`, which is 33×16.
- It overlaps the kept old building at (7, 112), which is 24×14.4×14 at yaw 90, by 8.6 m.
- The cut removes x 0-14, z 100-108.6 of that building. Its interior is left open at z ≈ 108.6, 0.6 m behind the kit's back wall.
- Two weaknesses in the code cause this: the cut never protects non-replaced neighbours, and whole-triangle deletion by centre (line 107) can also remove geometry outside the lot.
- **Suspected:** the outer walls and eaves of the 7 old shop buildings next to lots, lying more than 0.35 m outside the protected shop area, get clipped. The data shows 0.4-0.5 m of overlap at, for example, (−147.8, −21.5) and (−113.8, −21.5).

**D. Hazel's cottage has inverted faces (proven data; holes suspected until seen in Play Mode).**
- `cottage.fbx` has 20 parts and no UVs.
- 1,216 faces have their stored normal opposite to their winding, concentrated in garden 476, wood 231, plaster 231, stone 135 and roof 67.
- The importer recalculates normals (`SidneyMeshyExpansion` line 72) on an opaque Standard material with Cull Back. Inward-wound faces are therefore culled from outside, which shows as holes.
- It also renders as flat Standard colour, unlike the `Sidney/Lit` look of the rest of town.

**E. Shop rooms have no ceiling collider (proven).** In `Shell()`, walls and floor get `Wall()` colliders (lines 860, 867, 884, 888) but the ceiling (line 891) does not. The rooms are 3.5 m high. At pitch above about 36° and distance 4.2 m, the camera goes above the ceiling and looks at its top face.

**F. Double-sided faces and z-fighting (proven pairs).**
- Kit `M_GlassClear` railings are built as opposite-facing pairs: 97 to 194 per apartment. With `Sidney/Glass` set to Cull Off, each pane draws twice, doubling its opacity and causing sorting flicker.
- Same-facing coincident faces that will fight:
  - `cozy_house_1`: 18 pairs in `M_Wood`;
  - `Ground_-1_0`: 12 pairs in `M_Wood` (boardwalk), made worse by Cull Off.
- Window glass sits only 2 cm off the wall (already noted in the earlier audit).

**G. Blanket Cull Off (proven; the task forbids this approach).**
- `SealArchitecture` covers all `Ground_` terrain as well.
- Measured open edges are 112-1,693 per chunk on wall and roof materials, so the remaining old buildings are genuinely open shells.
- There are no coincident pairs in `Buildings_`, so Cull Off causes no z-fighting there. It does, however, double the shadow-caster work on terrain.

**H. Kit height placement (suspected).** Line 151 takes the first raycast hit, which can be a prop's box or capsule collider. The building then stays at y = 0.15. There is no slope or plinth handling.

**I. Collision cost and quality (proven).** The 250 kit buildings use full render-mesh colliders of 3-13k triangles each, including flowers, lanterns and signs. That costs memory and makes the camera snag on details. Physics `queriesHitBackfaces=0`, so the old open-shell sheets cannot be hit from behind.

**J. Mixed visual quality (proven).**
- Four shading models sit side by side: `Sidney/Lit`, `Sidney/Toy`, Standard (cottage, Meshy vehicles) and Standard with photo-scanned textures. The scan example is `wooden_picnic_table`: 52 instances of a 6.7k-vertex mesh with 0.2 smoothness.
- Seven downtown shop facades, the fish market and buildings at (−42.9, 100.5), (−42.9, 140.9), (−41, 150) and (7, 112) are still old-style.
- The 24 shoprow lots are 18 m deep but the deepest kit reaches 14.2-16.5 m, leaving a 1.5-3.8 m strip at the back.
- The ±18% non-uniform scale makes doors, storeys and texture density vary between neighbours.

**Ruled out (proven):**
- Occlusion culling: no baked data (`m_OcclusionCullingData: {fileID: 0}`).
- `SidPerf` layer culling: affects small details only.
- LOD: no building LODGroups exist (the 2,852 LODGroups are on props, trees and characters).
- Negative scale: none found.
- Transparent or alpha-clip building materials: none.
- Near clip: 0.2 is reasonable.
- Normals in the old chunks: consistent (at most 3 mismatches per chunk).
- `Details_` meshes: they are waterside rails and piers outside any lot.
- `Harbor/Meshes` Gable assets: not referenced by the scene.

## 4. Verdict per sub-system
- **`SidFoliageFade`: refactor.** The idea is fine, but foliage must be explicitly tagged.
- **`SidCamera`: reuse, plus small fixes** (a penetration check, the interior pitch limit).
- **Shaders: reuse.** `Sidney/Lit` already has `_Cull`. Making `Sidney/Glass` Cull Back is optional.
- **`SealArchitecture`: replace** with targeted repair of the geometry itself.
- **`SidneyRebuild`: refactor** neighbour protection, extent-aware sizing and grounding.
- **Kit art (`bldkit` / `make_buildings`): refactor.** Add party-wall variants without overhang, a collision mesh and an LOD; separate the leaf submesh or tag it.
- **Hazel's cottage: refactor the import** (fix winding, use the town's material).
- **Picnic table scan: replace** with a stylised prop.
- **`SidneyPolish.Shell`: reuse, plus ceiling colliders.**
- **`SidneyValidate`: extend.**

## 5. Recommendations for Update 2.0
1. **Restore the binaries first.** Run `git lfs install --local && git lfs checkout` (offline, writes to D:) before any Unity run.
2. **Tag foliage explicitly.**
   - Add a runtime component `SidFoliage` (marker) in `Assets\Sidney\Scripts\Game`.
   - Attach it in `SidneyTownBuilder.Configure` (trees, shrubs, hedges), in `SidneyCozyTown.Props` and for garden dressing.
   - `SidFoliageFade.Scan` should use `FindObjectsByType<SidFoliage>` only. As a fallback, require *all* materials to be foliage and skip anything under "Storybook buildings", "Cozy buildings" or Expansion.
   - Do not touch skinned renderers, which keeps the heroes safe.
3. **Camera.**
   - After positioning, run `Physics.CheckSphere(camPos, 0.25, camMask)`. If it hits, step in with `ComputePenetration` instead of trusting a sphere cast that started inside geometry.
   - When `InInterior`, limit pitch and distance using the room height.
   - Add the ceiling `Wall(...)` at `SidneyPolish.cs` line 891.
4. **Replace `SealArchitecture`.**
   - Per submesh of the 16 remaining `Buildings_` meshes and the `Details_` meshes, find triangles with open edges and append reversed-winding copies offset 1 mm along the negative normal into the generated mesh.
   - Keep `_Cull=2` and one-sided shadows. Leave `Ground_` alone, except dedupe its 12 boardwalk pairs.
5. **`SidneyRebuild`.**
   - Collect non-replaced solid colliders with height ≥ 2.5 m (plus 0.3 m) and treat them like `InShop` in `InCut`, `LotAt` and the `Clipper`.
   - Clip triangles whose centre is inside the lot instead of dropping them (line 107).
   - Either add the (7, 112) building to the lot list or skip lot (−1, 100).
   - Store mesh extents in `sidney_buildings_meta.json` (`ext:{l,r,f,b,top}`, `ox`) and size each building so its mesh extent, not `w`, fits the lot width.
   - Export "terrace" variants with `og=0` on shared sides in `make_buildings.py`.
   - Grounding: use `RaycastAll` with `SidneyScenePolish.IsGround`, sample the 4 corners, take the minimum and add a plinth skirt.
   - Fill the 1.5-3.8 m rear strips with annex or yard pieces.
6. **Kit art.**
   - Emit a `<id>_col` child (walls, roof slabs, porch, steps). `SidneyPolish.Collision` should use it, not the render mesh.
   - Emit a lite LOD1 (`build_budgeted` / `lite`) and add LODGroups to buildings.
   - Optionally move `M_LeafBlob` into its own child renderer.
   - Remove the double-faced glass railing quads, or give `Sidney/Glass` Cull Back for railings.
7. **Cottage.**
   - In `Tools\prepare_meshy_expansion.py`: recalculate normals per connected component (or flip faces whose winding disagrees with the source normal), add UVs or vertex colour, and re-export.
   - Use a `Sidney/Lit` material with `_CozyColor`.
8. **Cohesion.** Swap the picnic-table scan for a stylised prop and assign `Sidney/Lit` palette materials. Consider replacing the 7 legacy shop shells with kit shops: since v0.10 the shop interiors are separate rooms below the town (lines 734-736), so the street-level interiors that `InShop` protects are no longer used.
9. **Validation.**
   - Extend `SidneyValidate` to check: leafy renderers with non-foliage materials; building OBB overlaps using the stored extents; per-submesh open-edge, winding and coincident-face reports; rooms without ceiling colliders.
   - Write `Reports/Sidney/buildings-placement.json`.
   - Add a `SidShots` sweep that orbits each building at 1.5-6 m and logs `ShadowsOnly` renderers and camera-inside-collider frames.
10. **Pitfalls.**
    - Make all fixes in the builders; never hand-edit `Sidney.unity`.
    - Do not modify `Sidney/Toy`, which the heroes share.
    - Mesh colliders and the triangle clipper are memory-heavy. Keep SceneOnly, Install and PlayerOnly as separate runs with `-nographics`, and re-export buildings in budgeted batches.

## 6. Open questions / Play Mode checks
- Confirm (A) by walking the z ≈ −12.5 shopfronts (x −370 to −340) and zooming in at house doors, logging the count of hidden renderers.
- View (C) from about (15, 3, 108) looking west.
- Orbit Hazel's cottage at (−180, 2, −114.8) to look for holes.
- Check the roof clashes at x = −360.5 and −352.5 (z −13 to −30) and along the z = +21.5 row.
- Pitch the camera up inside a shop room, for example Golden Lantern at (−82.3, −53, 16.1).
- Measure each kit building's base against the ground at its corners to test (H).
- Check first-person near-plane clipping (0.1) against kit walls.
- Check whether the clipped eaves of the old shops at (−147.8, −21.5) and (−113.8, −21.5) are visible.
- Check whether the camera can pass through the old open sheets (bandshell, seawalls) from behind, given `queriesHitBackfaces=0`.