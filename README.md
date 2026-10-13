# Sidney Harbor — By the Sea

An offline 3D adaptation of the user's StitchingGame, inspired by Sidney, British Columbia. Version **0.3.0** connects the cottage and sewing progression to a brighter coastal town: walkable shops, neighbourhood friendships, six additional activities, character styling, traffic, parks, and a flower-lined waterfront. Built with Unity 6000.6.4f1 and Blender 5.1.2.

## Play

Double-click **Play.cmd**, or extract the complete `Builds/SidneyHarbor-Windows.zip` and launch `SidneyHarbor.exe`. Keep the executable and its data folder together. Unity and Blender are not required to play.

Begin your stay at cottage 16. Read the mailbox, accept a commission at the quay, buy **2 linen and 1 thread** inside Needle & Thread, make the quilt at home, and deliver it to the noticeboard. Buy furnishings inside Woods & Co. and place them in your cottage. The commission and three neighbourhood chores remain repeatable.

Press **M** to choose a walking destination. Stores have open doorways: walk inside and approach the counter, then press **E**. Seventeen commercial interiors offer groceries, sewing supplies, furniture, clothing choices, café service, flowers, or social-club activities. The blue market on the pier is accessible from the waterfront dock. Other residential houses are private; your own cottage is enterable.

## Life in town

The playable town spans approximately 360 × 224 metres, with coastal terraces, Beacon Green, Mariner Gardens, shopping streets, the music lawn, a blue pier market, and a protected waterfront. This is an interpretation of Sidney's coastal character, not a street-for-street reconstruction.

Forty-one named residents include walkers, social pairs, seated neighbours, and shopkeepers. Talk with **E**, type a message, or choose a conversation topic. Replies are written locally for the game and keyed to topics; this is offline NPC conversation. Different topics build friendship up to three times per day. Bread, bouquets, and packed picnics make gifts, once per neighbour per day. Nearby neighbours greet you and respond to gestures.

Nora at the Beacon Green fountain offers the picnic errand: buy two vegetable baskets and one loaf, pack the picnic at your cottage kitchen, and bring it back for 110 coins. Eight moving cars follow street circuits and yield to people; eight parked cars use the six new vehicle styles. Cars are scenery and traffic, not player-driveable vehicles.

Select from six character and hairstyle presets, eight outfit colours, and four skin tones under **C**. Choose one of four cottage wall palettes there too. **B** offers wave, cheer, dance, and talking gestures. Unoccupied waterfront benches can be used with E; move or press E to stand. **J** records friendships, activity results, and the five collectible Sidney postcards.

## Activities

| Activity | Where | Play |
| --- | --- | --- |
| Quilt commissions | Cottage sewing table | Choose fabrics, reproduce a patchwork, time twelve stitches, then deliver the quilt. |
| Catch and release | Old pier | Wait for a bite, press Space to hook, hold/release to keep line tension in the safe band. |
| Café service | Café or bakery counter | Read four orders and assemble the ingredients in order. Three mistakes end the shift; retry freely. |
| Bouquet workshop | Florist counter | Follow three four-flower arrangements; keep the bouquet to give away. |
| Complete the Stitch | Social club / bookshop | Complete five repeating motif patterns. |
| The Notions Cabinet | Social club / bookshop | Find eight matching pairs in sixteen drawers. |
| Thread Rush | Social club / bookshop | Sort falling notions into four baskets with 1–4 or the mouse before time runs out. |

Each activity displays its instructions before it starts. The first three successful completions of each additional activity pay coins each day; later attempts remain available as practice. Leaving an unfinished game has no fee. Rest in your cottage bed to advance the day and refresh chores, friendship opportunities, gifts, and activity rewards. The daylight clock moves slowly into a warm evening and waits for you to rest.

Nine furniture items can be bought, placed, rotated, moved, and returned to inventory. The catalogue includes a patchwork rug, potted flowers, side table, floor lamp, reading chair, bookcase, flower box, bistro set, and sofa. It preserves space at the cottage doorway and caps placed furniture at 30 pieces.

## Controls

| Input | Action |
| --- | --- |
| WASD / mouse / Shift | Walk / look / run |
| V / mouse wheel | First- or third-person view / third-person camera distance |
| E | Interact; hold for a chore; sit or stand at an available bench |
| Tab / M / I | Commission journal / walking map / inventory |
| C / B / J | Character and cottage colours / gestures / town album |
| H | Furniture catalogue, inside your cottage |
| Left click / Q / R | Place furniture / rotate left / rotate right |
| 1–4 / click / Space | Activity-specific controls shown before play |
| Escape / F11 | Close, cancel or pause / fullscreen |

Aim at placed furniture and press E to return it to the catalogue. The pause menu includes graphics and sensitivity settings, controls, and a return-to-entrance action. Two graphics presets are available; normal play targets 60 FPS.

## Saves and compatibility

Progress lives in `%USERPROFILE%/AppData/LocalLow/SidneyHarbor/Sidney Harbor/Harbor/save-v1.json`. Purchases, rewards, furniture, name/style, friendships, conversation history, postcards, and activity records save locally. Writes use an atomic replacement, checksum, and previous-save backup. An unreadable main save falls back to the backup. Version 0.2 saves initialize the new fields without resetting existing progress.

Automated verification uses isolated saves under `Reports`; it does not read or overwrite your normal game progress. The original local StitchingGame files are unchanged. A pre-upgrade source archive is retained at `../Backups/Harbor-0.2.0-source.zip`.

## Unity and Blender source

**Open in Unity.cmd** launches the extracted local Unity editor. The editable scene is `Assets/Harbor/Scenes/SidneyHarbor.unity`. Use **Sidney Harbor → Build scene and Windows player**, or run `Tools/build_windows.ps1`. Authoring code is in `HarborWorld.cs`, `HarborCityAuthoring.cs`, and `HarborCozyAuthoring.cs`. Runtime gameplay, UI, save data, and activity state machines are separate files under `Assets/Harbor/Scripts`.

Editable Blender sources under `ArtSource/City` include:

- `Sidney_ByTheSea_Collection.blend` and `Sidney_Coastal_Architecture.blend`: coastal architecture, civic details, and shop props.
- `Sidney_Living_Gardens.blend`: planters arranged from free botanical scans.
- `Sidney_Blue_Wharf_Market.blend`: the open blue market building on the pier.
- `Sidney_Shop_Furnishings.blend`: café shelves, shop counters, and clothing displays.
- `CozyCar_*.blend`: six adapted Kenney vehicles with separate wheels.
- `ResidentMale*.blend` and `ResidentFemale*.blend`: six dressed and animated characters.
- Earlier `SidneyHarbor_City.blend`, `Harbor_Headland.blend`, and `ArtSource/SidneyHarbor_Props.blend` preserve the initial city, landscape, and cottage props.

To regenerate the new Blender collection, run these with Blender's background `--python` option, in order: `build_cozy_art.py`, `build_living_gardens.py`, `build_waterfront_market.py`, `build_cozy_interiors.py`, `build_cozy_vehicles.py`, `build_cozy_characters.py`. The later garden and market scripts intentionally replace the initial placeholders. The character script uses `sculpt_cozy_clothes.py`; it bakes animations onto each final native rig. Do not replace these clips with a second humanoid-retargeting pass.

Rendering uses Unity's built-in deferred pipeline, shared materials, static batching, mipmaps, distance culling, capped scan meshes, a photographic HDR sky, neutral tone mapping, SMAA, ambient occlusion, and restrained bloom. Resident animation is culled offscreen. Recorded harbor and park ambience blend by location; vehicle engines use spatial attenuation. The game has no runtime network dependencies.

## Verification

Run `Tools/verify_windows.ps1` to exercise the new interiors and activities, city simulation, original commission/decorating loop, and actual keyboard/mouse controls, then package and checksum the Windows player. Keep its test windows visible: minimized Direct3D windows produce invalid rendering measurements. Do not use the keyboard or mouse during the real-input phase.

The authoritative reports are:

- `Reports/build-result.json` and `logic-tests.json`: build and save/economy checks.
- `Reports/CozyCheck/cozy-results.json`: all commercial entrances, pier access, character animations, every activity, daily caps, friendships, furniture assets, save reloads, and four rendering benchmarks.
- `Reports/CityCheck/city-results.json`: traffic motion/yielding, NPC animation, cameras, picnic progression, and district performance.
- `Reports/ReleaseCheck/playtest-results.json`: original crafting, purchasing, cottage access, decoration, save reload, and rendering checks.
- `Reports/InputCheck/input-status.json`: 38 checks driven through real keyboard and mouse input, including styling, typed chat, gifting, a complete pattern game, quilt sewing, and furniture placement/removal.
- `Reports/verification-summary.json`: counts, local performance measurements, assembly SHA-256, and portable ZIP checksum/CRC result.

Screenshots in those folders are rendered by the actual player. Earlier preview folders retain development evidence, including superseded visuals and failures; they are not the final verification result. Performance figures are short uncapped local measurements at 1600 × 900 on the test machine, not guarantees for other computers or every view. Normal play is capped at 60 FPS.

## Scope and credits

This build is offline and single-player. NPCs and traffic use authored routes and routines. There is no online chat, driving system, Firebase/account service, or administrative web tooling. It expands the home and crafting loop into a social town; it is not a complete port of every original 2D minigame. Extended player testing remains valuable beyond automated checks.

Free assets come from Kenney, Quaternius, Poly Haven, and the credited audio creators. Fab's free catalogue was investigated, but direct asset access returned HTTP 403; no Fab model is included. No image-generation model was used. All asset licenses and source links are in **ATTRIBUTIONS.md** and bundled with the portable build.
