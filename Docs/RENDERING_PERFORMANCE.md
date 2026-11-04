# Rendering and loading review

## Findings and changes

- The authored harbor scene has no baked occlusion data. Its camera used a 0.06 m near plane with a 600 m far plane; both camera controllers now use a more precise near plane while keeping close views usable.
- The harbor camera's forward collision cast could miss a one-sided surface or start inside a collider. It now checks from the proposed camera position, retreats from overlaps before rendering, and eases back out when the path clears.
- The harbor scene contains 672 single-level LOD groups at a 0.009 screen-height cutoff. The 65 groups smaller than 1.25 m are extended to 0.005 at runtime, and future scene builds author that same selective cutoff. Larger objects keep their original range.
- The indoor cutaway used a moving closest point to decide which side of a wall the camera was on. A fixed wall plane and a small dead zone prevent rapid visibility changes at the boundary.
- The Sidney town's sky reflection probe rendered all cube faces together every four seconds. It now time-slices them. Ambient walkers are checked in batches of eight and at most two change active state per frame.
- Wardrobe assets remain cached after closing the window, avoiding repeated synchronous unload and reload work. Harbor catalogue thumbnails load asynchronously and are filled into open cards when ready. Same-room teleports no longer deactivate and reactivate the room.
- The furniture follow-up identified two asset-specific causes from interior screenshots. `M_Lampshade` was back-face culled even though both the inside and outside of its thin shell are visible during an orbit; it is now two-sided. Indoor potted plants used the outdoor foliage wind path on densely overlapping alpha-cutout cards; only furniture plants now opt out of wind and use a small stabilizing mip bias. The original textures, colours, lighting response, meshes, placement, and interactions are unchanged, and outdoor foliage keeps its existing wind. A geometry inspection found no exact duplicate triangles in the floor lamp, table lamp, or two potted-plant FBX meshes.
- Other materials and shaders were not changed. The avatar's original shadow modes are preserved when switching views.

## Benchmark status

The existing uncapped `SidQualityAudit` ran against the pre-change Windows player at 1280 × 720. It reported zero Unity errors. Its static-view frame times were:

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
