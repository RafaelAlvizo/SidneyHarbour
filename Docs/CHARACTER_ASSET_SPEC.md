# Character asset specification

How to make a new playable character that the game can rig automatically, and how to add it.
Reference character: **Woodland Wanderer** (`woodland_wanderer`), the first one made this way.

A playable character is **one complete model**: body, clothes and hair in a single mesh with a single painted
texture. Nothing is swapped on it in the game. Players pick a character and may change its colours: hair (with the
eyebrows), beard (when the character has one), skin, and eyes. The game makes the skeleton itself, so every
character moves with the same animations.

---

## 1. What to deliver

One folder per character, anywhere under `D:\WORK\VIDEOGAMES\Assets`, containing:

| File | Required | Notes |
| --- | --- | --- |
| `<name>.fbx` | yes | The model. **Unrigged** (no armature, no animation). One mesh is best; several meshes are joined. |
| `<name>.png` | yes | Painted colour (base colour / albedo). Same file name as the FBX. 2048 × 2048. |
| `<name>_normal.png` | no | Tangent-space normal map. Used at 1024 × 1024. |
| `<name>_metallic.png`, `<name>_roughness.png` | no | Ignored. Characters use one matte finish. |

This is exactly what Meshy's "FBX + textures" download contains, so a Meshy export can be dropped in unchanged.

**The model that is used is the textured one.** An extra `.fbx` in the folder without its own `<name>.png` beside
it (for example an untextured T-pose "generate" export) is ignored: it has no colours and no UVs, so it cannot be
the character, and a model made in a separate generation is a different sculpt even when it looks alike. Such a
file is still useful as a reference: the shoulder height of the Woodland Wanderer's skeleton was checked against
its T-pose export.

## 2. Rules for the model

These are what let the automatic rig work. A model that breaks one of the **must** rules either fails with a clear
message or needs a manual setting (section 6).

### Pose (most important)

- **Must** stand upright in a **T pose** (arms straight out to the sides, level, palms down) or an **A pose**
  (arms straight, held away from the body at roughly 30 to 45 degrees, palms toward the thighs). The script tells
  the two apart by the width of the export (set `"pose"` if it guesses wrong).
  - **T pose is the better one**: the arms are clear of everything, the game's own bind pose is a T pose, and
    nothing has to be cut or raised. Long hair, skirts, coats and bags beside the hips are no trouble in a T pose.
    The four characters after the Woodland Wanderer were made this way.
  - An A pose is read by following the arms as they hang; the script raises them to the T pose itself.
- A pose: **must** have a clear gap of air between each arm and the body, all the way from the hand up to the
  armpit. The hands must not touch the hips, pockets, a skirt, a coat or a bag.
- T pose: the arms **must** be clear of the body, the clothes and the hair from the fingertips in to the armpit
  (hair may lie on the shoulders, not on the forearms).
- **Must** have the legs apart with a visible gap between them up to the crotch (trousers, shorts, bare legs).
  Skirts, dresses and long coats are accepted: the legs are then rigged by position and the skirt follows both legs.
- **Must** be symmetric in stance: both feet flat on the same ground, weight even, no step forward, no hip tilt.
  (A T-pose export whose upper body sits a few centimetres to one side of its legs is straightened by the script:
  the manifest then has `"straightened"` in the character's notes. Golden Meadow Doll needed it.)
- **Must** face straight forward with the head level (no head turn or tilt). The whole face must be visible.
- Fingers together (mitten or relaxed hand). There are no finger bones: each hand moves as one piece.
- Nothing held in the hands, nothing attached that crosses from one body part to another (a strap from shoulder
  to hip is fine; a scarf end resting on an arm is not).

### Head and hair

- Hair is **part of the mesh** (sculpted on the head). No separate wig file.
- Short hair (it ends at or above the shoulders) moves rigidly with the head.
- **Long hair** (down the back, over the shoulders) is accepted **in a T-pose export**: above the chin line it is
  rigid on the head, below it the hair goes over to the body it lies on, so it stays on the shoulders and the back
  when the head turns, and the arms never drag it. There is no strand physics: the arms pass through curls that
  hang beside the body. Expect to set `hairFloor` (section 6) so the whole length counts as hair.
- The hair colour **should be clearly different from the skin colour** (the game tells them apart by colour).
  Blonde or sandy hair on fair skin is read by its palette instead (every shade seen at the back of the head
  against the shades seen on the face): it works, but look at the `mask_*` pictures with extra care.
- Eyebrows are recoloured with the hair. A beard or moustache gets **its own colour choice** in the game: it is
  found as the hair-coloured paint on the front of the face below the eyes.
- Hats, hoods and helmets: allowed, but then the hair cannot be recoloured. Set `"hair": false` for that character
  so the hat is not tinted.
- Eyes: open, with visible **eye white** on at least one side of each iris. The eye white is how the eyes are
  found. Closed eyes, sunglasses or solid black eyes are accepted, but the eye colour then cannot be changed.
  The dark line drawn round the eye and the pupil keep their colour; the whole iris takes the chosen one (a dark
  iris with a bright crescent becomes a deep and a bright shade of it).
- Avoid pure white or pale grey hair in the source (it is mistaken for eye white). Paint it a colour; players can
  still choose white in the game.

### Skin and clothes

- Bare skin must be **one consistent skin colour** on face, neck, hands, arms and legs. Blush, lips and soft shade
  are fine.
- Clothes **must not be skin-coloured** where they touch skin (a beige glove on a beige hand cannot be told apart).
- Avoid clothing in the hair's exact colour **touching the hair** (a brown hood under brown hair).
- Any proportions are accepted (big-headed chibi, taller cartoon). The body is measured, not assumed.

### Mesh and texture

- Any triangle count. The game mesh is reduced to **30 000 triangles** automatically (the face keeps more).
- One UV set, one material, one colour texture. UVs are kept as they are.
- The mesh must be closed where it matters: no missing back of the head, no open sleeves showing the inside.
- Real-world scale and position do not matter. The model is scaled to the height in `characters.json` and stood
  on the ground.

### Meshy settings that work

Text or image to 3D, then **Texture**, then download **FBX**. Ask for the pose in the prompt, for example:
`full body, standing A-pose, arms straight and held away from the body, legs slightly apart, facing forward,
symmetrical`. Do **not** use Meshy's own rigging or animation. Check the preview from the side and the back for
arms fused to the body before downloading.

## 3. Adding a character

1. Put the folder under `D:\WORK\VIDEOGAMES\Assets`.
2. Add a row to `Tools/characters.json`:

   ```json
   { "id": "harbor_baker", "name": "Harbor Baker", "source": "Meshy_AI_Harbor_Baker_texture_fbx", "height": 1.5 }
   ```

   - `id`: lowercase letters, digits and `_`, at most 33 characters. **Permanent**: saves and the network carry it.
     Never rename or reuse one.
   - `name`: shown on the character's tile.
   - `source`: the folder (or the `.fbx`) relative to `sourceRoot`.
   - `height`: metres from the soles to the top of the hair. Woodland Wanderer is 1.5; Alex is 1.45. Keep new
     characters between 1.3 and 1.6 so they fit doors, seats and vehicles.
   - The order of the rows is the order of the tiles. The first row is the default character.
3. Prepare, install, check, build:

   ```
   Toolchain/bpy-venv/Scripts/python.exe Tools/prepare_character.py harbor_baker
   Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyAvatars.Install -LogDir Reports/Sidney/Characters -LogName install-unity.log
   Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyAvatarPreview.Run -Graphics -LogDir Reports/Sidney/Characters -LogName preview.log -ExtraArgs @('-sidneyPreview','harbor_baker,hero_explorer')
   Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory
   Tools/test_customizer_on_d.ps1
   ```

   Run from the repository root (`SidneyHarbor\SidneyHarbor`), one Unity at a time. No code changes are needed: the
   selector, the save, the closet and online play read the catalog.

### Another outfit for a character

An outfit is a complete model of the same character in other clothes, made to the same rules. Give it a row of its own
that names its character:

```json
{ "id": "harbor_baker_apron", "name": "Harbor Baker", "outfit": "Striped Apron", "outfitOf": "harbor_baker", "source": "Meshy_AI_Harbor_Baker_Apron_texture_fbx", "height": 1.5 }
```

- `outfit`: the name on its card in the Outfit tab. Give the character's own row an `outfit` too (what it wears there).
- `outfitOf`: the character's `id`. The row is then listed on that character's Outfit tab, not among the characters.
- `name` and `height`: the character's own, so changing clothes changes neither. A hat counts in the height: with one, set
  the height so the eyes stay where they are in the other outfits.
- The passport shows the character's portrait whatever the outfit. The portraits are drawn by hand
  (`Assets/Sidney/Resources/UI/Profile/Avatars/<id>.png`); a character without one has an empty photo.

Then the same steps: prepare, `Tools/complete_hair_masks.py <id>`, `Tools/limit_masks.py <id> --preview out.png`, install,
check, build. Look at the preview: under a deep skin tone and pink hair no clothing may change colour. Where it does, give
the row `skinZones` (or `hat`, `whites`, `streaks`…; all explained at the top of `Tools/limit_masks.py`) and run the three
mask steps again. Clothes in cream, tan or camel and white shirts under grey hair nearly always need it.

## 4. What to look at before accepting a character

`prepare_character.py` writes check pictures to `Reports/Sidney/Characters/prepared/<id>_*.png`. Look at them in
this order; each one answers one question.

| Picture | Must show |
| --- | --- |
| `landmarks_front`, `_side`, `_back` | Blue line at the chin, pink line at the crotch, light blue at the armpits. Left arm red and right arm green from fingertips to armpit, nothing else red or green. Violet covers all the hair and beard and nothing else. |
| `mask_face`, `mask_front`, `mask_back`, `mask_head_side` | Skin painted blue, irises green, hair pink, beard orange. No blue on clothes, no pink on clothes, no green outside the irises, eye whites untouched. |
| `tint_hair_*`, `tint_beard_*`, `tint_skin_*`, `tint_eyes_*`, `tint_all_changed` | Each recolour looks clean: no patches of the old colour, no colour leaking onto neighbours. |
| `tint_eyes_*_close` | The eyes close up: the whole iris recoloured, the pupil and the line round the eye still dark, the eye white still white (also with a darker skin: `tint_eyes_teal_skin_tan_close`). |
| `tpose`, `tpose_back` | The bind pose: arms level, no web of cloth between arm and body, shoulders not caved in. |
| `skeleton_front`, `skeleton_side` | The skeleton inside the body (T-pose exports, or `--bones`): every joint inside the part it moves, the shoulder joints inside the shoulders at the arms' height, the leg bones down the middle of the legs, the spine in the middle of the body. |
| `idle`, `stride`, `sit`, `reach`, `look`, `look_back` | Simple test poses. `look` turns the head: the hair must stay whole and on the head. |
| `hold`, `hold_back` | Both arms forward and down, as when sitting or driving. With long hair: no lock and no strip of hair may come away with an arm. |

Then `Reports/Sidney/Characters/install.txt` (one line per character with its measured height, ground offset and
the longest stretched edge in each animation) and the preview sheet
`Reports/Sidney/Characters/preview/<id>.png`: the character in the game's real idle, walk, jog and sitting clips,
from the front, side and back, with Alex beside it as the reference.

With long hair, look at the **sitting and driving** cells first: a lock drawn out into a spike towards an elbow or
a hip means hair is following an arm (it must never: check `stretched_arms_forward` in the notes and the `hold`
pictures), and a spike at a hand means a finger was left out of the arm (`*_hand_completed`).

Walking hides shoulder problems. Also render the hard poses once per new character and compare with Alex:

```
Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyAvatarPreview.Run -Graphics -LogDir Reports/Sidney/Characters -LogName preview.log -ExtraArgs @('-sidneyPreview','harbor_baker,hero_explorer','-sidneyPreviewSize','560x700','-sidneyPreviewOut','Reports/Sidney/Characters/preview/hard','-sidneyPreviewPoses','A_TPose@0.0,SH_Wave@0.5,SH_Cheer@0.5,SH_Stretch@0.5,Sitting_Idle_Loop@0.3,Driving_Loop@0.5,Idle_Loop@0.4,Walk_Loop@0.25')
```

The arms must leave the body at the shoulders (not the chest), a waving hand must reach head height, and the
seated thighs must come up level.

The installer refuses a character whose feet are off the ground, whose legs cross, whose skin tears in an
animation, whose skeleton is incomplete, or **whose posture differs from Alex's**: it plays the T pose, idle,
walk, sitting and landing clips on the new character and on Alex and compares how far the hips tip. More than 2.5
degrees apart is a failure; the report line ends with "posture within N deg of Alex".

## 5. What the pipeline produces (the template)

Every character gets the same parts, so adding one never needs code:

- **Skeleton, 22 bones**, named after Unity's humanoid bones and imported as a Humanoid avatar:
  `Hips, Spine, Chest, UpperChest, Neck, Head`, and on each side
  `Shoulder, UpperArm, LowerArm, Hand, UpperLeg, LowerLeg, Foot, Toes`.
- **Bind pose**: an exact T pose. Each leg is one straight vertical line hip, knee, ankle with the foot pointing
  forward (Unity twists a leg whose knee is off that line). A T-pose export keeps the pose it was made in; an
  A-pose export has its arms raised.
- **Tile picture pose**: an A-pose export is pictured as it was made; a T-pose export after the rig, with its
  arms lowered, so every tile shows a character standing at ease.
- **Skeleton layout**. A humanoid animation stores no bone rotations: Unity works the pose out again for every
  skeleton, so where the joints sit in the bind pose decides how the character holds itself in every clip. These
  rules are why each character stands and moves like Alex. They were measured on bare skeletons
  (`SidneyRigLab`), are built into the script, and the installer checks the result:
  1. Hips, spine, both shoulder joints and both hip joints lie in **one frontal plane**. Unity reads the body's
     upright from the line hip joints → shoulder joints; shoulders a few centimetres behind the hips make every
     animation pitch the whole body forward.
  2. The spine joints sit at **22 %, 55 % and 84 %** of the way from the hips to the shoulder joints, as Alex's do.
  3. Each **collarbone is 41.8 % of that hip-to-shoulder height long** and ends at the shoulder joint, so its inner
     end sits near the breastbone. A shorter collarbone tips the whole body backwards by several degrees.
  4. The shoulder joint is **inside the shoulder**, one arm radius under the top of the shoulder on the arm's own
     line (where the arm's axis runs in a T pose), and never outside the body's outline. At the armpit the arm
     hinges like a flipper and a raised hand barely reaches the chin.
  5. The hip joint is the **middle of the thigh** where it leaves the body, and the leg is one straight line from
     there through the knee to the ankle. A hip joint beside the thigh makes legs that come together overlap and
     pinch at the crotch.

  What does **not** change the posture (so it follows the model freely): how far apart the legs stand, the length
  of the arms, the height of the neck and head, the feet.
- **Skin weights**: at most 4 bones per vertex. The head and everything belonging to it (hair, beard, anything
  hair-coloured that hangs below the chin) is 100 % on the `Head` bone, so hair cannot stretch, float or sink
  into the face. Long hair (T-pose exports) is on the `Head` bone down to the chin line and goes over to the
  spine bones of its own height below it; the arm bones never carry hair. To keep it so, long hair is rigged
  wider than it is recoloured (the manifest's notes count each step): the darker undersides of the locks
  (`hair_shade_vertices`), whatever rests on an arm beyond the armpit without being arm
  (`hair_resting_on_arms`) and the clefts between locks (`hair_islands`) all count as hair; the hair is cut free
  of the sleeves it rests on and both cut faces are closed (`arms_freed_from_hair`); and on the game mesh the
  hair's weights are set again by that rule alone (`long_hair_reweighted`).
- **Stretch check**: `stretched_arms_forward` in the notes is the number of triangles that an edge of grows by
  more than 2 % of the height when both arms come forward and down (the `hold` pictures). 0 to a handful is
  cloth giving at the armpits; dozens mean something follows the arms that should not.
- **Mesh**: one skinned mesh, about 30 000 triangles, original UVs.
- **Textures**: `<id>_color.png` (2048), `<id>_normal.png` (1024), `<id>_mask.png` (2048, with alpha).
- **Mask channels**: R = skin, G = iris, B = hair with the brows, alpha = 1 − beard. Soft edges, drawn per texel
  from the painted texture, at the texture's own size (2048). The `Sidney/Avatar` shader recolours each channel and
  leaves everything else alone.
- **Reference colours** measured from the texture (`skinRef`, `eyeRef`, `hairRef`, `beardRef`): what "Original"
  shows in the game, and what a chosen colour is scaled against.
- **Tile picture**: `Resources/Avatars/Thumbs/<id>.png`, 512 × 640, transparent.
- **Prefab**: `Resources/Avatars/Characters/<id>.prefab`, and a row in `Resources/SidAvatarCatalog.asset`.

Files:

| | |
| --- | --- |
| Registry | `Tools/characters.json` |
| Rig, masks, textures, tile picture | `Tools/prepare_character.py` |
| Prepared assets | `Assets/Sidney/Avatars/Characters/<id>/`, `Assets/Sidney/Avatars/characters_manifest.json` |
| Unity install and rig acceptance | `Assets/Sidney/Editor/SidneyAvatars.cs` |
| Skeleton layout experiments (bare skeletons against Alex) | `Assets/Sidney/Editor/SidneyRigLab.cs` |
| Preview sheets | `Assets/Sidney/Editor/SidneyAvatarPreview.cs` |
| Recolouring shader | `Assets/Sidney/Shaders/SidneyAvatar.shader` |
| Colour lists (hair, skin, eyes) | `Assets/Sidney/Scripts/Game/SidAppearance.cs` |

## 6. When the automatic result is wrong

Add any of these to the character's row in `characters.json` and prepare again. All heights are fractions of the
character's height (0 = soles, 1 = top of the hair); read them off the `landmarks` pictures.

| Setting | Use it when |
| --- | --- |
| `"neck": 0.64` | The blue chin line is in the wrong place (a long beard, a high collar, a hood). |
| `"crotch": 0.27` | The pink line is wrong, or the character wears a skirt or long coat and the legs bend too high or too low. |
| `"armpit": 0.46` | The arms were not followed up to the armpit (light blue line far from the real armpit). |
| `"hair": false` | Hat, hood, helmet or bald head: nothing should be recoloured as hair. |
| `"eyes": false` | Something other than the eyes is being recoloured as iris. |
| `"hairFloor": 0.50` | Clothing below the chin is being recoloured as hair (raise it), or long hair is cut off (lower it). |
| `"beard": false` | Something on the lower face that is not a beard is offered as one (a brown scarf over the chin, a pipe, lips and lashes of the hair's colour). What is not joined to the hair beside the face is then left alone by the hair colour too. |
| `"skin": false` | The skin cannot be told from the clothes (they are painted in the skin's colour): the skin keeps its own colour and the game offers no skin tab. |
| `"hairPalette": true` | Force (or, with `false`, forbid) reading the hair by its palette. It is chosen automatically when the hair has shades one reference colour cannot cover: pale lengths under darker roots, blonde or sandy hair near the skin's colour. |
| `"beardTop": 0.70` | The line between beard and hair is in the wrong place (sideburns): everything hair-coloured on the front of the face below this height is beard. |
| `"eyeLine": 0.12` | The dark line round the eyes takes the eye colour (raise it), or a rim of the iris keeps its old colour (lower it). A fraction of the eye's size. |
| `"weights": "heat"` | Try Blender's automatic weights instead of the measured ones, when a joint folds badly. The head and hair stay rigid either way. |
| `"turn": 0` | The export faces the wrong way (default 180: Meshy exports face backwards). |
| `"pose": "T"` | The pose was guessed wrong (`"T"` or `"A"`; default: an export wider than 0.62 of its height is a T pose). |
| `"longHair": true` | Hair below the chin line should (or, with `false`, should not) go over to the body instead of staying rigid on the head (default: a T pose with 3 % of its hair below the shoulder joints). |
| `"triangles": 36000` | The game mesh needs more or fewer triangles. |

If an arm is still joined to the body after that, or a hand is welded to the clothes, the export itself has to be
regenerated with the arms further from the body. That cannot be fixed by a setting.

## 7. Limits to know about

- **Colour edits and whole outfits only**: hair, beard (when there is one), skin and eyes. Clothes, body shape and hairstyle
  belong to the model. A different outfit is another model of the character (section 3).
- Hair moves with the head as one rigid piece (no strand physics).
- Hands have no fingers. Faces have no expressions or blinking.
- Colour detection reads the painted texture. Unusual paint (a tattoo in the hair's colour, face paint, a beard
  very close to the skin colour) can end up in the wrong channel. The `mask_*` pictures show it before it reaches
  the game.
- Adding a colour to the game's lists: append it to `Skins`, `Eyes` or `Hairs` in `SidAppearance.cs` (new id at
  the end, never rename an id).
