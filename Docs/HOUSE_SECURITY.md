# House security

Stand near the **inside** of your own front door. **E** exits as before; **F** opens
**House security**. The prompts are stacked so they fit smaller windows. Visitors see
the exit prompt only. This panel is separate from the general Settings menu.

Privacy choices:

* **Public (everyone):** any connected player can enter.
* **Friends only:** account friends, checked by the host using the account service.
* **Selected players:** the owner's saved welcome list. Players in the server and account
  friends appear in the picker; selected players remain listed when offline.
* **Private (owner only):** only the owner can enter.

Decorating, chores (washing dishes), closet access, and other household interactions
are independent switches. All visitor switches start off; the owner always retains
all permissions. Existing saves start with Public access. Settings and the welcome
list are additive fields on `SidHouse`, saved through `SidSave` in the owner's adventure.
Player/account IDs grant access; changing a display name does not change a grant.

## Multiplayer

`SidNetPlayerHouse` implements the NGO host authority. Requests use the sender's owned
network object; callers cannot nominate someone else as owner. The host checks ownership,
privacy, friendship, the selected list, interior membership and position. Changes to
security also require the owner to be at the interior door. The client UI is feedback,
not authorization. Old NGO clients are rejected by protocol `SidneyOnline/4`.

For account players, the host verifies the Firebase ID token through the existing
account lookup endpoint and reads the owner's actual account friendships. It does not
trust a client-written account ID or an asserted friends list. Sign-in tokens are used
only for those requests: they are not saved, logged or replicated to other players.
Automated/offline LAN players use a separate `local:` identity namespace and cannot
impersonate an `account:` identity or assert account friendships.

Accepted snapshots are delivered to everyone and replayed to late joiners. Each owner
has a separate interior slot in every copy of the town. The host gives each lot to
one player (see "Homes in an online town" in ONLINE.md), so an address has one home;
a saved house whose lot is taken stands on the lot its owner chooses for the visit,
and the save keeps its own lot. Temporary room/exterior copies never change scene
assets. Leaving online play restores the local room and removes guest copies.

The host records permitted entries and corrects entry into unauthorized interiors.
Changing privacy to deny an existing visitor, moving a home, or its owner disconnecting
returns the visitor to the street. Permission changes also close a visitor activity
that is no longer allowed. Door exits never require a visitor permission.

Online decorating uses a revision-checked transaction. A local draft is not broadcast;
on completion the host rechecks permission and validates furniture/paint with the
existing placement rules, then publishes the accepted result. A stale/revoked edit
restores the canonical house and undoes only the draft's furniture/bag transfers,
retaining other purchases. Security fields cannot be changed through a furniture edit.
Autosaves keep the canonical owner house and the corresponding bag until approval.

Classic UDP co-op continues to have independent local houses, as before; shared house
visits use the current NGO online/LAN system. Inventories, quests, NPCs and traffic
remain local. No existing scene or prefab needs to be rebuilt to install this feature.

## Verification

`SidneyHarbor.EditorTools.SidneyHouseSecurityChecks.Build` checks the privacy/permission
matrix, JSON persistence and legacy defaults and builds an isolated player under
`LocalToolData/HouseSecurity/Player`.

The opt-in player audit requires `-sidneyHouseAudit ROLE`, `-sidneyHouseAuditOut DIR`
and **`-sidneySaveDir DIR`**. Roles are `host`, `visitor`, `outsider`, `rejoin`, `restart`.
From the repository root, `powershell -File Tools/test_house_security.ps1` runs all
five roles against that isolated player build and keeps reports under `LocalToolData`.
The audit covers three owners choosing lots (the visitors start from a copy of the owner's save, so all three saved the same lot), privacy decisions and all four
permissions, privacy revocation, approved/rejected decorating requests, a remembered
visitor reconnecting, an owner restarting, owner departure, and the door panel at
1024x768, 1280x720 and 1920x1080. Test saves are independent of normal player data.
Authenticated Firebase friendships are not created by this audit; its anonymous LAN
players must be denied Friends only. Positive friendship decisions are covered by the
permission matrix; live account-service testing requires existing signed-in accounts.
