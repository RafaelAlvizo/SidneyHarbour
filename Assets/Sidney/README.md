# Sidney Harbour — "A New Life in Sidney"

A cozy third-person life game set in Sidney-by-the-Sea, British Columbia, for players
who want a gentle, beautiful place to spend an evening: quilting, decorating a home,
gardening, fishing off the pier, helping at the bakery and getting to know the neighbours.

## October 2026 polish update

The main shop windows now show merchandise appropriate to their shop, aligned to the facade,
with restrained clear glazing and readable cream-on-dark signs. Thin town architecture,
including the bandshell, renders and casts shadows from both sides. A repeatable placement
pass checks street props against terrain, door approaches, roads and nearby colliders before
navigation and the map are baked. Its report is `Reports/Sidney/placement-audit.txt`.
The old sidewalk beneath the roundabout is clipped out of the visible road, and townspeople
find a valid navigation surface before resuming after sitting or leaving a shop.

Characters blink, breathe and move subtly while idle. Open **Actions with B** (or the phone's
Actions tab) for the wave, the handshake, three dances and ground sitting. **G** sits on a clear, dry, level floor;
**E, G, Space or movement** stands up. **X** cancels a gesture. The map supports wheel/button
zoom, drag panning, **Whole town**, and **Find me**. Its sidebar scrolls independently and
text/popups adapt to the larger-text setting.

## Run it

* **Play the build:** `Builds/Windows/SidneyHarbor.exe`.
* **Rebuild everything:** open the project in Unity 6000.6 and run
  **Sidney Harbor ▸ Build game (scene + player)**.
  * This builds characters, portraits and icons, the scene, the navmesh, the map, and the Windows player.
* **Scene only:** run **Sidney Harbor ▸ Build game scene only**. It writes `Assets/Sidney/Scenes/Sidney.unity`.
* **Automated tour:** launch `SidneyHarbor.exe -sidneyShots`. It plays through the game and writes screenshots and a log to `Reports/Sidney/play/`.
* **Polish checks:** launch `SidneyHarbor.exe -sidneyPolishAudit -screen-fullscreen 0`.
  It checks map controls/layout at three resolutions, large text, popup flow, blinking,
  idle/emote/seating states and each main shop entrance, and captures day/night frontage
  and bandshell views in `Reports/Sidney/PolishAudit/`. Automated runs use a separate
  `Reports/Sidney/TestSave/` folder and never overwrite normal progress.

## Controls

The game is played with **point and click** (the pov update): click where you want to go and your character walks
there, click a person or thing to walk up and use it.  There are exactly two camera views, switched with **C**, the
**View** button or **Settings ▸ Controls ▸ Camera view**: **Follow** (the everyday camera, from behind and above; the
button reads "View: Follow") and **Town Overview** (`SidTownOverview`: a free camera that looks across the town at a
slant, like a city builder's, and pans, turns and zooms with the wheel while your character stands still; C, Esc or
the button glides back down to Follow).  In Town Overview the **Camera** panel (bottom right, built from the interface
guide in `SidDesign`: Sour Gummy / Quicksand, the guide's colours and buttons) turns the view left or right, has a
compass whose needle shows north (click it to face north) and *Back to me*;
a click on a building opens a card of what you can do there (`SidTownOverviewPick`): shops *Go inside*, your house
*Go inside* / *Decorate* / *Teleport to front door*, a neighbour's house just *Someone lives here.*

| Mouse | Action |
| --- | --- |
| Click | walk to that spot |
| Click a person or thing | walk up to it and use it |
| Hold the button | keep walking after the pointer |
| Double click | hurry there |
| Right-drag | turn the view |
| Wheel | zoom the view |
| C | Town Overview / back to Follow |

| Key | Action |
| --- | --- |
| WASD | walk |
| Shift | jog |
| Wheel | zoom |
| Q / R | turn the camera |
| E | interact / sit / stand |
| Tab or M | phone & map |
| J | journal |
| I | bag |
| H | decorate (when you're in your home) |
| 1 / 2 | wave / hold out your hand (a friend shakes it with E) |
| 3 / 4 / 5 | dance / groove / disco (the same key again stops) |
| B / G / X | actions menu / sit on the ground or stand / stop gesture |
| T | co-op chat |
| V | hold to talk (voice chat) |
| Esc | pause |

## What's in the game

### Town
A hand-laid model of downtown Sidney, generated in Blender. It includes:
* Beacon Avenue with its roundabout and heritage clock, plus First to Fourth Streets.
* Beacon Park with the bandshell.
* The wharf with the fish market.
* The cove, the promenade, the Bevan fishing pier and Port Sidney Marina.
* Residential streets with fenced gardens.
* The countryside, Sidney and James Islands, and Mount Baker on the horizon.

It also has a full day/night cycle and weather.

### Neighbours
Twelve townsfolk, most of them over 40. Each one has:
* their own face, skin, hair and clothes;
* a daily and weekend routine (shop shifts, benches, park strolls, fishing, painting, gardening, going home at night);
* dialogue that deepens over 10 friendship hearts, plus gift likes and dislikes.

### Story
"Settling In" takes you through the main chain:
1. choosing your home, then the letter in its mailbox
2. meeting Nora
3. the noticeboard
4. your first quilt
5. delivering it
6. decorating
7. gardening
8. the bandshell picnic

### Repeatable activities
* Noticeboard quilt commissions.
* Bea's post round.
* Hal's fish requests.
* Maggie's missing-thimble hunt.

### Minigames
* **Quilt Studio:** colour a patchwork pattern with fabrics you bought, then stitch it in a timing round.
* **Fishing:** in-world cast, bite and reel, with six Salish Sea species.
* **Café counter shift** at Morning Tide Coffee House (which replaced Beacon Bakery).
* **Bouquet arranging** at Seaside Florist.
* **Washing up.**
* **Gardening:** plant, water, grow overnight, harvest.

### Home
A new life starts without a house: explore the green lots and build the cottage you like on the one you choose. It becomes your only home, with a real interior and a dollhouse cut-away camera. The old starter cottage on Bevan Avenue is gone; its corner lot is one of the plots, and its garden beds are now the community garden. The decorating mode lets you place, rotate, move and store about 37 pieces of furniture, with wall snapping.

### UI
* A cinematic title screen and a character creator (hairstyles, colours, skin tones).
* A guided tutorial in a practice meadow (`SidTutorial`, `SidTutorialWorld`, `SidTutorialCard`, `SidTutorialChat`): offered to
  new players on Play, and always on the title screen and the pause menu as **Play tutorial**.
* The HUD: clock, coins, goal tracker, minimap, prompts, speech barks and toasts.
* The phone: map, journal, friends and bag.
* Shops, the noticeboard, handwritten letters, settings and accessibility options (text size, minimap, reduce motion, invert Y, always jog).

### Co-op (experimental)
* LAN discovery, or joining a host IP directly on UDP port 47115.
* Avatars and animations stay in sync, and the host's clock and weather are shared.
* Text chat, plus push-to-talk voice that comes from the speaker's avatar in 3D.

### Audio
Everything is synthesised: one slow jazz tune that plays throughout the game (`Tools/art_scripts/audio/cozy_jazz.py`: a 32-bar tune, a chorus of piano and one of guitar improvised by the script, walking bass, brushes), sea, birdsong, crickets, rain and town ambience, and the effects. The same script makes the soft notes that took the bells' place (`complete_cozy`, `ui_chime`, `chime_soft`) and the water's sound while swimming (`swim_loop`, `swim_enter`).

## How it's made

| Folder | What it holds |
| --- | --- |
| `ArtSource` (outside Unity) and the Blender scripts | Town, props, cars and furniture are procedural meshes exported as FBX with a material manifest. |
| `Assets/Sidney/Town`, `Props` | Generated FBX chunks and props. |
| `Assets/Sidney/Characters` | MakeHuman-based (CC0) bodies with painted skin, procedural hair and clothing on a Unity-humanoid skeleton. |
| `Assets/Sidney/Animations` | The Quaternius Universal Animation Library (CC0) plus the custom gestures in `SH_Gestures.fbx`. |
| `Assets/Sidney/Scripts/Game` | All gameplay. `SidGame` (flow), `SidWorld` (clock, weather, POIs), `SidPlayer` / `SidCamera`, `SidNPC` / `SidCast`, `SidDialogue`, `SidQuests`, `SidHome`, `SidGarden`, the minigames, `SidUI` / `SidHUD` / `SidPhone` / `SidMenu`, `SidNet`, `SidAudio`. |
| `Assets/Sidney/Editor` | Import rules, the town and character builders, and the game builder. |

Fonts are Nunito, DM Serif Display, Lora and Caveat (SIL Open Font License).

## Ideas for next steps
* Lip-sync for conversations.
* More hairstyles and outfits in the wardrobe.
* Seasons (autumn colours, snow).
* A Sidney Days festival event.
* Shop interiors that change with the seasons.
* An online relay server for co-op without port forwarding.
