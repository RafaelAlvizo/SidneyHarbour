# Sidney Harbor audit: build/validation pipeline, scene assembly, testing, performance, console health

## 1. Files examined
**Build and validation editor code:**
- `Assets/Sidney/Editor/SidneyGameBuilder.cs`
- `SidneyBuildInstancing.cs`
- `SidneyMeshyExpansion.cs`
- `SidneyValidate.cs`
- `SidneyInspect.cs`
- `SidneyPipelineTest.cs` (contains `SidneyLook`)
- `SidneyPreview.cs`
- `SidneyDeploy.cs`
- `SidneyHeroScene.cs`
- `SidneyCharacters.cs`
- `SidneyScenePolish.cs`
- Parts of `SidneyPolish.cs` / `SidneyStorefrontPolish.cs` / `SidneyTownBuilder.cs`

**Runtime:**
- `SidGame.cs`, `SidData.cs` (`SidSave`), `SidShots.cs`
- `SidPolishAudit.cs`, `SidQualityAudit.cs`, `SidExpansionAudit.cs`
- `SidPerf.cs`, `SidWorld.cs`, `SidTownLife.cs`, `SidNavMesh.cs`, `SidRoom.cs`
- Parts of `SidHome.cs`, `SidWalker.cs`, `SidLooks.cs`

**Tools and launchers:**
- `Tools/run_unity_on_d.ps1` (has an uncommitted `-LogDir/-ExtraArgs` change)
- `test_expansion_on_d.ps1`, `test_textured_hero_on_d.ps1`
- `sidney_build_helper.cmd`, `sidney_pipeline_test.cmd`
- `build_windows.ps1`, `verify_windows.ps1`, `package_expansion_on_d.ps1`
- `Play.cmd`, `Open in Unity.cmd`, `Builds/Windows/Play.cmd`

**Settings and packages:**
- `Packages/manifest.json`, `packages-lock.json`
- `ProjectSettings/{TagManager,QualitySettings,GraphicsSettings,ProjectSettings,DynamicsManager,EditorBuildSettings}.asset`
- `Builds/Windows/SidneyHarbor_Data/{boot.config,RuntimeInitializeOnLoads.json}`

**Logs and reports:**
- `Reports/Sidney/TexturedHero/wheels-install.log`
- `LocalToolData/Crashes/Crash_2026-10-16_175307442/`
- `Reports/Sidney/QualityPass/{scene-build,meshy-install-2,player-build-2,validate,calm-idle-preview,car-prepare}.log`, `validation.txt`, `runtime/quality-audit.txt`, `AUDIT.md`
- `Reports/Sidney/{game-build,player-build}.txt`, `play/play-log.txt`
- `Reports/Sidney/ExpansionAudit/{checks.txt,player.log,TestSave/*}`, `MeshyExpansion/installation.txt`
- `LocalToolData/PlayerLogs/player.log`
- `.gitattributes`, git and LFS state

## 2. How it works now
**Editor entry points** (`SidneyGameBuilder.cs`):
- `BuildAll` (`:24`) runs `Build(true)`; `SceneOnly` (`:26`) runs `Build(false)`.
- `Build` (`:53-72`) runs, in order:
  1. `SidneyDeploy.UnpackIfPresent` (extracts `Reports/Sidney/deploy*.zip` over `Assets`/`Tools`, then deletes the zip).
  2. `SidneyCharacters.Build`: rebuilds every prefab from `Characters/*.fbx`, including `hero_boy`, `hero_girl` and `player`. It deletes and recreates `SidneyCharacter.controller` (`:176`) and calls `SidneyImportedHero.Build`.
  3. `StudioRenders` (`:75`): NPC portraits; hero and `player` portraits are skipped if the file exists (`:92`); furniture icons.
  4. `BuildScene`, then `BuildPlayer` if requested.
- `TownOnly` (`:28`) runs `BuildScene` only. It does not rebuild characters or render studio images.
- `PlayerOnly` (`:38`): in batch mode it opens an empty scene, unloads assets, then runs `BuildPlayer` (`:470`). Output is `Builds/Windows/SidneyHarbor.exe`, StandaloneWindows64, Linear colour.

**`BuildScene` order** (`:154-328`):
1. Camera with `SidneyLook.Setup` and `SidCamera`.
2. `SidneyTownBuilder.Build`; `HarborInteractable` components are removed.
3. Seats, POI interactables (from `sidney_layout.json` `pois`), cafe seating, easel prefab.
4. Managers on the "Sidney Game" object: `SidWorld` (with rain FX), `SidGame`, `SidHome`, `SidPerf`, `SidTownLife`, `SidNet`.
5. Player with all three hero instances.
6. NPCs from `SidCast.People`.
7. `SidneyCozyTown.Runtime` (traffic, taxi, walkers, menu stage).
8. `SidneyStreets.ClearRoads/Streets/Backdrop/Dress`, `SidneyRebuild.StreetFurniture`, `SidneyPolish.Run`, `SidneyScenePolish.Run`, `Critters`.
9. `BakeNavMesh` (`:414`, writes `Scenes/SidneyNavMesh.asset`, about 4.3 s).
10. `RenderMap` (skipped when `-sidneyKeepMap` is set and `sidney_map.png` exists, `:322`).
11. Save and set `EditorBuildSettings`.

**`SidneyMeshyExpansion.Install`** (`:40-55`):
- `BuildAsset` for poppy, hazel, finn, cedar, buddy, roadtrip, harborboat and cottage. This configures importers and materials and saves prefabs to `Expansion/Prefabs`.
- Opens the saved scene, destroys the root "Meshy town expansion" and recreates it.
- `InstallCar`: player car visuals, `SidTraffic.carPrefabs`, taxi, and 108 parked cars.
- `InstallBoats`: 37 boats.
- `InstallCottage`: deactivates `cozy_cottage_9` and adds a carving `NavMeshObstacle`; throws if the lot is missing.
- `InstallPeople`: 4 `SidNPC`s.
- `InstallDog`.
- Saves the scene. The navmesh is not re-baked.

**`-sidneyLowMemoryBuild`** (`SidneyBuildInstancing.cs:21`): build-time only. It clears `BatchingStatic` on every renderer. Without it, mesh groups with at least 8 instances and at least 100k vertices are un-batched.

**Other editor tools:**
- **`SidneyValidate.Run`**: scans the scene and all `Assets/Sidney/**/*.prefab` for missing scripts, meshless renderers, empty slots, unsupported shaders, scales, colliders and avatars. Writes `QualityPass/validation.txt` (first line `RESULT PASS|FAIL n`).
- **`SidneyInspect.Run`**: renders from `inspect.txt` lines (`name hour cx cy cz lx ly lz [fov]`, `obj …`, `row …`, `dump …`). Flags: `-sidneyInspectList`, `-sidneyInspectOut`, `-sidneyInspectPose [clip] [t]`.

**Runtime bootstrap:**
- **Placed in the scene by the builder:** `SidWorld`, `SidGame`, `SidHome`, `SidPerf`, `SidTownLife`, `SidNet`, `SidCamera`, `SidPlayer`, NPCs, `SidNavMesh`, `SidTraffic`, `SidTaxi`, `SidMenuStage`.
- **Created at runtime:** `SidUI.Init`, `SidAudio.Ensure`, `SidMenu` "Menus", `SidHUD.Create` (in `Begin`), `SidDialogue`, minigames.
- `SidGame.Awake` (`:19`) runs `LoadSettings`, `SidUI.Init` and `SidAudio.Ensure`. `Start` (`:28`) runs `SidShots.Boot` and handles `-sidneyAutoplay`.
- Command-line arguments are plain `Environment.GetCommandLineArgs().Contains(...)` checks in 10 files. There is no central parser.

**Save isolation** (`SidData.cs:94-122`):
- Normal play saves to `<dataPath>/../UserData`, i.e. `Builds/Windows/UserData`. On first launch only, it copies the two legacy files from `persistentDataPath`.
- Audit flags save to `<dataPath>/../../../Reports/Sidney/{ExpansionAudit|ImportedHeroAudit|QualityPass|''}/TestSave`. `-sidneyShots` and `-sidneyPolishAudit` share `TestSave`.
- `Load` rejects any save with `version != 2` (`:142`).

**Automated tours** (all under `Reports/Sidney/` on D:):
- **`SidShots`** (`-sidneyShots`, optional `-sidneySurvey`): about 50 steps covering menu, creator, taxi, car and bump, aerials, signals, first person, swimming, boats, jump, dialogue, shop, board, phone, decorate, minigames, night, hero front and back, sitting, dance, three interiors, lobby and lift, rain heavy then light, shop door and interior. Drives the game through `Teleport`, `SidCamera.Shot`, `Test*` hooks and direct API calls. Captures with `ScreenCapture.CaptureScreenshot` (`:36`). Output: `play/*.png` and `play-log.txt`, then `Application.Quit()` with exit code 0 (`:412`).
- **`SidPolishAudit`** (`-sidneyPolishAudit`, `-sidneyImportedHeroAudit`, `-charactersOnly`): `PolishAudit/` or `ImportedHeroAudit/`.
- **`SidExpansionAudit`**: `ExpansionAudit/`. Captures by rendering the camera and canvas into a RenderTexture, so it works in a hidden window (`:27-41`).
- **`SidQualityAudit`** (with `-sidneyUncapped` for frame times): `QualityPass/runtime/`.
- The three audits boot via `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`, write `PASS/FAIL` lines, and end with `RESULT PASS failures=0 errors=0` and `Application.Quit(0|1)`, except Quality.

**Performance architecture:**
- **`SidGame.ApplySettings`**: v-sync or frame cap at 30/60; shadows 50/80/110 m; cascades 2/4; LOD bias 0.6/0.9/1.25; pixel lights 2/4.
- **`SidPerf`**: every 0.5 s, `SetActive(false)` on walkers beyond 110 m (wake within 95 m). Only walkers found in `Start` are tracked; NPCs are never slept. Layer 9 is culled beyond 85 m. The sky probe re-renders every 4 s.
- **Rooms and characters:** `SidRoom` keeps interiors inactive until entered. Characters use LOD groups and `CullUpdateTransforms`.
- **Player and quality settings:** CPU skinning (`gpuSkinning: 0`); graphics jobs on (`boot.config`); Standalone default quality "Ultra" (index 5).
- **Measured** (`quality-audit.txt`, RX 580, 1600x900, uncapped): street 8.8 ms mean / 9.5 ms p95; park 10.2 ms.

**Layers:**
- Named: 0 Default, 1 TransparentFX, 2 Ignore Raycast (vehicles, gulls), 4 Water, 5 UI.
- Used but unnamed: 8 = shore walls (`SidneyTownBuilder.cs:151`, ignored by the player in `SidPlayer.cs:37`); 9 = Detail (`SidPerf.DetailLayer`); 31 = build-time `TempLayer` (`SidneyPolish.cs:27`).
- No custom tags. Collision matrix is all-on.

**Packages and assemblies:**
- Packages: postprocessing 3.5.4, ugui 2.6.0, and modules. **No Unity Test Framework.**
- No asmdefs under `Assets`. All code, including the legacy `Assets/Harbor`, compiles into `Assembly-CSharp` / `-Editor`.

## 3. Defects and root causes
**P = proven, S = suspected.**

1. **P, critical: every binary asset in the working tree is a Git LFS pointer.**
   - 459 of 459 fbx/png under `Assets/Sidney`, 103 of 103 under `Assets/Harbor`, and 960 of 960 PNGs under `Reports` (all about 130 bytes, mtime 2026-10-16 11:02:48, after commit c2ba766 at 10:59).
   - `git lfs ls-files` shows `-` (not checked out) for all 2268 files. The objects do appear to be local: `.git/lfs` is 2.6 GB with 2047 objects for 1993 OIDs.
   - Opening Unity now would reimport pointers as broken meshes, textures, audio and fonts.
   - `-sidneyKeepMap` (`:322`) and the hero-portrait skip (`:92`) test `File.Exists`, so they would keep the broken PNGs.
   - The screenshots under `Reports` cannot be viewed.
   - The existing `Builds/Windows` (built Oct 15 23:50, git-ignored) is intact.
2. **P: the latest Unity run crashed out of memory at startup.** `wheels-install.log` (`SidneyMeshyExpansion.Install`) shows a mimalloc allocation failure in `BuildShaderCacheIndexJob`. C: has 421 MB free (100% used), so a C:-hosted pagefile cannot grow. `calm-idle-preview.log` also ends abruptly.
3. **P: committed code is ahead of the scene and prefabs.**
   - The calm-idle `AnimatorOverrideController` (`SidneyMeshyExpansion.cs:221`) was never installed. `Assets/Sidney/Expansion/Animations` does not exist, and `poppy.prefab` still references the shared controller (guid 1d99…).
   - The re-exported `roadtrip.fbx` (new OID, 10:47) was never re-installed. The existing wheel-pivot prefabs (23:25) were built from the old mesh (S: possible mismatch on reimport).
4. **P: `SceneOnly` / `BuildAll` rewrite protected hero assets.** `SidneyCharacters.BuildPrefabs` re-saves `hero_boy`, `hero_girl` and `player` prefabs (confirmed in `game-build.txt`: "prefab hero_boy …"), and the controller is deleted and recreated. `SidneyHeroScene.Refresh` re-renders Alex's portrait unless `-skipHeroPortrait` is passed.
5. **P: exit codes do not reflect failure.**
   - `Build`, `TownOnly` and `PlayerOnly` catch everything, so `-quit` returns 0.
   - A failed `BuildPlayer` result is only written to `player-build.txt`.
   - `SidneyValidate` (`:90`) and `SidneyInspect` (`:106`) always call `Exit(0)`.
   - `SidShots` and `SidQualityAudit` always quit with 0, and `SidShots` has no RESULT line.
6. **P: tours have no watchdog.** An exception in a coroutine stops it, so `Application.Quit` is never reached. `test_textured_hero_on_d.ps1` and `sidney_build_helper.cmd play` would then wait forever (`test_expansion` has a 4-minute deadline).
7. **P: several tools write to C:.**
   - `sidney_build_helper.cmd` and `Open in Unity.cmd` do not redirect `TEMP` / `LOCALAPPDATA`. The helper's "play" passes no `-logFile`, so `Player.log` goes to `%USERPROFILE%\AppData\LocalLow\Sidney Harbour\Sidney Harbour`.
   - `SidSave`'s first-launch migration touches `persistentDataPath` (S: Unity may create that folder).
   - S: env redirection does not cover FOLDERID-based `LocalLow` paths used by the editor.
8. **P: legacy scripts are hazardous.** `Tools/build_windows.ps1` calls `HarborBuild.BuildAll`, which overwrites `Builds/Windows/SidneyHarbor.exe` with the old Harbor game and resets `EditorBuildSettings` to `Assets/Harbor/Scenes/SidneyHarbor.unity`. `Play.cmd`'s error message tells users to run it. `verify_windows.ps1` uses `-harbor*` flags, which hang the Sidney player.
9. **P: audit output paths assume a player build.** `Application.dataPath+"/../../.."` (`SidData.cs:118`, `SidPolishAudit.cs:25`, etc.) and `SidShots.cs:24` resolve to `D:\WORK\VIDEOGAMES\Reports\…` (outside the repo) in editor Play Mode.
10. **P: shipped size includes avoidable assets.**
    - The legacy `Assets/Harbor/Resources` adds 41 MB because it is a Resources folder.
    - Meadow meshes total 279 MB.
    - Build is 1.1 GB (meshes 544 MB, textures 465 MB).
    - Alex's textures are 21 MB each, apparently uncompressed (protected; report only).
11. **P: compile warnings.** Repeated CS0618 (`FindObjectsSortMode` deprecated) in `SidWorld:75`, `SidCamera:85`, `SidPerf:22`, `SidHome:221`, `SidShots:183,214`, `SidExpansionAudit:94,100`; UAC1001/1009/1015 on `SidNPC.person` and `SidWorld.layout/pois`; CS0414 ×2. No errors. Player logs are clean. `scene-build.log` has one benign "Curl error 42".
12. **P: log noise.** `SceneOnly` logs "missing npc prefab poppy/hazel/finn/cedar", because `SidCast` includes the expansion IDs and `SceneOnly` looks in the wrong prefab folder.
13. **P: save robustness.** `SidSave.Save` deletes then moves rather than using `File.Replace`. Save failures are only `LogWarning`, which the audits' Error/Exception counters miss. TestSave folders are committed and never wiped. `-sidneyShots` and `-sidneyPolishAudit` share one folder.
14. **S, needs a live check:**
    - Last tour reported "agents on mesh 9/16" and "neighbour priya moving -". This may be NPCs at home or stuck.
    - `ScreenCapture` in `SidShots` / `SidPolishAudit` probably produces blank images in hidden windows. `SidExpansionAudit`'s own comment says hidden windows skip rendering.
    - CPU skinning plus the `-sidneyLowMemoryBuild` path (no static batching, 6324 renderers) are the main frame-cost levers.

## 4. Verdicts
| Sub-system | Verdict | Reason |
|---|---|---|
| `SidneyGameBuilder` scene assembly | **Reuse**, small refactor | Order is correct and battle-tested. Add exit codes, step timing and memory logging. Prefer `TownOnly` over `SceneOnly` (no hero churn). |
| `SidneyMeshyExpansion.Install` | **Reuse as the template** | Idempotent root, opens the saved scene, fails loudly on missing anchors, saves atomically. |
| `SidneyValidate` | **Refactor / extend** | Add a non-zero exit, null serialized references on `Sid*` components, Door interactables without a target, duplicate singletons, NPC `castId`s not in `SidCast`, and a protected-asset hash check. |
| `SidneyInspect` | **Reuse** | Fast visual checks without a player build. |
| `SidneyPreview`, `SidneyPipelineTest` | **Leave as legacy** | `SidneyLook` (inside `PipelineTest.cs`) is core; keep it. |
| `SidneyDeploy` | **Refactor** | Auto-extracts at `SceneOnly` start. Add a guard against protected paths. |
| `SidShots` | **Refactor** | Add per-step exception isolation, a watchdog, a RESULT line and exit code, and RenderTexture capture. |
| Polish / Expansion / Quality audits | **Reuse**; extract a shared `SidAuditBase` | They duplicate `Check`, `Capture`, `RESULT`, `Quit` and folder logic. |
| `SidSave` test isolation | **Refactor** | Use a flag-to-folder table, a `-sidneySaveDir` override, and a wipe before scene load. |
| `SidPerf` | **Reuse**, extend | Register walkers dynamically and optionally sleep NPCs. |
| `run_unity_on_d.ps1`, `test_expansion_on_d.ps1` | **Reuse** | Commit the `-ExtraArgs` change. |
| `sidney_build_helper.cmd`, `build_windows.ps1`, `verify_windows.ps1` | **Replace or delete** | They write to C: or target the legacy Harbor game. |
| Unity Test Framework | **Do not add** | No asmdefs exist. Asmdef test assemblies cannot reference `Assembly-CSharp`, so it would mean an assembly refactor plus a package download. The flag-driven player harness already works. |

## 5. Recommendations for Update 2.0
**A. Before any Unity launch:**
1. `git lfs checkout`, then confirm `git lfs ls-files` shows `*` for every file. Run `git lfs fsck` if any stay `-`.
2. Ask the user to free C: or move the pagefile to D:. This is a system setting the user must change themselves.
3. Delete the stale `Temp/UnityLockfile` only if no Unity process is running.

**B. Where new systems go:**
- **Managers** (housing, decor, wardrobe, weather extensions, NPC state): create them at runtime. Use `Ensure()` called from `SidGame.Awake` (`SidGame.cs:19-26`), next to `SidAudio.Ensure`, attached to `SidGame.I.gameObject`.
  - Data goes in `Resources/*.json`, matching the `sidney_cozy.json` / `sidney_catalog.json` style.
  - This survives every scene regeneration and needs only compile plus `PlayerOnly`.
- **Scene-placed content** (house plots, decor anchors, new doors and rooms, NPC spots): a new `Assets/Sidney/Editor/SidneyUpdate2.cs` with `Install()` cloned from `SidneyMeshyExpansion.Install`.
  - Run it after Meshy `Install`.
  - Destroy and recreate the root "Update 2.0".
  - Look anchors up by `SidStore`, POI ids or `SidWorld` data rather than object names where possible, and throw when an anchor is missing.
  - Never touch hero prefabs.
  - For walkable changes, either use carving `NavMeshObstacle`s (as the cottage does) or call `SidneyGameBuilder.BakeNavMesh()` (`internal`, same assembly) and reassign `SidNavMesh.data`. Note that `BakeNavMesh` recreates `SidneyNavMesh.asset`.
  - The minimap is not refreshed by installers.
- **Persistence:** add fields to `SidState` with initializers, and keep `version = 2`. `Load` rejects any other version (`SidData.cs:142`), which would silently start a new game. If a migration is needed, add a separate `schema` int.
  - Suggested fields: `List<SidPlaced>` keyed by house id, per-room `wallTint`/`floorTint`, owned and equipped outfits, NPC state flags.
  - Wardrobe must not modify hero assets. `SidLooks.Apply` already returns early for heroes, so use accessories or overlays at runtime.

**C. Test harness** (`-sidneyUpdate2Test`):
- New `Assets/Sidney/Scripts/Game/SidUpdate2Audit.cs`, modelled on `SidExpansionAudit`:
  - Boot with `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`.
  - Output folder `Reports/Sidney/Update2Audit`.
  - Copy its RenderTexture `Capture` (`:27-41`), which works in hidden windows.
  - Run steps through a wrapper that catches exceptions from `MoveNext`.
  - Global watchdog of about 5 minutes that writes `RESULT FAIL timeout` and quits with code 2.
  - Wait on conditions (`SidGame.I.Mode == Play`) rather than fixed sleeps.
- **Save isolation:**
  - In `SidSave.Dir`, map `-sidneyUpdate2Test` to `Update2Audit/TestSave`, and add a `-sidneySaveDir <path>` override.
  - Wipe the test save in a `[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]` method. `AfterSceneLoad` runs after `SidGame.Awake` has already loaded settings.
- **Checks:**
  - **Housing and decor:** `SidHome.Enter`, place via a new `SidHome.TestPlace`, `Exit`, then `SidSave.Load` round-trip; compare `home` counts and positions; capture views 0-3.
  - **Paint:** check `wallTint` persists.
  - **Wardrobe:** `SidWindows.Wardrobe` buttons; hero `castId` unchanged.
  - **Weather:** `SetWeatherChoice` 0-3, `HeavyRain`, `rainFx` emission, persistence across `StartDay`.
  - **NPCs:** sweep hours 8/12/18/22 with `clockRunning = false`; for each `SidNPC.All` record `agent.isOnNavMesh`, `CurrentSlot().act`, `atHome`; capture.
  - **Performance:** a `Frames()` line per scene as in `SidQualityAudit`.
  - **Errors:** count Errors/Exceptions plus warnings starting with "save".
  - **Exit:** `RESULT PASS failures=0 errors=0`, then `Application.Quit(code)`.
- **Wrapper:** `Tools/test_update2_on_d.ps1`, cloned from `test_expansion_on_d.ps1` (D: TEMP/APPDATA, `-logFile`, `-crash-report-folder`, deadline, fresh-PASS check).
- **Compile check:** add `Assets/Sidney/Editor/SidneyCI.cs` with `CompileCheck()` that writes `Reports/Sidney/compile-ok.txt` and calls `EditorApplication.Exit(0)`. Also make `SidneyValidate` exit with 1 on FAIL and `PlayerOnly` exit with 1 when the build result is not Succeeded.

**D. Command sequence** (PowerShell, separate processes, Bash sandbox off):
```
git lfs checkout
.\Tools\run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyCI.CompileCheck -LogDir Reports/Sidney/Update2 -LogName compile.log
.\Tools\run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.TownOnly -Graphics -ExtraArgs '-sidneyKeepMap' -LogDir Reports/Sidney/Update2 -LogName scene.log
.\Tools\run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyMeshyExpansion.Install -LogDir Reports/Sidney/Update2 -LogName meshy.log
.\Tools\run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyUpdate2.Install -LogDir Reports/Sidney/Update2 -LogName update2.log
.\Tools\run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyValidate.Run -LogDir Reports/Sidney/Update2 -LogName validate.log
git diff --quiet -- Assets/Sidney/Characters/hero_* Assets/Sidney/Characters/player.fbx Assets/Sidney/Characters/Imported Assets/Sidney/Prefabs/Characters/hero_* Assets/Sidney/Prefabs/Characters/player.prefab Assets/Sidney/Resources/Portraits/hero_* Assets/Sidney/Resources/Portraits/player.png
.\Tools\run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory -LogDir Reports/Sidney/Update2 -LogName player.log
.\Tools\test_expansion_on_d.ps1 ; .\Tools\test_update2_on_d.ps1
```
- Without `SidneyCI`, `SidneyValidate.Run` doubles as the compile check: a compile error means the method cannot be found and Unity exits with 1.
- Use `SceneOnly` instead of `TownOnly` only when characters or furniture icons changed, then restore hero files with `git checkout`.
- Run the `SidShots` tour in a visible window, with `TEMP` set to `LocalToolData` and `-logFile` / `-crash-report-folder` pointing to D:.
- Never use `BuildAll` or `InstallAndBuild` (combined runs exhaust memory).

## 6. Open questions / live checks
- Does `git lfs checkout` restore all 2268 files? Does the first editor open then reimport cleanly?
- Do the prefabs survive the new `roadtrip.fbx` until `Install` re-runs? Does the calm-idle override install successfully?
- Do `ScreenCapture` shots from `SidShots` / `SidPolishAudit` come out blank in hidden windows?
- Are the "agents on mesh 9/16" NPCs at home as expected, or stuck?
- Does `SceneOnly` change the controller GUID on every run?
- What is the frame-time effect of GPU skinning, and of the normal build versus the low-memory (no static batching) build? Measure with `-sidneyUncapped`.
- Does the player create `C:\Users\…\AppData\LocalLow\Sidney Harbour` even when `-logFile` is passed?
- How much commit-memory headroom is left once the pagefile is moved off C:?