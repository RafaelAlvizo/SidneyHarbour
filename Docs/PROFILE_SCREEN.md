# My Profile screens (UI Toolkit): implementation report

## Motion from the supplied recording

The 17-second `My profile transition.mp4` shows the title-to-passport entrance. The patterned blue page wipes down over the title, then the passport descends from above with a slight counterclockwise tilt and fades to its resting position. `SidProfileScreen` reproduces this with a 0.62-second page wipe, followed by a short pause and a 0.86-second card movement beginning at 0.9 seconds. Back and Esc reverse the motion. Edit Profile, More Options, and their dialogs use a short 0.18-second fade and vertical movement; those windows do not appear in the supplied recording, so their movement is a consistent extension rather than a measured Figma match. All motion uses unscaled time so it also runs while game time is paused.

Verified in Unity 6000.6.4f1 Play Mode with Direct3D 11: 214 audit checks passed, no failures or runtime errors. The audit writes `transition-wipe-1920x1080.png` and `transition-card-1920x1080.png` as reproducible intermediate poses alongside the three settled Profile frames.

Implements the approved My Profile frames (1920 x 1080) with Unity UI Toolkit, connected to the existing account system:

* frame 7 – the profile ("SINDNEY PASSPORT"): `Docs/profile-screen/reference/frame-profile.jpg`
* frame 5 – Edit Profile modal: `reference/frame-edit-profile.jpg`
* frame 6 – More Options modal: `reference/frame-more-options.jpg`
* the four supplied pictures (grandma, grandpa, guilloche, stamp): `reference/supplied-*.png`

It follows the login / registration / settings screens in structure (absolute-positioned 1920 x 1080 "design box", Quicksand + Fredoka,
the same button face / strip / lip build).

## What was built

| Piece | File |
|---|---|
| Layout (UXML) | `Assets/Sidney/Resources/UI/Profile/SidProfile.uxml` |
| Styles and states (USS) + theme | `Resources/UI/Profile/SidProfile.uss`, `SidProfileTheme.tss` |
| Pictures: guilloche, both portraits (not shown for now, see below), stamp (supplied, see deviations for the stamp), backdrop motif, header gradient, dashed rule, coins, plus, arrow, cross, star | `Resources/UI/Profile/*.png`, built by `Tools/build_profile_assets.py` from the reference folder |
| Controller (data, fitting, edit, more, dialogs, toast) | `Assets/Sidney/Scripts/Game/SidProfileScreen.cs` |
| Nationality (country code → "Canadian") | `Assets/Sidney/Scripts/Game/Account/SidNationality.cs` |
| Flags: one picture per country (199), shown after the nationality word | `Assets/Sidney/Resources/UI/Flags/<code>.png`, fetched by `Tools/build_flags.py` |
| Account additions (houses, nationality, two-week username rule) | `Assets/Sidney/Scripts/Game/Account/SidAccount.cs` |
| Wiring (`OpenProfile`, sign-out, leave game) | `Assets/Sidney/Scripts/Game/Account/SidAccountUI.cs` |
| Acceptance audit | `Assets/Sidney/Scripts/Game/SidProfileScreenAudit.cs` (`-sidneyProfileScreenAudit <folder>`) |
| Comparison with the frames | `Tools/compare_profile.py` |

`SidAccountUI.OpenProfile` (title chip, pause menu) builds the screen and pushes it on `SidWindows`, so Esc, Back and "close everything"
work as for every other window. The panel is 1920 x 1080 reference, scale with screen, width/height weight 0.5, sorting order 21.

## Behaviour

| Element | Does |
|---|---|
| Back | Closes the profile (window stack) |
| Edit Profile | Opens the Edit Profile modal over a 30 % black shade; nothing behind it takes the keyboard |
| More | Opens More Options |
| + (balance chip) | Says "Buying coins isn't available yet." (toast) – there is no shop to open |
| Username (modal) | 3–20 characters (nametag rules). Live check after 0.5 s: "Checking…", green "“name” is available.", or red "already taken" with a suggestion. Locked for 14 days after a change ("You can change your username again on December 17, 2026.") |
| Your Bio (modal) | Up to 80 characters (the database rule for `motto`); whitespace is tidied |
| Apply Changes | Nothing changed → closes. Otherwise username first (`SidAccount.ClaimNametag`), then bio (`SaveMotto`); while saving the form is locked and says "Saving…"; refusals appear under the field they belong to and the modal stays open; success → "Profile updated." |
| Close, X, Esc | Close the modal, discarding what was typed; Esc closes the modal before the screen |
| Sign Out | Asks "Sign Out?" first (Cancel stays signed in), then signs out |
| Email Me a Reset Link | `SidAccount.SendPasswordReset`; the result is said on the profile (green, or red for errors) |
| Change Password | Dialog: current, new, confirmed (masked); errors under the fields |
| Delete Account | Warns it can't be undone, asks for the password; a wrong password deletes nothing |
| Gold star | Shown when the email is verified (frames 5 and 6 show it, frame 7 doesn't) |

Data comes from the account system: nametag, motto (bio), `createdAt` (In Sidney Since, in both formats of the frame), `stats.friends`,
`stats.coins`, `stats.houses` (new), `stats.nationality` (new; the computer's region until the player has one). **The portrait picture is blank for every player for now** (the
frame, its peach outline and cream fill stay; the pictures will be replaced later): `SidProfileScreen.ShowPortrait = false`; setting it to
`true` brings back the outfit portrait (grandma / grandpa art by the player's look).

## States

Every button has default, hover (lighter face), pressed (face sinks 3 px onto the lip, darker), keyboard focus (blue outline) and disabled
(opacity 0.4). Inputs have default, hover, focus, error (red), available (green) and locked. The audit forces them with `is-hover` /
`is-pressed` classes (no pointer needed) and checks colours and movement; pictures are in `Docs/profile-screen/states/`.

## Visual comparison with the frames

Rendered at 1920 x 1080 and compared with the frames by `Tools/compare_profile.py` (`comparison/numbers.txt`, `*-diff.png`,
`*-sidebyside.png`). Mean per-channel difference (0–255; the JPEG frames alone keep it around 1). **These went up from 2.65 / 2.47 / 2.43
when the portrait picture was blanked** (the frames still show the avatar, in the profile and dimmed behind the two modals; the portrait region
alone is now 42.9) and the flag moved next to its word, both on request:

| Frame | Mean | Pixels differing > 24 |
|---|---|---|
| Profile | 5.23 | 4.0 % |
| Edit Profile | 4.07 | 3.5 % |
| More Options | 4.09 | 3.5 % |

Every text, icon and panel lands within 0–3 px of the frame (name 0,0; dashes 0; portrait frame 0; flag 0; buttons 0–1; facts 0–1;
modals and their buttons 0–1); the nationality word is at +0,-2 and its flag follows it instead of sitting at the frame's far-right position. What is left: the display face of the name / modal titles / balance (below), the 80-character bio, and
JPEG noise.

## Testing (Unity 6000.6.4f1, batch mode, Direct3D 11)

`SidProfileScreenAudit` – **202 checks, 0 failures** (`standalone-audit-checks.txt`): data shown (the portrait picture blank inside its frame, a flag for each of the 199 countries, nine flag shapes placed next to their word), formats, empty / zero / unknown values; position
of every element against the frame's numbers; colours sampled from the render; all states; Back / + / Edit / More; Apply (no change, bio only,
username only, both, refusal, bio failure, two-week lock, saving lock, double press); Close / X / Esc order; More Options (reset, failure,
sign-out confirm, password, delete); long values (20-letter username, 80-letter bio with no spaces, long nationality, ten-digit balance,
eight-digit friends, very long e-mail in a message); resolutions 1920x1080, 1280x720, 1366x768, 2560x1080, 1024x768, 1280x1024, 960x540,
800x600, 3840x2160 (whole design inside the screen, centred, controls on screen, balance chip clear of the card, modals inside, text in its
box); zero runtime errors. Pictures: `implementation/`, `resolutions/`.

Long values: the username shrinks to its box and ends with "…" before the gold star; the bio wraps and pushes the second dashed rule and the
facts down; the balance ends with "…" before the +; messages wrap inside a 1026 px toast.

**Not run**: the live-Firebase `SidAccountTest` (it creates real accounts); the window-stack path through `SidAccountUI.OpenProfile` with a
real signed-in session (the screen is audited stand-alone with the account calls replaced; the wiring compiles and uses the same `SidWindows`
calls as the other screens).

## Deviations, missing assets, unsupported interactions

1. **Figma not readable.** The prototype link returned HTTP 403, so button behaviour was taken from the frames and from the existing account
   flows (above). If the prototype shows something else (transitions, hover pictures), tell us which.
2. **"SINDNEY PASSPORT"** is kept exactly as drawn (it looks like a typo of "Sidney").
3. **Stamp.** The supplied art is used, but the frame shows it turned 29° anticlockwise and printed pale (41 %). The game renders in linear colour
   space, where a 41 % overlay comes out much fainter, so the rotation and the pale colour are baked into `stamp.png` (opacity 1).
   The 30 % shade of the modals has the same cause and is 54.4 % in the USS (it measures the same as the frame).
4. **Bio length.** The frame's sample is 98 characters; the database rule for `motto` allows 80, so the field stops at 80 (the profile shows
   what is stored). To allow the sample, raise the limit in `Docs/firebase/database.rules.json` and `SidAccount.MottoMax`.
5. **Display font.** The name, "Edit Profile / More Options" and the balance are drawn in a rounder face than anything in the project; Fredoka
   (Bold / SemiBold) is the closest we have – same widths to within 1–5 px, different letter shapes (the "1" in 67,231, the "i" dots). Supply the
   font to match exactly.
6. **Nationality and flags.** There is no nationality in the account yet: the computer's region is stored in `stats.nationality`. Every country
   of the Country list has its flag (`Resources/UI/Flags/<code>.png`, 160 px wide, from flagcdn.com's free set, built on the MIT-licensed
   "flag-icons"; the supplied frame's Canada flag was a 64 x 41 cut-out and is no longer used). The flag is fitted into a 42 x 28 box keeping its
   own shape (3:2, 2:1 and square flags all read at the text's size), 12 px after the word with a thin outline so white flags stay visible;
   the frame had it fixed at the far right. A code outside the list shows the word with no flag. To change the size, edit `FlagBoxWidth` /
   `FlagBoxHeight` in `SidProfileScreen.cs` (and `.pp-flag` in the USS).
7. **Total Houses** is `stats.houses` (number of houses owned), synced with the other stats.
8. **Undesigned parts** built in the approved modal style: Sign Out confirmation, Change Password, Delete Account dialogs, the toast under the
   card, the error / available / locked field states, the "Saving…" state.
9. **Derived pictures.** Cut from the frames because no separate files were supplied: backdrop motif, header gradient, dashed rule,
   coins icon, plus, arrow, cross, star.
10. **Username rule.** "Once every two weeks" is enforced from the server's own `nametags/<name>/at` time; the first username (taken when the
    account is made) doesn't count.
11. The phone's Profile tab still shows the previous (uGUI) profile panel; only the window version was redesigned.
12. Opening the Edit Profile modal focuses neither field (the frame shows both at rest); Tab or a click starts typing. After closing a
    modal the keyboard focus returns to the button that opened it, which shows the blue focus outline.

## Files

Modified: `Assets/Sidney/Scripts/Game/Account/SidAccount.cs`, `SidAccountTest.cs`, `SidAccountUI.cs`, `Docs/ACCOUNTS.md`.

Changed afterwards (blank portrait, flags for every nationality): `SidProfileScreen.cs`, `SidProfileScreenAudit.cs`, `Resources/UI/Profile/SidProfile.uxml` and `.uss`,
`Tools/build_profile_assets.py`; new `Assets/Sidney/Resources/UI/Flags/` (199 pictures + `.meta`), `Tools/build_flags.py`, `Docs/profile-screen/flags/`;
deleted `Resources/UI/Profile/flag-ca.png` (+ `.meta`); `Docs/profile-screen/` pictures, comparison and audit checks regenerated.

New: `Assets/Sidney/Resources/UI/Profile/` (+ `Profile.meta`: `SidProfile.uxml`, `.uss`, `SidProfileTheme.tss`, 13 pictures), `Assets/Sidney/Scripts/Game/SidProfileScreen.cs`,
`SidProfileScreenAudit.cs`, `Account/SidNationality.cs`, `Tools/build_profile_assets.py`, `Tools/compare_profile.py`, `Docs/PROFILE_SCREEN.md`,
`Docs/profile-screen/` (reference, implementation, states, resolutions, comparison, audit checks),
`Reports/Sidney/TexturedHero/unity-profile-audit.log` (and the `.meta` files Unity made for the new assets).
