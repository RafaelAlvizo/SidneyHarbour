# SH-23: Trees update

- **Ticket ID:** `t_c40adf76c6f743f1ad24`
- **Board:** Sidney Harbour (`b_8eb0952cf54f4bfa95e1`)
- **Column (when briefed):** To Do
- **Assignee:** Rafael Alvizo (`67AOGcxq1RbIeX7Ec6CEmeNB6TE2`)
- **Priority:** medium
- **Type:** update
- **Estimate:** 2
- **Team:** engineering
- **Model:** Astra 6.2 Muy alto

## Description

Trees should be taller and more variety like in actual Sidney BC. Residential areas should feel more cozy and filled with a certain types of trees.

## Links

None.

## Images

None attached to this ticket.


## Review feedback from Rafael (round 2, 2026-12-07)
The first pass (taller trees, varied species) looks good, but it needs more work. Build on the existing changes on this branch:
- Add MORE trees overall; streets and residential areas should feel fuller and cozier.
- On some streets, use large-leaf trees whose canopies curve/arch over toward the street (like tree-lined avenues in Sidney, BC), forming a partial canopy over the road.
- Add falling leaves drifting onto those streets (e.g. a lightweight particle effect and/or leaf decals on the road and sidewalks), keeping performance reasonable.
- Overall make it look more like real Sidney, BC.
- Make sure the effect works at runtime / in player builds, not only in the Unity Editor (the previous script lives in an Editor folder, which is excluded from builds; move or restructure as needed).
