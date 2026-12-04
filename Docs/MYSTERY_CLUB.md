# The Sidney Harbour Mystery Club

A cooperative mystery for **2 or 3 players** in an online town, run by **Maria** from the Sidney Library. Mission 01 is *The Missing Harbour Compass* (from `Gameplay_Script.pdf` and `Sidney_Harbour_Mystery_Club_Concept.pdf`). Players walk the 3D town to follow their leads, and the close-up puzzles open as 2D screens. There is no timer, no competition and no penalty.

This document covers how a case plays, how it differs from the script, how it is built, which assets it uses and which we still want, and how to test it.

---

## 1. How a case plays

Every 2D screen has the same layout, taken from the concept deck's mock-ups: the place as a backdrop, Maria at the left with her speech box, cream panels with a navy title tab, five step dots at the top right (**Briefing, Investigate, Compare clues, Recover, Return**) and **one big button** at the bottom right for the next thing to do.

| Step | Where | What happens |
|---|---|---|
| **Join** | The **Mystery Club board** in the Sidney Library (the cork community board, with Maria beside it), Maria herself, the chalkboard sign outside the library door, or **phone → Mystery** from anywhere in town | *Start a team* or join one (up to 3). Everyone presses **I'm ready!**; the leader presses **Start the case** (at least 2 players). **Invite** posts a line in the town chat. |
| **Briefing** (2D) | Opens by itself for every team member | Maria tells the story in three short lines. The item card and the three leads pop in as she talks. **Deal the roles** deals three cards face down and turns them over one by one: the roles are **dealt at random**. Each card shows the role, who has it, the task and the place. **Start Investigation** closes the briefing; once everyone has pressed it the team is placed together at the library entrance. |
| **Investigate** (3D + 2D) | Each role walks to its own lead (table below). A floating magnifying glass marks the spot; the goal card and the minimap route lead there | Each role solves its own small puzzle and gets a **Clue Found!** card with the button **Share with the team**. The host refuses another role's clue or slip. |
| **Compare clues** (2D) | Back at the club board in the library | The cork case board. Each investigator **pins** their clue (red string runs from each clue to the question). The team picks a place on the dispatch grid and **everyone presses I agree!**. A wrong answer costs nothing: Maria gives a hint and the grid lights the row of the time, then the column of the bird. |
| **Recover** (3D + 2D) | **Beacon Wharf**, beside the Fish Market | George, the harbour attendant, checks the dispatch record. Four crates stand on the wharf, each with a label (bird stamp, time, number). The team picks one; the **Observer checks the bird, the Interviewer the time, the Analyst the number**. When all three pass, the lid lifts off in the town (straw flies, the wave-marked parcel shows). In the close-up the team picks the brass lid that matches the exhibition photo (anchor, **wave**, star). |
| **Return** (2D) | Back to Maria | The compass goes back into the display case, which shows it in 3D from then on. Maria closes the case (*"A packing mistake, not a theft"*). Every player earns the **Harbour Helpers** badge and, the first time they solve the case, **50 coins**; replays are practice. The end screen offers **Play again** and **Return to town**. |

### The leads (roles)

| Role | Script location | **In game** | Puzzle | Clue |
|---|---|---|---|---|
| Observer | Sidney Library | **Sidney Library**: the empty display case, the packing table and the recycling basket | Two "looks" (display case, packing table): find the three sparkles in each picture; each one adds a short note. Then the recycling basket: scraps tumble out, and the two torn halves with the wave mark rebuild the label (drag, or tap a piece and then the slot; one decoy is torn the same way). Then pick the bird on its stamp. | HERON packing label |
| Interviewer | Fresh Market | **Fresh Market**, Beacon Avenue: Rory, a delivery worker, with a hand truck of parcels at the door | Three questions, no typing. Two get an honest non-answer and a tip from Maria. The right one gets the 10:30 statement and Rory's collection slip; tapping the line that says when the parcel left circles it. | 10:30 delivery time |
| Analyst | Harbour delivery office | **Beacon Plaza**: Sam, a dispatch clerk, at a dispatch stand beside the old Harbour Noticeboard | Drag (or tap) four shuffled slips onto the 2 × 2 grid of times and birds. A wrong square sends the slip back and says whether the row or the column is off. **Hint** names the time first, then the bird. | The dispatch grid |

**Two players:** one is Observer + Analyst and the other Interviewer + Analyst. The dispatch grid is shared: each player places two slips and sees the other's appear live. **Three players:** one role each.

### The dispatch grid (case board)

| Time | HERON | GULL |
|---|---|---|
| 09:00 | Fresh Market, crate 1 | Harbour Homes Realty, crate 4 |
| 10:30 | **Beacon Wharf stores, crate 2** | The Stitchery, crate 3 |

The correct answer is the script's: **10:30 + HERON**.

---

## 2. Changes from the approved script

| Script | In game | Why |
|---|---|---|
| Harbour delivery office (the Analyst's lead) | **A dispatch stand in Beacon Plaza**, set up beside the old Harbour Noticeboard while a team is on the case | There is no delivery or post office in town, and we were asked not to add locations. The noticeboard is central, between the market and the wharf. |
| Marina storeroom (the answer) | **Beacon Wharf stores**: crates on the wharf beside the Fish Market | Port Sidney Marina is now open water. The wharf is the harbour landmark that still stands. |
| Seaside Properties (a wrong answer) | **Harbour Homes Realty** | Seaside Properties doesn't exist in town. Fresh Market and The Stitchery are unchanged. |
| "Choose Role" in the briefing UI | **Roles dealt at random** as cards when the case starts | Requested. It also avoids everyone wanting the same role. |
| A briefing with a map of the leads | The three leads are tiles in the briefing, and each role card carries its own task and place | Fewer screens and less text before the game starts. The goal card and the minimap route do the guiding. |
| Players "click the engraved wave" | Pick the matching engraving out of three lids (anchor, **wave**, star) | A real choice to make, rather than a single click. |
| "The Analyst confirms crate 2" | The team first **chooses** one of four crates (decoys: 09:00 heron, 10:30 gull, 11:15 heron), then each role checks its own detail | Every role's evidence is needed at the crate as well as on the board. |
| The case board lights the bird's column and the time's row as clues are pinned | The grid stays plain until the team has tried; hints light the row, then the column | Otherwise the board solved itself as soon as the clues were pinned. |
| Reward 60 coins | **50 coins**, first solve only | As approved in the plan. `coins` in the case file changes it. |
| Delivery worker, clerk, attendant (unnamed) | **Rory**, **Sam**, **George**: existing townsfolk models; the names are in the case file | |
| Optional voice or text chat | The town's existing chat and voice, plus **quick messages** and a **map ping** in the phone's Mystery tab | Uses what the game already has. |

Two notes on the setting:
- The club's things in the library (display case, packing table, basket, plaque, Maria) and the sign outside are placed **at runtime, relative to the library**, not baked into the library's producer. A town rebuild therefore never loses them, and nothing was added to the scene files.
- Hal keeps working his Fish Market counter during the recovery. George is a separate attendant so that the crates never depend on Hal's work hours.

---

## 3. How it is built

All of the code is in `Assets/Sidney/Scripts/Game/Mystery/`, plus one netcode partial and one test partial in `Online/`.

| File | What it does |
|---|---|
| `SidMysteryData.cs` | Roles, phases, the request and note enums, the team state (`MysTeam`, sent as JSON), and the case file classes and loader (`SidMysteryCases`, with the case of the week picked by date) |
| `SidMysteryHost.cs` | **The rules**, run by the host only. Every request is checked against the sender's team, role and phase; answers are checked against the case file, never taken from a client. Covers reconnection by player key and restoring a team from a player's saved copy. |
| `Online/SidNetPlayerMystery.cs` | The netcode glue on `SidNetPlayer`: requests to the host (owner-only, rate-limited), team snapshots and notes back |
| `SidMystery.cs` | This player's side: follows the team's phase (opens the briefing, places the team at the library, runs the finale), fills the goal card and the minimap route, draws the team tracker, handles the club's interaction points and pays the reward once per case |
| `SidMysteryWorld.cs` | Everything 3D, **placed at runtime** relative to existing places (the library room, the stores' `outside` spots, the noticeboard), never at world coordinates (TOWN_RULES §0). Outdoor spots are found by searching for clear, level ground. Loads the modelled props, writes the signs and the crates' labels on them, animates the crate lid, and floats the magnifier markers. The mission's people and props appear **only for the team on the case**. |
| `SidMysteryUI.cs` | The screens' kit: the scene (backdrop, club name, step dots), panels with tabs, the big button, Maria and other speakers with typed lines, the hint strip, evidence cards, the card flip, the sparkle hotspots |
| `SidMysteryScreens.cs` | Club board and lobby, the briefing and the deal, the Observer's looks, the case file |
| `SidMysteryPuzzles.cs` | The label, the interview, the dispatch grid, and the shared *Clue Found!* card |
| `SidMysteryBoard.cs` | The case board, the attendant, the crates, the close-up, the finale and the badge |
| `SidMysteryArt.cs` | Loads the club's pictures by name from `Resources/MysteryClub/Art`; each has a drawn fallback (SidVector) so a build without the picture still works |
| `SidMysteryPhone.cs` | The phone's **Mystery** tab: the case file, team and evidence, quick messages, map ping, take over a lead, leave, badges |
| `SidMysteryAudit.cs` | The walk-through used for review (§6) |
| `Resources/MysteryClub/Cases/01_harbour_compass.json` | The case: every line of dialogue, the leads and their tasks, the things to notice, the birds, the questions, the grid, the crates, the engravings, the reward and the badge |

### Multiplayer rules (from the script)

- **No one can complete the case alone.** Each clue can only be shared by its role, and the host checks the answer that found it. The board needs all three pins plus everyone's agreement. The crate needs all three role checks.
- **Joining:** a team in the lobby takes up to 3 players. A team on a case that has lost a player shows as *needs a {role}*, and a newcomer can take over that role.
- **Dropping out:** the player keeps their place and their role's work **waits**. When they come back to town they are on their team again with the same role. A teammate can also **take over** the role from the phone's Mystery tab. In a two-player team, the partner who is still there places the away player's dispatch slips.
- **Leaving:** the role goes back to the team until someone takes it over.
- **The host leaves:** every member's game keeps a copy of the team (in the save). After the town passes to a new host, or the next time the town opens within 24 hours, the first member to arrive brings the team back.
- **Exiting:** leave from the club board, the phone or the end screen (**Return to town**). Esc or the cross closes any club screen without losing progress.

---

## 4. Adding the next mystery

Add a JSON file next to `01_harbour_compass.json`, using the same fields. `SidMysteryCases.Current` rotates through the files by calendar week, so the club board changes by itself. The loader checks each file and skips a broken one with a warning in the log.

- The puzzle types (looks, label, interview, dispatch grid, case board, crates and engraving) take their content from the file: finds, birds, questions, times, places, crates, engravings and all the lines.
- The lead places are anchors in `SidMysteryWorld`: `library`, `market`, `plaza` (the noticeboard) and `wharf` (the Fish Market).
- New kinds of puzzle or place are code. Add them alongside the existing ones.
- The coins are paid once per case id, and the badge name comes from the file.

---

## 5. Assets

### What the game uses now

| What | Source | Where |
|---|---|---|
| **3D props** (10): display case, compass (lid opens, needle moves), packing table, recycling basket, hand truck, dispatch stand, crate (lid, straw), parcel, club sign, magnifier marker | Modelled by script in Blender: `Tools/art_scripts/art/make_mystery_club.py` (header has the command). Vertex colour, the town's toy look. | `Assets/Sidney/Resources/MysteryClub/Models/*.fbx` |
| Pictures of the compass (closed, open), crate (closed, open), parcel, display case (empty, with the compass) | Rendered from those models by the same script (`--art`) | `Assets/Sidney/Resources/MysteryClub/Art/*.png` |
| **Maria** (cut-out and face) and the three **role pictures** | Taken from the concept deck by `Tools/art_scripts/art/make_mystery_art.py` | `.../Art/maria_full.png`, `maria.png`, `role_*.png` |
| The four **backdrops** (library, market, plaza, wharf) | Photographs of the game's own places, taken by the audit (`-mysteryBackdrops`) and prepared by `make_mystery_art.py --backdrops` | `.../Art/*_scene.jpg` |
| Birds, wave mark, engravings, torn label, scraps, cork, planks | Drawn in code (`SidMysteryArt`) | |
| Maria in the town | Bea's model with brown hair (`SidMysteryArt.DressMaria`) | |

Any picture dropped into `Resources/MysteryClub/Art` with the same name replaces the current one, with no code change.

### What we would like, to make it better

| Asset | Why | Notes |
|---|---|---|
| **Maria as a 3D character** | In the town she is still Bea's model with different hair, and Bea walks around town looking similar. The 2D Maria is the deck's own illustration, so the two don't match. | Same format as the other townsfolk; set `SidMysteryArt.MariaModel` to her id. |
| **Maria illustrations made for the game** | The cut-out comes from the deck's cover: one pose, one expression, and soft edges where it was cut out. | Three or four poses (welcoming, thinking, pleased, pointing), transparent PNG, about 900 px high: `maria_full.png` (and more names if we add poses). |
| **Role illustrations** | The deck's three avatars are used as they are (small, square, with backgrounds). | `role_observer.png`, `role_interviewer.png`, `role_analyst.png`, 400 × 400. |
| **Portraits of Rory, Sam and George** | They are rendered from the townsfolk models. | Optional. |
| **Illustrated backdrops** | The four backdrops are in-game photographs, softened. Painted scenes in the deck's style would look richer. | `library_scene`, `market_scene`, `plaza_scene`, `wharf_scene`, 1840 × 900 or larger. |
| **Bird stamps and engravings** | Drawn in code: simple silhouettes. | `bird_heron.png`, `bird_gull.png`, `bird_cormorant.png` (384 × 384, one colour), engraving icons. |
| **Sounds** | The club uses the game's existing sounds (paper, pop, chime, success). | A card flip, a rubber stamp, a crate creak and a short "case solved" jingle would add a lot. |

---

## 6. Testing

- **Compile check without opening Unity:** `Tools/check_compile.ps1 -UnityRoot <editor folder>`, and again with `-Assembly Assembly-CSharp-Editor`.
- **Build the player:** `Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly` (never `build_windows.ps1`).
- **The walk-through (one player, for review):** `SidneyHarbor.exe -sidneyMysteryAudit <folder>` plays a whole case alone in a local town with all three roles, takes a screenshot of every screen and 3D spot, and writes `checks.txt`. Add `-mysteryBackdrops` to photograph the four places again.
- **Try it alone:** `SidneyHarbor.exe -sidneyMysterySolo` lets one player start a case with all three roles (review only; a normal game needs two players in an online town).
- **The online tests** (two or three copies of the game on this machine):
  - `Tools/test_online_on_d.ps1 -Scenario mystery`: two players, a whole case including the refusals, the wrong board answer, a wrong crate check, a wrong engraving, the coins and the badge.
  - `Tools/test_online_on_d.ps1 -Scenario mystery3`: three players; the third leaves mid-case and the host takes over its lead.
  - `Tools/test_online_on_d.ps1 -Scenario mysteryrejoin`: the visitor's game is killed mid-case and comes back with the same save.

  Results go to `LocalToolData/Online/test/<scenario>-<time>`.

### Results

Windows build of this branch, 4 December 2026:

| Run | Result |
|---|---|
| Compile check, game and editor assemblies | 0 errors in both |
| Walk-through (`-sidneyMysteryAudit`) | **PASS**, 62 checks, no runtime errors. 67 screenshots reviewed: every screen and every 3D spot of the case. |
| Online `mystery` (2 players) | **PASS** on host and visitor, 89 checks: roles at random, refusals, wrong answer, wrong crate, wrong engraving, 50 coins, badge, leave |
| Online `mystery3` (3 players) | **PASS** on all three, 103 checks: the third leaves mid-case and the host takes over its lead |
| Online `mysteryrejoin` | **PASS** on host and returning visitor, 94 checks (the first visitor's copy is killed on purpose, so its own report is incomplete by design) |

Not covered by these runs:
- The online test copies run in hidden windows, so their screenshots are black. The screens were reviewed from the one-player walk-through only. **What two or three real players see has not been looked at by a person:** the lobby with several names, the role cards with teammates' names, the shared dispatch grid, the team rows on the case board.
- Drag and drop was exercised through the puzzles' tap path by the walk-through, not by a mouse.
- Relay (internet) sessions: the tests use a direct local connection.
