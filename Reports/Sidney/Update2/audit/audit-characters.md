## Sidney Harbor audit: character selection, wardrobe, saves, UI and input (update-2.0, read-only)

**Two findings come before any work.**
- **The project's binary files are placeholders right now.** Every Git-LFS file in the working tree is a pointer stub, not the real file. That is 2268 files: all character FBX, textures, portraits, fonts, audio and report PNGs. Run `git lfs checkout` before opening Unity, or every model will re-import broken. Details are in D1.
- **Alex (`hero_explorer`) is the most recently added hero.** The evidence is listed in section 2c. Git history cannot settle this on its own, because all three heroes first appear in the same commit.

### 1. Files examined
**Runtime (`Assets/Sidney/Scripts/Game/`):** SidMenu.cs, SidMenuStage.cs, SidLooks.cs, SidPlayer.cs, SidCharacter.cs, SidData.cs, SidGame.cs, SidUI.cs, SidHUD.cs, SidWindows.cs, SidModalLayout.cs, SidScreenFit.cs, SidPhone.cs, SidCamera.cs, SidInteractable.cs, SidHover.cs, SidStride.cs, SidMini.cs (frame part), SidShops.cs.
- Grep-level only: SidNet.cs (lines 160–330), SidDialogue.cs, SidHome.cs, SidNPC.cs:287, SidTravel.cs, SidPolishAudit.cs, SidShots.cs, SidExpansionAudit.cs.

**Editor (`Assets/Sidney/Editor/`):** SidneyImportedHero.cs, SidneyHeroScene.cs, SidneyCharacters.cs, SidneyMeshyExpansion.cs, SidneyGameBuilder.cs (lines 1–330), SidneyCozyTown.cs (lines 440–513).

**Assets and data:**
- `Assets/Sidney/Characters/*.fbx(.meta)`, `Characters/Imported/*`, `characters.json`
- `Assets/Sidney/Prefabs/Characters/*.prefab`, `Assets/Sidney/Expansion/Prefabs/*`
- `Assets/Sidney/Resources/{Portraits,UI,Fonts,PlayerSkins}`, `sidney_layout.json`
- `Assets/Harbor/Resources/Characters/*.fbx.meta`
- `Assets/Sidney/Scenes/Sidney.unity` (the SidPlayer, SidMenuStage and SidNet blocks)
- `ProjectSettings/{ProjectSettings,InputManager,TagManager}.asset`
- `README.md`, `Reports/Sidney/QualityPass/QUALITY-REPORT.md`, `Reports/Sidney/ImportedHeroAudit/checks.txt`, `Tools/art_scripts/art/make_heroes.py` (header)
- `Builds/Windows/UserData/sidney_save.json` and `sidney_settings.json` (look and hero fields only)
- git log, reflog, `git lfs ls-files`

### 2. How it works now

**a. Boot and character selection**
1. `SidGame.Awake` (SidGame.cs:19) loads settings, runs `SidUI.Init` and applies settings.
2. `Start` (:28) calls `SidMenu.ShowMain`.
3. `ShowMain` (SidMenu.cs:25–62) clamps `Settings.hero`, then calls `SidMenuStage.ShowTitle(hero)`. That activates one of three display copies on the title stage, seats it, and runs the `TitleScene` camera.
4. **New Life** opens `ShowCreator` (SidMenu.cs:129–170):
   - It builds `look = new SidLook{hero=Settings.hero}` and calls `stage.ShowSelect`.
   - It shows a 1080×960 card with `SidLooks.HeroPicker`: one card per entry in `SidLooks.Heroes` (SidLooks.cs:20–25, :30–77), with buttons named `"Hero <name>"`.
   - It shows a name field (16 characters).
   - **Begin your new life** (:164) runs `SidGame.NewGame(n, look)`.
5. `NewGame` and `Begin` (SidGame.cs:74–115) call `player.SetHero(SidLooks.HeroIndex(s.look))` and then `SidLooks.Apply` (:95–96). They teleport the player to the mailbox +2.2 m, point the camera at the player root, and enter Play.
6. Autosave runs every 90 s of real time, only while in Play (:117–124).

**b. How the character is swapped**
- `Player` is a root GameObject (SidneyGameBuilder.cs:245–266) with:
  - a `CharacterController` (h 1.7, r 0.3, center 0.87)
  - a `NavMeshObstacle`
  - `SidPlayer`
  - one prefab instance per hero as a child
- In the scene file (Sidney.unity:105669): `heroes` has three entries, and `body` = heroes[1] (Mia).
- `SidPlayer.SetHero` (SidPlayer.cs:41–50) only calls `SetActive` on the pre-built children and reassigns `body`. Nothing is instantiated, rebound or validated.
- The camera follows the player root (`SidCamera.target`, pivot +1.4 m, SidCamera.cs:154). First-person uses `body.animator`'s head bone (:53–58) and hides the body by setting its renderers to ShadowsOnly (:41–47).
- Every consumer reads `SidPlayer.I.body` live: SidCamera, SidNet:196, SidFishing:33, SidGarden, SidBuddy, SidNPC:287. So swapping the child model while keeping the root is structurally safe.

**c. Which hero is newest (evidence)**
- README.md:23 has the heading "Imported Alex character (October 15, 2026)".
- `characters.json` `heroes` lists only `hero_boy` and `hero_girl`.
- `make_heroes.py` (created 2026-10-14) describes "The two playable heroes".
- File creation times:

  | File | Created |
  |---|---|
  | `hero_boy.prefab.meta`, `hero_girl.prefab.meta` | 2026-10-13 20:43 |
  | `prepare_imported_hero.py` | 2026-10-15 10:54 |
  | `SidneyImportedHero.cs.meta` | 2026-10-15 11:30 |
  | `hero_explorer.prefab.meta` | 2026-10-15 11:31 |

- Alex was appended at index 2 (`SidData.cs:30` reads "0 Leo, 1 Mia, 2 Alex").
- `SidneyHeroScene` describes itself as installing "a newly authored hero" and renders only Alex's portrait.
- `git log` lists all three only in `0aeeda5` (2026-10-15 22:46). The initial commit `b9bd4ab` contains none of them, so git history does not separate them.
- **Conclusion: keep `hero_explorer` (Alex).** The user's real save already uses `"hero": 2`.

**d. Data that is saved**
- Saves are written with JsonUtility. `SidState.version = 2` (SidData.cs:38).
- `SidLook` = {hair, skin, hero (int), hairColor, top, bottom, shoes} (:27–32).
- `SidSettings` includes `playerName = "Alex"` and `hero = 1` (:22–23).
- Save folder `SidSave.Dir` (:94–122):
  - Normal play: `<dataPath>/../UserData`, with legacy files copied in once.
  - Runs with `-sidneyShots`, `-sidneyPolishAudit`, `-sidneyImportedHeroAudit`, `-sidneyExpansionAudit` or `-sidneyQualityAudit`: `<dataPath>/../../../Reports/Sidney/<X>/TestSave`.
- `Save` writes a .tmp file, deletes the old save, then moves (:147–157).

**e. Wardrobe**
- Opened from the cottage dresser (`SidHome.cs:93`, a default home item) or the Coastal Threads shop (`SidWindows.Shop`, :133).
- `SidWindows.Wardrobe` (:235–240) opens a modal containing the same `HeroPicker`, bound to `State.look`. A click calls `SetHero` and sets `Settings.hero`. **Nothing is written to disk at that point.**

**f. UI framework**
- All UI is built in code with uGUI and legacy `Text`. There are no prefabs and no TextMeshPro.
- `SidUI` (SidUI.cs) provides:
  - an overlay Canvas (sorting 10, CanvasScaler 1920×1080, match 0.5)
  - procedurally drawn rounded sprites
  - fonts from `Resources/Fonts` (Nunito, Caveat). `Assets/Sidney/Fonts` is an unreferenced duplicate.
  - button styles Primary/Secondary/Ghost/Danger/Tile
  - `Modal` (:222–245): a dim layer plus a card with `SidScreenFit` (scales the card to the screen) and `SidModalLayout` (measures wrapped titles)
- `SidWindows` keeps a stack, and Esc runs `CloseTop`.
- The HUD interaction prompt (SidHUD.cs:60–68, :243–251) is a bottom-centre pill with a fixed **"E"** key badge. Its text is `verb · label` (SidInteractable.cs:24).

**g. Input**
- Legacy Input Manager only (`activeInputHandler: 0`), with hard-coded KeyCodes:

  | Key | Action | Where |
  |---|---|---|
  | E / F | Interact | SidPlayer.cs:179 |
  | B, G, X, 1–8 | Actions, sit, stop emote, emotes | SidPlayer.cs:112–114, :182–185 |
  | Tab, M, J, I, H, T, Esc | Map, map, journal, bag, decorate, chat, menu | SidGame.cs:135–156 |
  | C | Camera view | SidCamera.cs:129 |
  | Q, R | Rotate camera; Q also works during normal play, undocumented | SidCamera.cs:148–149 |
  | V | Voice chat | SidNet.cs:362 |

- There is no rebinding, no gamepad support, and buttons are never given keyboard focus.

**h. How characters become prefabs**
- `SidneyCharacters.BuildPrefabs` (:275–316) turns every `Characters/*.fbx` into `Prefabs/Characters/<id>.prefab` with:
  - an Animator using the shared `Animations/SidneyCharacter.controller` (guid 1d99…)
  - `SidCharacter`
  - a LODGroup (LOD1 = `_LOD1` meshes)
- `displayName` comes only from `cast` in characters.json (:297), so Leo, Mia and the townsfolk keep raw ids as display names.
- Alex is built by `SidneyImportedHero.Build` (Humanoid, Standard PBR material, 2048 textures **Uncompressed** at :108, `standingHeightOffset` 0.026).
- The Meshy neighbours are built by `SidneyMeshyExpansion.ConfigurePerson` (:196–218).
- **No character prefab is in any Resources folder.** At runtime the only character objects are the scene instances, `SidNet.heroPrefabs` (3 entries, Sidney.unity:129101) and `avatarPrefab` (player).

**i. Candidate characters**
All Sidney rigs use Unity-named bones (Hips…RightToes), Humanoid import, root rotation x=90°, and hips 0.39–0.48 m (Alex `humanScale` 0.546). That means one animator controller retargets across all of them.

| Id(s) | Model / prefab path | Rig | Compatibility |
|---|---|---|---|
| hero_explorer (Alex) | `Characters/Imported/hero_explorer.fbx` → `Prefabs/Characters/hero_explorer.prefab` | Humanoid, 22 bones, shared controller | **Yes. Keep as default.** |
| hero_boy (Leo), hero_girl (Mia) | `Characters/hero_*.fbx` → `Prefabs/Characters/hero_*.prefab` | Humanoid, 20 bones, no LOD; displayName is the raw id | Yes, but to be removed from active selection |
| player ("You") | `Characters/player.fbx` → `player.prefab` | Humanoid, 20 bones, 6 `Hair_*` meshes, tintable `CH_*_player` materials | Yes (protected). Needs `SidLooks.Apply`, otherwise all six hair meshes show. |
| maggie, rosa, evelyn, nora, hal, daniel, june, bea, priya, tom, grace, walter | `Characters/<id>.fbx` → `Prefabs/Characters/<id>.prefab` | Humanoid, 20 bones, LODGroup, blink meshes, portraits exist | Yes |
| folk_0 … folk_19 | same pattern | Humanoid, 20 bones, LOD; names are "folk_N"; **no portraits** | Yes |
| poppy, hazel, finn, cedar | `Expansion/<id>/<id>.fbx` → `Expansion/Prefabs/<id>.prefab` | Humanoid, 22 bones, widened arm limits, shared controller, offsets 0.028–0.037, portraits exist | Yes |
| buddy (dog) | `Expansion/buddy/buddy.fbx` | animationType None | **No** |
| ResidentMale/Female 1–3 | `Assets/Harbor/Resources/Characters/*.fbx` | **Generic**, 16 baked clips each | No, unless re-imported as Humanoid (currently shipped via Resources but unused) |
| OriginalFemale | `Harbor/Reference/Characters/OriginalFemale.fbx` | Generic | No |

In total, 40 models are compatible today.

### 3. Defects and root causes

**Proven**

**D1. All binary assets in the working tree are LFS pointers.**
- 132-byte stubs: `bea.fbx` → `oid sha256:fd01…`. `git lfs ls-files` shows all 2268 files with `-` (not checked out).
- History was rewritten at 2026-10-16 11:02:39 (reflog entry with an empty message). Commit `84b54d3` became `c2ba766`; the old commit still holds the real FBX binary.
- The objects are present locally in `.git/lfs` (2.6 GB, for example `.git/lfs/objects/fd/01/fd01a843…`).
- Unity's `Library/ArtifactDB` dates from 10:51, before the rewrite. Opening Unity or running any builder would re-import broken FBX, textures and fonts. `SidUI.Init` would silently fall back to `LegacyRuntime.ttf`. `SidneyCharacters`, `SidneyImportedHero` and `SidneyMeshyExpansion` would either throw or save broken prefabs. This includes the protected hero prefabs.
- The report screenshots are pointers too (0 of 960 PNGs are real images), so I could not view any of them.

**D2. Mia is the hard-coded default.**
- `SidSettings.hero = 1` and `SidLook.hero = 1` (SidData.cs:23, :30)
- `HeroIndex(null) = 1` (SidLooks.cs:26)
- `pl.body = heroes[Min(1,…)]` (SidneyGameBuilder.cs:261–262)
- `SetActive(i == 1)` and `heroes[Min(1,…)]` (SidneyHeroScene.cs:37, :39)
- In the scene, `body` = heroes[1]
- `-sidneyAutoplay` calls `NewGame("Alex", new SidLook())`, which produces Mia named "Alex" (SidGame.cs:32)
- `SidQualityAudit` and `SidShots` (:62, :101) also play as Mia.

**D3. The hero list is index-coupled in seven places.**
`SidLooks.Heroes` order must match `SidPlayer.heroes`, `SidMenuStage.heroes`, `SidNet.heroPrefabs`, the save int, the co-op byte (`SidNet.WriteLook`, :173), the editor builders and the audits (`SidPolishAudit.cs:88–115` asserts three heroes; `SidShots.cs:291–295` calls `SetHero(0)` for "19b-leo-front").

**D4. No runtime swapping exists.**
- Only pre-built children can be worn (SidPlayer.cs:47).
- There is no catalog, no instantiate-and-rebind, and no compatibility validation, and no character prefab is loadable from Resources.

**D5. Wardrobe and creator choices are not saved when made.**
- SidWindows.cs:239 changes memory only.
- The save is written by autosave (90 s, Play mode only), "Save game", or quitting.
- Settings are written only when the phone or the Settings modal closes.

**D6. Bumping the save version would destroy the user's progress.**
`Load()` rejects `version != 2` (SidData.cs:142). `Continue()` then calls `NewGame(...)` (SidGame.cs:82), and the next autosave overwrites the old save file.

**D7. The customisation code is mostly unused and side-effecting.**
- `SidLooks.Apply` uses `r.materials`, which creates per-renderer material copies and breaks instancing on any body whose castId doesn't start with "hero" (SidLooks.cs:81, :90–100). It is re-run on every vehicle exit (SidPlayer.cs:97).
- `SidLooks.Editor` and `SidCharacter.Tint` are never called.
- `Resources/PlayerSkins/*.jpg` are unused but shipped.

**D8. The HUD prompt badge always shows "E".**
SidHUD.cs:64 hard-codes it. It still shows "E" next to "Stand up · E, G, Space…", the swimming prompt that says Space, and the driving speedometer (:249–251). F also interacts but is never shown.

**D9. Esc and modal handling is inconsistent.**
- `SidGame.Update` has no branch for `Minigame` (:138–145), and `SidMini` has no key handling. Fishing handles Esc itself.
- The pause and settings modals are not on the `SidWindows` stack.
- Esc does nothing on the title screen (`started == false`, :137).

**D10. Control documentation disagrees in four places.**
SidMenu.cs:186, SidHUD.cs:70, SidPhone.cs:207 and README.md:61–75 differ. The README says Tab opens the journal (the code opens the map), H opens the furniture catalogue (the code enters decorate mode), and there are two graphics presets (the code has three). The title screen shows "v0.7" (SidMenu.cs:60).

**D11. Sprites leak.**
`Sprite.Create` is called every time the picker, a dialogue or the Friends tab opens (SidLooks.cs:59, `SidDialogue.Begin`, `SidPhone.Friends`), and the sprites are never destroyed.

**D12. Display data is missing for the picker.**
- Leo and Mia prefabs have `displayName: hero_boy` / `hero_girl`; the folk prefabs have "folk_N".
- None of the 20 folk have a portrait (there are 20 portraits for 40 models).
- Portraits are uncompressed (`textureCompression: 0`, about 1.3 MB each).

**D13. The Meshy neighbours' calm idle was never applied.**
`SidneyMeshyExpansion.cs:29,201` assigns `Neighbour.overrideController`, but `Expansion/Animations/` does not exist and `poppy.prefab` still uses the shared controller. This is harmless for the wardrobe.

**D14. The test-save path depends on folder depth.**
`../../../Reports` (SidData.cs:118) resolves to `D:\WORK\VIDEOGAMES\Reports` when running in the Editor. Any new audit flag not added to the list at :99–102 will write into the user's real `UserData`.

**D15. Alex's textures cost about 64 MB of GPU memory.**
Three 2048 maps are imported Uncompressed (SidneyImportedHero.cs:108). Alex is protected, so this cannot be changed; it has to be budgeted for.

**Suspected (needs a live check)**
- **S1.** Double-clicking **Begin** or **Continue** could start two `Begin` coroutines (no guard; `started` is only set at the end). That would mean two autosave loops.
- **S2.** The player gait constants (`AnimRate 1.6`, SidPlayer.cs:32, :167–169) were tuned for the heroes. Shorter bodies (finn, hips 0.39) may slide their feet. `SidStride` calibrates NPCs only.
- **S3.** Toy NPC and Leo/Mia prefabs have `standingHeightOffset` 0. Check that their feet sit on the ground when the player controller drives them.
- **S4.** In decorate mode, one Esc press may be handled twice (SidHome.cs:385 and SidGame.cs:142).
- **S5.** The "✕" close glyph probably isn't in Nunito and relies on OS font fallback.

### 4. Verdict per sub-system

| Sub-system | Verdict | Reason |
|---|---|---|
| `SidUI` kit, `SidScreenFit`, `SidModalLayout` | **Reuse**, extend | Consistent and code-built; add window, footer and key-hint helpers |
| `SidWindows` stack | **Refactor** | Make it the single owner of Esc for every surface |
| HUD prompt | **Refactor** | Key badge needs to be a parameter |
| `SidCharacter` | **Reuse** | Works for any humanoid body |
| `SidPlayer` root / CharacterController / camera | **Reuse** | Already separate from the visual model |
| `SidPlayer.SetHero` | **Replace** with `SetModel(id)` | — |
| `SidLooks` hero table and picker | **Replace** with a catalog and wardrobe browser | Keep `Apply` for `castId == "player"` only |
| `SidMenuStage` | **Refactor** | Spawn the display copy from the catalog instead of a fixed array |
| `SidMenu` creator | **Refactor** | Alex as default, plus "Change look" |
| `SidSave` | **Refactor additively** | Keep version 2; make the file replace atomic |
| `SidNet` look sync | **Refactor** | Append a model id string |
| Editor builders | **Refactor** | Builders plus an incremental installer |
| Input | **Reuse** | Centralise one key table (`SidControls`) |

### 5. Recommendations for Update 2.0

**Step 0.** Run `git lfs checkout` (no network needed; the objects are local) and confirm `git lfs ls-files` shows `*`. Do this before any Unity launch. Keep the hero byte-identity check from QUALITY-REPORT §3. Do **not** run `SidneyCharacters.Build`: it re-saves the hero prefabs (SidneyCharacters.cs:312, SidneyImportedHero.cs:95).

**Goal 1: Alex only**
1. Add a new `Editor/SidneyWardrobeInstall.cs`, modelled on `SidneyHeroScene.Refresh` (open scene → patch → save; no town rebuild). It should:
   - destroy the `hero_boy` and `hero_girl` children under `Player`
   - set `player.heroes = [Alex]` and `body = Alex`
   - remove `Display hero_boy` / `Display hero_girl` from the Title stage and set `stage.heroes = [Alex]`
   - set `SidNet.heroPrefabs = [hero_explorer]`
   - leave all hero assets untouched
2. Mirror the same change in `SidneyGameBuilder.cs:241–266` and `SidneyCozyTown.ConfigureTitleHeroes`. `ConfigureTitleHeroes` only adds objects and never removes stale ones, so it needs explicit removal.
3. Make `SidLooks.Heroes` contain only Alex, or rename the current table to `LegacyHeroes` and keep it only for mapping old saves.
4. Change every default to `"hero_explorer"` (SidData.cs, SidLooks.cs:26, the autoplay path).
5. Update the audits and tour: SidPolishAudit.cs:88–115, SidShots.cs:62, :101, :291–295, SidExpansionAudit.cs:45, SidQualityAudit.cs:34.

**Goal 2: wardrobe**

*Data*
- Add `public string modelId = "";` to `SidLook` and `public string modelId = "hero_explorer";` to `SidSettings`.
- Keep `version = 2` (D6). On load, if `modelId` is empty, set it to `"hero_explorer"`. Every legacy hero index maps to Alex; the user's save is already index 2.
- Make the save atomic with `File.Replace`.

*Catalog*
- Add `SidCharacterCatalog : ScriptableObject` at `Assets/Sidney/Resources/SidCharacterCatalog.asset`.
- Each entry: `{id, displayName, group (Hero/Neighbour/Visitor/Townsfolk), resourcePath, portrait, hipsHeight, ok, reason}`.
- Build it with an editor step that:
  - scans `Prefabs/Characters` plus `Expansion/Prefabs/{SidExpansionNeighbors.Ids}`
  - creates **prefab variants** under `Resources/PlayerModels/` so models load on demand and the original prefabs are never modified
  - takes names from `SidCast.Get(id)` and characters.json, with friendly names for folk
  - runs editor-side validation
  - renders only the *missing* folk portraits at 256 px, compressed (follow `StudioRenders`' existing skip rule at SidneyGameBuilder.cs:92)

*Swapping the model:* add `SidPlayer.SetModel(id)`, or a separate `SidAppearance` component on the Player root:
1. Stand up, then `CancelAction` and `Eat(false)`.
2. `Resources.Load` the entry and instantiate it inactive under the root at local identity.
3. Strip every MonoBehaviour except `SidCharacter` (the same pattern as `SidNet.SpawnAvatar`), plus Colliders, NavMeshAgent and NavMeshObstacle.
4. On the Animator: set `runtimeAnimatorController` to the player controller (captured from Alex's Animator in `Awake`), `applyRootMotion = false`, then `Rebind()`, and set `SidCharacter.animator`.
5. Run runtime validation:
   - `avatar.isValid && isHuman`
   - `GetBoneTransform` returns non-null for Hips, Spine, Chest, Head, both upper/lower arms and hands, and both upper/lower legs and feet. These are used by idle life, seat fitting, IK, eating and the first-person head.
   - `humanScale` between 0.35 and 0.8
   - renderer bounds height between 0.7 and 1.7 m, and XZ radius ≤ 0.45, so the existing capsule (1.7 / 0.3 / 0.87) stays valid. Do not resize the CharacterController.
6. Activate the model and restore state: `SetGrounded(true)`, `Swim(Swimming)`, and renderers hidden if in a vehicle or taxi. First-person hiding is handled automatically.
7. Destroy the previous instance, keeping the scene's Alex inactive for instant revert. Call `Resources.UnloadUnusedAssets()` when the wardrobe closes.
8. Save immediately: set both `modelId` fields, then `SaveNow(false)` and `SaveSettings()`.

*Wardrobe UI:* add `SidWardrobe`, built through the `SidWindows` stack (Window mode freezes player control).
- Group tabs, a scrollable `SidUI.Grid` of portrait tiles (lazy-load the portraits, destroy their sprites on close), and a right panel with name, group, a "Currently wearing" badge, **Confirm** (Primary) and **Cancel** (Secondary).
- For the preview, use an **in-world try-on**: `SetModel(previewId)` on the real player, framed by `SidCamera.Shot` in front of the player (the same pattern as `SidMenuStage.SelectCamera`). Cancel restores the saved model.
- This avoids RenderTextures and spare layers. Deferred rendering only partly supports light culling masks, so if a RenderTexture preview is used instead, it needs its own forward-path camera.

*Other hooks*
- Point `SidKind.Wardrobe` (SidGame.cs:194) and the shop route (SidWindows.cs:133) at `SidWardrobe`.
- The creator shows Alex with the name field plus a "Change look later at your dresser" note.
- `SidMenuStage.ShowTitle` spawns the display copy from `Settings.modelId`.
- In `SidNet`, append the `modelId` string at the end of `WriteLook`. In `ReadLook`, read it only if bytes remain, which keeps older clients compatible.
- Gate `SidLooks.Apply` to `castId == "player"`.
- Add `-sidneyWardrobeAudit` to `SidSave.Dir`.

**Goal 3: consistent UX**
- Add helpers: `SidUI.Window(title, sub, w, h)` with a standard footer (Secondary on the left, Primary on the right), `SidUI.KeyHint(key, text)`, and focus on the primary button via `EventSystem.SetSelectedGameObject`.
- Route Esc for every surface through `SidWindows`: pause, settings, minigames, title settings.
- Make the HUD prompt badge a parameter (`SidInteractable.key`).
- Create one `SidControls` table that feeds the pause Controls screen, the HUD hint, the phone Actions tab and the README.
- Unify title sizes: 46 Title for modals; the creator uses 42 and minigames 50.

**Pitfalls**
- Never hand-edit the 29.7 MB scene; it is regenerated, so make every change in both the builders and the installer.
- Never modify hero or player assets or shared materials (`r.materials`).
- Low memory: load one candidate at a time and unload after; with uncompressed portraits, about 53 MB if all were loaded at once.
- C: has 155 MB free. Keep Unity temp files on D:.
- The current build order is: lfs checkout → compile → `SidneyWardrobeInstall` → `PlayerOnly -LowMemory`.

### 6. Questions for you and Play Mode checks
- **Should Leo and Mia appear in the wardrobe as ordinary models?** Goal 1 (remove them) and goal 2 (any hero) conflict. I'd exclude them by default and unload their prefabs. Also: may the player wear a named neighbour (for example Nora) while that NPC is walking around town?
- In Play Mode, check for each body:
  - foot slide at walk and jog
  - feet on the ground (offset 0 bodies)
  - seat and ground-sit hips fit
  - emotes and IK
  - first-person eye height, and whether head updates continue with CullUpdateTransforms while the body is ShadowsOnly
  - blink (toy bodies only)
- Co-op between an old and a new build; double-click on **Begin**; Esc in a minigame.
- Any Expansion assets that weren't committed (for example the missing `Expansion/Animations` folder) before the LFS rewrite.