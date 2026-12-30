# Characters: the character screen and the colour edits

Players choose one of the playable characters, one of its **outfits** (three each), and may change its **hair colour,
beard colour (when it has a beard), skin colour and eye colour**. Nothing else is customisable: each outfit of a
character is one complete model (body, clothes and hair). The same screen is used the first time a player arrives in a town and every time they open a
closet afterwards. It was rebuilt from the approved design frames in SH-052 (see "The screen" below).

Making and adding characters: see `Docs/CHARACTER_ASSET_SPEC.md`.

## For players

- **The screen**: the character stands in the dressing room on the left; the panel on the right has one tab for
  each thing that can be chosen: **Character**, **Outfit**, **Hair**, **Beard** (only for a character with a beard), **Eyes** and
  **Skin** (not for Golden Meadow Doll, whose skin cannot be recoloured). A tab is only there when the character has that to change. Click a tab, or press **Q** / **E** for the one before / after. The tabs can be used in any order, as often as
  you like; the dot on a tab shows the colour it is set to. **Original** is the character as it was painted. The hair
  and the beard are chosen separately; the eyebrows follow the hair. Changing character or outfit
  keeps the chosen colours, and a character looked at again comes back in the outfit it had.
- **Turning the character**: drag it, hold **A** / **D** (or the arrow keys), or use the **Turn left** / **Turn right**
  buttons (a click is a step, holding turns steadily).
- **Nothing is saved until you press Done.** Every choice is shown at once on the character, but only **Done** saves
  it (and only then do other players see it). **Undo changes** goes back to how the screen opened. If the save fails
  the screen says so and stays open.
- **First time in town** (a new life, or a save with no finished character): the screen opens before the town
  appears, on the Character tab. It cannot be left without **Done**: Esc only reminds you.
- **Closet** (the dresser at home, Coastal Threads, phone → Actions → Change look): the same screen, opened on the
  Outfit tab of the character being worn. **Done** saves and closes; **Esc** closes without saving, in the look you came
  in.
- **Saves from before characters** keep the look they had and are not sent through creation. Their closet opens on
  the Character tab and shows that look as a "Classic look" tile next to the characters, so it can be kept or put
  back. While it is worn the other tabs are switched off: it has no outfits or colours to change.
- **Saves from the outfit-and-wig version** (the first character creator) become the default character and keep
  the skin and eye colour they had chosen.

## How it fits together

| Piece | File |
| --- | --- |
| The appearance and its key (`av2/<character>/<skin>/<eyes>/<hair>/<beard>`, stable ids), the colour lists | `Scripts/Game/SidAppearance.cs` |
| The characters (built by the installer) | `Scripts/Game/SidAvatarCatalog.cs`, `Resources/SidAvatarCatalog.asset` |
| The body: the character's model with the colours on it (player, online avatars, preview) | `Scripts/Game/SidAvatarBody.cs` |
| The screen's layout (UXML), styles (USS) and theme | `Resources/UI/Customizer/SidCustomizer.uxml`, `SidCustomizer.uss`, `SidCustomizerTheme.tss` |
| The screen's controller (tabs, tiles, choosing, Done / Undo, creation and closet) and its icons | `Scripts/Game/SidCustomizer.cs` (`SidCustomizer`, `SidCustomizerIcons`) |
| The preview studio (the 3D character drawn into a texture) | `Scripts/Game/SidAvatarStage.cs` |
| The dressing room backdrop | `Resources/Avatars/background_costumization.png`, the picture the old screen used, placed by `SidCustomizer.uss` |
| Hair / beard / skin / eye recolouring | `Shaders/SidneyAvatar.shader` (mask texture: R skin, G iris, B hair, alpha = 1 − beard) |
| Audit of the screen in the game, and the comparison with the frames | `Scripts/Game/SidCustomizerScreenAudit.cs`, `Tools/compare_character.py` |
| Acceptance run in the built player (solo and three players) | `Scripts/Game/SidCustomizerTest.cs`, `Tools/test_customizer_on_d.ps1` |

The key's `<character>` is the id of the worn **outfit's** model: the character's own id (`autumn_charm`) in its first
outfit, the outfit's id (`autumn_charm_camel`) in another. In the catalog an outfit names its character in `outfitOf`;
`SidAvatarCatalog.Characters` lists each character once, `Outfits(id)` everything that character can wear. So the format
of the key, the save, the network and the profile did not change when outfits were added, and saves made before them are in
the first outfit.

The key *is* the worn model id. It is stored in `SidLook.modelId`, worn through `SidPlayer.SetModel`, published in
the online player's `model` variable (and the LAN look message) and synced to the account profile, so the screen,
the body, other players and the save cannot disagree. A colour of `natural` means "as painted". `SidLook.created`
says creation was finished; `appearanceVersion` 0 marks a save from before character creation
(`SidAppearance.Migrate`), `legacyModel` remembers the look it wore. A key naming a character or a colour this
build no longer has is repaired part by part (`SidAppearance.Valid`); first-version keys (`av1/...`) are read and
converted, and an `av2` key written before the beard had its own colour (five parts) gives the beard the hair's
colour, as it looked then.

The colours are material properties set through a property block on the character's one skinned mesh, so changing
a colour never rebuilds the body and never copies a material. The hair is part of the mesh and is skinned entirely
to the Head bone: there is no attached wig, nothing to align, and nothing that can pass through the head. Long
hair (Autumn Charm, Golden Meadow Doll) is on the Head bone down to the chin and follows the back and shoulders
it lies on below that.

Landing from a jump: the shared animation controller only looks for the ground a third of the way through its
one-second take-off clip and again at its end, while a hop lasts 0.6 s, so a body stood on the ground with its
arms still out for a third of a second. The playable characters go to the landing the moment their feet touch
(`SidCharacter.quickLanding`, switched on by `SidAvatarBody`). Alex, the classic looks and the townsfolk keep the
controller's own timing; setting `quickLanding` on them too is a one-line change.

Every character is available to every player. There are ten: Woodland Wanderer, Autumn Charm, Adventure Buddy, Golden Meadow
Doll, Little Gentleman, Cozy Grandpa, Grandma Daisy, and since 2026-12-30 Dapper Arthur, Elegant Eleanor and Golden Grace (two
words each, so nobody takes them for the townspeople Arthur, Evelyn and Grace).

## The screen (SH-052)

The screen was rebuilt with UI Toolkit from the five approved design frames, kept in `Docs/character-creation/reference/`
(`character.png`, `hair.png`, `beard.png`, `eyes.png`, `skin.png`, 1920 x 1080). It follows the Pause, Map, Profile and
Settings screens: a document with its own panel settings, a controller and an audit. The old uGUI screen had two steps
(a selector, then the colours behind a "Customize" button); the design has one panel with tabs, so the Character tab took
the selector's place. The state, the preview, the body and the save are the ones the old screen used.

### Measured from the design (1920 x 1080)

| Element | Value |
|---|---|
| Panel | 929 x 1001 at 951.5, 39.5 (39.5 from the right, centred in the height); 3 px navy outline #2D4361, a 5 px navy lip, corner radius 44, paper #FEF7EE; its content is 860 wide from x 986 |
| "Your look" card | 240 x 105 at 39.5, 39.5, same outline and lip, radius 24; "Your look" Sour Gummy Bold 30, the character's name Quicksand 18 |
| Tabs | six tabs 137.5 x 88 from 986, 74, 7 apart (five share the same row when there is no beard; the frames had five and Q / E key caps, before the Outfit tab and SH-079); white with a 2 px #D7D9DB rim, radius 18; the open one blue #186DD9 with a navy rim and a 5 px lip; icon 24, label Quicksand Bold 20; a 16 px dot in the corner shows the colour the tab is set to |
| Title and help | Sour Gummy Bold 30 at 986, 199 (ink #16202A); Quicksand 20 at 986, 243 (#5B636C) |
| Colour tiles | 158.4 x 202 from 986, 292.5, 17 apart, rows 18 apart, radius 18; swatch 96 px with a 2 px navy rim; name Quicksand Bold 20. Chosen: blue on a navy lip, a white ring round the swatch, a tick before the name |
| Character cards | four across: 202.25 x 365, 17 apart, radius 22; the picture 9 px in, 290 high, radius 14; the name Quicksand Bold 19. Chosen: blue on a navy lip, a tick before the name |
| Outfit cards | three across: 275.3 x 470, 17 apart; built like the character cards, with the whole tile picture (395 high) so the shoes show |
| Note under the characters | 860 x 88 at 986, 678.5, white, radius 18; Quicksand 18 on 24.5 px lines, the name bold |
| Rule and buttons | a 2 px rule at y 923.5; Undo changes 222 x 52 at 1473.5, 948.5 and Done 135 x 52 at 1710.5, 948.5 (2 px navy rim, 5 px lip, radius 18, Quicksand Bold 20); "Nothing is saved until you press Done." Quicksand 16 (#5C6269) |
| Turn buttons | white pills 48 high at y 988, 16 apart, centred between the left edge and the panel; Sour Gummy Medium 22; key caps A and D |
| Character | the preview studio's picture (720 x 980) drawn 660 x 898 at 242, 90, as the old screen drew it; its shadow 310 x 58 around 572, 925 |
| Backdrop | the game's own dressing room picture, sharp, at the size the old screen drew it (1920 wide), moved 388 px left so the lamp and the rug are over and under the character at x 572. The 388 px that leaves on the right, nearly all behind the panel, carry the same picture mirrored, so wall, floor and ceiling go on without a seam |
| Tiles | the tiles of a tab stand in rows the controller builds (five colours, or four or five characters, to a row); a row cannot wrap, so the tiles are in line at every window size |

On a window that is not 16 : 9 the panel keeps its size and stays 39.5 px from the right, centred in the height; the
dressing room is scaled to cover the screen with the rug kept at 29.8 % of the width, and the character stands on it.

### Decisions

1. **"Your look so far" is not part of the screen**, as the ticket asks. The dots on the tabs show what each is set to.
2. **No "None" tile for hair and beard.** The frames show one ("go without", "go clean-shaven"). The characters cannot do
   that today: the hair is part of the model, with no scalp under it, and the beard is painted on the face. It needs new
   art or shader work, so the tile is left out rather than shown doing nothing, and the help lines do not mention it.
3. **The character's own colour is the first tile, named "Original".** The frames name it by its colour ("Brown",
   with "Original" under it). The game does not know a name for a character's painted colour, and the nearest named colour
   would often repeat a tile that is already in the list ("Fair" twice).
4. **Every colour the game had is still offered.** The frames list nine hair colours and nine skin tones; the game has
   sixteen hair colours and six skin tones, and their ids are in players' saves. The grids keep the frames' five columns
   and their order; the hair and beard colours that do not fit scroll.
5. **The characters are the catalog's.** The frames show four, two of them under other names ("Seaside Scout" is Adventure
   Buddy's picture, "Meadow Muse" Golden Meadow Doll's); the catalog has five, under their own names. Up to four are drawn
   as the frames have them; five share the row, each as wide as a colour tile. With the ten there are now, they stand in two
   rows of five; the second row's names are below the fold and the list scrolls. Renaming a character is a change to
   `Tools/characters.json` and the installer, not to this screen.
6. **Nothing is saved until Done, in the closet too.** The old closet saved every click and showed it to other players at
   once. The frames say "Nothing is saved until you press Done.", so the closet now works as creation always did: choices
   are worn at once, saved by Done, and Esc leaves in the look you came in.
7. **Done replaces "Customize" and "Confirm and start playing"**, and **Undo changes** is there in creation too (back to
   the first character as painted).
8. **The dressing room is sharp (review of 2026-12-14).** The frames show it out of focus either side of the character, and
   the first version copied that into a baked picture. At the review the blur was asked out: the screen now draws the game's
   own picture as it is, in the same place.

9. **The Outfit tab is not in the frames** (added 2026-12-29). It stands between Character and Hair and is built from the same
   parts. The closet opens on it, since that is where a player goes to change clothes.

### Corrections after the first review (2026-12-14)

- **Backdrop**: see decision 8. The baked `background.png` and `Tools/build_character_assets.py` are gone.
- **Colour tiles out of line**: in a real window of some sizes (1917 x 992, for one) the tiles wrapped four to a row instead
  of five, and the tiles then stood out of line with the ones above. The grid was one wrapping row with less than a pixel
  to spare (five tiles and four gaps are 860 of 861), and the last tile of each row was found by counting in fives. The
  tiles now stand in rows built five at a time, which cannot wrap. The audit checks every tab's rows and columns at the
  window's own size and at seven others.

### Checking it

```
Tools/check_compile.ps1                                # the game scripts compile (about a minute, no editor)
Tools/run_unity_on_d.ps1 -Graphics -NoQuit -Method SidneyHarbor.Editor.SidTitleScreenRunner.RunInGame -LogDir LocalToolData/Customizer -LogName audit.log -ExtraArgs @('-sidneyCustomizerAudit','C:\sidlook\audit','-sidneySaveDir','C:\sidlook\save','-sidneyRequireCharacter')
python Tools/compare_character.py C:\sidlook\audit    # numbers, side-by-side and difference pictures
Tools/test_customizer_on_d.ps1                         # the acceptance run in the built player (solo + three players)
```

The audit (`SidCustomizerScreenAudit`) runs in the town scene in batch Play Mode (folders without spaces; about ten minutes).
It starts a new life, so the screen opens as character creation, puts on the look the frames show and draws every tab at
1920 x 1080; then it checks the layout against the frames, the tabs and the Q / E keys, the colours, changing character, Undo
changes, that Esc does not abandon creation, a failed save, Done, and the closet (worn at once, not saved, Undo, leaving
without Done, Done), and draws the closet at 1280 x 720, 1024 x 768, 1366 x 768, 1600 x 900, 1917 x 992, 2560 x 1080 and
1920 x 1200. It also checks that the dressing room is the game's own picture and sharp, and that the tiles of every tab are
in straight rows and columns, at the window's own size and at each of those. The same audit runs in the built player
(`Builds/Windows/SidneyHarbor.exe -screen-width 1917 -screen-height 992 -screen-fullscreen 0 -sidneySaveDir <dir>
-sidneyCustomizerAudit <dir> -sidneyRequireCharacter`), and with `-sidneyOnlineHostLan <port> -sidneyOnlineListen 127.0.0.1`
added it does everything while hosting a town, which is the multiplayer game.

Run on 2026-12-14, after the corrections, in the built player in a 1917 x 992 window (the size the tiles went out of line
at): **138 PASS, 0 FAIL** as a solo game and **138 PASS, 0 FAIL** while hosting a town (`RESULT PASS failures=0`, no errors
logged; `Docs/character-creation/audit-checks.txt` and `audit-checks-multiplayer.txt`). The pictures it drew are in
`Docs/character-creation/implementation/`. The first version passed the audit in the editor (80 of 80) with the tiles
five to a row at every size it drew, yet wrapped them four to a row in a real window, which is why the audit now also
measures the tiles at the window's own size.

Against the frames (the first version, before the backdrop was made sharp) the mean difference per colour channel (0-255)
was about 0.2 on the backdrop left of the character, 1 above it, 5 on the tabs and 6 on the footer (text edges); the tiles
differ where the lists do (see "Decisions").

The acceptance run in the built player (`Tools/test_customizer_on_d.ps1`, updated to the tabs and to saving with Done) was run
the same day, before and after the corrections:

- three players over LAN: **17 PASS, 0 FAIL** each time (host 6, visitor 7, late joiner 4): each sees what the others wear,
  live and when joining late;
- one player: every check of the screen, the save, the closet, rejoining and old or damaged saves passes. Three runs gave
  91, 93 and 90 passes of 94, and every failure is in the "the character plays" part, a different set each time: "no frame
  stalls during the jump" (frames of 150 to 560 ms), and in two of the runs a low walking jump (0.24 m, 0.17 m) and once a
  late landing, in the same long frames. Those frames are the ones in which the test takes its own pictures of the jump,
  on an 8 GB machine short of memory (26, 72 and 29 frames a second), so they read as this machine's speed rather than the
  screen's, which is closed by then. That was not checked against a build without SH-052.

With the outfits (2026-12-29, a rebuilt player): the screen's audit 245 checks, 0 FAIL (every outfit of every character);
three players over LAN 17 PASS, 0 FAIL (one of them in another character's outfit); one player 113 PASS, 3 FAIL, in each of
two runs, all three "no frame stalls during the jump" (147 to 376 ms), on an original character as well as on an outfit.

With the three older characters (2026-12-30, a rebuilt player): the screen's audit 314 checks, 0 FAIL (ten characters, thirty
outfits); three players 17 PASS, 0 FAIL; one player 113 PASS, 3 FAIL, again all "no frame stalls during the jump" (125 to 252 ms);
the profile's audit 219 PASS, 5 FAIL: no passport portrait for Cozy Grandpa, Grandma Daisy and the three new characters.

The acceptance run's own screenshots film the uGUI canvas, so the new screen does not appear in them (the audit's do).

## The art pipeline

`Tools/prepare_character.py` turns each export listed in `Tools/characters.json` into a rigged character under
`Assets/Sidney/Avatars/Characters/<id>` (details and the rules for the exports: `Docs/CHARACTER_ASSET_SPEC.md`).
It reads A-pose and T-pose exports. The Woodland Wanderer came from an A pose; Autumn Charm, Adventure Buddy,
Golden Meadow Doll and Little Gentleman from the T-pose exports in `D:\WORK\VIDEOGAMES\Assets\meshy avatars T pose`
(the A-pose versions of the same designs in `meshy avatars` are kept as reference only: their arms touch the
skirts and coats, and their hair lies on the arms).
`SidneyHarbor.EditorTools.SidneyAvatars.Install` (Sidney Harbor → Characters → Install playable characters) imports
them as Humanoid, runs the rig acceptance in the game's own clips, builds the prefabs under
`Resources/Avatars/Characters` and writes the catalog; its report is `Reports/Sidney/Characters/install.txt`.

`Tools/complete_hair_masks.py` runs after it, on the game's own files (numpy and Pillow, no Blender): the first pass
measures ONE hair colour, so hair painted in several shades lost some of them from the mask and kept its painted
colour whatever the player picked (the pale front locks and grey brows of Grandma Daisy and Cozy Grandpa, the dark
ends of Autumn Charm's hair). It adds to the hair channel what has the hair's colours and is joined to the hair,
leaving eyes, skin, jewellery and clothes alone. `"hairEnds": true` in `characters.json` also follows long hair's ends
down the back to `hairFloor` (off by default: a necklace behind the neck would join blonde hair). `--preview out.png`
draws the heads before and after in a strong blue.

`Tools/limit_masks.py` runs last. Colour alone cannot tell a camel coat from skin or a white shirt from silver hair;
place can. Each character's row in `characters.json` says where it is bare (`skinZones`), whether it wears a cap
(`hat`), where pale or brown locks were missed (`streaks`) and so on: the full list is at the top of the script. A
character without such settings is left as it is. Without this pass the coat, the cap or the shirt changes colour with
the player's skin or hair.
`streaks` and `whites` are read by `prepare_character.py` too (`Tools/mask_rules.py` holds the rules): a lock it does not
recognise beside an arm, or a white shirt it takes for silver hair, would put the shoulder joint out at the elbow, and the
sleeves would stay raised when the arms come down. In the check pictures (`<id>_landmarks_front.png`) the two light blue
upright lines must stand at the armpits, not out along the arms.
`lengths` is read by both too: it tells brown hair from the brown leather jacket under it by place alone. A band that reaches
out over the shoulders also catches the top of a puffed sleeve, which then hangs on the head: the idle picture shows it as spikes
at the elbows, and `STRETCH` in the log is high (35, where the other new outfits have 0 to 7).
Settings added for the three older characters: `greys` (grey locks, and Arthur's grey beard, strand by strand), `iris`,
`skinAgain`, and for the preparation `hairNear` (hair nearly the skin's colour) and `eyeZone` (grey locks beside the eyes).

**Mending.** Simplifying a mesh to 28,000 triangles lets a few of them run across the edge of their patch of the texture, and a
sliver of whatever is painted beside it shows (an orange streak on the back of a charcoal jacket). `prepare_character.py` finds
them against the full mesh and gives each one point of the cloth that is really there (`MENDED <id> <how many>` in its
output); `mend` in the character's row makes it stricter for dark clothes close in colour. The first outfits of the seven characters from before 2026-12-29 were prepared without it. `limit_masks.py` gives those
points their place in the mask as its last step; `--settle` does only that, for a mask that is finished.

```
Toolchain/bpy-venv/Scripts/python.exe Tools/prepare_character.py                   # every character in characters.json
blender -b --factory-startup -P Tools/prepare_character.py -- autumn_charm_camel   # or with an installed Blender (SIDNEY_CHARACTER_SOURCE: the sources' folder)
python Tools/complete_hair_masks.py                                                 # then: the hair the masks missed
python Tools/limit_masks.py --preview out.png                                       # last: colours kept off the clothes
Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyAvatars.Install -LogDir Reports/Sidney/Characters -LogName install-unity.log
Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory
Tools/test_customizer_on_d.ps1                                                     # acceptance run (solo + three players)
```

Checking a character without a player build: `SidneyAvatarPreview.Run` renders a sheet a character (idle, walk,
jog, sit; front, side, back; a floor at y = 0) into `Reports/Sidney/Characters/preview`, in the game's own clips.
A full key shows it recoloured; Alex (`hero_explorer`) is the reference:

```
Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyAvatarPreview.Run -Graphics -LogDir Reports/Sidney/Characters -LogName preview.log -ExtraArgs @('-sidneyPreview','woodland_wanderer,av2/woodland_wanderer/deep/blue/blonde,hero_explorer')
```

## The first version's parts

The outfits and wigs of the first character creator (20 dressed bald bodies, 11 hairstyles) are no longer offered.
Their prepared models stay in `Assets/Sidney/Avatars/Bodies` and `Assets/Sidney/Avatars/Hair`; their prefabs and
tile pictures were moved out of `Resources` to `Assets/Sidney/Avatars/Retired`, so they are not part of the built
game any more. `Tools/prepare_character_closet.py` (their pipeline) is kept for reference only.
