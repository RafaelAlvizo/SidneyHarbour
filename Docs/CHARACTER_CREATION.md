# Characters: the selector and the colour edits

Players choose one of the playable characters and may change its **hair colour, beard colour (when it has a
beard), skin colour and eye colour**. Nothing else is customisable: a character is one complete model (body,
clothes and hair). The same screen is used the first time a player arrives in a town and every time they open a
closet afterwards.

Making and adding characters: see `Docs/CHARACTER_ASSET_SPEC.md`.

## For players

- **First time in town** (a new life, or a save with no finished character): the character screen opens before the
  town appears, on the **character selector**. Tap a character to try it on, then **Customize**. The next step has
  a tab for each colour, Hair colour, Beard colour (only for a character with a beard), Skin colour and Eye
  colour, used in any order, as often as you like. The hair and the beard are chosen separately; the eyebrows
  follow the hair. **Original** is the character as it was painted. **Change character** goes back to the selector and keeps the chosen colours.
  **Confirm and start playing** saves the character. If the save fails the screen says so and stays open.
- **Closet** (the dresser at home, Coastal Threads, phone → Actions → Change look): the same screen, opened on the
  colours of the character being worn. Every choice is worn and saved at once; other players see it straight
  away. **Undo changes** goes back to how you came in, **Done** or Esc closes.
- **Saves from before characters** keep the look they had and are not sent through creation. Their closet opens on
  the selector and shows that look as a "Classic look" tile next to the characters, so it can be kept or put back.
- **Saves from the outfit-and-wig version** (the first character creator) become the default character and keep
  the skin and eye colour they had chosen.

## How it fits together

| Piece | File |
| --- | --- |
| The appearance and its key (`av2/<character>/<skin>/<eyes>/<hair>/<beard>`, stable ids), the colour lists | `Scripts/Game/SidAppearance.cs` |
| The characters (built by the installer) | `Scripts/Game/SidAvatarCatalog.cs`, `Resources/SidAvatarCatalog.asset` |
| The body: the character's model with the colours on it (player, online avatars, preview) | `Scripts/Game/SidAvatarBody.cs` |
| The screen (selector and edits, creation and closet) and its preview studio | `Scripts/Game/SidCustomizer.cs`, `SidAvatarStage.cs` |
| Hair / beard / skin / eye recolouring | `Shaders/SidneyAvatar.shader` (mask texture: R skin, G iris, B hair, alpha = 1 − beard) |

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

Every character is available to every player.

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

```
Toolchain/bpy-venv/Scripts/python.exe Tools/prepare_character.py                   # every character in characters.json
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
