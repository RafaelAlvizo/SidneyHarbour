## NPC Models, Rigs and Animation Audit (read-only)

**Most important finding:** the working copy holds only Git LFS pointer stubs. `git lfs ls-files` lists 2,268 objects, all marked `-` (not checked out). Every `*.fbx` and `*.png` is a 131–133-byte pointer, for example `Assets/Sidney/Characters/folk_0.fbx` → `oid sha256:1ec0ee79…`. The real objects are in `.git/lfs` (2.6 GB). The pointer files were written at Oct 16 11:02, after `Library/ArtifactDB` (10:51). Opening Unity now would reimport every character, Meshy and animation FBX as broken data, and the generators would throw. Run `git lfs checkout` before any Unity run. I read the screenshots straight from `.git/lfs/objects`.

### 1. Files examined

- **Character editor code:** `Assets/Sidney/Editor/SidneyCharacters.cs`, `SidneyCharacterPolish.cs`, `SidneyMeshyExpansion.cs`, `SidneyStride.cs`, `SidneyAssets.cs`, `SidneyImportedHero.cs` (grep only).
- **Builder call sites:** `SidneyGameBuilder.cs` (53–67, 273–284), `SidneyCozyTown.cs` (424–433), `SidneyPolish.cs` (1810–1813).
- **Runtime:** `Scripts/Game/SidCharacter.cs`, `SidNPC.cs`, `SidWalker.cs`, `SidStride.cs`, `SidSettle.cs`, `SidTownLife.cs`, `SidDialogue.cs` (42–56), `SidCast.cs`, `SidExpansionNeighbors.cs`, `SidBuddy.cs`, `SidPerf.cs`.
- **Import metas:** `Characters/folk_0.fbx.meta`, plus parsed skeletons of `maggie`, `hero_*`, `player`. `Expansion/poppy/poppy.fbx.meta` (and greps of hazel, finn, cedar). `Animations/UAL1_Standard.fbx.meta`, `SH_Gestures.fbx.meta`, `SH_Bow.anim`.
- **Animation and prefab assets:** `SidneyCharacter.controller`, `Expansion/Prefabs/poppy.prefab`, `Characters/characters.json`.
- **Tools:** `Tools/prepare_meshy_expansion.py`, `inspect_meshy_weights.py`, `normalize_animations.py` (legacy, targets `Assets/Harbor`), `Tools/art_scripts/art/make_characters.py` (skeleton, weights, arms).
- **Reports:** `QualityPass/QUALITY-REPORT.md`, `AUDIT.md`, `animator-diagnose.txt`, `runtime/quality-audit.txt`, `calm-idle-preview.log`, `MeshyExpansion/installation.txt`, `rig-islands.json`, `rig-correction.log`.
- **Screenshots (via LFS):** `expansion-after/new-neighbours.png`, `pose-bc-front.png`, `rig-compare-1.png`, `MeshyExpansion/poppy-prepared.png`, `runtime/closeup-poppy.png`, `townsfolk-idle-front.png`, `neighbours-walking-side.png`.

### 2. How it works now

**Character sources**
- **Procedural chibi cast and townsfolk** (12 named cast, `folk_0..19`, heroes, `player`) come from `make_characters.py`.
  - Skeleton is fixed (lines 31–55): `ARM_Z=.73`; shoulder → UpperArm head at x `.145`, elbow `.275`, wrist `.40`, hand `.48`; Hips at `.46`.
  - Arms are modelled as capsules along that same axis (1187–1210). Weights come from `arm_w` (441–448).
  - The bind pose is an exact T-pose. The parsed `folk_0`/`maggie`/`hero_*` metas give upper-arm elevation 0.0°, forward 0.0°, upper arm 0.130 m, forearm 0.125 m.
- **Meshy NPCs** (`poppy`, `hazel`, `finn`, `cedar`) are prepared by `prepare_meshy_expansion.py`.
  - `rig()` (43–163) builds 22 bones from fixed height fractions. `ARM_JOINTS` (line 41) sets pit/elbow/wrist per character, e.g. Poppy `.135/.175/.215`.
  - Every arm bone runs along pure ±X at y=0, z=`shoulder` (lines 53–56).
  - Weights are banded by |x| and z thresholds over connectivity islands (90–93, 117–157); there are no geometric or heat weights.
  - Export is a T-pose bind (365).
- **Avatars**
  - Cast: `SidneyCharacters.FixAvatars` (71–100) maps bones by identical name and takes `hd.skeleton` from the imported transforms (line 89). Twist 0.5, stretch 0.05.
  - Meshy: `SidneyMeshyExpansion.BuildAsset` (96–111) does the same.
  - `SidneyAssets.OnPreprocessModel` (31–64) forces Humanoid + CreateFromThisModel for `/Characters/`, `/Animations/` and the 4 Meshy ids.
- **Animation source**
  - Quaternius `UAL1_Standard.fbx`: 44 clips, Humanoid, T-pose bind (upper arm +0.5°).
  - `SH_Gestures.fbx` (Wave, Clap, Cast, Point) is on a full-size T-pose rig.
  - `SH_Cheer`/`Bow`/`Shrug`/`Stretch.anim` are Idle_Loop clones with edited muscle curves (`SidneyCharacterPolish.BuildGestures` 14–51).
  - `OnPreprocessAnimation` (79–92) bakes all root motion into the pose (`lockRoot*`, `keepOriginal*` true) with `heightFromFeet` off.
- **Controller** `SidneyCharacter.controller` (guid `1d99…`), built by `BuildController` (165–272), which deletes and recreates it (176):
  - One layer, IK pass on, 23 states, 67 transitions, Foot IK off on all states.
  - Locomotion 1D tree on `Speed`: Idle_Loop 0, Walk_Loop 1.35, Jog_Fwd_Loop 3.3, Sprint_Loop 5.8.
  - States: Talk(Idle_Talking_Loop), SitEnter/Sit/SitTalk/SitExit, Kneel(Fixing_Kneeling), Dance, Swim, JumpStart/Loop/Land, Down(Death01).
  - Gestures, tag "Gesture", `ActId` 1–10: Interact, PickUp, Wave, Clap, Cast(0.8×), Point, Cheer, Bow, Shrug, Stretch.
  - There are no turn, stop or start states and no upper-body layer.
  - Unused UAL clips include `Walk_Formal_Loop`, `Crouch_*`, `Push_Loop`, `Spell_*`.
- **Shared with protected heroes:** all 40 humanoid prefabs reference this controller, including `hero_boy`, `hero_girl`, `hero_explorer`, `player` and the 4 Meshy prefabs (`poppy.prefab:591`).
  - `SceneOnly` → `SidneyGameBuilder.Build` (60) → `SidneyCharacters.Build`, which re-saves every prefab including the heroes and calls `SidneyImportedHero.Build` (33).
- **Runtime chain**
  - `SidNPC`/`SidWalker` move with a NavMeshAgent that drives position and rotation directly; there is no root motion anywhere.
  - Each frame they call `SidStride.Drive(body, agent.velocity.magnitude, walkSpeed, jogSpeed)` (SidNPC 239/259, SidWalker 306/330).
  - `Drive` (SidStride 17–38) sets `Speed` (smoothed in `SidCharacter.Move` 48–52) and sets `animator.speed` unsmoothed, capped at `MaxRate=1.8`.
  - `walkSpeed`/`jogSpeed` come from `SidneyStride.For` (planted-foot measurement; installation.txt: walk 0.36–0.43, jog 1.84–2.30 m/s).
- **`SidCharacter`**
  - LateUpdate (162–201) shifts hips by `standingHeightOffset` (Meshy 0.037; cast/folk 0) or onto seats.
  - `IdleLife` (134–156) adds chest/head sway. `OnAnimatorIK` (203–261) handles grass-sit, umbrella and eating IK plus look-at.
- **Facing**
  - `SidNPC` talking: `RotateTowards` 240°/s (236–246). Wave: 300°/s (250–256). Arrival yaw: 180°/s (266).
  - `SidWalker.Face` uses a slerp at rate 5/s (398–402).
  - `SidDialogue.Begin` snaps the player's rotation in one frame (51).
  - `SidSettle` (13–30) lerps position and rotation onto seats.
- **Agent settings**
  - SidNPC: speed 1.15–1.35, angular 300, acceleration 4, stop 0.25.
  - SidWalker: 1.05–1.45 (joggers 2.9–3.4), angular 360, stop 0.4, priority 30–69.
  - All agents use `LowQualityObstacleAvoidance`.

### 3. Defects and root causes

**PROVEN: the bind/avatar T-pose is not the cause.** Every source and target avatar is a true T-pose: UAL +0.5°, SH_Gestures −1.0°, the cast 0.0°, and Meshy LeftShoulder rotated −90°Z with identity children (horizontal). There is no A-pose vs T-pose retarget mismatch.

**A. Meshy arm problem (Poppy, Hazel, Finn, Cedar). Visible in `new-neighbours.png` and `closeup-poppy.png`.** Symptoms: a horizontal sleeve "shelf", forearms kinked out at the cuff, hands hovering.

1. **PROVEN, Poppy's joints are on the wrong anatomy.** In `rig-islands.json`:
   - The shirt ends at x=.22H. The bare forearm+hand island spans x .206–.374H.
   - `ARM_JOINTS` puts the elbow (.175) and wrist (.215) inside the sleeve.
   - So the "Hand" bone carries the whole bare forearm: .159H ≈ 0.235 m. Compare Cedar .108H and Finn .096H.
   - The real elbow never bends. Any wrist muscle swings a 23 cm lever, e.g. the idle's `Hand In-Out` −0.33 and Shrug's `Forearm Twist` ±0.5.
2. **PROVEN, the mesh arm is off the bone axis.**
   - Poppy's bare-arm island sits at y .027–.110H: centre ≈ 10 cm in front of the y=0 bone line, about a 24° forward sweep.
   - The other three are about 2.5–3 cm in front.
   - The rig ignores this (lines 53–56), so every twist or bend rotates geometry on an offset lever, giving the "detached" look.
3. **STRONGLY SUSPECTED (visual evidence plus code), the shoulder pivot is too far out and skinned as a rigid band.**
   - The UpperArm head sits at pit = .135–.16H from the midline. Compare the procedural cast at ≈.107H.
   - The sleeve cap inside `pit−.025` gets zero arm weight: `arm_t` (143) is torso, plus at most 55% Shoulder bone on the top (132–133).
   - When the arm drops, the cap stays horizontal and the arm hangs from outside the torso.
   - The Blender relaxed-pose renders (`rig-compare-1` rows 2–3, `poppy-prepared.png`) already show this before Unity.
4. **PROVEN, the claimed "−80° arm-down" fix is dead code.**
   - `SidneyMeshyExpansion.cs:104` tests `humanName=="Left Upper Arm"`, but `HumanTrait.BoneName` gives `"LeftUpperArm"`. The meta stores `humanName: LeftUpperArm`, and `FixAvatars` relies on the space-free names.
   - Result: `poppy.fbx.meta` has `LeftUpperArm limit … modified: 0` in all three commits (0aeeda5, fa783f3, c2ba766).
5. **PROVEN, the "calm idle" override was never generated.**
   - `Assets/Sidney/Expansion/Animations/` does not exist.
   - `poppy.prefab` `m_Controller` is the shared controller guid.
   - `calm-idle-preview.log` stops after 107 lines of startup, so the run never executed.
   - QUALITY-REPORT §2/§3 claims about the arm-limit and override fixes are not what ships.

**B. Shared idle on chibi bodies, all NPCs, mild on the procedural cast. PROVEN data, suspected interpretation.**
- Idle_Loop muscles (read from the `SH_Bow.anim` clone): `Arm Down-Up` −0.48…−0.50, `Shoulder Down-Up` −0.34…−0.52, `Forearm Stretch` 0.60–0.65, `Hand In-Out` −0.33, `Upper Leg In-Out` 0.22.
- Muscle-space retargeting keeps joint angles, not hand-to-body clearance. Chibi torsos are proportionally much wider than the UAL mannequin's, so the same angles read as arms out and a wide stance (report: "20–30° out, Mia included").
- Default limits (Arm −60°, Shoulder −15°) also cap how far an arm can drop.
- The fix belongs in NPC clip variants. Changing the shared clip or controller would also change the heroes.

**C. Gait and foot sliding. PROVEN.**
- Agent speeds of 1.05–1.45 m/s are about 3× the bodies' natural walk ground speed (0.36–0.43 m/s).
- `MaxRate=1.8` caps the cadence, so NPCs run a permanent walk/jog blend (about 16% jog) and still slide 0.29 m/s, 24% of walking speed (`quality-audit.txt`).
- `animator.speed` is set from raw `agent.velocity` each frame with no smoothing, so cadence jitters under avoidance. It also jumps from about 1.5 to 1 at v<0.05 (SidStride 26, 37).

**D. Turning, stopping and facing. PROVEN by code.**
- No turn animation exists. The agent rotates the root at 300–360°/s while walking.
- Talk, wave and arrival turns are pure root rotation at 180–300°/s, or a slerp, with feet planted, which reads as spinning on the spot.
- Stops are `isStopped` toggles (SidWalker 303, SidNPC 238/252) with no braking curve.
- **SUSPECTED:** a visible pop on stop; needs a live check.

**E. Grounding. SUSPECTED.**
- Clips are baked with "Based upon Original" Y and Foot IK is off, so feet height depends on retargeted leg proportions per clip.
- Only Meshy bodies get a measured offset, and from a single idle sample at 0.4 s (`ConfigurePerson` 204–216). Cast and folk use 0.
- `SidCharacter.OnAnimatorIK` zeroes foot IK every frame (227–228), so any other foot-IK component on the same Animator would be overwritten.

**F. Pipeline hazards. PROVEN.**
- `SidneyCharacters.Build` runs on every `SceneOnly`. It deletes and recreates the shared controller and re-saves the hero prefabs, so any edit there touches the heroes.
- `walkSpeed` calibration uses `Walk_Loop`/`Jog_Fwd_Loop` only, so Talk and Sit poses are never measured.

### 4. Verdict per sub-system

| Sub-system | Verdict | Reason |
|---|---|---|
| Procedural cast / townsfolk models and rig (`make_characters.py`) | **Reuse** | Clean T-pose, joints on the geometry. |
| Meshy rig and weights (`prepare_meshy_expansion.rig`) | **Replace** | Fixed-fraction joints, band weights, bones off the mesh axis. |
| Avatar import (`BuildAsset` human branch, `FixAvatars`) | **Refactor** | Fix or remove `ArmLimit`. Keep the T-pose skeleton approach. |
| UAL / SH clips | **Reuse** the clips | Use them through NPC-only variants. |
| `SidneyCharacter.controller` | **Keep untouched** | Shared with the heroes. |
| NPC state machine | **New** NPC-only controller | An override controller cannot add states or layers. |
| `SidStride` | **Replace** | Stride-matched agent speed with smoothed rate, or root motion. |
| `SidNPC` / `SidWalker` steering and facing | **Refactor** | Schedules and behaviour are fine; motion and turning are not. |
| `SidSettle`, `SidTownLife`, `SidneyStride.Measure` | **Reuse** | Working as intended. |
| `SidCharacter` | **Reuse** | Change it only additively behind an NPC flag; it is shared with the heroes. |

### 5. Recommendations for Update 2.0

1. **Restore the LFS working copy first** with `git lfs checkout`. Then confirm the hero FBX, meta and prefab hashes still match HEAD.
2. **Re-rig the Meshy NPCs** (`prepare_meshy_expansion.py`, then `SidneyMeshyExpansion.Install`):
   - Derive the shoulder, elbow and wrist from mesh landmarks per island. For Poppy, the wrist should be about .30–.31H inside the bare island, not at the cuff.
   - Lay the arm bones along a line fitted through the arm-island centroids, so the forward sweep is in the bind.
   - Then pass a corrected T-pose (arms rotated into the frontal plane) in `HumanDescription.skeleton` (`BuildAsset` 108). This is the scripted "Enforce T-Pose".
   - Replace the |x| bands with distance-to-segment weights or Blender `ARMATURE_AUTO` per island, keeping the head/legs island locks. Move the pit inward to the armpit seam.
   - Keep the relaxed-pose renders (368–385) as the acceptance check.
3. **Remove `ArmLimit`, or fix it** to compare against `HumanBodyBones.LeftUpperArm.ToString()`. Prefer clip offsets over limits, because limits rescale every clip.
4. **Add a new `Editor/SidneyNpcAnimation.cs`**, run after `SidneyCharacters.Build` and before `Install`. It should:
   - **Copy the clip library:** copy `UAL1_Standard.fbx` to `Assets/Sidney/Animations/NPC/UAL1_NPC.fbx`. Add an `OnPreprocessAnimation` branch for that path: `heightFromFeet=true`, and root motion not baked for the walk/jog clips if you choose root motion.
   - **Generate per-archetype variants** (procedural chibi, each Meshy body) into `Animations/NPC/*.anim`: Idle, Walk (consider `Walk_Formal_Loop`), Talk, SitIdle, SitTalk. Add arm Down-Up, Forearm and Upper Leg In-Out offsets computed from each prefab's torso half-width so the hand clears the body by a margin. This reuses the `CalmIdle` logic (`SidneyMeshyExpansion` 221–248).
   - **Build `SidneyNPC.controller`** with the same parameter names, so the `SidCharacter` API keeps working:
     - Base layer: locomotion tree on a stride-normalised parameter.
     - New states: TurnL and TurnR (stepping in place at low playback rate), plus Start/Stop.
     - Foot IK on the locomotion and idle states.
     - An upper-body layer with an `AvatarMask` for the Talk gestures (Point, Clap, Wave, Shrug).
     - A Sit sub-machine.
     - One `AnimatorOverrideController` per archetype.
   - **Assign it to NPCs only:** in `SidneyCharacters.BuildPrefabs` (293–294) for ids not in `SidLooks.Heroes`/`player`, in `ConfigurePerson` (201–202), and in the builder call sites listed in section 1.
5. **Add a runtime `SidNpcMotor`** and call it instead of `SidStride.Drive` in SidNPC (239, 259) and SidWalker (306, 330):
   - Set `agent.updateRotation=false`.
   - Agent speed ≈ 1.4–1.6 × `walkSpeed` (about 0.55–0.65 m/s) for walkers; joggers use `jogSpeed`.
   - Smooth both the parameter and `animator.speed`.
   - Cap the turn rate at about 150°/s scaled by speed. Above about 60° at low speed, stop and play the turn state.
   - Ramp down on `remainingDistance` instead of hard `isStopped`.
   - Use MedQuality avoidance near the player, LowQuality when far, and set priority by state.
   - Alternative: root motion with `agent.updatePosition=false` and `OnAnimatorMove` synced to `agent.nextPosition`.
6. **Conversation facing:** in SidNPC (236–246) and the SidWalker chat (309), turn the head first via `lookTarget`, then the body through the turn state. Do not change `SidDialogue`'s player snap (that is hero behaviour).
7. **Grounding:** bake `standingHeightOffset` for every NPC prefab per clip, or add ground-raycast foot IK. Either goes into `SidCharacter.OnAnimatorIK` behind an `npc` flag, because the else-branch reset (227–228) would override a separate component.
8. **Persist per-body metrics** (walk/jog speed, arm offsets, ground offset) in `SidNPC`/`SidWalker` fields or a generated `Resources/sidney_npc_bodies.json`. Nothing needs to go in the save file.
9. **Memory limits:** run the generators in separate batch steps without the big scene open, keep one clip set per archetype, and keep the clip compression default.

### 6. Open questions and Play Mode checks

- Measure idle and walk arm, elbow and stance angles per body before and after (`SidneyMeshyExpansion.PoseNumbers`). Unity's muscle-zero mapping and how target limits behave should be confirmed live.
- Check foot contact for cast/folk (offset 0) on Idle, Walk, Talk and Sit, and whether walk/jog blending keeps foot phase.
- Check whether `isStopped` brakes or pops in this Unity version, and whether there is avoidance jitter in dense chats and dances.
- Confirm Poppy's forward arm sweep exists in the source Meshy FBX (`ArtSource/MeshyExpansion`), not only in the prepared mesh.
- After assigning the NPC controller, confirm the hero prefabs, controller GUID and hero tour frames are still identical.
- Confirm the `Library` cache is valid after the LFS restore, i.e. no forced reimport of the heroes.