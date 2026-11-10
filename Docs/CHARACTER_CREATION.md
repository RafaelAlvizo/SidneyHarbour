# Character creation and the closet

Players make their own character: male or female, skin colour, eye colour, hairstyle and outfit. The same screen is
used the first time a player arrives in a town and every time they open a closet afterwards.

## For players

- **First time in town** (a new life, or a save with no finished character): the customisation screen opens before the
  town appears. The five tabs can be used in any order, as often as you like; nothing resets anything else. Changing
  male / female keeps your skin and eye colour and remembers each side's own hairstyle and outfit. **Confirm and start
  playing** saves the character. If the save fails the screen says so and stays open.
- **Closet** (the dresser at home, Coastal Threads, phone → Actions → Change outfit): the same screen, opened on
  Outfits. Every choice is worn and saved at once; other players see it straight away. **Undo changes** goes back to
  how you came in, **Done** or Esc closes.
- **Saves from before this update** keep the look they had and are not sent through creation. Their closet shows that
  look as a "Classic look" tile next to the new outfits, so it can be put back on.

## How it fits together

| Piece | File |
| --- | --- |
| The appearance and its key (`av1/<sex>/<skin>/<eyes>/<hair>/<outfit>`, stable ids) | `Scripts/Game/SidAppearance.cs` |
| Outfits and hairstyles (built by the installer) | `Scripts/Game/SidAvatarCatalog.cs`, `Resources/SidAvatarCatalog.asset` |
| The body: outfit + hair + colours (player, online avatars, preview) | `Scripts/Game/SidAvatarBody.cs` |
| The screen (creation and closet) and its preview studio | `Scripts/Game/SidCustomizer.cs`, `SidAvatarStage.cs` |
| Skin / eye recolouring | `Shaders/SidneyAvatar.shader` (mask texture: R skin, G iris) |

The key *is* the worn model id. It is stored in `SidLook.modelId`, worn through `SidPlayer.SetModel`, published in the
online player's `model` variable (and the LAN look message) and synced to the account profile, so the screen, the body,
other players and the save cannot disagree. `SidLook.created` says creation was finished; `appearanceVersion` 0 marks a
save from before character creation (`SidAppearance.Migrate`), `legacyModel` remembers the look it wore. A key naming
an outfit or hairstyle this build no longer has is repaired part by part (`SidAppearance.Valid`).

Every outfit is available to every player (the game has no clothing ownership; the old wardrobe offered every look to
everyone too). Outfits are per sex because an outfit is a whole dressed body.

## The art pipeline

The supplied Meshy exports (`Assets/Character closet`, outside the repository) are static, unrigged, single-shell
meshes in an A pose. `Tools/prepare_character_closet.py` makes them playable and writes `Assets/Sidney/Avatars`:

1. **Bodies** (10 male, 10 female outfits): scaled to 1.40 m, each upper arm cut free from the side of the body (the
   exports join them with a neck of surface; the cut is the fewest mesh edges that part the hanging arm from the body
   below the armpit, and both cut faces are closed), skinned to the game's 22-bone humanoid on measured landmarks,
   decimated to 18 000 triangles with the face kept denser, raised to a T pose for the bind and exported with a
   `HairAnchor` bone at the centre of the skull.
2. **Masks**: skin (R) and iris (G) per texel, from the body's own texture (head by colour; body skin grown from the
   neck, the hands and bare legs, never across a cuff or hem).
3. **Hairstyles** (3 male, 8 female; source folders 2 and 3 hold the same file): turned to face forward, fitted over
   the bald reference head of their sex and stored in skull radii, so one hairstyle fits every body of that sex.
4. Tile pictures in `Resources/Avatars/Thumbs`, check renders in `Reports/Sidney/CharacterCloset/prepared`.

Then `SidneyHarbor.EditorTools.SidneyAvatars.Install` (Sidney Harbor → Characters → Install created-character bodies
and hair) imports the bodies as Humanoid, builds the prefabs under `Resources/Avatars` and writes the catalog; its
report is `Reports/Sidney/CharacterCloset/install.txt`. A player build follows.

```
Toolchain/bpy-venv/Scripts/python.exe Tools/prepare_character_closet.py            # all bodies and hairstyles
Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyAvatars.Install -LogDir Reports/Sidney/CharacterCloset -LogName install-unity.log
Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory
Tools/test_customizer_on_d.ps1                                                     # acceptance run (solo + three players)
```

Adding an outfit or hairstyle: put the export in the source folder, add a row (with a new, permanent id) to `BODIES`
or `HAIRS` in the prepare script, and run the three steps above.

## Known limits of the supplied assets

See `Reports/Sidney/CharacterCloset/ASSET_REPORT.md` for the per-file list.
