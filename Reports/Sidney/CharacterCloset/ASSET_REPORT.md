# Character closet assets: what was supplied, what was done, what is left

Source folder: `D:\WORK\VIDEOGAMES\Assets\Character closet` (10 November 2026). Machine-readable inventory:
`inventory.json`; renders of every file as supplied: `renders/`; of every prepared file: `prepared/`.

## What the folder holds

| Group | Files | Kind | Used as |
| --- | --- | --- | --- |
| `background_costumization.png` | 1 | picture, 1672 × 941 | the customisation screen's background |
| `CHIBI 3D MEN` | 10 FBX + maps | 3D, a whole dressed bald character each | the 10 male outfits |
| `CHIBI 3D WOMAN` | 10 FBX + maps | 3D, a whole dressed bald character each | the 10 female outfits |
| `HAIRSTYLE MEN` | 3 FBX + maps | 3D wigs (hollow shells) | the 3 male hairstyles |
| `HAIRSTYLE WOMAN` | 9 folders, 8 different FBX | 3D wigs | the 8 female hairstyles (folders `2` and `3` hold the same `Golden_Side_Swept_Bob`) |
| `BODY BALD` | 2 FBX + maps | 3D, a bald body in underwear per sex | the reference head each sex's wigs are fitted on; not offered as outfits |
| `1 AL 5 / 6 AL 10 CHIBI HOMBRE / MUJER` | 20 PNG | concept pictures of the dressed characters | reference only |
| `hairstyle men`, `hairstyle woman` | 10 + 11 PNG | concept pictures of hairstyles | reference only: only 3 of the 10 men's and 8 of the 11 women's pictures have a 3D export |
| `AVATAR 3D MESHY` (4 files), `acortar_zip.*`, `nombres_originales_vs_nuevos.csv` | | an earlier partial unpacking and the renaming script | not used (`AVATAR_3D_MESHY_corto` is the complete set) |

## As supplied, none of the 3D files could be played

Measured on every FBX (`inventory.json`):

- **No skeleton, no skinning.** 0 armatures, 0 bones, 0 vertex groups, 0 animations in all 33 files.
- **One welded surface.** Every body is a single shell of about 51 000 vertices / 103 000 triangles: clothes, skin,
  eyes and shoes are one mesh with one painted texture. There are no separate garments, so an "outfit" can only be a
  whole body.
- **A pose with the arms joined to the body.** Each upper arm is fused to the side of the torso by a neck of surface
  from the forearm up to the armpit (`sections/slices_*.png`). Rigged as they are, a raised arm drags a web of jacket.
- **No material regions.** Skin and iris are paint in the same texture as the clothes; nothing marks them.
- **Wigs are not sized or placed for any head.** Each is normalised to its own bounding box, and two of them
  (`Auburn_Waves`, `Golden_Waves`) face the other way.

## What the pipeline does about it (`Tools/prepare_character_closet.py`)

| Problem | Repair | Result |
| --- | --- | --- |
| No rig | A 22-bone humanoid skeleton fitted to each mesh (chin line, crotch, ankles, each arm traced as rings of its own), weights by region and smoothed, T-pose bind | 20 / 20 import as valid Unity Humanoid avatars and pass the installer's checks (bones, height, feet on the ground in the idle) |
| Arms fused to the body | Each arm is cut free along the fewest mesh edges that part it from the body below the armpit; both cut faces are closed | 20 / 20 cut; 17 clean, 3 with a remaining join (below) |
| 103 000 triangles | Decimated to 18 000 with the face kept denser, original UVs kept | Alex is 15 000 |
| Skin / eye colour | A mask texture per body: skin (R), iris (G); the `Sidney/Avatar` shader rescales skin from the body's measured skin colour and tints the iris keeping its pattern | Skin: 20 / 20. Eyes: 16 / 20 (below) |
| Wig fit | Facing detected, then scale and position fitted so the inside of the wig sits just off the scalp of the reference head; stored in skull radii and placed through each body's `HairAnchor` bone | 11 / 11 fitted (`prepared/*_front|side|back.png`) |

## Second pass (10 November 2026, afternoon)

The first build looked wrong in play: oversized hair, crossed legs, feet off the ground. What was found and changed:

| Seen | Cause | Change |
| --- | --- | --- |
| Legs crossed, toes in the ground, bodies floating 5 to 8 cm | The hip, knee and ankle of each leg were not on one line (the ankle was taken at the middle of the shoe). Unity reads the bind pose as its T pose and turned each leg about its length | Each leg is one vertical line, the foot points forward. Ground offsets are now 0.6 to 3.5 cm (Alex: 2.6 cm) |
| Hair a third of a head too big all round | The wigs are thick shells and were sized so their inside cleared the scalp | Each wig is 10 % smaller and its thickness over the scalp pressed down (95th percentile stand-off, in skull radii: 0.27 to 1.21 before, 0.15 to 0.40 after) |
| Long hair stuck out like a board when the head moved | It was rigid on the head bone | The part below the chin is skinned to a `HairHang` bone that stays with the chest (5 hairstyles) |
| Eye colour could not be changed on 4 outfits | Grey or near-black irises have no colour to find them by | Found by position and lightness instead: 3 of the 4 now change; `Luna_Boho_Bloom` still keeps its painted eyes |
| A wing of cloth when an arm lifts, on 3 outfits | A hand is welded to the trousers or jacket hem in the export | Not solved. These 3 outfits are **held back** (not offered in the game) until their exports are redone: see below |

Check sheets of every offered outfit in the game's own animations: `preview/` (made by `SidneyAvatarPreview.Run`).

## What is still wrong with specific files

These are limits of the supplied meshes that the tools here could not fully repair. The three outfits with a welded
hand are held back from the game (`HELD_BACK` in the prepare script); the Eyes tab says when an outfit keeps its
own eye colour.

**A hand still joined to the clothes** (a web of cloth shows when that arm lifts or swings):

| File | Where |
| --- | --- |
| `CHIBI 3D WOMAN/Pearl_Eyed_Poppy/Pearl_Eyed_Poppy.fbx` | one hand is welded into the wide trouser leg |
| `CHIBI 3D WOMAN/Stella_Starling/Stella_Starling.fbx` | the left hand is welded into the jeans / cardigan hem |
| `CHIBI 3D MEN/Dapper_RED_Gentleman/Dapper_Little_Gentleman/Dapper_Little_Gentleman.fbx` | his right hand touches the trouser leg (visible in `prepared/m_dapper_red_gentleman_tpose.png`; the automatic check did not flag it) |

Needed: re-export from Meshy with the arms away from the body (a T pose or a wider A pose), or separate the hand from
the leg in a modelling tool. No code change is needed afterwards: run the prepare script and the installer again.

**Eye colour not mapped** (the iris is grey or near-black in the painting, so it cannot be told from the shaded eye
white or the lashes; these four keep their painted eyes):

`Luna_Boho_Bloom` (women). (`Little_Explorer`, `Little_Maverick` and `Sunny_Street_Kid` were mapped in the second pass.)

Needed: a hand-painted iris mask (green channel of `Assets/Sidney/Avatars/Bodies/<id>/<id>_mask.png`), or a re-export
with coloured irises.

**All bodies**

- No fingers, toes, jaw or eyelid bones: hands are mittens (as on Alex), there is no blinking or lip movement.
- The inner faces of the cut arms have no painting of their own; each new triangle takes one colour from its rim.
- Long hair follows the chest below the chin but has no physics: it does not swing, and it can pass through a
  raised arm.
- The hairstyles were fitted on the bald reference head of their sex. The dressed bodies' heads differ slightly from
  it (each was generated separately), so a wig can sit a few millimetres proud of, or into, a particular scalp.
- A skirt or dress is skinned to both thighs; a long stride stretches the front panel.
- 7 of the 10 men's and 3 of the 11 women's hairstyle pictures have no 3D export, so they are not in the game.

## Ids (permanent: saves and the network carry them)

Outfits, male: `m_autumn_oliver`, `m_dapper_gentleman`, `m_dapper_red_gentleman`, `m_blue_explorer`, `m_little_explorer`,
`m_little_gentleman`, `m_hoodie_buddy`, `m_little_maverick`, `m_plaid_pal`, `m_sunny_street_kid`.
Outfits, female: `f_button_boo`, `f_chic_executive`, `f_daisy_doll`, `f_luna_boho_bloom`, `f_luna_punk`, `f_mila`,
`f_pearl_eyed_poppy`, `f_rosy_gold_star`, `f_sienna_smiles`, `f_stella_starling`.
Hair, male: `m_auburn_whirl`, `m_chestnut_waves`, `m_sunlit_tousle`. Hair, female: `f_auburn_cascade`, `f_golden_bob`,
`f_midnight_bob`, `f_chocolate_cascades`, `f_auburn_waves`, `f_golden_waves`, `f_curtain_bob`, `f_chestnut_whorls`.
No hair: `none`. Skin: `porcelain`, `fair`, `warm`, `tan`, `brown`, `deep`. Eyes: `brown`, `hazel`, `green`, `blue`,
`grey`, `amber`.
