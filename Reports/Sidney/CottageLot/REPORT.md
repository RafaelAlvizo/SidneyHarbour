# Starter cottage retired

A new life used to start with the cottage on Bevan Avenue already yours. After you chose a lot you had two homes. The starter cottage is now gone. Its corner lot is plot **P8, "12 Bevan Avenue"**, a vacant lot like the others. The house you build is your only home.

## What changed

**Scene** (`SidneyCottageLot.Apply`, then `SidneyTownOverhaul.Navigation`)

- Removed:
  - the cottage chunk `Sidney_Home`;
  - its 15 wall, floor, porch and step colliders;
  - the `Cottage polish` dressing (porch furniture, lanterns, pendants, pictures and front-garden pieces);
  - the cottage door marker and its `home` store;
  - the cottage mailbox prompt;
  - the three flower borders along its front.
- Added P8 through the new `SidneyHousing.AddVacantPlot`. It uses the same checks, garden gate and interior as `Install`, and the interior reuses the template meshes that are already installed. No other plot is rebuilt.
- P8 has no extra white fence. The town's picket fence along the pavement already encloses the corner, the same as the other converted lots. `"fence": false` in `sidney_plots.json` tells both `Install` and `AddVacantPlot` to skip it.
- Removed floating roof remnants (`SidneyHousing.ClearFloatingRemnants`). The merged `Buildings_` chunks still held the eave trim and flat roof skins of the original houses that the Storybook and cozy models now cover. While a new life hides a lot's house, these hung in the air over the lawn as long beams; Bevan Avenue · 148 was the reported case. The pass removes 1,488 triangles from 14 chunk meshes. Only triangles that lie wholly in the air, inside a lot, and within 0.75 m of that lot's own house are removed. With the houses standing, the town looks the same (`lots/*-house.png`).
- The authored mailbox post on the lot becomes the mailbox of any house built there.
- The navigation mesh was rebaked.
- The garden beds and the picnic table behind the lot stay. They are now the community garden.

**Runtime**

- `SidWorld.HasCottage` is false when the cottage chunk is absent. When it is false:
  - no cottage home or furniture is registered;
  - `InHome` returns false;
  - there is no cottage rain shelter and no cottage map pin.
- A new life spawns on the Bevan Avenue pavement facing the lot. "Unstuck", quitting and passing out before you have a house also return you there.
- The first goal is "A place to call home" whenever you have no house. This applies to co-op lives too.
- Old saves: furniture added to the cottage beyond its starter set goes to the bag, the cottage list is cleared, and a toast explains the change.
- Text no longer mentions the cottage: the welcome letter, the claim card, shops, the taxi stop (now "Bevan Avenue"), the pause menu and both READMEs.

## Checks

| Check | Result |
| --- | --- |
| New `-sidneyCottageLotAudit` (`audit/checks.txt`) | PASS, 28 checks, 0 errors |
| Neighbourhood housing tour (`regression-housing-checks.txt`) | PASS |
| Update 2.0 regression (`regression-update2-checks.txt`, cottage section skipped) | PASS |
| Mailbox creation (`regression-mailbox-checks.txt`) | PASS, 73 posts matched; the lot's post now belongs to P8 |
| Floating geometry over lots with their houses hidden (`SidneyCottageLot.Inspect`) | 1 fragment left, 3 cm, on one lot (was 96 clusters) |
| Windows player build | Succeeded, 0 errors |

The new audit covers:

- a new life: no home and no furniture, P8 available, clear lawn and the right first goal;
- building on P8 through the claim window: exactly one home, all furniture inside it, the post reused as its mailbox, the door, the bed, and save/reload;
- a second life on P7: P8 gets a neighbour;
- migration of an old save.

Screenshots:

- `shots/cottage-*.png` show the cottage lot before the change.
- `lots/before-*` and `lots/after-*` show lots as a new life sees them, before and after the fence and remnant fixes. `R_-14820_-9548` is Bevan Avenue · 148. `-house` views show the same lots with their houses standing.
- `audit/01-03` show the vacant lot, your house on it, and a neighbour's house on it.
