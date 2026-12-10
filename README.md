# Sidney Harbor — By the Sea

An offline 3D adaptation of the user's StitchingGame, inspired by Sidney, British Columbia. Version **0.3.0** connects the cottage and sewing progression to a brighter coastal town: walkable shops, neighbourhood friendships, six additional activities, character styling, traffic, parks, and a flower-lined waterfront. Built with Unity 6000.6.4f1 and Blender 5.1.2.

## Play

To play the latest `SidneyHarbourMain` after a teammate pushes, double-click **Global.cmd**. Automatic closes nothing by itself: close Unity from the menu first if this project is open, then update and play. **Branch.cmd** still builds a branch you pick. The shared steps are in [UPDATE.md](UPDATE.md).

### The Mystery Club (December 3, 2026)

Maria runs the **Sidney Harbour Mystery Club** from the Sidney Library: cooperative cases for **2 or 3 players** in an online town. Make or join a team at the **Mystery Club board** in the library (or **phone → Mystery**), get ready, and the leader starts the case. Maria briefs the team and hands out the roles at random:
- The **Observer** searches the library's packing area and rebuilds a torn label.
- The **Interviewer** questions Rory, the delivery worker at Fresh Market.
- The **Analyst** sorts dispatch slips at the noticeboard in Beacon Plaza. Two players share this grid.

Back at the case board, everyone pins their clue and agrees on where to look. The team then checks the crates on Beacon Wharf together and returns the item to Maria for the **Harbour Helpers** badge, plus 60 coins the first time.

There's no timer and no penalty. Hints and retries are always there. A player who drops out keeps their place, and a teammate can take over a lead. Case 01 is *The Missing Harbour Compass*; a new case is a new file in `Resources/MysteryClub/Cases`. Details, the changes from the approved script, the art the club is still waiting for and the tests: [Docs/MYSTERY_CLUB.md](Docs/MYSTERY_CLUB.md).

### Online only (November 20, 2026)

Sidney Harbour is now played online only: there is no solo game. **Play** on the title screen opens the Play together window, where you join a public town, open or join a private town with a code, or play with people on the same Wi-Fi or LAN. Your save (character, house, coins and progress) still lives on your computer and comes with you into every town; a brand-new player makes their character on arriving in their first town. If the town closes or the connection drops, the game saves and goes back to the title with the Play window open, saying what happened. The Play window's **Continue** and **New life in Sidney** buttons, the new-life name screen and the classic co-op lobby for older builds are gone.

### Jobs (November 20, 2026)

Open the phone (**M**) and choose **Jobs** to work a shift and earn coins for every finished task: **taxi driver** (20 coins a ride: pick up a townsperson waving at a taxi stop and drive them to theirs), **delivery worker** (20 coins a delivery: collect an order at a shop's door and hand it to the customer or leave it at the right neighbour's door) or **store cashier** (10 coins a customer, at the café, The Harbour Lights, the bank, The Stitchery, the department store, the library or the arcade: **E** serves, scans and takes payment). The goal card and the minimap always show the next step. While no player works a register, a townsperson does, so the shops stay open. Online, other players can ride in your taxi, order a delivery from you or pay at your till. Pay is adjustable (`Resources/sidney_jobs.json`, or live from the Harbour Office) and each task pays once. Details: [Docs/JOBS.md](Docs/JOBS.md).

### The tutorial (November 20, 2026)

A gentle, guided tutorial for people who have never played a game like this. The first time a new player presses **Play**, the game asks whether they'd like it ("Yes, show me how" or "No thanks, skip it"). It can be played again any time: **Play tutorial** on the title screen, or **Esc → Play tutorial** in town.

It takes place in a practice meadow of its own, far from town, on a sunny morning (the town clock waits meanwhile, and nothing of the meadow is saved). A guide card in the top-left corner shows one small step at a time, with the keys drawn as key caps and a checklist that ticks itself off:

1. **Look around**: slide the mouse to find three balloons (why: it's how you see where you're going).
2. **Walk** with W, A, S and D (the arrow keys work too).
3. **Walk and steer together**: hold W and steer with the mouse through three numbered flower arches.
4. **Walk to the next stop**: follow the stepping stones to a glowing green square, like the green lots in town.
5. **Jump** with Space, then hop over the log in the hedge.
6. **Use things with E**: say hello to a neighbour, sit on a bench, open the mailbox, water the flowers.
7. **Chat** with T: a practice chat box (type a hello, Enter sends, Esc closes); nobody else sees it.
8. **The game menu**: Esc opens it, and the card explains what's in it.
9. **Emotes** 1 to 5 on a little stage: wave, handshake, and three dances.
10. **Driving**: press E at a parked car's door for a short explanation of the car keys and taxis.

In the tutorial, **Esc** also offers **Skip this step** and **Leave the tutorial**, and **Unstuck me** goes back to the start of the step. When it ends, the game saves and the Play window opens so you can choose a town (the game is online only). From an online town, **Play tutorial** leaves the town first, since the tutorial is played on your own. Automated check: `Tools/test_tutorial.ps1` (build the test player first, see the top of the script).

### The bank's ATMs (November 20, 2026)

Inside the Sidney Harbour Bank, walk up to either ATM and press **E**. The ATM screen shows your balance, a **daily bank bonus** (10 coins a day, 50 on the fifth day in a row, then a new run; missing a day starts over), your last 8 purchases, and **transfers**: send coins to a friend or any player by nametag, and they arrive as soon as that player is in town. Transfers need a signed-in account and a connection. Details, the database layout and the rules to publish: [Docs/BANK.md](Docs/BANK.md).

### Town and neighborhood overhaul (October 19, 2026)

Use **Global.cmd** and choose Play for the current Windows build. In a new life, explore the green residential lots and press **E** to preview a home. Every one of the 142 validated lots offers a cottage covered by your welcome deed, including the big corner lot at 12 Bevan Avenue where the old starter cottage stood. Cancel freely; confirming fixes your home for that adventure and populates the remaining neighborhood. The house you choose is your only home: your chosen home, neighbors, and furnishings persist on reload. Later you can buy a different house for your lot at **Harbour Homes Realty** (or from the realty flyer in your mailbox): you pay the difference to the house you have, your furniture comes along, and a two-lot house buys out the neighbour next door. In an online town you can also buy a different house when you choose your lot there; it becomes your house at home too. Existing adventures keep their house; anything they added to the retired starter cottage waits in the bag.

Beacon Avenue's buildings and layout are preserved. The residential streets now use low white boundaries; marina walking surfaces and berths are corrected; the waterfront has grey shingle and calmer coastal colors; the shell park keeps its landmark with clearer paths and seating. Traffic uses safe spawn checks, physical obstacle clearance, and junction admission that prevents a following car from blocking its leader.

See [the town audit and validation report](Reports/Sidney/TownOverhaul/REPORT.md) and [six fixed before/after views](Reports/Sidney/TownOverhaul/comparison.html). The older downloadable ZIP mentioned below is a previous release; the rebuilt `Builds/Windows` folder contains this milestone.

### Character creation and the closet (November 10, 2026)

A new life now starts by making your own character: male or female, skin colour, eye colour, hairstyle and outfit, in any order, with a live preview. The closet (your dresser, Coastal Threads, phone → Actions → Change outfit) opens the same screen on Outfits; what you pick there is worn and saved at once and other players see it. Adventures saved before this keep the look they had (it appears in their closet as "Classic look"). The 20 outfits and 11 hairstyles come from the supplied Meshy pack; how they were rigged, what could not be repaired and how to add more is in [Docs/CHARACTER_CREATION.md](Docs/CHARACTER_CREATION.md) and [the asset report](Reports/Sidney/CharacterCloset/ASSET_REPORT.md). Acceptance run: `Tools/test_customizer_on_d.ps1`.

### Meshy town expansion (October 15, 2026)

The supplied Meshy exports now add four neighbours: **Poppy** near the cafe, **Hazel** in the park, **Finn** at the wharf and fishing pier, and **Cedar** along Beacon Avenue. They have conversations, friendships, daily schedules, and fitted animation rigs. Their original textures and face artwork are retained.

**Buddy**, the bandana dog, waits outside your home. Press **E** near him to pet him and ask him to follow; press E again to ask him to stay. He waits outside while you enter a building or drive.

Your driveable car, traffic, and 108 parked cars use the supplied road-trip model in five paint colours. Taxis use the yellow version. The harbour has 37 instances of the supplied fishing boat in four colours, with 14 original sailing boats and 10 moored sailboats retained. Colour masks preserve the car's windows, tires, roof and luggage, and the boat's wooden details.

**Hazel's seaside cottage** replaces a residential cottage southwest of your home, at approximately (-180, -115). It is an exterior model with collision. Its source export had no UVs or materials, so its simple temporary colours can be replaced when a textured export arrives. The original starter cottage has since been retired; its lot is now plot P8.

The weather follows the automatic daily forecast. Only the Harbour Office (the admin website, `Docs/HARBOUR_OFFICE.md`) can set Sunny, Light rain or Heavy rain for everyone; players no longer choose it.

The preserved source packages are in `ArtSource/MeshyExpansion`. `Tools/prepare_meshy_expansion.py` prepares game meshes, rigs, and maps; `SidneyHarbor.EditorTools.SidneyMeshyExpansion.Install` imports and places them without rebuilding the town. Inventory, preparation manifests and installation reports are in `Reports/Sidney/MeshyExpansion`; the rendered gameplay acceptance tour is `Tools/test_expansion_on_d.ps1`.

The remaining PNGs are reference images. In particular, `cat.png` has no accompanying 3D export, so no substitute cat model was made.

### Imported Alex character (October 15, 2026)

Choose **Alex** in character creation or the wardrobe to use the supplied textured Meshy explorer. The original model topology, UVs, and four 2048-pixel texture maps are retained, with a fitted humanoid rig for the existing game animations. The export has no eyelid morphs, so Alex uses the original textured eyes without the earlier replacement eye geometry.

Original assets are in `ArtSource/ImportedHero/MeshyOriginal`; `Tools/prepare_imported_hero.py` prepares the rig and Unity texture maps. `Reports/Sidney/TexturedHero/import-manifest.json` records source hashes and geometry counts. To rebuild with temporary files, package caches, logs, and crash reports on D:, use `Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory`. The optional `-LowMemory` flag keeps shared town meshes instead of allocating static combined copies during the build; it does not change the saved scene or character quality.

Double-click **Global.cmd** and choose Play. An older zip, `Builds/SidneyHarbor-Meshy-Town-Windows.zip`, carried its own launcher beside that package. Keep the executable and its data folder together. Unity and Blender are not required to play. The launcher puts temporary files and logs on the game's drive; saves live in `UserData` beside the executable. Existing Sidney saves are copied from the former location on the first launch.

In a new life, choose your home first, then read its mailbox. Existing adventures without a house start by choosing one too. Accept a commission at the quay, buy **2 linen and 1 thread** inside Needle & Thread, make the quilt at home, and deliver it to the noticeboard. Buy furnishings inside Woods & Co. and place them in your home. The commission and three neighbourhood chores remain repeatable.

Press **M** to open the Map screen: the illustrated town with ten places listed either side of it and pinned on it. Drag to pan, scroll or use **+** / **−** to zoom, and the pin button brings your red marker back to the middle; other players in your town show as named markers. Click a place (in the list or on the map), confirm, and you are taken to its doorstep. **Esc** or **M** closes it. The phone's **Map** tab (open the phone with **J** or **I**) is the directions map: click any place there (or right-click anywhere to drop your own marker) and a card shows how far it is with the way there drawn on the map. **Start route** draws the route on your minimap (blue dots on foot, a blue line along the streets in a car or taxi). It re-plans if you wander off and ends when you arrive; while it's on, opening the phone's map shows its card with **End route**. The map names every street and area, and its legend shows or hides activities, shops, apartments, taxi stands, landmarks and friends. On the minimap, the blue arrow is you (the soft cone is where the camera looks), N/E/S/W turn around the rim, and your home, car, goal and destination stay on the rim when they're out of view. **Esc → Settings → Minimap** switches between a map that turns with the camera and one that keeps north at the top. Stores have open doorways: walk inside and approach the counter, then press **E**. Seventeen commercial interiors offer groceries, sewing supplies, furniture, clothing choices, café service, flowers, or social-club activities. The blue market on the pier is accessible from the waterfront dock. Other residential houses are private; your own house is enterable.

## Life in town

The playable town spans approximately 360 × 224 metres, with coastal terraces, Beacon Green, Mariner Gardens, shopping streets, the music lawn, a blue pier market, and a protected waterfront. This is an interpretation of Sidney's coastal character, not a street-for-street reconstruction.

Forty-one named residents include walkers, social pairs, seated neighbours, and shopkeepers. Talk with **E**, type a message, or choose a conversation topic. Replies are written locally for the game and keyed to topics; this is offline NPC conversation. Different topics build friendship up to three times per day. Bread, bouquets, and packed picnics make gifts, once per neighbour per day. Nearby neighbours greet you and respond to gestures.

Your car waits on Bevan Avenue. Approach its driver's side and press E. W/S accelerate and reverse, A/D steer, Space brakes, H sounds the horn, and E gets out when stopped. Town traffic follows the streets; taxis can be called from taxi stands.

**Shared cars online.** When friends visit, everyone's car is in town and seats four. Beside your own car, **F – Car settings** opens **Car security**: choose who can drive it (**Everyone**, **Friends only**, **Selected players** or **Owner only**, the default) and pick friends or allowed drivers from the players who have visited. Your choice is saved with your game, and your friends list is kept with your settings. Anyone can press E at a friend's car to ride along: the driver's door gives you the wheel when the seat is free and you're allowed, otherwise a passenger seat. Passengers have no controls, are seen sitting in the car by everyone, and get out with E when the car stops. When the driver gets out, the passengers stay in their seats. Your car arrives at the lot you choose in town and leaves with you. Cars stop for friends on foot just as for the townsfolk: drive into a friend and they take the same cartoon tumble (everyone sees it, and they're back up in about three seconds); creep into them and you only nudge them along.

Choose your playable character during creation or at the wardrobe. **C** switches camera views; **B** opens actions and gestures. Unoccupied waterfront benches can be used with E; move or press E to stand. **J** opens the journal.

## Activities

| Activity | Where | Play |
| --- | --- | --- |
| Quilt commissions | Your home's sewing table | Choose fabrics, reproduce a patchwork, time twelve stitches, then deliver the quilt. |
| Catch and release | Old pier | Wait for a bite, press Space to hook, hold/release to keep line tension in the safe band. |
| Café service | Café or bakery counter | Read four orders and assemble the ingredients in order. Three mistakes end the shift; retry freely. |
| Bouquet workshop | Florist counter | Follow three four-flower arrangements; keep the bouquet to give away. |
| Complete the Stitch | Social club / bookshop | Complete five repeating motif patterns. |
| The Notions Cabinet | Social club / bookshop | Find eight matching pairs in sixteen drawers. |
| Thread Rush | Social club / bookshop | Sort falling notions into four baskets with 1–4 or the mouse before time runs out. |
| Mystery Club (2–3 players, online) | Sidney Library club board, then around town | Follow your role's lead, share your clue, agree on the answer together, recover the item and return it to Maria. |

Each activity displays its instructions before it starts. The first three successful completions of each additional activity pay coins each day; later attempts remain available as practice. Leaving an unfinished game has no fee. Rest in your own bed to advance the day and refresh chores, friendship opportunities, gifts, and activity rewards. The clock continues through the entire night: stay outside, explore, and play available activities at any hour. The next town day begins at 7 am without sending you home. Sleeping in a bed remains optional.

Nine furniture items can be bought, placed, rotated, moved, and returned to inventory. The catalogue includes a patchwork rug, potted flowers, side table, floor lamp, reading chair, bookcase, flower box, bistro set, and sofa. It preserves space at the doorway and caps placed furniture at 30 pieces.

## Controls

Every list of controls in the game (the hint on your first days, **Esc → Controls**, the phone's **Actions** tab) is generated from one table, `Assets/Sidney/Scripts/Game/SidControls.cs`; this section mirrors it.

**Point and click (the pov update).** The game is played with the mouse: click where you want to go and your character walks there, round whatever is in the way; click a person or a thing and you walk up and use it. There are exactly **two camera views**, switched with **C**, the **View** button at the bottom right (it reads *View: Follow* or *View: Town Overview*) or **Settings → Controls → Camera view**:

- **Follow** — the everyday camera: it looks down on you from behind and above and glides round behind you as you walk.
- **Town Overview** — a free camera that looks across Sidney Harbour at a slant (about 36° down, like a city builder's camera, rather than a map from straight above) for looking round the whole town. Your character stands perfectly still where you left it (nothing is sent to other players but that you're standing there). Drag or W A S D to pan, right-drag or Q / R to turn (drag up and down to tilt), the wheel to zoom (out to 150 m, where the town still reads well), Space to come back over your character. The **Camera** panel at the bottom right does the same with buttons: **turn left / right**, a **compass** whose needle shows where north is (click it to face north) and **Back to me**; zooming is the wheel's job. It is built from the interface guide (`SidDesign`: Sour Gummy headings, Quicksand text, the guide's colours and its 57-high Primary / Secondary buttons), and so are the building cards. **Click a building** for what you can do there: a shop, café, bar, arcade or store — *Go inside* (the apartment blocks: *Enter the lobby*; Grace's House: *Visit*); your own house — *Go inside*, *Decorate*, *Teleport to front door*; a neighbour's house — *Someone lives here.* (nothing to press yet); online, another player's house shows their name. Pointing at a building names it; Esc, the card's × or a click on open ground closes the card. **C**, **Esc** or the View button glides the camera back down into the Follow view. It opens outdoors and on foot (step out of a car or a building first).

`Tools/test_click_move.ps1` plays through both views in four places round the town and saves pictures of each, and tries the Camera menu, the zoom-out limit and picking buildings (every shop, a neighbour's house, and going into, decorating and teleporting to your own house); `Tools/test_online_on_d.ps1 -Scenario overview` checks Town Overview with two players online.

| Point and click · Follow view | |
| --- | --- |
| Click | Walk to that spot (a ring shows where you're going) |
| Click a person or thing | Walk up to it and talk, use, sit, open the door, get in |
| Hold the button | Keep walking after the pointer |
| Double click | Hurry there (longer trips are jogged anyway) |
| Right-drag · Q / R | Turn the view (or the arrows at the bottom right) |
| Wheel | Zoom the view in and out |
| C | Camera view: Town Overview (C again, or Esc, comes back to Follow) |
| W A S D · E · Space | The keys still walk, use and jump |

| Town Overview | |
| --- | --- |
| C · Esc · the View button | Back to the Follow view, down by your character |
| Drag · W A S D / arrows | Pan across the town (Shift: faster) |
| Right-drag · Q / R | Turn the view (drag up and down to tilt it) |
| Wheel · + / - | Zoom in and out (only as far out as the town still reads well) |
| Click a building | What you can do there: go into a shop; at your house go in, decorate or go to the front door; a neighbour's house just shows who lives there |
| Camera menu | The panel at the bottom right: turn left / right, the compass (click: face north), Back to me |
| Space | Back over your character |

| Walking with the keyboard | |
| --- | --- |
| W A S D | Walk |
| Shift | Jog while held (or always jog, in Settings) |
| Space | Jump |
| E / F | Talk, use, sit, open doors, get in your car |
| Q / R | Turn the camera |
| K | Photo mode: frame a picture and save it |

| Phone & menus | |
| --- | --- |
| M | Town map: places and fast travel |
| Tab | Who's in your online town, and its code |
| J / I | Journal / bag |
| B | Actions: emotes, outfits, decorating |
| Esc | Back, or the pause menu (on every screen, including the title, minigames and the wardrobe) |

| Emotes & resting | |
| --- | --- |
| 1 – 5 | Wave, handshake, and three dances (the same key again stops a dance) |
| 2 | Hold out your hand: a friend beside you shakes it with E (move to stop) |
| G | Sit on the ground / stand up |
| X | Stop an emote |
| E · Space · move | Stand up from a seat |

| At home | |
| --- | --- |
| H | Decorate (inside your home) |
| Click | Pick up or place a piece |
| R · wheel | Rotate the piece (Shift + R the other way) |
| Ctrl | Fine placement while held |
| Delete | Put the piece away |
| H / Esc | Done decorating (Esc first drops a held piece) |

| Driving & taxis | |
| --- | --- |
| W / S · A / D | Drive / reverse · steer |
| Space | Brake (hold during a taxi ride to hurry it along) |
| H | Horn |
| E | Get out |
| F (by your car) | Car security: choose who can drive it |

| In the sea · playing together | |
| --- | --- |
| W A S D / Space | Swim / climb out at a ledge |
| T | Chat with everyone in town |
| V (hold) · N | Talk to players near you · mute your microphone |
| P | People & friends: mute, block, friend requests, join friends (see `Docs/SOCIAL.md`) |
| Y | Answer a friend's town invitation |
| E (friend's car) | Drive it if they let you, or ride along as a passenger |
| E (friend's held-out hand) | Shake hands |

| Photo mode | |
| --- | --- |
| K | Photo mode on / off (also **Esc → Photo mode** and **B → Photo mode**) |
| Drag (right or left mouse) | Look around |
| W A S D · Q / E | Move the camera · down / up (Shift faster, Ctrl slower) |
| Wheel · Z / X | Zoom · tilt |
| 1 – 8 | Strike a pose (emotes) |
| G · H · R | Thirds grid · hide the photo panels · back to where the camera started |
| Space · Enter | Take the photo |
| Esc | Leave photo mode |

**Photo mode.** Press **K** (or choose **Photo mode** in the pause menu or the phone's **Actions**) to free the camera and frame a picture. The HUD steps aside and you stand still while the camera flies, turns, zooms and tilts; it slides along walls and stays within 30 m of you (inside the room you are in, indoors). Photos are the game view only — the HUD, the photo panels, name tags, chat and notifications are never in them, and the floating door badges and green free-lot lawns hide too. Each photo is saved as its own PNG in **Pictures\Sidney Harbour** (`SidneyHarbour_2026-11-19_001.png`, numbered on from the day's highest number; an existing file is never replaced). A card shows the picture with its exact file name and folder (**Show in folder**, **Copy path**), and a notification says the same. If the folder can't be written (permissions, a missing drive, a full disk) the card says why; when the game's own backup folder (`%USERPROFILE%\AppData\LocalLow\…\Photos`) works, the photo is saved there instead and the card says so. Online, photo mode is yours alone: the town, its clock and your friends carry on, they see you standing (and posing) where you were, and push-to-talk still works. Leaving puts the camera, the view (first or third person), the HUD and the controls back exactly as they were. The check is `-sidneyPhotoAudit <dir>` (`SidPhotoModeAudit.cs`) and `Tools/test_online_on_d.ps1 -Scenario photo`.

**Your look.** Every new life starts as Alex. The **wardrobe** — the dresser in your home, Coastal Threads, or **B → Change outfit** — lets you dress as any neighbour or townsperson: pick a tile to try the look on in the world, drag (or A / D) to turn round, then **Wear this look** to keep it or **Cancel** / **Esc** to change back. Your choice is saved straight away and friends visiting in co-op see it too.

The pause menu also has Settings (three graphics presets: Gentle, Balanced, Beautiful; a 30 / 60 FPS cap) and an "Unstuck me" return to your house (or Bevan Avenue before you have one).

## Saves and compatibility

Current Sidney progress lives in `UserData/sidney_save.json` beside the executable, with preferences in `sidney_settings.json`. The existing version-2 save format is retained; older saves default to Automatic forecast. On the first portable launch, existing Sidney save/settings files are copied from Unity's former user-data location without modifying the originals. Keep `UserData` when updating a build.

Automated verification uses isolated saves under `Reports`; it does not read or overwrite your normal game progress. The original local StitchingGame files are unchanged. A pre-upgrade source archive is retained at `../Backups/Harbor-0.2.0-source.zip`.

## Unity and Blender source

The current playable scene is `Assets/Sidney/Scenes/Sidney.unity`; gameplay scripts are under `Assets/Sidney/Scripts/Game`. Build it with `Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory`. This uses the existing portable Unity installation on D: and redirects task caches and logs to D:. The older `Assets/Harbor` scene and authoring tools are retained as historical source.

**Town Planner (developer mode).** Run `dev.cmd` to start the local game build in dev mode (it rebuilds the build once, with hidden Unity, when it predates dev mode): fly around, test townsfolk and traffic, and move, rotate or remove existing buildings (including the old ones baked into the town meshes), fences, trees and props as a proposal. It also has an asset showroom (F4), a photo mode (F5), resident schedules, minigame shortcuts, dev-save cheats, a performance overlay (F9) and an accessibility preview. Proposals are saved and exported, as JSON plus Markdown for an AI assistant, to `Reports/Sidney/TownPlanner`; nothing in the game or its data is changed. See [Docs/TOWN_PLANNER.md](Docs/TOWN_PLANNER.md).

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

For the current Meshy expansion, run `Tools/test_expansion_on_d.ps1`. It checks the four imported NPCs, conversations, animation and navigation, Buddy's follow/stay behavior, driving and wheel motion, boat routes, retained sailboats, the cottage, and rain controls including save/reload and small-screen layouts. It writes a fresh result and rendered screenshots to `Reports/Sidney/ExpansionAudit`. `Tools/package_expansion_on_d.ps1` packages the passing build and verifies the ZIP. These tools keep their temporary data and isolated test saves on D:.

The following reports describe earlier development milestones and are retained for reference:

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

This build is online only: every game is played in a town, public, private or on your local network. NPCs and traffic use authored routes and routines. It expands the home and crafting loop into a social town; it is not a complete port of every original 2D minigame. Extended player testing remains valuable beyond automated checks.

Free assets come from Kenney, Quaternius, Poly Haven, and the credited audio creators. Fab's free catalogue was investigated, but direct asset access returned HTTP 403; no Fab model is included. No image-generation model was used. All asset licenses and source links are in **ATTRIBUTIONS.md** and bundled with the portable build.
