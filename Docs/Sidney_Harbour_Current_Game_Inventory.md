# Sidney Harbour — current game inventory

Static inspection of the Unity project as of 2 November 2026. This document describes what the current Sidney gameplay code and data actually support. It is a reference for design proposals. It does not recommend new features.

**Verification for this document: static inspection only.** The game was not launched. Behaviour below is what the scripts, data files, and project settings say will happen. Places where a running build would be needed to confirm a count, a scene placement, or a feel are marked **Needs verification**.

**Which game this describes.** The playable town is `Assets/Sidney/Scenes/Sidney.unity`, built by `SidneyGameBuilder` and played as `Builds/Windows/SidneyHarbor.exe`. Gameplay scripts live in `Assets/Sidney/Scripts/Game`. An older scene, `Assets/Harbor/Scenes/SidneyHarbor.unity`, and the `Assets/Harbor/Scripts` gameplay layer are still in the project. Several claims in the root `README.md` describe that older layer (or an earlier Sidney milestone) and do not match the Sidney scripts read for this inventory. Those differences are called out where they matter.

---

## 1. Game overview

| | |
| --- | --- |
| Feature | Coastal life game in an interpreted Sidney, British Columbia |
| Player-facing behaviour | Walk a single town, choose one home, talk to neighbours, sew quilts, fish, garden, shop, decorate, drive, and optionally play with other people in the same town |
| Access | Title screen after sign-in. Play starts in `Sidney.unity` |
| Status | Implemented and connected |
| Evidence | `Assets/Sidney/Scripts/Game/SidGame.cs` (flow), `SidMenu.cs` lines 95–107 (title buttons), `ProjectSettings/ProjectSettings.asset` (`productName: Sidney Harbour`, `bundleVersion: 0.3.0`) |
| Verification | Static inspection only |

### What the player does

A new life starts on Bevan Avenue. The current goal system asks the player to choose a house on a green lot, read that house’s mailbox, meet Nora, take a quilt commission from the harbour noticeboard, buy fabric and thread, sew at home, deliver the quilt, buy and place furniture, plant the community garden, and bring a scone and flowers to Nora’s evening picnic. After that chain, the goal text becomes “Explore, visit friends, or check the noticeboard,” with repeatable commissions and daily errands still available.

The apparent loop is: explore the town on foot, by car, or by taxi; earn coins from commissions, errands, shops’ work shifts, fishing sales, and decorating; spend coins on supplies, food, seeds, and furniture; return home to sew, cook, wash up, and sleep if the player wants the next morning.

### Modes

| Mode | What it is | Status |
| --- | --- | --- |
| Solo adventure | One local save. The town’s people, traffic, and clock run on this machine | Implemented and connected |
| Play together (online) | Up to 8 players in one town through Unity sessions (public, private with a code, or same-network). Each player keeps their own save | Implemented and connected |
| Classic co-op | Older UDP session on the local network, still offered on the Local network tab | Implemented and connected, older path |

Solo and online use the same scene. Online does not load a different map.

### Platform, controls, camera

| Topic | Finding |
| --- | --- |
| Platform | The player builder targets 64-bit Windows (`Builds/Windows/SidneyHarbor.exe`). Project graphics APIs list only `WindowsStandaloneSupport`. No mobile or console target was found in the inspected settings |
| Controls | Keyboard and mouse. The control list is generated from `SidControls`. Legacy Unity input (`activeInputHandler: 0`). No gamepad table was found |
| Camera | Third-person orbit by default (mouse look, wheel zoom, Q/R orbit). **C**, or zooming all the way in, switches to first person. Conversations use a two-shot. Decorating uses a dollhouse cut-away |
| Perspective | 3D, metres, Y up |

Evidence: `SidControls.cs` lines 9–21; `SidCamera.cs` lines 6–36; `SidneyGameBuilder.PlayerOnly` builds `BuildTarget.StandaloneWindows64` (`SidneyGameBuilder.cs` line 480); `ProjectSettings/ProjectSettings.asset` lines 306–307 and `activeInputHandler: 0`.

### Starting experience and navigation

1. Title screen. If accounts are configured, a sign-in card blocks play until the player has an account and a unique nametag. A remembered account can play while offline.
2. **Continue** loads that account’s save. **New life in Sidney** confirms the nametag and starts as Alex.
3. The screen fades into the town. A new life, or a save with no stored position, is placed on Bevan Avenue (or at the owned house’s front path once a home exists).
4. The HUD shows the clock, coins, the current goal, a minimap, and an **E** prompt when something usable is in front of the player.
5. **M** opens the phone on the map. **J** journal, **I** bag, **B** actions, **H** decorate inside the player’s home, **Esc** pause. **Tab** opens the online town panel (who is here, and the town code) even in solo play.

Evidence: `SidGame.Start` / `NewGame` / `Continue` / `Begin` (`SidGame.cs` lines 51–188); `SidMenu.cs` lines 95–107 and 250–268.

---

## 2. Player capabilities

| Feature | Player-facing behaviour | Access | Status | Rules and limits | Evidence | Verification |
| --- | --- | --- | --- | --- | --- | --- |
| Walk, jog, jump | WASD walks. Shift jogs, or always-jog in Settings. Space jumps. Indoor walk is slightly slower | Anywhere the capsule can stand | Implemented and connected | Walk about 2.3 m/s, jog about 5.2 m/s. Jog is suppressed indoors | `SidPlayer.cs` lines 14, 260 | Static inspection only |
| Look and camera | Mouse looks, wheel zooms, Q/R turns the camera, C toggles first person | Play mode | Implemented and connected | First-person hides the body except its shadow. Reduce-motion removes walk bob | `SidCamera.cs` lines 20–57 | Static inspection only |
| Interact | **E** or **F** uses the nearest valid target in front of the player | HUD prompt | Implemented and connected | Target must be inside its radius, roughly in front of the player, enabled, and not occupied | `SidPlayer.FindTarget` lines 599–614; `SidInteractable.cs` lines 12–28 | Static inspection only |
| Sit | Benches, picnic tables, and other seats. **G** sits on clear ground. Stand with E, Space, or movement | Seats in the town; ground anywhere the sit check passes | Implemented and connected | Ground sit is refused while swimming, driving, riding, airborne, or frozen | `SidPlayer.cs` lines 353–402; `SidGame.Interact` seat case line 239 | Static inspection only |
| Emotes | 1–5: wave, handshake (2 holds a hand out; a friend beside you presses **E** to shake it), dance, groove, disco. **X** stops an emote. **B** opens the actions list | On foot | Implemented and connected | Refused while swimming, driving, riding, airborne, or frozen | `SidControls.EmoteNames`; `SidPlayer.cs` lines 353–357 | Static inspection only |
| Swim | Entering deep water floats the player. WASD swims. Space climbs out at a ledge | Open water around the town | Implemented and connected | Swimming is off inside closed rooms | `SidPlayer.cs` lines 24–26, 281–286, 514 | Static inspection only |
| Drive own car | Approach the driver’s side and press E. W/S drive, A/D steer, Space brakes, H horn, E exits when stopped | Car appears once the player owns a house; it parks with that home | Implemented and connected | About 13 m/s top speed. The car is hidden until a house is owned. Passengers have no controls | `SidVehicle.cs` lines 7–33, 185–200; `SidGame.SaveNow` lines 203–204 | Static inspection only |
| Ride or drive a friend’s car | E at a friend’s car. Driver’s seat if allowed and free, otherwise a passenger seat | Online, beside that car | Implemented and connected | Four seats. Default permission is owner-only for driving; anyone can ride. Host assigns seats | `Docs/ONLINE.md`; `SidNetPlayerCar.cs`; `SidCarAccess` in `SidData.cs` lines 41 | Static inspection only |
| Car security | **F** beside the player’s own car | Next to own car | Implemented and connected | Everyone / Friends only / Selected players / Owner only. Saved on the adventure. Friends list is in settings | `SidData.cs` lines 63–65, 136–137 | Static inspection only |
| Taxi | Call from a taxi stand (the map no longer calls taxis). Space during the ride hurries it | Stands placed from town data | Implemented and connected | Local only. A riding player’s avatar is hidden from other players. Cancelled when the player goes to bed | `SidTravel.cs`; `SidTaxi.cs`; `SidGame.SleepRoutine` line 313; `Docs/ONLINE.md` line 55 | Static inspection only |
| Routes | Map: click a place or right-click to drop a marker, then **Start route**. Shown on the minimap. Replans if the player leaves it. Ends on arrival | Phone map (**M**) | Implemented and connected | Foot route uses dots; a car or taxi uses a street line | Root `README.md` map section matches `SidMapView` / `SidRoute` | Static inspection only. Exact replan feel: Needs verification |
| Talk | **E** on a named neighbour opens a portrait conversation | Near that person | Implemented and connected | See activities and NPCs | `SidDialogue.cs` | Static inspection only |
| Gifts | One giftable item per neighbour per day | Dialogue option | Implemented and connected | Notions, letters, thimbles, and seeds cannot be gifted. Loved +80, liked +45, disliked −10, other +20 friendship points. Menu shows at most six items | `SidDialogue.cs` lines 113–118, 170–189 | Static inspection only |
| Wardrobe | Wear another character’s look | Dresser at home, Coastal Threads, or **B → Change outfit** | Implemented and connected | New lives start as Alex. Choice saves immediately and is shown to other players. Hair and skin tables exist; the creator no longer offers Leo or Mia | `SidLooks.cs` lines 17–24; `SidWardrobe.cs`; `SidMenu.cs` lines 241–242 | Static inspection only |
| Bag | View carried items. No use-from-bag action was found | **I** or phone Bag tab | Implemented and connected | Stack size caps at 999. Selling happens at the market (harvest) and fish market or Hal (fish), not from the bag | `SidState.Add` `SidData.cs` lines 143–148; `SidPhone.Bag` lines 483–497 | Static inspection only |
| Journal | Current goals and quest cards | **J** | Implemented and connected | Reads the same quest state as the HUD | `SidPhone.cs` lines 77, 425 | Static inspection only |
| Decorate | Pick up, place, rotate, store furniture. Paint walls and floors | **H** inside the player’s own home | Implemented and connected | See Homes. Visitors need the owner’s decorate permission | `SidHome.CanDecorateHere` lines 428–438 | Static inspection only |
| Pet Buddy | **E** toggles follow / stay | The dog placed outside the home area | Implemented and connected | Follow uses the navmesh. He is a local pet, not a synced online object | `SidBuddy.cs` lines 23–28; placement in `SidneyMeshyExpansion.cs` lines 355–359 | Placement in the saved scene: Needs verification |
| Stand on boats | Some boats have collision the player can stand on. Sailing boats move on loops by themselves | Harbour water | Implemented as world objects | No player helm, throttle, or “drive this boat” interaction was found | `SidBoat.cs`; `SidSailing.cs` lines 5–17 | Whether every placed boat is walkable: Needs verification |
| Unstuck | Pause → **Unstuck me** returns to the house, or Bevan Avenue if there is no house | Pause menu | Implemented and connected | | `SidMenu.cs` line 261; `SidGame.ResetToHome` | Static inspection only |

**Not found:** a player-sailed boat, a second personal vehicle to buy, climbing beyond the swim-out ledge, an inventory hotbar, or combat.

---

## 3. World and locations

The town is one scene. Doors do not load another Unity scene. Closed rooms (shops, apartment lobbies, house interiors) are objects in the same scene and are switched on only while the player is inside.

Documented town bounds in `sidney_layout.json`: x from −402 to 170, z from −275 to 255, sea level y = −1.7. The root README’s “about 360 × 224 metres” is a smaller description of the walkable character of the town, not these data bounds. Units are metres.

| Location | Purpose | How the player gets there | What they can do | Status |
| --- | --- | --- | --- | --- |
| Bevan Avenue and the corner lot (12 Bevan, plot P8) | Start of a new life; community garden; old starter cottage is retired | Spawn before a home exists; map | Choose a lot, garden, find the car once a home exists | Implemented and connected |
| Residential lots | Player home and neighbour houses | Walk up to a green lot and press **E** while choosing | Preview and confirm one home. Other houses are private unless online house rules allow entry | Implemented and connected |
| Beacon Avenue shops | The main shopping street | Walk in through open doorways, then **E** at the counter | See shop table below | Implemented and connected |
| Beacon Park / bandshell | Nora’s meeting place and the picnic | Walk; goal marker | Talk, sit, postcard/admire spots | Implemented and connected |
| Harbour noticeboard | Quilt commissions and news | Walk; goal “board” | Read and accept a commission | Implemented and connected |
| Wharf and fish market | Fish sales and Hal | Walk | Shop when Hal is working; sell fish | Implemented and connected |
| Fishing pier | Three fishing spots in layout data (`wharf_fishing`, `pier_fishing`, `pier_fishing2`) | Walk | Fish | Implemented and connected |
| Port Sidney Marina and waterfront | Scenery, boats, promenade | Walk or swim | Admire landmarks, sit, swim | Playable space. Boats are not player-driven |
| The Harbour Lights, Restaurant & Bar (Beacon Avenue, in place of Golden Lantern Kitchen) | The dancing place: dining room, curved bar, dance floor, stage | Door on Beacon Avenue (map: activities) | Sit at 28 dining chairs and 6 bar stools, order from the bar menu, dance on the dance floor (the synced dance emote), see the stage | Implemented and connected (`SidneyRestaurant.cs`, `SidRestaurant.cs`). Live music and table service are prepared as zones and interaction points but not playable yet ("coming soon") |
| Morning Tide Coffee House (Beacon Avenue, in place of Beacon Bakery) | The coffee shop: counter, pastry case, lounge, tables, pavement bistro sets | Door on Beacon Avenue | Sit on 16 seats inside (chairs, tub armchairs, the sofa) and 4 bistro chairs outside, order at the counter (Rosa's menu), look at the pastry case and the menu board | Implemented and connected (`SidneyCafe.cs`, `SidCoffeeShop.cs`). Ordering pastries and social activities are prepared as zones but not playable yet |
| Harbour Homes Realty, Saanich Motors | Extra interiors built by the town polish pass, below the street | Door, then counter | Realty sells a new house for your lot (the house chooser, paying the difference) or shows the free lots before your first home; the dealership is a keyring conversation | Implemented and connected. “Test drives” are spoken as not available yet (`SidShops.cs`) |
| Apartment blocks (`cozy_apartment_*`) | Lobby, lift, roof garden with seated residents | Front door, then the lift | Visit and sit. These are not player-owned homes | Built by `SidneyPolish.Apartments`. How many blocks the saved scene contains: Needs verification |
| Hazel's seaside cottage | Exterior neighbour model with collision | Walk up to it | Scenery / collision. Not a player interior in the housing list | Placed by the Meshy expansion installer. Present in the saved scene: Needs verification |
| Islands, Mount Baker, far shore | Horizon scenery | Seen from town | Not a destination with interactions | Decorative |
| Shop and house interiors | Real rooms the player enters | Door fade, then the room is enabled | Counters, seats, home functions | Implemented and connected. Window displays on the street are separate from the room behind the door (`Docs/TOWN_RULES.md` RC8) |

### Shops from town data

Layout POIs (`sidney_layout.json`) define these counters. A normal shop is open only while its keeper is at work and within 12 m. `furniture_catalog` is exempt from that check, but no POI with that id was found.

| Id | Name | Keeper | Sells or does |
| --- | --- | --- | --- |
| supplies | Needle & Thread | Maggie | Eight fabrics, thread, batting |
| cafe | Morning Tide Coffee House (replaced Beacon Bakery, same lot and store id) | Rosa | Coffee, tea, scone, bread. While she is working, dialogue can start a counter shift |
| flowers | Seaside Florist | Evelyn | Seeds and three plant furnishings. While she is working, dialogue can start bouquet arranging |
| market | Fresh Market | Tom | Groceries and some seeds. Can sell the whole harvest |
| furniture | Woods & Co. | Priya | Furniture with a price, except the Plants category |
| books | Sidney Booktown | Daniel | Decor furniture, the bookshelf, and the lantern. No book minigames are started from this counter in Sidney scripts |
| wardrobe | Coastal Threads | Grace | Opens the wardrobe |
| fishmarket | Fish Market | Hal | Sells every fish in the bag at the catalog sell price |

Three further counters are created by `SidneyPolish` rather than the layout POI list: The Harbour Lights (food and alcohol-free drinks, the bar's Order counter), Harbour Homes Realty (sells houses: `SidShops.Realty`), Saanich Motors (keyring only). They do not use the keeper-hours check.

Evidence: `SidneyGameBuilder.cs` lines 190–208; `SidGame.Interact` shop case lines 248–255; `SidCatalog.Shop` `SidData.cs` lines 507–519; `SidneyPolish.cs` lines 705–717 and 1557–1585.

### Moving between places

- On foot, by swim, by the player’s car, by taxi, or by a map route.
- Entering a shop, lobby, or house fades and teleports. The destination room is enabled; the previous room is disabled (`SidGame.PlaceAt`, `SidRoom`).
- There is no fast travel that skips the taxi or the walk, other than the pause-menu unstuck return home.
- Locked homes: in solo play, other houses are not the player’s door. In online play, entry follows that house’s security setting.

### Lots

`sidney_plots.json` authors six named plots: P1, P3, P4, P5, P7, and P8 (P2 and P6 are noted in that file as dropped). Further residential lots are generated at town-install time from existing house models, with ids `R_<x>_<z>` (`SidneyHousing.ResidentialPlot`). The root README and `Docs/ONLINE.md` say 142 validated lots and 124 lots where every cottage fits. Those numbers are not constants in the runtime script; `SidHousing.OnlinePlot` computes the online-capable set. **Needs verification** against the current `Sidney.unity` if a proposal depends on an exact lot count.

A separate list, `sidney_layout.json` `lots` (83 entries), is an authoring/layout list. Town rules say it is not the same system as housing plots.

---

## 4. Activities and gameplay systems

Shared pattern for a new activity that should feel native: an object with `SidInteractable` and a `SidKind`, a prompt when the player faces it, then either a `SidWindows` card or a minigame. Minigames that use the paper frame extend `SidMini` (title band, close button, three-star results, mode `Minigame`). Fishing is in-world and does not use that frame. `SidGame.Handlers` can register an extra kind without editing the big switch.

The root README’s table lists **Complete the Stitch**, **The Notions Cabinet**, and **Thread Rush** at a social club or bookshop, with a daily coin cap on the first three successes. Those three activities exist in `Assets/Harbor/Scripts/HarborLifeUI.cs` and `HarborActivitySession.cs`. No Sidney script starts them. Sidney Booktown sells furnishings. Treat those three games as **prototype or unused** relative to the current Sidney scene.

### Story: Settling in

| | |
| --- | --- |
| How it starts | Automatically on a new life, after a home exists |
| Steps | Read mailbox → find Nora at the bandshell → noticeboard → buy fabric and thread → sew → deliver → buy and place furniture → plant the community garden → picnic with Nora from 5 pm (scone, plus a bouquet or sweet peas) |
| Completion | Picnic sets `picnic_ready`, +150 friendship with Nora, +100 coins |
| Failure | No fail state. Steps wait until their items and flags exist |
| Repeatable | No. Flags stay set |
| Status | Implemented and connected |
| Evidence | `SidQuests.Story` lines 14–24; `SidDialogue.Picnic` lines 146–154; mailbox letter `SidWindows.cs` line 206 |

### Quilt commission

| | |
| --- | --- |
| How it starts | Harbour noticeboard. Three offers per day, seeded from the day number. Accepting replaces any current commission |
| Player actions | Buy at least two fabric bundles and one thread. At the sewing table: choose fabrics, match a patchwork, then a stitching timing round. Deliver the finished quilt to the named neighbour |
| Completion | Delivery removes the quilt, pays the commission, +120 friendship |
| Pay | Base 140 plus 0–5 steps of 15, plus 40 if more than three quilts have been made, plus 20 coins per sewing star |
| Failure | Leaving the minigame does not charge a fee. Materials are consumed when a quilt is finished |
| Repeatable | Yes. Another commission can be accepted after delivery |
| Requirement | Sewing table (an essential piece; the game puts one back if it would be lost) |
| Status | Implemented and connected |
| Evidence | `SidQuests.cs` lines 73–115; `SidQuilt.Open` lines 23–30 and 218–227 |

### Bea's post round

| | |
| --- | --- |
| How it starts | Talk to Bea once per day, if no post quest is active |
| Player actions | Carry three letters and deliver each by dialogue |
| Completion | +60 coins. Each delivery is +20 friendship |
| Repeatable | Once per in-game day (`post_<day>` flag). Finished quests are cleared on a new day |
| Status | Implemented and connected |
| Evidence | `SidQuests.StartPost` / `TryPost` lines 119–139; `SidDialogue.cs` lines 104–105 |

### Hal's fish request

| | |
| --- | --- |
| How it starts | Talk to Hal from day 2, once per day |
| Player actions | Catch 3 fish after accepting (any species; it counts `fishCaught`, it does not remove fish from the bag) |
| Completion | +90 coins, +60 friendship |
| Repeatable | Once per day |
| Status | Implemented and connected |
| Evidence | `SidDialogue.HalOptions` lines 120–126 |

### Maggie's thimbles

| | |
| --- | --- |
| How it starts | After the first quilt delivery, ask Maggie if she lost something. Five thimbles are scattered at fixed town positions, five of eight authored spots, chosen from the day number |
| Player actions | Find and pick up five shiny thimbles, then return them |
| Completion | +150 coins, +100 friendship, two sea-glass and two rose fabric bundles |
| Repeatable | The offer appears only while the quest does not already exist. No daily reset was found |
| Status | Implemented and connected |
| Evidence | `SidThimbles` `SidGarden.cs` lines 129–150; `SidDialogue.MaggieOptions` lines 131–137; pickup `SidGame.cs` lines 264–268 |

### Fishing

| | |
| --- | --- |
| How it starts | **E** at a fishing spot |
| Player actions | Hold Space or the mouse to set cast power, release to cast, wait for a bite, then keep the fish in the reel zone |
| Completion | The fish is added to the bag. The player may cast again. Esc stops |
| Failure | Esc, or losing the reel (the fish is not added). No coin fee |
| Species | Herring, copper rockfish, rock sole, Dungeness crab, pink salmon, lingcod, with weights 34 / 24 / 20 / 10 / 8 / 4 |
| Reward | The item itself. Coins come from selling at the fish market or to Hal while he is working. Sell prices in the catalog: 12, 26, 22, 40, 48, 60 |
| Repeatable | Yes, with no daily coin cap in this script |
| Status | Implemented and connected |
| Note | The root README’s “catch and release” and “press Space to hook, hold for line tension” does not match this script. Fish are kept |
| Evidence | `SidFishing.cs` lines 10–24, 76–78, 154–165; sell `SidWindows.SellFish` lines 339–346 |

### Café counter shift

| | |
| --- | --- |
| How it starts | Talk to Rosa while she is working and choose **Help behind the counter** |
| Player actions | Assemble the listed ingredients for each order during a 120-second shift |
| Completion | Shift timer ends. Stars from customers served (10 / 6 / otherwise). Coins equal the in-shift earnings. +1 scone. Friendship with Rosa rises with customers served |
| Failure | A wrong order or a customer whose patience runs out increments a mistake counter. That counter does not end the shift in the current script. Closing the minigame pays nothing for that attempt |
| Repeatable | Yes, whenever Rosa is working. No “three paid clears per day” counter was found |
| Note | The root README’s “three mistakes end the shift” matches the older Harbor activity text, not `SidCafe.Update` |
| Status | Implemented and connected |
| Evidence | `SidCafe.cs` lines 21–23, 50–65, 85–105; `SidDialogue.cs` line 110 |

### Bouquet arranging

| | |
| --- | --- |
| How it starts | Talk to Evelyn while she is working |
| Player actions | Build one bouquet of at least three stems for a customer mood |
| Completion | Stars from a score. Pay is 12 + 8 × stars. The first bouquet of the session also puts a `bouquet` item in the bag. Friendship with Evelyn rises |
| Repeatable | Yes, whenever she is working |
| Note | The root README’s “three arrangements of four flowers” is not what `SidFlowers` does. It scores one bouquet and shows the results card |
| Status | Implemented and connected |
| Evidence | `SidFlowers.cs` lines 27–31, 74–85 |

### Washing up

| | |
| --- | --- |
| How it starts | Kitchen → **Wash the dishes**, which requires the sink. Online visitors need the chores permission |
| Player actions | Scrub five plates with the mouse |
| Completion | `dishesWashed` increments. The results card does not add coins |
| Repeatable | Yes |
| Status | Implemented and connected |
| Evidence | `SidDishes.cs` lines 16–23, 75–84; `SidWindows.Kitchen` lines 370–384 |

### House chores (chore board)

| | |
| --- | --- |
| How it starts | Walk up to the cork chore board on a wall of your own home (cottage or plot house) and press **E** (“Check · Chore board (2/5)”). It opens full screen. Not placed in a friend's house you are visiting |
| The list | Five of the 14 chores per town day, picked at random but fixed for the player and the day (`SidChores.Pick`, the web chores' seeded picker). A new day brings a new list. Unfinished chores drop off. No rewards or penalties yet |
| Player actions | Click a note to see how the chore works (**Start** / **Not now**), then play it in 2D: Laundry, Fix Leaks, Window Cleaning, Reset Wi-Fi Router, Trim Bushes, Change Batteries, Water Plants / Seeds, Cutting Grass, Dusting, Washing Dishes, Take Out Trash, Fuse Box, Mop Floor, Leaf Cleaning / Blowing. These are the web household minigames rebuilt natively with the same rules and art |
| Completion | “Chore done!” card, then the note is ticked on the board and on the wall. **All chores** lets you play any chore for practice. Practice runs do not tick |
| Leaving | **Chore board** / **Exit** / Esc part-way asks first and loses that try. The laundry wash runs in real time (12–18 min), as on the web. It can be left running and unloaded later (`SidState.choreLaundry`) |
| Online | The board interaction uses the house's **Chores** permission. Progress belongs to the player whose home it is |
| Status | Implemented and connected. Check with `LocalToolData/chore-run.ps1` (`-sidneyChoreAudit`) |
| Evidence | `Scripts/Game/Chores/` (`SidChores`, `SidChoreBoard`, `SidChoreBoardSpot`, `Chore*.cs`); art from `Tools/art_scripts/art/house_chores/make_house_chores.py` |

### Kitchen

| | |
| --- | --- |
| Put the kettle on | Adds one tea. No ingredient cost |
| Pack a picnic | Costs one bread and one lettuce or tomato. Produces one picnic basket |
| Status | Implemented and connected |
| Evidence | `SidWindows.Kitchen` lines 370–384 |

### Gardening

| | |
| --- | --- |
| Where | Community garden beds on Bevan Avenue. Layout data has three `garden_bed` POIs; the game makes two plots on each |
| Actions | Plant a seed from the bag (first seed the code finds), water once a day, harvest when grown. Rain counts as watering |
| Growth | One stage per morning if watered or if the day’s weather is rain. Sweet pea and lettuce 3 days, tomato 5, dahlia 6. Harvest gives 2 or 3 of the crop |
| Repeatable | Yes. Beds persist in the save |
| Status | Implemented and connected |
| Evidence | `SidGarden.cs` lines 11–38, 79–126 |

### Friendships

Hearts are `points / 100`, capped at 10 (`SidFriend.Hearts`). One **Chat** option per neighbour per day grants +15 points. Heart thresholds at 2, 5, and 8 play a special line once. Gifts are once per neighbour per day. This is not the root README’s “different topics, up to three times per day.” Topics are not a separate system in `SidDialogue.Chat`.

Nearby neighbours can bark a short line (`SidGame.Bark`). That is separate from the conversation card.

### Realty and the dealership

Realty sells houses: with a home of your own it opens the house chooser on your lot (`SidHousingClaim.OpenRenovation`), where any house the Harbour Office offers can replace yours for the price difference (a smaller one is free), keeping the furniture; a two-lot house takes the neighbour's lot next door. Before your first home it shows you the free lots; in an online town a different house is bought in the lot chooser ("Buy and build here"), and it becomes your house at home too. Your mailbox carries the same offer as a flyer. **Status: implemented as a transaction.** The dealership says a test drive is “coming soon” and gives a keyring toast. **Status: flavour, not a transaction.**

---

## 5. Homes and decoration

| Topic | Current behaviour |
| --- | --- |
| Ownership | One home per solo adventure. The first home uses a welcome deed: the cheapest cottage that fits is free, and a dearer one costs the difference. Confirming populates the rest of the neighbourhood. The player cannot pick a different solo lot afterwards, but can have a different house built on their lot (Harbour Homes Realty or the mailbox flyer), paying the difference |
| Types in data | Primrose Cottage, 350 coins, cream. Sagebrook Cottage, 450, sage. Rosehip Cottage, 520, blush. A new life starts with 150 coins, so Primrose is free and the other two cost 100 and 170 |
| Online | On every join, the player chooses a lot again. The saved house (type, furniture, paint, security) is shown on that lot. The solo lot in the save is kept. One player per lot. Leaving restores a neighbour house on that lot. Narrow lots that cannot fit every cottage stay as neighbour houses |
| Entry | Own door with **E**. Online, the host checks privacy. Click **Exit house** in the room controls or use **E** at the front door |
| Privacy | Public, Friends, Selected players, or Private (owner only). Separate switches for decorate, chores, closet, and other household use. Sitting is allowed to anyone who may enter. Switches start off for visitors. Older saves start as Public |
| Interior | One generated interior per house, template version 1, described as 10.8 × 9.6 m. The room exists under the town and is enabled on entry. Dollhouse camera while decorating |
| Starter furniture | 27 pieces listed in `sidney_plots.json` `starter`, including bed, sewing table, sink, stove, and fridge |
| Placement | Floor, rug, wall, or table-top, from catalog `mount`. Pieces must stay in the room, clear doorways and walkways, and not overlap. Essentials (bed, sewing, sink, stove, fridge) are restored if they would otherwise disappear |
| Paint | Eight wall tints and six floor tints |
| Cozy stars | Score from variety, groups, item value, and paint. Five thresholds: 40, 100, 180, 280, 400 points above the starter baseline. New stars pay 25 × star level in coins. Guest copies and unconfirmed drafts do not pay |
| Save | Furniture is stored on the house in interior-local coordinates. Moving house in solo play brings the furniture |
| Multiplayer edits | Approved furniture edits go through the host. A shared house snapshot with more than 512 items is rejected |
| Piece cap of 30 | Described in the root README. No 30-piece limit was found in `SidDecor` or `SidHome`. The limit that does exist is the 512-item network check, plus physical fit |

Evidence: `sidney_plots.json`; `SidHousing.cs` lines 193–203, 618; `SidHousePolicy.cs`; `SidHouseInterior` `SidHousePlot.cs` lines 100–106; `SidHome.cs` lines 428–446, 495–537; `SidNetPlayerHouse.cs` line 164; `Docs/HOUSE_SECURITY.md`; `Docs/ONLINE.md` “Homes in an online town.”

**Not found:** multiple owned plots, tenant rent, outdoor furniture placement on the lawn as a separate mode, or buying an apartment.

---

## 6. Progression and economy

> **Out of date since Economy Consistency (December 2026):** every reward and price below was rebalanced. A new life starts with 1,000 coins and house prices are 25,000 to 77,000. The current numbers are in [ECONOMY.md](ECONOMY.md).

There is one currency: **coins**, stored on the save. A new life starts with **150**. There is no level number. Progression is day count, story flags, friendship hearts, collection counters, and cozy stars.

| Source | What the player receives |
| --- | --- |
| New game | 150 coins, 1 cream calico, 1 thread, 3 sweet pea seeds, 3 lettuce seeds |
| Quilt delivery | Commission coins |
| Post round | 60 |
| Hal | 90 |
| Maggie’s thimbles | 150 plus fabric |
| Nora’s picnic | 100 |
| Café shift | Per-order pay (5 plus a small tip) |
| Bouquets | 12 + 8 × stars |
| Selling fish or harvest | Catalog `sell` price. Harvest names: sweet peas 14, lettuce 10, tomatoes 16, dahlias 28 |
| Cozy stars | 25, then 50, then 75, then 100, then 125 as each new star is reached |

Spending: shop prices in `SidCatalog` and `sidney_catalog.json`, and the house price difference. Food, fabric, seeds, and furniture are the sinks. Realty takes the price difference for a new house; the dealership does not take coins.

| Persists in the save | Resets or does not persist |
| --- | --- |
| Coins, inventory, quests, flags, friendships, garden, house, furniture, paint, car permissions, position when on foot outdoors, day and clock | Position is not written while seated, driving, riding, or indoors (`SidGame.SaveNow`). Autosave every 90 seconds only in Play mode |
| Online visit: the adventure’s own day, clock, and weather are stored aside while following the host’s clock (`homeDay`, `homeMinutes`, `homeWeather`) | Other players’ positions, their inventories, and their quests |
| Profile numbers can sync to the account (day, coins, friends, hearts, quilts, fish, and similar), at most about once a minute | The town save itself stays on this computer. Cloud save of the town was not found |

Placeholder or flavour UI: Harbour Homes and Saanich Motors do not sell anything. The noticeboard includes a “Sidney Days is coming” news card (`SidWindows.cs` line 259) with no event system behind it. **Status: Documented only / flavour.**

Shop prices and fish sell values are real catalog numbers, not placeholder labels. They are spent and paid in `SidState.Spend` and the shop/sell windows.

---

## 7. Multiplayer and social features

| Feature | Behaviour | Status |
| --- | --- | --- |
| Public town | Listed under Play together. Join one, or start a new one. Matchmaking does not return private towns | Implemented and connected |
| Private town | Create, or join with a code. Code is on the Tab panel | Implemented and connected |
| Same-network town | Host announces over UDP. Join from the Local network list. No IP is typed | Implemented and connected |
| Classic co-op | Older `SidNet` UDP on ports 47115 (game) and 47116 (beacon), still linked from the Local network tab | Implemented and connected |
| Capacity | 8 public and 8 private. Hard ceiling 16, also limited by house-interior slots (shared rooms use slots below 20). Test flag `-sidneyOnlineCapacity` can override inside that ceiling | Implemented and connected |
| Protocol | `SidneyOnline/11`. A different protocol is refused at connection | Implemented and connected |
| Arrival | Next to the host. One network player object each. The local machine does not draw a second copy of itself | Implemented and connected |
| Movement | Each player predicts locally. The host validates contact and publishes position. Owner publishes pose (sit, swim, emote, indoors, and similar) | Implemented and connected |
| Shared clock and weather | Host’s clock and weather. Clock keeps running in menus while online | Implemented and connected |
| Shared cars and houses | See sections 2 and 5. Host owns seat assignment and house permission | Implemented and connected |
| Sleep | Voluntary. Morning comes when at least one player is in bed and either everyone who is not paused is in bed, or more than half the town is. Awake players stay where they are. If nobody sleeps, the clock rolls to 7 am by itself | Implemented and connected |
| Chat | **T**. Everyone in the session sees lines. Per-player chat mute | Implemented and connected |
| Voice | Hold **V**, or open mic. **N** mutes. Default range 24 m, host can set 8–48 m. Spatial, from the speaker | Implemented and connected |
| Friends | **P**. Requests, block, mute, volume. Account friends can show presence and a Join button when they host a Relay town with room. Car “friends only” uses the friends list | Implemented and connected |
| Host migration | If the Relay host leaves, another player can take over | Implemented and connected (`Docs/ONLINE.md`; protocol comment in `SidOnline.cs` line 51) |
| Not shared | Taxis, NPCs, traffic, inventories, quests, and the classic-UDP house path. Each machine simulates its own townsfolk and cars | Documented in `Docs/ONLINE.md` line 55 and consistent with the absence of network code on `SidNPC` / `SidTraffic` |

**Important solo difference:** solo time pauses in decorating and in reading windows. Online, the town clock runs anyway (`SidGame.ClockShouldRun`). Solo sleep always advances that player’s morning. Online sleep waits for the host’s morning rule. Solo house choice is permanent for the adventure; online choice is per visit.

**Networking approach:** Unity Netcode for GameObjects 2.13.3, Unity Multiplayer Services 2.4.1 (sessions and Relay), Unity Transport. The `NetworkManager` is created in code. Scene management is off because everyone already has the town loaded. Classic co-op is a separate raw UDP host-relay (`SidNet.cs`) and is not the same session as Relay.

`Docs/HOUSE_SECURITY.md` still mentions protocol `SidneyOnline/4`. The code constant is `SidneyOnline/11`, which includes later clock, pause, and sleep rules. Use the code constant when talking about what today’s build accepts.

Player identity for permissions is an id (account id when signed in, otherwise a GUID in settings), not the display name.

---

## 8. Interface and player flows

| Surface | How it opens | What it shows |
| --- | --- | --- |
| Title | Launch | Continue, New life, Play together, My profile, Settings, Quit. Or the sign-in card |
| HUD | During play and while decorating | Clock, day, coins, goal, minimap, interaction prompt, toasts, speech barks, bed line when someone online is sleeping |
| Phone | **M** map, **J** journal, **I** bag. Tabs: Map, Journal, Friends, Bag, Actions, Profile, Settings | Friends here means neighbour hearts, not the online people list |
| Town panel | **Tab** | Who is in the online town, and its code |
| People & friends | **P**, also pause | Online players, requests, blocks, join |
| Chat | **T** | Session text chat |
| Dialogue | **E** on a neighbour | Portrait, typewriter line, hearts, option buttons |
| Pause | **Esc** in play | Resume, Save, Unstuck, Profile, People, Settings, Controls, Back to title. Weather appears only for automated runs |
| Settings | Title, pause, or phone | Graphics (Gentle / Balanced / Beautiful), 30 or 60 FPS, audio, text size, minimap north-up, invert Y, always jog, reduce motion, subtitles, voice, harbour radio |
| Map | Phone Map tab | Click places, legend (activities, shops, apartments, taxi stands, landmarks, friends), route, taxi |
| Noticeboard, shops, mailbox, kitchen | **E** on that object | Modal windows |
| Minigames | From the sewing table, fishing spot, Rosa, Evelyn, or the sink | Full-screen or, for fishing, in-world with a bottom prompt |
| Car security | **F** beside the owned car | Car permissions |
| Profile | Title chip, pause, phone Profile tab | Nametag, motto, portrait, life stats |

### How a player finds an action

The HUD prompt appears for the best `SidInteractable` inside its radius and in front of the player. The goal card points at the next story step. The map legend marks activities, shops, and friends. Named neighbours also offer shop, shift, and errand lines in dialogue. There is no separate quest log beyond the journal and the goal card.

### Flows

| Flow | Path |
| --- | --- |
| Start play | Sign in → Continue or New life → fade → Bevan or home path → Play mode |
| Join a session | Title → Play together → public list, private code, or local network → connection approval (version, privacy, capacity, and a join ticket when accounts are in use) → spawn near the host → choose a lot |
| Enter a location | Walk to a door → fade → room enabled, outdoors room disabled |
| Complete an activity | Prompt or dialogue → minigame or delivery line → coins, items, flags, and friendship written on the local save → toast |
| Save | Autosave every 90 s in play, pause → Save game, and quit to title. Profile stats may upload. The town file stays local |

Evidence: `SidMenu.cs`, `SidPhone.cs` lines 10–34, `SidHUD.cs` lines 9–18, `SidGame.Update` lines 211–227, `SidPlayer.FindTarget`.

---

## 9. Time, NPCs, and world behaviour

| System | Gameplay effect | Multiplayer |
| --- | --- | --- |
| Clock | 1 game minute per real second, so a full day-night cycle is 24 real minutes. A new life starts at 8:30 am. The day rolls at 7:00 am without sending the player home. Displayed time rounds to 10 minutes. Seasons are 28 days (Spring, Summer, Autumn, Winter) and are labels on the save; no seasonal art change was found in the clock code | Online, everyone follows the host clock. Solo, the clock pauses while decorating or reading a window |
| Sleep | Optional. Bed asks for confirmation. Solo: wake at 7 am, or 8 am if bedtime was stored past midnight. Garden growth and the new-day quest cleanup run. Online: see the majority-sleep rule. Getting up before morning leaves the player in the same night | Host sends one morning to everyone |
| Weather | Forecast is automatic from the day (clear, cloudy, or rain). Days 1 and 2 are clear. Rain waters the garden. Players do not pick the weather in normal play. The Harbour Office can override sunny, light rain, or heavy rain for everyone | The override is an external live value, not a save field. Online visitors follow the host town |
| Named neighbours | 12 people authored in `SidCast` plus Poppy, Hazel, Finn, and Cedar from `SidExpansionNeighbors` (16 total). Each has a weekday and weekend schedule: home, work, sit, wander, garden, paint, or fish. Shops are open only while the keeper’s current slot is Work and they are near the counter | Each machine runs its own NPCs. They are not synchronized |
| Ambient people | The town builder tries to place up to 100 walkers from 20 `folk_` models, plus seated `SidExtra` staff in interiors and on apartment roofs. About one in three walkers is marked to stay out in the evening. They are not conversation targets | Local only |
| Buddy | Follows or stays. Local | Local only |
| Traffic | Up to 24 moving cars on a 30-node, 41-edge street graph, plus parked cars. They are obstacles and scenery. Hitting a person on foot can play a short tumble | Local only. Online, other players’ bodies are a separate contact system |
| Boats and gulls | Sailing loops and seagulls. Ambience, plus collision where a boat component exists | Local |
| Shop hours | From each keeper’s schedule. Examples: Maggie works the shop morning and afternoon on weekdays; weekend hours differ. Being “at home” or away from the counter closes the shop | Local schedules, so two players can see a keeper in different places |

The root README’s “forty-one named residents” and `Assets/Sidney/README.md`’s “twelve townsfolk” are both out of date relative to `SidCast` plus the four expansion neighbours. Walkers are unnamed duplicates of folk models, not extra named characters.

Evidence: `SidWorld.cs` lines 17, 189–216; `SidCast.cs` (12 people, expansion added at line 230); `SidExpansionNeighbors.cs`; `SidneyCozyTown.Runtime` lines 385–435; `SidGame.ClockShouldRun` lines 14–16.

---

## 10. Saving and external connections

| Item | Behaviour |
| --- | --- |
| Save file | `sidney_save.json` plus a `.bak`, under `UserData` next to the build, or `UserData/accounts/<account id>/` when an account is signed in. Editor play uses a folder beside the project unless a test flag redirects it |
| Settings | `sidney_settings.json` in `UserData`, shared by accounts on that computer: volumes, graphics, player id, friends, voice, radio toggle |
| Format | `version` must be 2 or the file is rejected. `schema` is raised to 3 on load (interior-local furniture). Unknown newer versions are not loaded; an unreadable save is quarantined rather than overwritten |
| When it writes | Continue loads it. New game replaces the in-memory state and the next save writes it. Autosave, manual save, quit |
| Accounts | Required to press Continue or New life, unless the launch is an automated `-sidney…` test. Email and password through Firebase Auth. Unique nametag. Forgot-password email. Offline play if this computer remembers the session. Profile stats can sync. Deleting the account frees the nametag and leaves the local town file |
| What is not in the cloud | The town save. `Docs/ACCOUNTS.md` states this directly |
| Unity online services | Anonymous Unity Authentication for Relay and sessions. A linked Unity Cloud project id is recorded in project settings and described in `Docs/ONLINE.md`. No keys are stored in the game for that |
| Firebase | Auth and Realtime Database for accounts, nametags, friends, presence, and the Harbour Office live channel. The web config is copied in at build time from a git-ignored local file. A build without that file shows that accounts are not set up and cannot start a game |
| Harbour Office | Separate admin site. The game sends a presence heartbeat and can receive weather, a radio stream, announcements, maintenance (save and return to title), bans or timeouts, warnings, kicks, and “send home” |
| Radio | Optional town-wide audio, a bundled track or a linked audio file (download capped at 50 MB). Volume follows the music slider. Settings can switch it off |
| Offline | Solo play works with a remembered account and no network. Public and private Relay towns need Unity services. Same-network and classic co-op do not. A host with no Firebase connection can admit visitors without the join-ticket check; that case is logged |
| Secrets | Not listed here. Do not copy `env.local.txt`, `firebase.json`, account files, or save files into design documents |

Evidence: `SidSave` in `SidData.cs` lines 174–385; `SidAccount.cs` lines 80–81 and 234–248; `Docs/ACCOUNTS.md`; `Docs/HARBOUR_OFFICE.md`; `Docs/ONLINE.md` “Firebase” and “Unity Cloud project.”

---

## 11. Asset and content conventions

| Kind of content | How it is defined | How it becomes playable |
| --- | --- | --- |
| Town ground, buildings, props | Blender chunks and kit FBX under `Assets/Sidney/Town`, placed by editor builders from `sidney_layout.json`, `sidney_cozy.json`, `sidney_buildings_meta.json`, and `Generated/surface_plan.bytes` | Baked into `Sidney.unity`. A full scene rebuild starts from an empty scene and does not automatically re-run every later polish pass (`Docs/TOWN_RULES.md`) |
| Housing plots | `sidney_plots.json` plus generated `R_*` plots from existing houses | `SidHousing` at runtime shows, hides, and claims them |
| Shops and POIs | `pois` in `sidney_layout.json` (`kind`, `id`, `pos`, sometimes `door` / `inside`) plus a few polish-built interiors | `SidneyGameBuilder` creates `SidInteractable` objects. Polish builds the rooms |
| Items | Goods are coded in `SidCatalog`. Furniture is `sidney_catalog.json` (37 entries, ids `furn_*`) | Shops filter by id. Placement reads `mount`, `box`, `essential`, `surfaceTop` |
| Characters | Humanoid prefabs. Player wardrobe entries live in a `SidCharacterCatalog` asset, loaded when worn | Must be a valid humanoid with the game’s animation expectations. Failed imports stay listed with a reason and are not wearable |
| Animations | Quaternius universal library plus `SH_Gestures.fbx`, played by `SidCharacter` | Off-screen residents are culled. New wearable bodies are expected to use this rig, not a second retarget at runtime |
| UI | Built in code with `SidUI` (no separate UI Toolkit screens were found for gameplay). Fonts include Fredoka and the OFL families named in `Assets/Sidney/README.md` | Windows are modal and push `GameMode.Window` |
| Map | A top-down image `Resources/sidney_map.png`, covering world rect x −420, z −300, size 640 × 560 | Markers are code categories in `SidMapMarkers`, not hand-placed pins in the image |
| Audio | `SidAudio` music ids such as `music_title` and `music_minigame`, plus one-shot names (`coin`, `pickup`, `dig`, …). Location ambience is blended in code | Missing a clip fails soft only if the audio component guards it. **Needs verification** per clip |
| Reference images | Root README: leftover PNGs, including `cat.png`, are references. No cat gameplay object was found | Do not treat loose images as integrated content |

### Scale and camera assumptions designers will run into

- Metres, Y up. Character capsule is on the order of 1.7 m tall (navmesh obstacle height 1.7, radius 0.35 on the player).
- Interact distances are small, mostly 1.3–2.8 m.
- Shop and house interiors are not where the façade is. The player is teleported into a room that is hidden until entered. Street windows are a display, not a view of that room.
- Furniture pivots sit on the floor with +Z as the front. Wall pieces use `wallY`. Table-top items need a host with `surfaceTop`.
- The decorating camera cuts away walls. A new room that does not go through `SidHomeContext` will not get that behaviour for free.
- Kit-building doors face +Z out of the front. Some shop POI yaws use the opposite convention; town rules warn about this.
- Ambient walkers and named NPCs need a navmesh. Agents are enabled only after the navmesh exists.

### Reusable foundations (already present)

- `SidInteractable` + `SidKind` + optional `SidGame.Handlers` entry.
- `SidMini` results frame.
- `SidCatalog` item ids for inventory, shops, and gifts.
- `SidQuest` records (`id`, `stage`, `done`, `target`, `data`, `reward`) and story flags.
- `SidWindows` modal pattern and `SidUI` widgets.
- `SidHouse` / placement solver for anything that must live inside a home.
- Online: owner-written network variables and host-checked RPCs, as used for cars and houses. New shared gameplay would have to be added on that pattern; it is not shared automatically.

**Not found** as a data-driven activity editor: there is no ScriptableObject list of minigames. Activities are C# classes.

---

## 12. Implementation constraints

| Topic | Constraint |
| --- | --- |
| Unity | 6000.6.4f1 (`ProjectSettings/ProjectVersion.txt`). The updater expects a portable editor beside the repo |
| Pipeline | Built-in render pipeline. The gameplay camera is set to deferred shading with HDR, a custom sky, and the post-processing package 3.5.4 (SMAA, and the look setup’s fog and shadows). No URP or HDRP package is in `Packages/manifest.json`. The project-wide default `m_RenderingPath` value does not replace the camera the builder configures |
| UI | uGUI 2.6.0. Gameplay UI is created from code |
| Input | Legacy input manager. Keyboard and mouse bindings in `SidControls` must be kept in step with the scripts that actually read the keys |
| Architecture | One scene. A few long-lived MonoBehaviours (`SidGame`, `SidWorld`, `SidPlayer`, `SidHousing`, `SidHome`) plus static systems (`SidQuests`, `SidCatalog`, `SidGarden`, `SidWindows`). Cross-system hooks are static events and `SidGame.Handlers` |
| Content setup | Visible town objects come from editor producers and JSON, not from hand-editing the scene. A rebuild can drop later polish passes. Town rules in `Docs/TOWN_RULES.md` describe that pipeline for anyone changing the town itself |
| Performance | Quality presets change shadow distance, cascades, LOD bias, and pixel lights. FPS cap is 30 or 60 with v-sync when the display divides evenly. Residents animate less when off screen. Low-memory player builds can skip extra static mesh copies |
| Networking | Host is a player’s PC. Movement is about 30 Hz and cost grows with the square of the player count (called out in `Docs/ONLINE.md`). Protocol must match. Scene loads are not used to join |
| Persistence | Local JSON only for the town. Account profile is a small stats blob. Saves with `version != 2` will not load |
| Interior slots | Online shared house interiors must stay under the slot scheme that caps towns at 16 players |
| Packages | Netcode 2.13.3, Multiplayer Services 2.4.1, post-processing, and built-in modules (animation, physics, AI/navmesh, audio, web request). No third-party gameplay framework was found |

### Extension points that already exist

These are places the current code already expects other systems to attach. Listing them is not a request to add features.

- `SidGame.Handlers` for a new `SidKind`.
- `SidGame.EscapeHandlers`, `OnBegin`, `OnModeChanged`, `HomeSpawn`, `BedSpawn`.
- `SidSave.OnMigrate` for older saves.
- `SidCatalog` / `sidney_catalog.json` for a new item id.
- `SidCast` / `SidExpansionNeighbors.Create` for another scheduled, talkable person.
- `SidInteractable` on a prefab or spawned object for a new prompt.
- `SidMini` for a full-screen activity with the existing results card.
- House policy actions: Enter, Sit, Decorate, Chores, Closet, Other.
- Online partials of `SidNetPlayer` (motion, car, house, sleep, social) for anything that must be host-checked.

### Differences, gaps, and limits (not labelled as bugs)

| Item | What the inspection showed |
| --- | --- |
| Checked-in build scene list | `ProjectSettings/EditorBuildSettings.asset` contains only `Assets/Harbor/Scenes/SidneyHarbor.unity`. `SidneyGameBuilder.PlayerOnly` rewrites that list to `Sidney.unity` when it builds. A build that does not go through that method can package the old scene |
| Root README “offline, no accounts, no admin site” | Contradicts `SidAccount`, `SidOnline`, and `SidHarbourOffice`, which are called from `SidGame.Start` and the title menu |
| Root README social-club minigames and the three-a-day coin cap | Implemented under `Assets/Harbor`, not referenced by Sidney gameplay |
| Root README furniture cap of 30 and “nine furniture items” | Catalog has 37 furniture entries. Placement fit is geometric. Network rejects more than 512 placed items |
| Root README café “three mistakes end the shift” and florist “three arrangements” | Current `SidCafe` ends on a 120-second timer. Current `SidFlowers` resolves one bouquet |
| Root README fishing “catch and release” | Current fishing adds the catch to the bag |
| `Docs/HOUSE_SECURITY.md` protocol 4 | Code protocol is `SidneyOnline/11` |
| `Assets/Sidney/README.md` “ideas for next steps” (seasons, festival, lip-sync, relay) | Seasons are a date label. Sidney Days is a noticeboard paragraph. Relay already exists. Lip-sync was not found |
| Lot count 142 / 124 | Documented. Runtime set is computed. Not re-counted from the scene in this pass |
| Apartment count, Buddy, and Hazel’s cottage in the saved scene | Produced by editor installers. Not re-opened in the scene file here |
| Player-chosen weather | Removed from the pause menu except automated runs. Harbour Office can still override |
| Two co-op stacks | `SidOnline` (Relay / NGO) and `SidNet` (classic UDP) both still have UI entry points. They do not share one session |

---

## Summary of current capabilities

Sidney Harbour is a single-scene, third-person (optional first-person) life game on Windows. The player walks, swims, drives one car, calls taxis, talks to 16 scheduled neighbours, shops on opening hours, fishes, gardens in shared beds, sews commissions, runs short work shifts for Rosa and Evelyn, washes dishes, and decorates one house. Coins, items, friendships, the house, and the clock persist in a local JSON save, per account on that PC. Online play puts up to eight people in that same town with shared time, weather, chat, proximity voice, cars, and house visits, while quests, inventories, traffic, and NPCs stay local to each machine.

## Systems and patterns to account for

- One town scene; interiors are toggled rooms, not new scenes.
- Actions are discovered by facing a tagged interactable or by a neighbour’s dialogue options.
- Story progress is flags plus a small set of quest records, shown on the HUD and in the journal.
- Shops, gifts, and errands depend on the keeper being on shift.
- The home is singular in solo play, per-visit in online play, and permissioned by the host.
- Time is fast (one real minute per game hour) and does not close the town at night.
- New items need a catalog id. New talkable people need a schedule and dialogue data. New shared multiplayer actions need host checks; they will not replicate by default.
- The older Harbor scene and the root README still describe activities the Sidney scene does not start.

## Unknowns that need a developer to confirm

1. Does the current `Sidney.unity` on this branch still contain Buddy, Hazel’s cottage, the four expansion neighbours, and the apartment lobbies, or have later town rebuilds dropped any of them?
2. How many residential plots and online-capable plots are in that scene today (the documented 142 / 124 versus the generated `R_*` set)?
3. Is the shipping build always produced by `SidneyGameBuilder.PlayerOnly`, given that the saved Editor build list still points at the Harbor scene?
4. Are the Harbor social-club minigames intentionally retired, or is a Sidney hook expected and missing?
5. Should café mistakes and a three-bouquet florist session still exist? The Sidney scripts do not implement the README versions.
6. Which ambient audio clips and music ids are actually present in the built player? Names are called from code; each file was not opened.
7. For online design: which of taxis, NPCs, traffic, and quests are deliberately local forever? `Docs/ONLINE.md` says they are not synchronized yet, on purpose.

## Coverage

**Inspected**

- Root `README.md`, `UPDATE.md`, `Assets/Sidney/README.md`, and `Docs/` (online, accounts, social, house security, harbour office, town rules, player collisions — the last used only as supporting context).
- `Packages/manifest.json`, Unity version, player settings, quality and build-scene settings.
- Gameplay scripts for flow, player, camera, controls, world clock, quests, dialogue, catalog, shops, fishing, café, flowers, dishes, garden, housing, decor, save, menu, phone, HUD, vehicles, taxis, boats, buddy, online session, classic UDP, accounts, and the Harbour Office hooks.
- Data summaries of `sidney_layout.json` (POI kinds, 8 shops, 3 fishing spots, 83 layout lots, bounds), `sidney_plots.json` (6 named plots, 3 cottage types, 27 starter pieces), `sidney_catalog.json` (37 furniture items), and `sidney_cozy.json` (131 kit buildings, 30 traffic nodes, 41 edges).
- Targeted reads of the town builder, cozy runtime (walkers, traffic, player car), shop interiors, and apartment setup.

**Not reviewed, or only sampled**

- The full `Sidney.unity` and `SidneyHarbor.unity` scene files (too large to treat as a line-by-line source; runtime links were traced from builders and scripts instead).
- Most of `Assets/Sidney/Editor` beyond the builders needed to see what becomes playable. Individual town-fix passes were not re-validated.
- `ArtSource`, audio clip assets, character FBX files, and the `Reports/` history. Reports are prior test logs, not a fresh playthrough.
- Every `*Audit.cs` and `*Test.cs` file. They show what automated runs can exercise; they were not treated as player-facing features.
- Admin website source outside this repo (`Docs/HARBOUR_OFFICE.md` points at a separate project).

This is not an exhaustive pass over every asset. Player-facing flows and the data that feeds them were the priority.
