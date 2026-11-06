# Rendering and loading review

## Findings and changes

- The authored harbor scene has no baked occlusion data. Its camera used a 0.06 m near plane with a 600 m far plane; both camera controllers now use a more precise near plane while keeping close views usable.
- The harbor camera's forward collision cast could miss a one-sided surface or start inside a collider. It now checks from the proposed camera position, retreats from overlaps before rendering, and eases back out when the path clears.
- The harbor scene contains 672 single-level LOD groups at a 0.009 screen-height cutoff. The 65 groups smaller than 1.25 m are extended to 0.005 at runtime, and future scene builds author that same selective cutoff. Larger objects keep their original range.
- The indoor cutaway used a moving closest point to decide which side of a wall the camera was on. A fixed wall plane and a small dead zone prevent rapid visibility changes at the boundary.
- The Sidney town's sky reflection probe rendered all cube faces together every four seconds. It now time-slices them. Ambient walkers are checked in batches of eight and at most two change active state per frame.
- Wardrobe assets remain cached after closing the window, avoiding repeated synchronous unload and reload work. Harbor catalogue thumbnails load asynchronously and are filled into open cards when ready. Same-room teleports no longer deactivate and reactivate the room.
- The earlier furniture pass made `M_Lampshade` two-sided and disabled outdoor wind on indoor plant cards, with a small mip bias. The November 4 video showed that this was insufficient: the ceramic pot visibly loses its outer wall during camera rotation. Unity's imported-mesh inspection found all 32 pot-side triangles wound inward on each of the tall and small plants, plus inward lamp bases, stems, and glow shells. Their materials cull back faces, so the camera sees far interior surfaces through absent near walls. No exact duplicate or degenerate triangles were found; pot and soil surfaces are separated, so this particular defect is not Z-fighting. A read-only scan of 182 imported prop meshes found three other closed, inward-wound models: `beacon_light`, `furn_birdbath`, and `furn_side_table`. Twelve-angle visual comparisons confirmed the hollow exterior appearance of the beacon and birdbath; the table change is subtler. `SidneyStableFurnitureMeshes` now builds seven shared derived meshes with corrected winding and normals (207 KB total). The two plants also lose 14 hidden ceramic top-cap triangles each, leaving the original soil visible. The birdbath's stone and water were both inward-wound; its corrected water disk is raised 1.7 cm in the derived mesh to clear the stone cap while retaining the blue surface and stone rim. All source FBXs, UVs, textures, material slots, colours, and placements remain unchanged. Apart from that water clearance, vertex positions remain unchanged.
- Other materials and shaders were not changed. The avatar's original shadow modes are preserved when switching views.

## Benchmark status

The existing uncapped `SidQualityAudit` ran against the pre-change Windows player at 1280 x 720. It reported zero Unity errors. Its static-view frame times were:

| View | Mean | 95th percentile |
| --- | ---: | ---: |
| Beacon Avenue | 56.8 ms | 67.0 ms |
| Town from above | 59.1 ms | 70.6 ms |
| Park and bandshell | 67.0 ms | 82.3 ms |
| Harbour | 36.6 ms | 47.1 ms |

These are baseline measurements, not a before/after comparison for the four town views. After license activation, Unity 6000.6.4f1 built the furniture player with zero build errors. The November 4 `-sidneyUpdate2Test` run at 1600 x 900 passed with zero failed checks and zero runtime errors. Its 72-frame furnished-interior orbit measured 26.3 ms at p95 with the benchmark frame cap disabled; furniture transforms, renderer state, bounds, materials, rugs, lamp shades, and indoor foliage all passed. Four orbit screenshots are saved in `Reports/Sidney/FurnitureVerification-2026-11-04-Pass/`. A CPU/GPU Unity Profiler comparison for the four town views is still outstanding.

## Unity verification

Build the Sidney player with `SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly` and run it with `-sidneyQualityAudit -sidneyUncapped -screen-fullscreen 0 -screen-width 1280 -screen-height 720`. Compare the same four frame-time entries in `Reports/Sidney/QualityPass/runtime/quality-audit.txt` against the table above, and inspect the Unity Profiler CPU, Rendering, and Memory modules during camera rotation, walking, wardrobe use, and room transitions. Build the authored harbor scene with `HarborBuild.BuildPlayer`, then run `-harborCityTest -harborReportDir <output-folder>` to check camera collision and district screenshots. Confirm props stay visible while orbiting, walls do not flicker at indoor boundaries, and the full-size buildings and textures remain unchanged.

For furniture specifically, run `Tools/test_update2_on_d.ps1 -Minutes 16`. The runner adds the project's `-sidneyUncapped` benchmark flag to `-sidneyUpdate2Test`, so the orbit frame time measures rendering cost without the player's normal 30/60 FPS frame pacing. Its `furniture rendering` section performs a 360-degree, 72-frame interior camera orbit, captures four review angles, and checks transforms, render bounds, material slots, rug clearance, two-sided lamp shades, static indoor foliage, and p95 frame time. Review `Reports/Sidney/FurnitureVerification-2026-11-04-Pass/checks.txt` and the four `furniture-orbit-*.png` images. Reposition both lamps and both potted plants once in decorate mode to confirm the same renderer settings survive the lift/ghost/commit cycle.

## November 4 camera-motion investigation

The user's `JUEGO.mp4` shows the indoor tall plant at about 8.0-8.3 s changing shape as the view moves: its white pot wall loses sectors while the soil disk remains. `LocalToolData/RenderBaseline/VideoReview/mesh-report.txt` records the imported triangle orientation. In Unity 6000.6.4f1, a controlled 36-angle orbit of the original and repaired plant shows the original hollow/inside-out pot and the repaired continuous outer wall (`LocalToolData/RenderBaseline/VideoReview/orbit/comparison-small.png`). Twelve-angle comparisons of both lamps are in `LocalToolData/RenderBaseline/VideoReview/lamp-orbit/`. These are visual checks under equal camera and lighting settings, not gameplay performance measurements.

Four Windows candidates were built separately under `LocalToolData/RenderCandidate*/Windows/`; all passed `-sidneyUpdate2Test` at 1600 x 900, uncapped D3D11, with isolated saves and zero runtime errors. The third candidate passed automated checks but visual review found its birdbath water hidden by the repaired stone cap. It was rolled back before the final water clearance adjustment. The fourth candidate preserves both water and rim from player eye height and passed the same tests. The optional `-sidneyPlantOrbitFrames` flag records 36 additional consecutive 512 x 512 views from the gameplay camera under `LocalToolData/Reports/Sidney/Update2Audit/plant-orbit-frames/` after the timing sample. Some artificial orbit positions cross a house wall; those frames cannot be used to judge the plant. The unobstructed frames show the repaired pot remaining closed from different views. After all checks passed, the fourth candidate was moved to `Builds/Windows/`; the previous complete player was preserved under `LocalToolData/PreviousWindowsPlayer-20261104-1400/`. All four user-save files were copied to the new `UserData` and their hashes verified. The installed `resources.assets` hash differs from both the previous player and the third candidate.

| Candidate | 72-frame interior orbit p95 | p99 | Result |
| --- | ---: | ---: | --- |
| Plant mesh repair | 9.8 ms | 10.5 ms | PASS, 0 errors |
| Plant and lamp mesh repair | 11.5 ms | 12.6 ms | PASS, 0 errors |
| Seven repaired props, first birdbath pass (rolled back) | 8.7 ms | 8.9 ms | PASS, 0 errors; visual review failed |
| Seven repaired props, water and rim preserved (installed) | 8.5 ms | 9.2 ms | PASS, 0 errors |

The four runs share resolution, GPU API, machine and uncapped setting, but the small sample and changing runtime load mean their p95 differences cannot be attributed to the mesh repairs. The earlier 26.3 ms result is not a controlled comparison for this repair. The installed candidate's `-sidneyQualityAudit` run at 1280 x 720, uncapped D3D11 reported p95 of 10.0 ms on Beacon Avenue, 10.5 ms above town, 10.7 ms in the park, 10.3 ms at the harbour, and 11.5 ms in the 516-frame Beacon Avenue camera orbit; it reported zero errors. The prior static-view figures at the top of this document were captured under different run conditions and cannot establish speedup from the mesh repair. No CPU/GPU Profiler trace or loading-spike trace was captured, so neither a CPU/GPU speedup nor absence of all stutter is established. The installed candidate's two-player LAN home test passed for both host and visitor with preserved furniture and no errors (`LocalToolData/Online/test/homes-20261104-135518/`).

The geometry repair covers these seven prop meshes. The environment sweep checks camera/building state across its sampled paths; it is not frame-by-frame visual proof of the entire world.

## Follow-up: fig leaf transparency and motion profiling

The supplied `JUEGO.mp4` is dated November 4 at 11:28, before the geometry build installed at 13:49. It is a reference for the original fault, not evidence that the installed geometry repair failed. The follow-up found a separate confirmed defect in the tall plant, catalogued as a fiddle-leaf fig: the alpha mask in its atlas tile exposes rows of veins and dots while leaving the coloured leaf interior transparent. Fourteen overlapping cards amplify this into changing stripes during camera rotation. The closest nearly parallel cards are 7.2 cm apart, excluding near-coplanar Z-fighting for those cards.

`SidneyIndoorLeafMask` derives a 512 x 512 leaf tile, closes the small gaps between vein rows, and fills the interior of the original silhouette. A byte comparison of decoded PNGs found **zero differing RGB bytes** between the original atlas tile and the derived texture; only alpha changes. Each leaf retains its original effective texture resolution. The tall plant's derived mesh rebases the atlas UVs onto this tile, and `SidStableFurnitureMesh` assigns a shared copy of the existing leaf material. The shader, source atlas, other plant species, object transforms, collisions, and interactions are unchanged. Alpha coverage at the material cutoff rises from 28.67% to 48.83% of the tile, restoring broad leaves instead of disconnected vein stripes.

Visual evidence is in `LocalToolData/RenderFollowup/fig-mask-before-after.mp4` (isolated model, same SMAA and light) and `fig-in-house-before-after.mp4` (actual gameplay house). Both contain 120 matched camera frames per variant; the gameplay `cameras.csv` files have identical hashes. The interior-facing arc avoids the walls that obscured some views in the earlier 360-degree close-up. Left is original, right is corrected. Full fixture results are under `LocalToolData/RenderFollowup/Profile/Reports/Sidney/Update2Audit/`.

The diagnostic player was built with `-sidneyProfilePlayer`, then run with `-sidneyUpdate2Test -sidneyMotionProfile -sidneyUncapped -sidneySaveDir <isolated-folder>` at 1600 x 900, quality 5, D3D11 on Intel Iris Xe. It compares 720 slow and 180 fast orbit frames with original and repaired furniture in the same house. Screenshots run separately from timing. Both complete diagnostic runs passed with zero failed checks and zero runtime errors. Binary Unity Profiler captures were reopened with `ProfilerDriver` and exported to `profiler-report.txt` and `.raw.frames.csv` files.

`FrameTimingManager` returned valid CPU samples but zero GPU samples. The actual binary Profiler data contains positive GPU timings. A second run used the documented `-force-gfx-mt` diagnostic override because Unity does not support GPU profiling with Graphics Jobs; the release rendering configuration is unchanged. The supported Profiler comparison is:

| Orbit | CPU before p95 / p99 | CPU after p95 / p99 | GPU before p95 / p99 | GPU after p95 / p99 |
| --- | ---: | ---: | ---: | ---: |
| Slow | 12.317 / 14.365 ms | 12.971 / 16.129 ms | 1.274 / 1.890 ms | 1.349 / 2.488 ms |
| Fast | 24.520 / 46.935 ms | 14.330 / 21.017 ms | 3.033 / 27.245 ms | 1.997 / 3.962 ms |

The slow pass adds 0.075 ms at GPU p95 in this sample. The larger fast-pass difference includes ambient traffic, physics, semaphore waits and Profiler work; it cannot be attributed to the leaf mask. Under the normal Graphics Jobs configuration, measured CPU p95 was 11.749 to 9.763 ms for slow movement and 10.071 to 10.169 ms for fast movement. These variable runs support a small rendering cost, not a claim of a general speedup or zero stutter. The heaviest inspected frames include `SidTrafficCar.Update`, `Physics.SyncTransforms`, physics simulation and waits; traffic behavior was not changed by this rendering repair.

No Frame Debugger trace or startup/loading-spike trace was captured. Full-world visual coverage, remote internet multiplayer, and guaranteed frame pacing remain unverified. GPU profiling limitations and the diagnostic threading override are documented by Unity: [GPU Usage Profiler](https://docs.unity.com/en-us/engine/6000.6/manual/analysis/graphics-performance-profiling/profile-rendering/profiler-gpu), [MultiThreaded diagnostic mode](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/rendering/renderingthreadingmode/multithreaded).

The normal release candidate was built with zero errors and passed `-sidneyUpdate2Test` with zero failed checks and zero runtime errors. At 1600 x 900, uncapped D3D11 with the normal rendering configuration, its 72-frame furniture orbit measured p95 8.1 ms and p99 9.0 ms. The separate 1280 x 720 quality audit reported zero errors, fixed-view p95 values of 8.7, 10.6, 15.0 and 11.0 ms, and p95 9.8 ms across 552 moving Beacon Avenue orbit frames. Reports are under `LocalToolData/RenderFollowup/Release/Reports/Sidney/`. The two-player LAN house test passed for host and visitor, preserving the visitor's 27 furniture pieces (`LocalToolData/Online/test/homes-20261104-144221/`). This is a functional multiplayer test, not a frame-by-frame visual review of both clients.

After these checks, the normal candidate was installed in `Builds/Windows/`. The complete previous player is preserved at `LocalToolData/RenderFollowup/PreviousWindowsPlayer-20261104-144436/`. All four user-save files were copied and their hashes matched. The installed resource package hash is `FC59CC6A07160CB76470C0EDD440E49DA1D4ACB02DF0C567BB7E163EF5DD3607`; installation details are in `LocalToolData/RenderFollowup/deployment.txt`. Profiling and comparison code is opt-in and does not run during normal gameplay.

## Night lighting pass (November 6, 2026)

The night lighting pass added 147 street lamps (203 in town), a far glow on each one, and a night colour grade. Real point lights stay a budget around the camera: 16, 26 or 34 by graphics quality (`SidneyDayCycle.LightBudget`). They are deferred and unshadowed, and they fade out towards the edge of the budget. Every other lamp shows only its emissive glass and its halo (`Sidney/LampHalo`, one GPU-instanced material, additive and fogged). The night audit (`-sidneyNightAudit -sidneyUncapped`, `LocalToolData/night-run.ps1`) measures the same three views by day and at 10 pm with 34 lights on:

| View | Day | Night |
|---|---|---|
| Bevan Avenue | 49.7 ms | 43.9 ms |
| Beacon Avenue | 51.5 ms | 50.6 ms |
| Park | 36.9 ms | 37.0 ms |

These measurements come from the same machine as the earlier benchmarks. Night costs no more than day here, within run-to-run noise. Details are in `Reports/Sidney/NightLighting/README.md`.
