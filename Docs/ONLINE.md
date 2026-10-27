# Online play (first version)

Sidney Harbour can now host **2–3 players in the same town** using **Unity Netcode for GameObjects 2.13.3** with
**Unity Multiplayer Services 2.4.1** (Sessions + Relay) and Unity Transport 2.7.4.

Everyone keeps their own character, camera, controls and save. Each player sees the others walking, jogging,
swimming, sitting, dancing, waving and jumping in real time. They also share the host's time of day and weather,
plus text chat (**T**), proximity voice chat (hold **V**) and friends (**P**): see `Docs/SOCIAL.md`.

## How it works

| Piece | What it does |
|---|---|
| `Assets/Sidney/Scripts/Game/Online/SidOnline.cs` | Lobby window, session code / LAN hosting and joining, the runtime `NetworkManager` + `UnityTransport` (made in code, no scene changes), connection approval (version check, 3-player cap), arrival next to the host, disconnect handling, session badge, chat window. |
| `Assets/Sidney/Scripts/Game/Online/SidNetPlayer.cs` | The Netcode player object (one per player). The owner predicts the local `SidPlayer`; the host validates player contact and publishes position/yaw (server-authoritative `NetworkTransform`, interpolated). The owner publishes a small `Pose` (`NetworkVariable`: animator speed + rate, seat height, flags for sit/dance/swim/jump/talk/hidden/indoors) and gestures (RPC). Everyone else's copy shows an avatar (the friend's wardrobe outfit, Alex by default) and replays it. The host's copy also sends the clock + weather every 3 s. |
| `Assets/Sidney/Scripts/Game/Online/SidNetPlayerCar.cs` | The car half of `SidNetPlayer` (same network object, `partial`). Owner-written: the player's id, their car (`CarState`: parked pose, car security setting), the ids allowed to drive it, and the pose of the car they are driving (`DriveState`). Host-written: the player's seat (`SeatState`: whose car, which seat). Seat requests go to the host (`RequestSeatRpc` / `LeaveSeatRpc`), which checks permission and occupancy and answers (`SeatAnswerRpc`). |
| `Assets/Sidney/Scripts/Game/Online/SidNetPlayerSleep.cs` | The bed half of `SidNetPlayer`. Owner-written: the day the player is in bed for (`inBedFor`, -1 while up). The host checks every connected client each frame and, once all of them are in bed for tonight, sends `MorningRpc` (next day + wake time) to everyone; each game then runs its own morning (garden growth, quests, waking beside its bed). |
| `Assets/Sidney/Scripts/Game/Online/SidNetCars.cs` | Runs on every machine during a session: a copy of each friend's car in this town, each car following the pose its driver publishes, the local seat state machine (board, switch to passenger, get out), door prompts, and on the host a seat tidy-up a few times a second. |
| `Assets/Sidney/Scripts/Game/SidCarSettings.cs` + `SidCarSettingsView.cs` | The Car security window (F beside your own car) and the friends / allowed-driver lists. |
| `Assets/Sidney/Resources/Online/SidNetPlayer.prefab` | The player prefab (NetworkObject + NetworkTransform + SidNetPlayer), created by `SidneyOnlineSetup.CreatePlayerPrefab`. |
| `Assets/Sidney/Editor/SidneyOnlineSetup.cs` | Menu **Sidney Harbor → Online → Create network player prefab** (re-creates the prefab; idempotent). |
| `Assets/Sidney/Scripts/Game/Online/SidOnlineTest.cs` + `Tools/test_online_on_d.ps1` + `Tools/online_test_report.py` | Automated multi-copy test on one PC (only active with `-sidneyOnlineTest`). |

Design choices:

* **Host = server** (client-hosted), **host-validated movement**. Each player predicts with the existing
  `SidPlayer` controller; the host sweeps movement against accepted player bodies and acknowledges positions.
  See [Player contacts](PLAYER_COLLISIONS.md) for reconciliation, spawn handling and test commands.
* **No duplicates / ownership:** Netcode spawns exactly one `SidNetPlayer` per connected client (the player
  prefab). The host writes its transform; its owner writes pose and appearance. The local machine never draws a duplicate avatar.
* **Scene management is off:** every player already has the single town scene loaded; nothing is re-loaded on join.
* **Shared cars:** each player's own car is shown in everyone's town (a copy of the local road-trip car).
  **The host owns the seats**: a player asks for one; the host gives the driver's seat only when it is free and the
  owner's car security setting allows that player, otherwise the first free passenger seat, and never more people
  than the car has seats (four). Only the driver's machine simulates the car; it publishes the pose and every other
  machine follows it, so there is exactly one driver per car. Passengers' avatars sit in the car on every machine
  (parented to its seat, so they move with it exactly). When the driver gets out the passengers stay and nobody is
  promoted. If the owner takes the permission back mid-drive, the host moves the driver to a passenger seat.
* **Car security** is saved in the owner's save (`carAccess`, `carDrivers`); the friends list and the player's id
  (`playerId`, a GUID made on first use) are in `sidney_settings.json`. Players are recognised by that id, not by name.
* **Sleeping together:** in a session the night only ends when **every connected player** is in bed. Going to bed
  darkens the screen and shows who is still up ("Wake up" or **Esc** gets you out of bed again; the clock keeps
  running meanwhile). When the last player lies down the host starts the next morning for everyone at once. A player
  who leaves stops counting, one who joins must sleep too, and the night is skipped only once (each bed counts for
  one day). At 2 am everyone passes out as in single player and the clock holds there until the last player has; if
  the session ends while you lie in bed, you simply sleep through on your own.
* **Shared houses:** the host validates entry, owner settings and visitor permissions. House owners use
  **F** near the inside door; **E** exits. Privacy and welcome lists persist with the house. Approved
  furniture edits synchronize through the host. See [House security](HOUSE_SECURITY.md).
* **Not synchronized yet (on purpose):** taxis (a riding player's avatar is hidden), NPCs, traffic,
  inventories and quests. Each player's NPCs and traffic run locally. Classic UDP houses remain local.

## Play (players)

Title screen → **Play together (online)**:

* **Host an online session** → you start playing and a badge at the top shows the **session code**
  (press **Esc** and click the badge to copy it). Send the code to your friends.
* **Join with code** → type the code. You arrive next to the host.
* **Host on this network / Join by IP** → the same game over your Wi-Fi/LAN, no Unity services needed
  (the host's address is shown on their badge; UDP port 7777; allow Sidney Harbour through Windows Firewall
  on **private** networks when Windows asks).
* **T** = chat. **Esc → Back to title** leaves the session. If the host leaves, everyone keeps playing alone.
* **Classic co-op (older builds)** opens the old UDP co-op (`SidNet`), unchanged.

Command-line shortcuts (also used by the tests):
`-sidneyOnlineHost`, `-sidneyOnlineJoin CODE`, `-sidneyOnlineHostLan [port]`, `-sidneyOnlineJoinLan IP[:port]`,
`-sidneyOnlineName NAME`, `-sidneyOnlineListen 127.0.0.1` (LAN host reachable from this PC only).
To run two copies on one PC, give each its own save folder:
`-sidneySaveDir D:\somewhere\save2` (saves live next to the game in `Builds/Windows/UserData` otherwise).

## Unity Cloud project (session codes)

**Done, Oct 23, 2026:** the project is linked to the existing Unity Cloud project **SidneyHarbor**
(organization `rafaelalvizorol`, project ID `30089b15-f518-497f-904f-3149e3d83a9e`, environment `production`).
The link is three lines in `ProjectSettings/ProjectSettings.asset` (`cloudProjectId`, `projectName`,
`organizationId`), so teammates get it with the branch: pull, rebuild the player, and session codes work. Relay and
Lobby need no extra switch on the dashboard (free tier, billed only past its limits). Usage shows under
cloud.unity.com → SidneyHarbor → Relay / Lobby.

If the link is ever lost (for example the project is re-linked to another cloud project), the lobby greys out
the code buttons and LAN play still works. Relink with **Edit → Project Settings → Services**, then rebuild
(`Tools/build_update2_on_d.ps1 -Steps player`).

The project ID is a public identifier (not a secret). Players sign in anonymously with Unity Authentication; no
keys or tokens are stored in the game.

## Firebase

Not used in this first version. Unity Authentication (anonymous) already gives every player the identity that
Sessions/Relay need, and movement must never go through Realtime Database. The configuration in
`env.local.txt` (project `stitchinggame-1941e`) is a **web client config**. Those values are public identifiers,
not secrets (access is controlled by Firebase Security Rules), and no service-account or admin key was provided
or used. The file is git-ignored and was not copied into the project. See "Next steps" for where Firebase fits.

**Update (player accounts, branch `player-account`):** Firebase now holds the player accounts and their unique
nametags (see `Docs/ACCOUNTS.md`); the build copies the web config into the game. Online sessions still use Unity
Authentication for Relay; the name friends see above your head is your nametag.

## Testing

`Tools/test_online_on_d.ps1 -Scenario basic|three|cars|cars3|sleep|sleep3 [-Relay]` starts 2–3 copies of the built game on this PC (LAN mode
over 127.0.0.1, or with `-Relay` through Unity Relay with a real session code), each running a scripted routine (walk, jog, emotes, sit, jump, teleport, chat; `cars` / `cars3`: the shared-car routine in
`SidOnlineTestCars.cs`: passengers under "Owner only", driving with passengers, the driver getting out, a selected visitor
driving the host's car, and the permission taken back mid-drive; `sleep` / `sleep3`: `SidOnlineTestSleep.cs`: no morning while
anyone is up, getting up again, a player leaving while the others sleep, and exactly one morning for everyone). It then writes
`LocalToolData/Online/test/<run>/report.md`: per observer/owner latency, position error, step size, animation and
flag agreement, plus each copy's ownership/camera/duplicate checks and join/leave events.

### Results (Oct 23, 2026, one PC)

| Check | Result |
|---|---|
| Host + visitor: join, see each other, walk/jog/dance/wave/sit/jump/chat, outfit change, visitor leaves | PASS on both copies |
| Host + visitor + late joiner: late joiner sees both at once (with current dance/outfit), late joiner's game killed (dropped connection), host leaves while the visitor stays | PASS (host, visitor); the killed copy is incomplete by design |
| Ownership: exactly one owned player object per copy, no duplicate player objects, camera always on the local player | PASS on every copy |
| **Relay session codes:** the same two tests through Unity Relay (codes LDMPHR, BJ8MHQ), anonymous sign-in with a separate player per copy | PASS (host, visitor); killed copy incomplete by design |
| Avatar delay behind the real player (interpolation + network) | LAN 150–200 ms; Relay 150–310 ms (visitor→host goes through Unity's Relay server) |
| Position error after that delay | mean 0.5–3 cm, p95 1–11 cm (LAN and Relay) |
| Flag changes (dance / sit / jump) seen by others | typically 15–110 ms |
| Dropped connection noticed by the others | ~10–15 s (graceful leaves: immediately) |
| Single player: same build, `-sidneyAutoplay` smoke run | no Netcode activity, no errors |
| Single player: `Tools/test_update2_on_d.ps1` | 120 PASS, 1 FAIL that predates this work: the audit still expects "Enter House", but commit e8ddc01 ("UI fix") changed the door verb to "Enter house" |
| Title screen + Play together window | renders; closing it returns to the title offline |

**Not tested yet:** play between separate computers (the Relay tests ran 2–3 copies on one PC, but through Unity's
real Relay servers on the internet). Next: the three of you on your own PCs with a session code.

### Known limitations

* Taxis are not shared: a friend riding in a taxi is hidden until they get out.
* Everyone's car is shown with the road-trip model in the local player's paint (all players drive the same car).
* The protocol is now `SidneyOnline/4` (host-checked chat, proximity voice, account ids; sleeping together): older builds can't join a newer host (and the reverse).
* NPCs, traffic, shops, quests, houses and furniture are each player's own (their own save). A friend's house only
  exists in their world.
* All players start as Alex unless they picked another outfit in the wardrobe. A name appears over a friend when they
  arrive or chat, but there are no permanent name tags yet.
* A late joiner can see a couple of small catch-up jumps in its first ~6 s while Netcode's clock settles.
* When the host leaves, the session ends for everyone (no host migration yet). Everyone keeps playing alone.
* Up to 3 players (`SidOnline.MaxPlayers`).
* Testing in the Unity Editor needs a second instance (a build, or the Multiplayer Play Mode package, not installed).

## Next steps toward a persistent shared world

1. Test session codes between the three of you on different computers and networks.
2. Shared world state on the host: vehicles (owner-authoritative NetworkTransform on the car while driven),
   taxis, then NPC schedules as host-simulated state, so everyone sees the same townsfolk.
3. Persistent player profiles: either **Unity Cloud Save** (already signed in through Unity Authentication), or
   Firebase Auth + Realtime Database / Firestore keyed by user ID with rules `auth.uid == $uid`. Store name, outfit,
   coins and the house plot, never positions every frame.
4. Host migration (`WithHostMigration`) or a dedicated server (Unity Multiplay / a headless build) so the town
   doesn't end when the host leaves.
5. ~~Voice chat, friends list / invites~~: done on branch `social-features-v1` (`Docs/SOCIAL.md`; voice runs over Netcode, not Vivox). Minimap markers for friends.
