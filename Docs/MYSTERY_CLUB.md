# The Sidney Harbour Mystery Club

A cooperative mystery for **2 or 3 players** in an online town, run by **Maria** from the Sidney Library. Mission 01 is *The Missing Harbour Compass* (from `Gameplay_Script.pdf` and the hybrid pitch). Players walk the 3D town to follow their leads, and close-up puzzles open as 2D screens. There is no timer, no competition and no penalty.

Implemented December 2026 on the `mystery-club-game-implementation` branch. This document covers how it plays, how it is built, how it differs from the script, which assets are still placeholders, and how to test it.

---

## 1. How a case plays

| Step | Where | What happens |
|---|---|---|
| **Join** | The **Mystery Club board** in the Sidney Library (the old community board), Maria, the chalkboard sign outside the door, or **phone → Mystery** from anywhere in town | Start a team or join one (up to 3). Everyone presses **I'm ready**; the leader presses **Start the case** (at least 2 players). **Invite** posts a line in the town chat. |
| **Briefing** (2D) | Opens by itself for every team member | Maria's illustrated briefing: the case, the compass photo with its engraved wave, a map with the three leads, then the **roles, dealt at random**. Each player presses **Let's investigate!**; once everyone has, the whole team is placed together at the library entrance. |
| **Investigate** (3D + 2D) | Each role follows its own lead (table below) | Each role solves its own puzzle and presses **Share clue**. The host refuses another role's clue or slip. Players who finish early can send quick messages, ping their spot on the team's maps, or read the case file. |
| **Case board** (2D) | Back at the club board in the library | Each investigator **pins** their clue. The bird lights a column of the dispatch grid and the time lights a row. The team picks a square and **everyone presses Agree**. A wrong answer brings a hint from Maria and nothing is lost. |
| **Recovery** (3D + 2D) | **Beacon Wharf**, beside the Fish Market | George, the harbour attendant, checks the record. The team chooses a crate. The **Observer checks the label's bird, the Interviewer the time stamp, the Analyst the crate number**. When all three pass, the lid comes off (3D animation with straw). In the close-up, a player picks the engraving that matches the exhibition photo, and the team gets a shared *Recovered item* card. |
| **Return** (2D) | Back to Maria | The compass goes back into the display case, which shows it in 3D from then on. Maria closes the case (*"A packing mistake, not a theft"*). Every player earns the **Harbour Helpers** badge, plus **60 coins the first time** they solve the case; replays are practice. The end screen offers **Replay**, **Next mystery** and **Return to town**. |

### The leads (roles)

| Role | Script location | **In game** | Puzzle | Clue |
|---|---|---|---|---|
| Observer | Sidney Library | **Sidney Library**: the display case, the packing table and the recycling basket in the west corner | Look at the display and the packing table, then rebuild the torn label: find the two pieces with the wave mark among 8 scraps (one decoy is torn the same way). Drag them, or tap a piece and then the slot. Then pick the bird on the stamp (heron, gull or cormorant). | HERON packing label |
| Interviewer | Fresh Market | **Fresh Market**, Beacon Avenue: Rory, a delivery worker, with a hand truck of parcels at the door | Three question buttons, no typing. A and C get an honest non-answer and a tip from Maria, and the buttons come back. B gets the 10:30 statement and the collection slip. | 10:30 delivery time |
| Analyst | Harbour delivery office | **Beacon Plaza**: Sam, a dispatch clerk, at a dispatch desk beside the old Harbour Noticeboard | Drag (or tap) four shuffled slips onto the 2 × 2 grid of times and birds. A wrong square sends the slip back and says whether the row or the column is off. **Hint** shows the time first, then the bird. | The dispatch grid |

**Two players:** one is Observer + Analyst and the other Interviewer + Analyst. The dispatch grid is shared: each player places two slips and sees the other's appear live. **Three players:** one role each.

### The dispatch grid (case board)

| Time | HERON | GULL |
|---|---|---|
| 09:00 | Seaside Florist, crate 1 | Harbour Homes Realty, crate 4 |
| 10:30 | **Fish Market storeroom, Beacon Wharf, crate 2** | The Stitchery, crate 3 |

The correct answer is still **10:30 + HERON**.

---

## 2. Changes from the approved script

| Script | In game | Why |
|---|---|---|
| Harbour delivery office (the Analyst's lead) | **Beacon Plaza dispatch desk**, set up beside the old Harbour Noticeboard | There is no delivery or post office in town. The noticeboard is central (between the market and the wharf) and is no longer used for anything else. |
| Marina storeroom (the answer) | **Fish Market storeroom, Beacon Wharf**: crates beside Hal's Fish Market counter | Port Sidney Marina is now open water. The wharf is the harbour landmark that still stands. |
| Fresh Market as a 09:00 HERON destination (wrong answer) | **Seaside Florist** | Fresh Market is the Interviewer's own lead, so a wrong answer pointing back at it would confuse players. |
| Seaside Properties (wrong answer) | **Harbour Homes Realty** | Seaside Properties doesn't exist in town. |
| "Choose Role" in the briefing UI | **Roles dealt at random** when the case starts | Requested by the team. It also avoids everyone wanting the same role. |
| Players "click the engraved wave" | Pick the matching engraving out of three (anchor, **wave**, star) on the lid | A real choice to make, rather than a single click. |
| Crate check "the Analyst confirms crate 2" | The team first **chooses** one of four crates (decoys: 09:00 heron, 10:30 gull, 11:15 heron), then each role checks its own detail | Every role's evidence is needed at the crate as well as on the board. |
| Observer at the display "the photo shows the compass was packed in a wave-marked parcel" | Two close-up "looks" (the exhibition card, the packing table) before the basket puzzle | Spreads the Observer's lead over three spots, as the script lists. |
| Delivery worker, clerk, attendant (unnamed) | **Rory** (`folk_12`, apron), **Sam** (`folk_6`, specs), **George** (`folk_10`, harbour jacket) | Existing townsfolk models; the names are in the case file. |
| Optional voice or text chat | The town's existing chat and voice, plus **quick messages** and a **map ping** in the phone's Mystery tab | Uses what the game already has. |

Two other notes on the setting:
- Maria's home already exists in the game's lore: she has the flat above Grace's garage (`Tools/art_scripts/art/grace_house.py`), which fits the pitch's link between Maria and Grace's handbook.
- Hal keeps working his Fish Market counter during the recovery. George is a separate attendant so that the crates never depend on Hal's work hours.

---

## 3. How it is built

All of the code is in `Assets/Sidney/Scripts/Game/Mystery/`, plus one netcode partial and one test partial in `Online/`.

| File | What it does |
|---|---|
| `SidMysteryData.cs` | Roles, phases, the request and note enums, the team state (`MysTeam`, sent as JSON), and the case file classes and loader (`SidMysteryCases`, with the case of the week picked by date) |
| `SidMysteryHost.cs` | **The rules**, run by the host only. Plain C#, so it can be unit-tested. Every request is checked against the sender's team, role and phase; answers are checked against the case file, never taken from a client. Covers reconnection by player key and restoring a team from a player's saved copy. |
| `Online/SidNetPlayerMystery.cs` | The netcode glue on `SidNetPlayer`. Players send requests to the host (owner-only, rate-limited, bound to the sender). The host sends back a snapshot of the town's teams (`ClientsAndHost`), team notes, and refusals to the sender. Hooks are in `Publish` (server tick) and `OnNetworkDespawn` (a dropped player). Online protocol bumped to `SidneyOnline/17`. |
| `SidMystery.cs` | This player's side. It follows the team's phase (opens the briefing, places the team at the library, runs the finale), fills the goal card (`SidQuests` asks it first) and the minimap route, draws the team tracker under the coin counter, handles the club's interaction points (`SidKind.Mystery`, added at the end of the enum) and pays the reward once per case. |
| `SidMysteryWorld.cs` | Everything 3D, **built at runtime** and placed only relative to existing places (the library room, the stores' `outside` spots, the noticeboard), never at world coordinates (TOWN_RULES §0). Outdoor spots are found by searching for clear, level ground. The mission NPCs and props appear **only for the team on the case**. Floating magnifier markers sit over each player's next step. |
| `SidMysteryUI.cs`, `SidMysteryScreens.cs`, `SidMysteryPuzzles.cs`, `SidMysteryBoard.cs` | The 2D screens (club board, briefing, looks, the three puzzles, case board, attendant, crates, close-up, finale). They are built on the arcade's `ArcUI` kit at 1840 × 900 design size, sit on the window stack (Esc closes them), and use typewriter dialogue, drag and drop with tap alternatives, confetti and sparkles. |
| `SidMysteryArt.cs` | Placeholder art drawn in code (SidVector paths): the birds, the wave mark, the compass and engravings, the torn label, scraps, cork, the library scene, the town map. Also **Maria**: Bea's model with brown hair, and a portrait rendered once from that model. Any supplied PNG (§5) replaces its placeholder automatically. |
| `SidMysteryPhone.cs` | The phone's **Mystery** tab: the case file, team and evidence, quick messages, map ping, take over a lead, leave, badges. |
| `Resources/MysteryClub/Cases/01_harbour_compass.json` | The case: every line of dialogue, the leads, the birds, the questions, the grid, the crates, the engravings, the reward and the badge. |

Changes to existing files: `SidLibrary` (the community board opens the club), `SidQuests` (the mystery goal comes before jobs), `SidPhone` (Mystery tab), `SidData` (`mysteryTeam`, `mysteriesSolved`, `badges`, `mysteryRewarded`, all additive and null-fixed in `Migrate`), `SidWorld` (`SidKind.Mystery`, appended), `SidJobActor` (`SpawnAs` a specific model), `SidNetPlayer` (two hooks), `SidOnline` (protocol 17), `SidOnlineTest` (routine names).

### Multiplayer rules (from the script)

- **No one can complete the case alone.** Each clue can only be shared by its role, and the host checks the answer that found it (the bird on the label, the question that got the time, the finished grid). The board needs all three pins plus everyone's Agree. The crate needs all three role checks.
- **Joining:** a team in the lobby takes up to 3 players. A team on a case that has lost a player shows as *needs a {role}*, and a newcomer can take over that role.
- **Dropping out:** the player keeps their place, and their role's work **waits** (the goal card and tracker say who is away). When they come back to town, their game says hello and they are on their team again with the same role. A teammate can also **take over** the role from the phone's Mystery tab. In a two-player team, the partner who is still there places the away player's dispatch slips. If the last player who hasn't agreed drops out, the board settles on what everyone else agreed.
- **Leaving:** the role goes back to the team until someone takes it over.
- **The host leaves:** every member's game keeps a copy of the team (in the save). After the town passes to a new host, or the next time the town opens within 24 hours, the first member to arrive brings the team back.
- **Exiting:** leave from the club board, the phone or the end screen (**Return to town**). Esc closes any club screen without losing progress.

---

## 4. Adding next week's mystery

Add a JSON file next to `01_harbour_compass.json`, using the same fields. `SidMysteryCases.Current` rotates through the files by calendar week, so the club board changes by itself. The loader checks each file and skips a broken one with a warning in the log.

- The five puzzle types (label, interview, dispatch grid, case board, crates and engraving) take their content from the file: birds, questions, times, places, crates, engravings and all the lines.
- The three lead places are anchors in `SidMysteryWorld`: `library`, `market` (any store id could be added), `plaza` (the noticeboard) and `wharf` (the Fish Market).
- New kinds of puzzle or place are code. Add them alongside the existing ones.
- The coins are paid once per case id (`mystery:<id>` flag), and the badge name comes from the file.

---

## 5. Assets

### Still placeholders (everything works without them)

| What | Placeholder now | To replace |
|---|---|---|
| **Maria's 3D model** | Bea's model (`bea`) with brown hair (`SidMysteryArt.DressMaria`) | Import the Meshy Maria into the character catalog like the other townsfolk, set `SidMysteryArt.MariaModel` to its id, and drop the recolour. Note that Bea still walks around town looking similar. |
| Maria's portrait | Rendered at runtime from the model | `maria.png` (below) |
| 3D props: display case, compass, packing table, basket, hand truck, dispatch desk, crates, chalkboard sign | Low-poly toy shapes built in code (`SidGardenMesh`, the town's vertex-colour look) | Modelled props, swapped in `SidMysteryWorld`'s builders |
| 2D illustrations | Drawn in code | The PNGs below |

### Images we'd like from the art team

Put them in `Assets/Sidney/Resources/MysteryClub/Art/` with these exact names. The game picks them up instead of the drawn placeholders, with no code change.

| File | Size | Content |
|---|---|---|
| `maria.png` | 512 × 512, transparent | Maria's head and shoulders, facing slightly right (the pitch's chibi style). Used everywhere she speaks. |
| `library_scene.png` | 2048 × 1024 | The library interior with the harbour window and **no characters**. It is the backdrop of the briefing and the finale; the right third stays fairly clear for the display case drawn over it. |
| `town_map.png` | 2048 × 1024 | An illustrated map from the library to Beacon Wharf. The pins are drawn by the game at fixed points: **library (23%, 36%), Fresh Market (41%, 36%), Beacon Plaza (59%, 47%)** of the width and height, with the wharf at the right edge. |
| `compass.png` | 640 × 640, transparent | The brass compass, closed, with the **engraved wave** on the lid |
| `compass_open.png` | 640 × 640, transparent | The compass open (the face with the needle) |
| `bird_heron.png`, `bird_gull.png`, `bird_cormorant.png` | 384 × 384, transparent | One-colour stamp silhouettes (shown on labels, slips, the grid and the crates) |

Optional later: an illustration for each role card (the pitch's Observer, Interviewer and Analyst avatars), engraving icons (`anchor`, `wave`, `star`), and the torn label pieces.

---

## 6. Testing

- **Compile check without opening Unity:** `Tools/check_compile.ps1`, then `Tools/check_compile.ps1 -Assembly Assembly-CSharp-Editor`. These run Unity's own C# compiler with the project's last references. Status on this branch: **0 errors in both**.
- **The online test:** build the Windows player first (`Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly`), then run:
  - `Tools/test_online_on_d.ps1 -Scenario mystery`: two players, a whole case including the refusals, the wrong board answer, a wrong crate check, a wrong engraving, the coins and the badge.
  - `Tools/test_online_on_d.ps1 -Scenario mystery3`: three players; the third leaves mid-case and the host takes over its lead.
  - `Tools/test_online_on_d.ps1 -Scenario mysteryrejoin`: the visitor's game is killed mid-case and comes back with the same save.

  Results go to `LocalToolData/Online/test/<scenario>-<time>`, with screenshots of every screen taken on the host.
- **Results, 3 December 2026** (Windows build of this branch):
  - `mystery` and `mystery3` each played a whole case to the end, and `mysteryrejoin` brought the dropped player back onto the team with its role and finished the case. Every gameplay and multiplayer check passed.
  - In each run, one check failed because of test timing, not the game: the club board was opened during the library door's transition, which closes windows. Similarly, the rejoining player's "refused" check ran after the host had already shared that clue. Both checks are fixed in the test code for the next build.
  - The test copies run in hidden windows, so their screenshots come out black. The look of the screens still needs a human playthrough.
- **Earlier (fixed since):** this machine's Unity had no activated licence, so batch mode refuses to start (`No valid Unity Editor license found`, exit 198). Until the editor runs, nothing here has been seen in game. To run it: open **Unity Hub**, sign in and activate a licence (Personal is fine). Note that `Tools/run_unity_on_d.ps1` redirects `APPDATA` and `LOCALAPPDATA`, which hides the Hub's sign-in from batch Unity; pass `-UnityPath` to the Hub's editor, and if licensing still fails, run the same Unity command with the normal environment. The things most likely to need adjusting in the first play-through are the placement of the library props and Maria, the outdoor spot searches, and the 2D layouts.
