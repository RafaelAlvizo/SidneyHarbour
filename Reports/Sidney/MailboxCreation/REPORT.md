# Mailbox creation

House creation now searches the property's full lawn and sidewalk frontage for its existing town mailbox. The measured sidewalk posts can stand up to 4.1 metres beyond the validated lawn; the former 3-metre search around the fallback spawn point missed many of them. Ownership stays constrained to the property's width, ground height and nearest frontage, with deterministic ties between adjacent plots.

The existing mailbox model stays in place. Its interaction uses the established mail window and quest target, and its prompt is cleaned up with the runtime house. A new mailbox is instantiated only when this search finds no existing post. Saved games use the same selection when restoring the house.

Validation:

- Windows build succeeded with zero errors.
- All 141 plots were checked; 72 reuse distinct authored posts and 69 require a new mailbox.
- Four fresh adventures exercised a distant sidewalk post, a nearby post, a plot without a post, and a repeated fresh adventure on the first property.
- Each case used the house confirmation window, including preview cancellation, and checked the mailbox count, welcome-letter interaction, quest target and house configuration both before and after save/reload.
- Runtime result: `PASS failures=0 errors=0`; see `checks.txt`.
- Deployment and original save/settings hash verification are recorded in `deployment.txt`.

The previously removed duplicate at Bevan Avenue 130 remains removed. That property creates its functional garden mailbox because it no longer has an authored post to reuse.
