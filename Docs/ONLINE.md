# Online play (first version)

Sidney Harbour can now host **up to 8 players in the same town** (public or private, see below) using
**Unity Netcode for GameObjects 2.13.3** with **Unity Multiplayer Services 2.4.1** (Sessions + Relay) and Unity Transport 2.7.4.

Everyone keeps their own character, camera, controls and save. Each player sees the others walking, jogging,
swimming, sitting, dancing, waving and jumping in real time. They also share the host's time of day and weather,
plus text chat (**T**), proximity voice chat (hold **V**) and friends (**P**): see `Docs/SOCIAL.md`.

**The game is online only** (November 20, 2026): the title's Play opens the Play together window and there is no
solo game. A game that loses its town (the session ends, the town closes, or an invitation's join fails after
leaving one) saves and returns to the title with the Play window open (`SidOnline.ToTitle`). The tutorial ends there
too. Notes below about playing "on your own" or "your own town" describe what the save keeps between towns.

## How it works

| Piece | What it does |
|---|---|
| `Assets/Sidney/Scripts/Game/Online/SidOnline.cs` | Lobby window (public-town list, private town with a code, same network), public matchmaking, private towns with a code, same-network hosting and joining (towns found automatically, no IP typed), the runtime `NetworkManager` + `UnityTransport` (made in code, no scene changes), connection approval (version check, private towns refuse matchmade players, town size), arrival next to the host, error messages, disconnect handling, host migration (a Relay town carries on when its host leaves), chat window. The town's kind, size and code are on the **Tab** panel (`SidTownPanel.cs`), which replaced the badge. |
| `Assets/Sidney/Scripts/Game/Online/SidLanBeacon.cs` | Same-network discovery: a LAN host announces its town once a second (UDP broadcast on port 7778 to every network the PC is on, plus 127.0.0.1); the lobby listens while it is open and lists the towns it hears (same protocol only) with a **Join** button. Nobody types or shares an IP address. |
| `Assets/Sidney/Scripts/Game/Online/SidNetPlayer.cs` | The Netcode player object (one per player). The owner predicts the local `SidPlayer`; the host validates player contact and publishes position/yaw (server-authoritative `NetworkTransform`, interpolated). The owner publishes a small `Pose` (`NetworkVariable`: animator speed + rate, seat height, flags for sit/dance/swim/jump/talk/hidden/indoors) and gestures (RPC). Everyone else's copy shows an avatar (the friend's wardrobe outfit, Alex by default) and replays it. The host's copy also sends the clock + weather every 3 s. |
| `Assets/Sidney/Scripts/Game/Online/SidNetPlayerCar.cs` | The car half of `SidNetPlayer` (same network object, `partial`). Owner-written: the player's id, their car (`CarState`: parked pose, car security setting), the ids allowed to drive it, and the pose of the car they are driving (`DriveState`). Host-written: the player's seat (`SeatState`: whose car, which seat). Seat requests go to the host (`RequestSeatRpc` / `LeaveSeatRpc`), which checks permission and occupancy and answers (`SeatAnswerRpc`). |
| `Assets/Sidney/Scripts/Game/Online/SidNetPlayerSleep.cs` | The bed half of `SidNetPlayer`. Owner-written: the day the player is in bed for (`inBedFor`, -1 while up). The host checks every connected client each frame and, once all of them are in bed for tonight, sends `MorningRpc` (next day + wake time) to everyone; each game then runs its own morning (garden growth, quests, waking beside its bed). |
| `Assets/Sidney/Scripts/Game/Online/SidNetCars.cs` | Runs on every machine during a session: a copy of each friend's car in this town, each car following the pose its driver publishes, the local seat state machine (board, switch to passenger, get out), door prompts, and on the host a seat tidy-up a few times a second. |
| `Assets/Sidney/Scripts/Game/SidCarSettings.cs` + `SidCarSettingsView.cs` | The Car security window (F beside your own car) and the friends / allowed-driver lists. |
| `Assets/Sidney/Resources/Online/SidNetPlayer.prefab` | The player prefab (NetworkObject + NetworkTransform + SidNetPlayer), created by `SidneyOnlineSetup.CreatePlayerPrefab`. |
| `Assets/Sidney/Editor/SidneyOnlineSetup.cs` | Menu **Sidney Harbor → Online → Create network player prefab** (re-creates the prefab; idempotent). |
| `Assets/Sidney/Scripts/Game/Online/SidOnlineTest.cs` + `Tools/test_online_on_d.ps1` + `Tools/online_test_report.py` | Automated multi-copy test on one PC (only active with `-sidneyOnlineTest`). |
| `Assets/Sidney/Scripts/Game/Online/SidOnlineTestServers.cs` + `Tools/test_servers_on_d.ps1` | Public / private town test: bad code, full town, a private town bigger than the old limit, Play public skipping a private town and filling a public one. |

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
* **Sleeping together:** sleep is voluntary. Going to bed darkens the screen and shows who is still up;
  **Wake up** or **Esc** gets you out of bed again while the town clock keeps running. The host skips to
  morning once at least one player is in bed and either everyone outside the pause menu is asleep or
  more than half the town is asleep. Awake players start that morning where they stand. With nobody
  sleeping, the clock continues all night and starts the next town day at 7 am without moving anyone,
  closing activities, or showing bedtime warnings. If the session ends while you lie in bed, you
  simply sleep through on your own.
* **A lot for every player:** each time you join (or open) a town you choose a lot for your house there; see
  [Homes in an online town](#homes-in-an-online-town).
* **Shared houses:** the host validates entry, owner settings and visitor permissions. House owners use
  **F** near the inside door; **E** exits. Privacy and welcome lists persist with the house. Approved
  furniture edits synchronize through the host. See [House security](HOUSE_SECURITY.md).
* **Not synchronized yet (on purpose):** taxis (a riding player's avatar is hidden), NPCs, traffic,
  inventories and quests. Each player's NPCs and traffic run locally. Classic UDP houses remain local.

## Homes in an online town

Every player in a town has a lot of their own, and every other lot has a neighbour's (NPC) house, so the town always
looks lived in.

* **Choose on every visit.** When you join or open a town your house isn't standing yet: walk up to a green lot and press
  **E**. The lot is yours while you stay. Leave and come back (or join another town) and you choose again.
* **Free lots show only on your screen while you choose.** Everyone else keeps seeing the neighbours' houses until you
  confirm; then your house replaces the neighbour's house on that lot for everyone.
* **One player per lot.** The host hands the lots out (`SidNetPlayer.HousePlotRpc`), first come, first served: a lot
  another player holds is refused ("Another player just chose that lot…") and you pick another. A house is only
  published (`HouseRegisterRpc`) on the lot the host gave you.
* **Your own house comes along.** If your save has a house, the same house (type, furniture, paint, security settings)
  stands on the lot you choose, for free. Your save keeps the lot in your own town (`SidHousing.SoloSave`); back on
  your own (you leave, or the town closes) your house is on that lot again, with your own neighbourhood. A new life
  builds its first home in town as usual (the welcome deed), and that lot becomes its home in its own town too.
* **Or buy a different house for the lot.** The chooser offers every house the Harbour Office has on offer ("Buy and
  build here"): you pay the difference to your house (a smaller one is free), and the new house becomes your house
  everywhere, furniture included. It must also fit your home lot in your own town (`SidHousing.FitsHomeLot`; others say
  "Look only"). Back home, the save checks settle it on your lot: a two-lot house buys out the neighbour next door.
  The host sees an ordinary first registration of the new type, so no host change is needed.
* **When a player leaves**, their lot shows a neighbour's house again until someone else chooses it.
* **Which lots:** the lots where every cottage fits (`SidHousing.OnlinePlot`, 124 of 142 today), so any player's house
  can stand on any of them. The narrow lots always show a neighbour's house in an online town. The host also turns a
  player away when every lot has a player's house (never reached: the town size is at most 16).
* **NPC houses.** A neighbour's house is one of the Design Team's two NPC designs (Garden Cottage, Harbour Townhouse) on
  every lot that offers them (`SidHousePlot.npcTypes`, set by `SidneyHousing.InstallNpcHouses`); the Design Team's
  showcase lots (House 1, 2, 3) keep their own house. Which design a lot shows is decided by the lot, not by who is in
  town (`SidHousing.NpcType`: the two designs alternate along each side of a street), so every screen shows the same
  house on the same lot, players coming and going never reshuffle the others, and a lot gets the same design back when
  its player leaves. A player's house always wins: it replaces the lot's NPC house the moment it is published (another
  player's lot never shows one, `SidHousing.RestoreTown`), and the NPC house returns when they leave.
* Neighbours' houses in a town are the same on every screen and never go into anyone's save. The host also checks the
  NPC plan at the door (`SidHousing.NpcSignature` in the connection data, `SidOnline.Approve`): a game whose plot data
  plans them differently is told to update, like another protocol. Solo play shows the same NPC designs on its
  neighbours' lots (see `Reports/Sidney/NpcHouses/README.md`).

## Public and private towns

Every online town is a Unity Multiplayer Services **session** hosted by one player (Relay, no port forwarding).

| | Public town | Private town |
|---|---|---|
| How you get in | **Play together**: pick a town in the list, or **Start a new public town** | **Create a private town**, then **Invite friends** (no code), or **Join with code** |
| Found by matchmaking | Yes | **Never** |
| Size | `SidOnline.PublicCapacity` (8) | `SidOnline.PrivateCapacity` (8) |
| Badge | `Public town · 3/8 here` | `Private · code BJ8MHQ · 3/8 here` |

* **The public-town list** (Play together) queries public sessions on this protocol and pool. Towns with room come
  first (most room first). Full towns are included after them when the page is not already full of open towns, so a
  full server stays visible instead of vanishing. Each row shows the town's name, a short id, and `players of max`
  plus how many places are left. Locked and password towns stay on the list with Join disabled. The list refreshes
  every few seconds. **Join** checks that town again and joins it by session id; a town that filled or closed is
  refused and is not replaced with another. **Start a new public town** always opens one. **Quick match**
  (`-sidneyOnlinePublic`, `FindPublicTown`) still searches for a public session with a free place, busiest first,
  tries up to three (a town can fill or close between the search and the knock; Lobby joins are rate limited, so it
  waits 3 s between tries), and opens a new public town when none has room. Two players who both find nothing at the
  same moment each open one; later players join the busier one.
* **Private towns are excluded from public matchmaking three ways:** the session is created with `IsPrivate = true`
  (Lobby never returns private sessions in a search), it is tagged `access = private` while the search asks for
  `access = public`, and its host refuses any player whose connection data says they came through matchmaking
  (`SidneyOnline/6|public`): "That town is private: only people with its code can join."
* Session properties (all public, indexed): `proto` = `SidOnline.Protocol` (string index 1), `access` = public/private
  (2), `pool` (3) = `town`, or `-sidneyOnlinePool NAME` so automated tests only match each other.
* Codes still work for any town: the friends list's **Join** button uses the code of the town a friend is in, public or
  private (the Tab panel copies it either way).
* **Messages** (coral in the lobby, a toast when started from the friends list): a code no town uses ("No town uses the
  code …"), a full town ("That town is full …", from Lobby or from the host), a private town reached through
  matchmaking, another game version, no connection to Unity's services ("Check your internet connection"), a host who
  doesn't answer, too many tries in a row. `SidOnline.LastProblem` holds the kind (tests read it).

### Town size

The old limit was 3. The new default is **8 players per town** (public and private), set in one place:
`SidOnline.PrivateCapacity` / `SidOnline.PublicCapacity`, clamped to **`SidOnline.CapacityCeiling` = 16**. The host's
connection approval enforces it, Lobby enforces it too (`MaxPlayers` of the session and its Relay allocation), and
`-sidneyOnlineCapacity N` overrides both for testing. Why 8 and not more:

* **Relay and Lobby are not the limit** (100 per session/allocation).
* **The host is a player's own PC and connection.** It relays every player's 30 Hz movement and pose to everyone else,
  so its upload grows with players²: roughly 0.5 Mbit/s at 8 players, about 2 Mbit/s at 16; forwarded voice adds 64
  kbit/s per speaker per listener in range (two people talking in a crowd of 8: ~0.9 Mbit/s).
* **Every machine draws every player**: an avatar, a copy of their car, and a copy of their house interior when they
  share it. These copies are what cost memory on smaller PCs.
* **House interiors** sit in room slots below the town: shared ones in slots 0…N-1, an owner's not-yet-shared one
  in slot 20 + its place (`SidHouseSession`), so a town must stay below 20 players. Hence the ceiling of 16.
* The transport's packet queue is raised to `CapacityCeiling × 16` (256) so a full town's packets fit in a frame.

Players can stay outside and continue available activities all night. Everyone in a session must use the same current build (online protocol 12: 11 plus the NPC houses' plan check).

## Play (players)

Title screen → **Play together (online)**:

* **Play together** opens on three tabs. **Public towns** lists each open town (name, short id, `3 / 8 players`, and **Join** or **Full**). **Create public town** starts one. **Private town** creates a town or joins with a code. **Local network** hosts or joins a town on your Wi-Fi. **Join** checks that town again and enters it only; a town that filled or closed is refused.
* **Private town → Create a private town** → you start playing; press **Tab** to see the town's **code**
  (**Copy code** on that panel). Send the code to your friends.
* **Private town → Join with code** → type the code (letters are capitalised for you). You arrive next to the host.
* **Invite friends** (Tab, or People & friends) → choose friends who are online. They get an invitation and join with
  one click, arriving next to you. Works in public and private online towns, for no more friends than the town has
  room for. Invitations last 10 minutes and end when you leave the town. See `Docs/SOCIAL.md` → Town invitations.
* **Local network → Host on this network** → the same game over your Wi-Fi/LAN, no internet or Unity services
  needed. Everyone else on that network opens **Local network** and sees **Join <name>'s Sidney · 1/8** within a
  second or two. No IP address is typed, shown or shared (the Tab panel of a same-network town says friends will
  find it under Play together). UDP 7777 for the game and 7778 for the announcements; allow Sidney Harbour through
  Windows Firewall on **private** networks when Windows asks.
* **T** = chat. **Tab** = who's here and the town code. **Esc → Back to title** leaves the session. If the player hosting a Relay town leaves, another player in it quietly takes over and the town carries on (see Host migration below).
* **Classic co-op (older builds)** is no longer offered: its lobby started your own game before any host answered
  (a way to play alone). `SidNet` remains for the automated audits that drive it directly.

Command-line shortcuts (also used by the tests):
`-sidneyOnlinePublic` (Play public), `-sidneyOnlineHost` (a private town), `-sidneyOnlineJoin CODE`,
`-sidneyOnlineHostLan [port]`, `-sidneyOnlineJoinLan IP[:port]` (tests only), `-sidneyOnlineFindLan` (join the first
same-network town heard, as a player clicks it), `-sidneyOnlineName NAME`,
`-sidneyOnlineListen 127.0.0.1` (LAN host reachable from this PC only), `-sidneyOnlineCapacity N` (town size, 2–16),
`-sidneyOnlinePool NAME` (public matchmaking among copies started with the same pool only).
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

`Tools/test_online_on_d.ps1 -Scenario basic|three|cars|cars3|sleep|sleep3|homes [-Relay | -Discover]` starts 2–3 copies of the built game on this PC (LAN mode
over 127.0.0.1, with `-Relay` through Unity Relay with a real session code, or with `-Discover` on the LAN with the
visitors finding the host's town through its announcements, `-sidneyOnlineFindLan`), each running a scripted routine (walk, jog, emotes, sit, jump, teleport, chat; `cars` / `cars3`: the shared-car routine in
`SidOnlineTestCars.cs`: passengers under "Owner only", driving with passengers, the driver getting out, a selected visitor
driving the host's car, and the permission taken back mid-drive; `sleep` / `sleep3`: `SidOnlineTestSleep.cs`: no morning while
anyone is up, getting up again, a player leaving while the others sleep, and exactly one morning for everyone; `homes`:
`SidOnlineTestHomes.cs`: every lot open while choosing, one player per lot (the host refuses a taken lot and a narrow one),
a visitor whose saved lot is taken moving its own house onto another lot for the visit while its save keeps the old one,
nobody else seeing open lots, and a neighbour's house back on a lot its player left; `npchomes`: `SidOnlineTestNpc.cs`, three
players: every free lot's NPC design on every screen, never one on a player's lot, each lot's NPC house back as its player
leaves). It then writes
`LocalToolData/Online/test/<run>/report.md`: per observer/owner latency, position error, step size, animation and
flag agreement, plus each copy's ownership/camera/duplicate checks and join/leave events.

`Tools/test_servers_on_d.ps1 [-Town 4]` (Relay only) checks public and private towns with at most `-Town` copies running
at once: a full private town of 2 refuses a probe as "full" (after a made-up code was refused as a bad code), a private
town of `-Town` players (default 4, more than the old limit) all see each other, then with that private town still open
one player chooses Play public and must open a new public town (not land in the private one) and a second player must
join it without a code. Results: `LocalToolData/Online/test/servers-<time>/summary.txt`.

**Oct 27, 2026 (one PC, real Unity Relay/Lobby): OVERALL PASS, 10 copies, every check passed.** Made-up code →
Lobby `SessionNotFound` → "No town uses the code QQ7QQ7…"; full town of 2 → Lobby "session is full" → "That town is
full…"; 4 players in one private town, each seeing the 3 others, badge `Private · code NKPJM6 · 4/8 here`; with that
private town open in the same pool the public search returned 0 towns, so Play public opened a new public town, and
the next Play public joined it (same town, no code typed). LAN `test_online_on_d.ps1 -Scenario basic`: PASS on both
copies. Not exercised yet: 5–8 players at once (this PC can't run that many copies), the host's own "private" refusal
(Lobby already hides private towns from the search, so no matchmade player reached one), and separate PCs.

**Oct 30, 2026 (no manual IP):** `test_online_on_d.ps1 -Scenario basic -Discover`: PASS on both copies; the visitor heard
the host's announcement and joined it at its network address (192.168.x.x:7787) without being given one. The interface
audit (`-sidneyInterfaceFlowAudit`, 172 checks PASS) opened Play together with a same-network town running on this PC:
the lobby showed **Join Rafael's Sidney · 1/8** at 1024×768, 1280×720 and 1920×1080, and no IP box.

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
* The protocol is now `SidneyOnline/7` (host-checked chat, proximity voice, account ids; sleeping together; public and private towns, bigger towns, the join route in the connection data; host-validated player contacts; Harbour Office join tickets, see [HARBOUR_OFFICE.md](HARBOUR_OFFICE.md); a lot per player, handed out by the host): older builds can't join a newer host (and the reverse), and Play public only finds towns on the same protocol.
* Host migration (protocol `SidneyOnline/8`): when a Relay town's host leaves, Multiplayer Services makes another player in it the host, that game restarts the network as host and everyone reconnects; players aren't told who hosts. Measured on one PC through real Relay: host leaves the town or closes the game, the town carries on in 6 s; host's game crashes, ~135 s (until Lobby notices), during which the others keep playing on their own and then reconnect. Car seats start empty again after a handover. Same-network (LAN) towns have no migration.
  and each player carries on alone; Play public again finds or opens another.
* NPCs, traffic, shops and quests are each player's own (their own save). Houses are shared (see Homes in an online
  town); their furniture still belongs to the owner's save.
* All players start as Alex unless they picked another outfit in the wardrobe. A name appears over a friend when they
  arrive or chat, but there are no permanent name tags yet.
* A late joiner can see a couple of small catch-up jumps in its first ~6 s while Netcode's clock settles.
* The player hosting a town still uploads everyone's movement and voice (about 0.5 Mbit/s with 8 players). A truly host-free town would need a dedicated server.
* Up to 8 players per town by default (`SidOnline.PrivateCapacity` / `PublicCapacity`, at most 16; `SidOnline.MaxPlayers` is the current town's size).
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
