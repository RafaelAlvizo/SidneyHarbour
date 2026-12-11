# Social features: chat, proximity voice, friends

Branch `social-features-v1`. Built on the existing online play (Netcode for GameObjects, `Docs/ONLINE.md`) and player
accounts (Firebase, `Docs/ACCOUNTS.md`). Each feature is its own module in `Assets/Sidney/Scripts/Game/Social/`; the
network half lives in `Online/SidNetPlayerSocial.cs`, a `partial` of the existing `SidNetPlayer`, so the player prefab
does not change.

## For players

| Key | What it does |
| --- | --- |
| **T** | Chat box: the whole conversation, click a name for options, Enter sends, Esc closes |
| **V** (hold) | Push-to-talk: players near you hear you |
| **N** | Mute / unmute your microphone |
| **P** | People & friends: players in town, friends, requests, find players, blocked |
| **Y** | Answer a friend's town invitation |

* **Chat.** Everyone in the session sees every line, with the sender's nametag. New lines appear at the bottom left
  and fade after a while. Arrivals, departures and the session ending are noted in the chat.
* **Voice.** Only players within the voice range hear you (24 m by default; the host sets it, from 8 to 48 m). Voices
  are full volume up close, fade with distance, and stop at the range. They come from the speaker's position (stereo
  panning follows your camera). Several people can talk at once. Push-to-talk is the default; open mic sends whenever
  the microphone hears you above the sensitivity line (use headphones with open mic).
* **Indicators.** A green pulsing dot and rim on a player's nameplate while they talk, a grey dot when they talk
  but you muted them, a coral dot when their microphone is muted. Bottom left: your own state (Hold V to talk / Talking /
  Open mic with a level bar / Mic muted / No microphone) and who is talking now.
* **Voice chat settings** (Settings, or the pause menu → Settings): voice chat on/off, push-to-talk or open mic, mute,
  which microphone, microphone volume, open-mic sensitivity with a live meter and the line where it opens, other players'
  volume, the voice range for towns you host, and "Hear myself" to test.
* **Per player** (click their name, or People → More...): their voice volume (0–200%), mute their voice, mute their
  chat, block, add friend. Mutes and volumes are kept on this computer.
* **Block.** You don't hear them, their chat is hidden, they can't send you friend requests, and a friendship ends.
  With an account, blocks are saved to the account (they follow you to other computers).
* **Friends** (needs an account): find players by the start of their nametag, send a request, accept / decline / cancel,
  remove, block / unblock. Friends show online (green) or offline with "seen ... ago", and where they are
  ("Hosting an online town", "Visiting Mia's town", "Playing in their own town"). When a friend hosts a Relay session
  with room, a **Join** button takes you straight in. You get a toast for new requests, accepted requests and friends
  coming online. Account friends also count for the car's "Friends only" setting.
* **Town invitations** (needs an account and an online town): invite friends to the town you're in and they join
  with one click: no code, no address. See [Town invitations](#town-invitations) below.

## Town invitations

**Sending.** In an online (Relay) town, press **Tab → Invite friends**, or **P → Friends → Invite friends... / Invite**.
The Invite friends window lists your friends: online ones can be chosen, the ones already here say so, and the ones
you've invited show how long the invitation has left, with **Take back**. It shows how much room the town has and never
lets you choose more friends than that: the town's size, less who's here, less invitations still waiting for an answer.
Same-network (LAN) towns have no invitations: friends on your Wi-Fi already see them under Play.

**Receiving.** A banner shows the newest invitation: the friend's name, "invited you to their town", the kind of town
and how full it was, and how long it lasts. On the title screen it sits bottom right with **Join town**, **Decline** and
**Later**. In town it sits under the minimap and says **Y – Answer the invitation** (the mouse is steering the camera);
**Y** opens the invitation window with the same three choices. Invitations are also listed in **P → Requests** and at the
top of the **Play** window. A chime and a chat line announce a new one. Later only hides the banner.

**Accepting** checks, in this order, and connects only when every check passes (`SidInvites.Check`):

| Check | Message when it fails |
| --- | --- |
| The sender is still your friend and not blocked | "That invitation isn't from one of your friends any more." |
| The invitation is still on the server and is the same one (not taken back, not replaced by a newer one) | "Mia took that invitation back, or sent you a newer one." |
| You aren't already in that town | "You're already in Mia's town." |
| It is under 10 minutes old (server time, stamped by the server) | "That invitation from Mia has expired. Ask them to invite you again." |
| The sender is online (presence under 2½ minutes old) | "Mia has gone offline, so their invitation can't be used…" |
| The sender is still in that town | "Mia has left that town, so their invitation has ended." |
| The town has room | "Mia's town is full (8 of 8 players). Try again when someone leaves." |

Then the game joins the town with the code the invitation carries (`SidOnline.JoinInvite`, connection route `invite`)
and you arrive beside the friend who invited you. If you're in another online town you're asked first, then you leave
it. The host's approval and Lobby still enforce the town's size, so a town that fills up between the check and the
knock says it is full, and a town that closed meanwhile says "Mia's town has closed." Messages appear in the Play
window's status line on the title screen and as toasts in town. Once you're in, the invitation is answered
("accepted"); a full town keeps it, so you can try again while it lasts. **Decline** removes it and tells the sender.

**The sender** gets a toast when a friend accepts or declines. Leaving the town (or the town closing) takes all your
waiting invitations to it back; expired ones are cleared away. Who hosts the town is still never shown.

## How it works

| Piece | What it does |
| --- | --- |
| `Online/SidNetPlayerSocial.cs` | Network half (same `NetworkObject` as the player). Owner-written `NetworkVariable`s: account id, voice flags (on / mic muted / open mic), and on the host the voice range. Chat: `ChatUpRpc` to the host, which checks the sender, cleans the text, rate-limits (5 lines at once, then 1 every 2 s), and sends `ChatDownRpc` to everyone, or `ChatRefusedRpc` to the sender. Voice: `VoiceUpRpc` (unreliable) to the host, which forwards each packet with `VoiceDownRpc` (unreliable) **only to players within range + 2.5 m** of the speaker, with a 16 KB/s flood guard per player. |
| `Social/SidChat.cs` | The chat log (150 lines), cleaning (no control or zero-width characters, single spaces, 200 characters), notes. |
| `Social/SidChatView.cs` | The fading feed and the T chat box. Message text is never parsed as rich text. |
| `Social/SidVoice.cs` | Microphone capture (Unity `Microphone`, 16 kHz, 20 ms frames, resampled if the device can't do 16 kHz), push-to-talk / open-mic gate (sensitivity -28 to -62 dBFS, 450 ms hangover, one frame of pre-roll so the first syllable isn't clipped, an echo guard that raises the gate while a loud remote voice is playing), packets of 40 ms, devices (refreshed every 2 s, falls back to the default when the chosen one is unplugged, restarts after a dropped device), and permission / "Windows is blocking the microphone" detection. The microphone only runs during a session with voice on, or while the voice settings window is open. |
| `Social/SidVoiceCodec.cs` | IMA ADPCM, 16 kHz mono, 4 bits/sample: 64 kbit/s while talking, nothing otherwise. Every packet carries the encoder state, so a lost packet only costs its 40 ms. Pure C#, no native plugin. |
| `Social/SidVoiceSpeaker.cs` | One per remote voice, at the player's head: a 60 ms jitter buffer (catches up past 300 ms), resampling to the output rate on the audio thread, Unity 3D panning, and our own distance falloff measured from your player (not the camera): full within 2.5 m, roughly inverse-distance beyond, smoothly to zero at the range. |
| `Social/SidVoiceHud.cs` · `SidVoiceSettings.cs` · `SidVoiceSettingsView.cs` | The bottom-left voice line, and the Voice chat window with its live meter. |
| `Social/SidSocial.cs` | Mutes, per-player volume and blocks (keyed by account id, or player id without an account), and the player card. |
| `Social/SidFriendsClient.cs` | One account's friends on the server (REST via `SidFirebase`): load, presence, search, request / accept / decline / cancel / remove / block / unblock. Every change that touches two players is one atomic multi-path write. |
| `Social/SidFriends.cs` | The signed-in account's friends: refresh every 30 s (10 s while the People window is open), presence heartbeat every 60 s and on changes (where you are, the session code when friends can join), notifications, a best-effort "offline" write when the game closes. A friend counts as online while their presence is under 2.5 minutes old, so a crash or dropped connection drops off by itself. |
| `Social/SidPeople.cs` · `SidPeopleView.cs` | The People & friends window. |
| `Social/SidInvites.cs` | Town invitations: send (never more than the town has room for), check and accept (the table above), decline, take back, a poll every 8 s while signed in (invitations to you, plus answers to yours), taking a town's invitations back when you leave it, and clearing expired ones. `TownKey` (12 hex digits of a SHA-256 of the town's code) goes in presence, so a friend's game can tell which town you're in without the code itself. |
| `Social/SidInviteView.cs` | The invitation banner, the invitation window (Y), the Play window's invitation row, and the Invite friends window. |
| `Social/SidSocialTest.cs` · `Tools/test_social_on_d.ps1` | Three-copy chat and voice test (below). |
| `Social/SidFriendsTest.cs` · `Tools/test_friends_on_d.ps1` | Friends test against the real Firebase project (below). |

Hooks in shared files: `SidData` (voice settings, `socialMutes`), `SidNetPlayer` (spawn / despawn / publish calls,
nameplate voice mark), `SidOnline` (protocol `SidneyOnline/3`, chat routed to `SidChat`, session notes,
`JoinByCode`, `Dropped` / `ServicesId` and the rejoin retry), `SidPlayerIdentity` + `SidPlayerNames` (voice mark on nameplates), `SidGame` (P key), `SidControls`,
`SidMenu` (pause menu People button, Voice chat settings button), `SidPhone` (Players & friends card),
`SidAccount` (`Token` for other systems' requests, friends cleanup when an account is deleted), `SidAccountUI`
(Friends button on the profile), `SidFirebase` (query parameters), `SidNetPlayerCar` (account friends count for
"Friends only").

### Why voice runs over Netcode (not Vivox)

Unity Vivox would add echo cancellation, noise suppression and Opus, but it needs the Vivox service set up on the Unity
Cloud dashboard and its credentials pulled through a signed-in editor, adds a ~650 MB package, and only works with
internet access. Voice over the existing session works the same over Relay and on a LAN, needs no new service or
sign-in, and the host enforces the range: a player out of range never receives the packets. The price: no acoustic echo
cancellation (push-to-talk is the default; open mic has a simple echo guard and asks for headphones) and ADPCM rather
than Opus (fine for speech at 64 kbit/s; with three players the host sends at most ~130 kbit/s of voice). The voice
modules are separate, so a Vivox back end could replace capture, transport and playback later without touching chat,
mutes or the UI.

### Network cost

Chat: a few bytes per line, reliable. Voice: one ~330-byte unreliable packet every 40 ms per talking player, only to
listeners in range; silence sends nothing. Speaking indicators need no extra traffic (a voice arriving is the
indicator); mic-muted and voice-on are a byte in a `NetworkVariable`. Friends and presence never touch the game
session; they are small REST requests to Firebase (one read per 30 s plus one per friend, one write per minute).

### Disconnects and reconnects

* A player whose game drops is removed by the host within ~10 s (`DisconnectTimeoutMS`); the chat notes it. In a Relay
  session the host also takes them off the session's member list right then (each player publishes their Unity Services
  id for this), because the session otherwise keeps them listed and refuses their comeback as "already a member". If
  they knock again before the host has noticed, joining waits and retries for up to 30 s. When they rejoin they are the
  same player to everyone's mutes and blocks (keyed by account id / player id).
* A voice that stops arriving fades out; the jitter buffer restarts with the next sentence.
* An unplugged microphone: the game notices, switches to the default (or to listen-only), and picks a new one up within
  two seconds.
* Friends: errors are retried on the next poll; offline accounts show "Offline" and recover with the account's own
  reconnect. Presence goes stale on its own after 2.5 minutes.

## Firebase data (rules: `Docs/firebase/database.rules.json`)

Everything under `sidneyHarbor/`:

* `social/<uid>/friends/<other>` = `{ name, at }`: readable only by `<uid>`. You can add or remove entries in your own
  list; the other player can remove themselves, or add themselves only while you have an open request to them (that is
  how accepting writes both sides).
* `social/<uid>/inbox/<from>` = `{ name, at }`: requests to `<uid>`. Only `<from>` can create one, and not while
  `<uid>` blocks them or they are already friends; `<uid>` (accept / decline) or `<from>` (cancel) can delete it.
* `social/<uid>/sent/<to>`: the sender's copy, so their pending requests show on any computer.
* `social/<uid>/blocked/<other>`: only `<uid>` writes it.
* `social/<uid>/invites/<from>` = `{ name, code, access, players, capacity, id, at }`: a town invitation to `<uid>`.
  Only `<from>` can write one, only while the two are friends on both sides and `<uid>` doesn't block them, and `at`
  must be the server's own time (an invitation can't be backdated to last longer). `<uid>` (answer, drop) or `<from>`
  (take back) can delete it. `id` changes with every invitation, so a replaced one can't be used.
* `social/<uid>/invited/<to>` = `{ name, code, id, at, answer? }`: the sender's copy. Only `<uid>` writes it; `<to>`
  may delete it, or set `answer` (`accepted` / `declined`) while it exists.
* `presence/<uid>` = `{ name, online, at, where, code, town, players, capacity }`: written by `<uid>`, readable by `<uid>`
  and their friends only. `town` is `SidInvites.TownKey` of the town's code ("" outside an online town), with how many
  are in it and its size; `code` is still only there while friends can join.
* `nametags`: signed-in players may now list nametags by prefix (`orderBy="$key"`, at most 20 at a time) for
  "Find players". Nametags were already public one at a time; the list can now be read page by page by a signed-in
  player. No emails are stored anywhere in the database.

**The invitation rules must be published to the game's Realtime Database.** Merge `social/$uid/invites`, `social/$uid/invited` and the `town`, `players` and `capacity` fields under `presence/$uid` from `Docs/firebase/database.rules.json` into the deployed rules under `sidneyHarbor`. Keep the deployment copy in `SidneyAdmin/database.rules.json` in sync.
With the older friends rules, accounts can still add friends and share basic presence. The database rejects direct invitations until the invitation rules are published.

## Testing

```
powershell -File Tools/test_social_on_d.ps1            # LAN over 127.0.0.1
powershell -File Tools/test_social_on_d.ps1 -Relay     # through Unity Relay with a session code
powershell -File Tools/test_friends_on_d.ps1           # needs the published rules
```

Both need a fresh player build (`Tools/build_update2_on_d.ps1 -Steps player`). The social test starts host, visitor
and third with a generated test voice (`-sidneyVoiceTone`) instead of the microphone and runs: chat both ways, the
rate limit, a chat mute, voice near (heard and loud), at ~8 m (quieter), far (the host never forwards it), two
talkers at once, a voice mute (still shown as talking, silent), a muted microphone (nothing sent), a block (no chat, no
voice, no nameplate mark), the third game killed and restarted (noted, rejoins as the same player, the mute still
applies, voice heard again), and a graceful leave. Results: `LocalToolData/Social/test/<time>/report.md`, per-copy
checks and logs, and the host's screenshots (chat box, talking indicators, People window, player card, voice settings).
The friends test makes three throwaway accounts and covers search, requests both ways, accept, decline, cancel,
presence (and that non-friends can't read it), remove, block (requests refused), the rules refusing writes into other
people's lists, unblock, and loading the same lists fresh; then deletes the accounts. It also covers town invitations: first every verdict of `SidInvites.Check` without the
server, then between the real accounts: a invites b (b sees a's nametag, the town and the server's time); b declines
(a sees it); a newer invitation replaces an older one; a takes one back; a's town fills up, a leaves it, a goes offline
(each stops the invitation); b accepts (a sees it); b is invited to two towns at once by a and c, and each invitation
checks out only against its own sender's town; and the rules refuse an invitation between non-friends, one in someone
else's name, a backdated one, an answer from a third player, and reading someone else's invitations.

`SidneyHarbor.exe -sidneyInviteAudit <dir>` (write into `LocalToolData/`) saves screenshots of the invitation banner
and the invitation window on the title screen, with a sample invitation (nothing is sent), then quits.

`Tools/test_social_on_d.ps1 -Mic` checks this computer's real microphone through the Voice chat window on the title
screen (listed, records, switching device, let go when the window closes); nothing is sent or saved.

Run `Tools/test_servers_on_d.ps1 -Town 2 -Lobby` to start players through the Play Together screen (Open Your Town ▸ Start Playing, Visit on a listed town; a private town joined by its code underneath) and check that the Tab panel shows no code but offers Invite friends.
Run `Tools/test_servers_on_d.ps1 -Invites -FirebaseConfig <emulator-config.json>` to send a direct invitation between two temporary friends and accept it while the guest is already browsing. This uses Unity Relay and the Firebase Auth and Realtime Database emulators configured in [Harbour Office](HARBOUR_OFFICE.md#development-against-the-emulators). Load `Docs/firebase/database.rules.json` into the database emulator before running it.

### Results (Oct 26, 2026, one PC)

| Test | Result |
| --- | --- |
| Social test, LAN (host + visitor + third, third killed and restarted) | 40/40 PASS |
| Social test, Relay (real session code) | 40/40 PASS. The first Relay run found a real bug: a player whose game dropped couldn't rejoin ("already a member of the session"). Fixed (see Disconnects above); the restarted copy now gets straight back in. |
| Voice levels measured | 3 m: gain 0.80 · 8 m: 0.39 · 42 m: ~125 packets sent, 0 forwarded, nothing heard · two talkers at once: both heard |
| Dropped player noticed by the host | 12 s |
| Real microphone (USB Audio CODEC) | 6/6 PASS: room noise -78 to -59 dBFS, under the default open-mic line (-45 dB) |
| Online regression: `test_online_on_d.ps1` basic, cars | PASS (the old test's result file could be overwritten with "incomplete" while quitting; fixed in `SidOnlineTest`) |
| Friends test (real Firebase, rules published Oct 26) | 31/31 PASS |

Not covered automatically: talking through real microphones and speakers end to end (the session tests use the
generated voice), and play between separate computers.
