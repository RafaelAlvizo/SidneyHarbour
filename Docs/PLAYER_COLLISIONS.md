# Multiplayer player contacts

Player bodies now block walking, running, swimming and jumping. The collision shape
uses the existing local CharacterController radius, height and centre; changing an
outfit keeps that same validated boundary. Hidden vehicle/taxi occupants do not leave
walking blockers. Character models remain animation-only, with a separate contact
capsule so animated limbs cannot introduce pushing forces.

`SidPlayerContacts` sweeps vertical capsules continuously, rather than checking only
the endpoint. Horizontal input can slide along a contact without being redirected
upwards. The existing CharacterController continues to handle terrain, buildings,
stairs, gravity and normal movement. No global physics layers or scene geometry were
changed. Player support is kept separate from furniture recovery.

## Authority and prediction

NGO uses protocol **SidneyOnline/5**. The owner predicts movement with its existing
controller and sends sequenced displacement. The host checks that displacement
against the other accepted player bodies before publishing the player's
server-authoritative NetworkTransform. Acknowledgements replay only unacknowledged
displacement. Short peer-motion prediction anticipates approaching players instead
of colliding with an old interpolation position. The rendered and accepted boundaries
remain in the contact sweep alongside that prediction. Prediction cannot cross the
local player's acknowledged body. Host validation separates steering from vertical
movement and retains the controller's world-tested height, so a blocked jump does not
accumulate an incorrect descent below the floor. Ordinary reconciliations are bounded;
explicit door/spawn/vehicle-exit warps use a free destination instead.

`SidPlayerContactPresentation` constrains displayed remote bodies after interpolation.
This prevents independently smoothed paths cutting through each other on a third
client. It leaves the local controller, accepted network positions and atlas data
unchanged, and keeps nameplates aligned with the displayed bodies. Local and seated
bodies retain their position; moving displays yield in stable order without forces.

The player prefab retains its references and GUIDs. Only its NetworkTransform authority
setting changes; the prefab generator also writes that setting for future installations.
Names, poses, outfits, voice, cars and house security retain their existing systems.

Classic UDP co-op uses the same capsule solver. Its host validates incoming player
movement and echoes accepted positions. Cumulative displacement survives dropped
packets and keeps corrections out of future input. Sequence numbers reject older
states. The handshake requires **SidneyContacts/1**; incompatible clients are refused.
Warp generations travel with every state so losing a door/spawn datagram cannot
turn subsequent packets into a large walking correction.
All players must update together.

## Verification

Build an isolated test player with
`SidneyHarbor.EditorTools.SidneyPlayerCollisionChecks.Build`. This runs continuous-sweep
geometry checks and builds under `LocalToolData/PlayerCollision/Player`.

From the repo root:

```powershell
powershell -File Tools/test_player_collisions.ps1
powershell -File Tools/test_player_collisions.ps1 -DelayMs 100
powershell -File Tools/test_player_collisions.ps1 -Classic
powershell -File Tools/test_player_collisions.ps1 -Classic -DelayMs 100
```

The delay test uses `collision_latency_proxy.py`, a standard-library Python UDP proxy
bound only to loopback. It delays packets in both directions and adds jitter. The
host renders screenshots; visitors run without graphics to avoid overloading this PC
with three simultaneous scene renders (`-RenderAll` enables those renders). Three
copies use isolated saves; the third leaves, and a new process rejoins. Cases cover
stationary blocking, both movement directions, head-on running, three-player crowds,
jumping, overlapping spawns, bounded corrections, acknowledgement convergence and
collider cleanup. Reports and screenshots stay in `LocalToolData` until reviewed.
