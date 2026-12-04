# Login screen (UI Toolkit) — implementation report

Implements the approved design "New" (1920 x 1080) with Unity UI Toolkit, connected to the existing account system.

## What was built

| Piece | File |
|---|---|
| Layout (UXML) | `Assets/Sidney/Resources/UI/Login/SidLogin.uxml` |
| Styles, states (USS) | `Assets/Sidney/Resources/UI/Login/SidLogin.uss` |
| Panel theme (needed by UI Toolkit) | `Assets/Sidney/Resources/UI/Login/SidLoginTheme.tss` |
| Controller (validation, sign-in, states) | `Assets/Sidney/Scripts/Game/SidLoginScreen.cs` |
| Assets | `Resources/UI/Login/avatar-grandma.png`, `avatar-grandpa.png`, `icon-back.png`, `icon-eye.png`, `icon-eye-off.png`; the harbour picture is the title's `Resources/UI/Title/background.png` (the supplied "T1" image is byte-identical) |
| Fonts | `Resources/Fonts/Quicksand-Medium.ttf`, `Quicksand-Bold.ttf` (+ `Quicksand-OFL.txt`) |
| Wiring | `SidMenu.cs` (builds it), `SidAccountUI.cs` (Sign Up / Forgot hand-offs) |
| Audit and comparison tool | `SidLoginScreenAudit.cs`, `Tools/compare_login.ps1` |

The screen is a UI Toolkit panel (1920 x 1080 reference, scale with screen, width/height weighted 0.5 like the title). `SidMenu.BuildMain`
creates it as a child of the "Main menu" object, over the title, whenever the signed-out sign-in form is wanted
(`SidLoginScreen.Wanted`), so it is shown, hidden and destroyed with the title exactly as the old sign-in card was. The panel sorts above
the title (1) and below the uGUI canvas (10), so toasts, windows and dialogs still draw over it.

### Behaviour

| Element | Does |
|---|---|
| Email field | Accepts input; Enter logs in; Tab / Shift+Tab walk the form: email, password, eye, forgot, Log In, Sign Up, Back |
| Password field | Masked with `•`; the eye reveals / hides it (icon switches to eye-off) |
| Log In | `SidAccount.SignIn(email, password, SidAccount.Remember, …)`. While waiting: "Logging in…", form locked. Success: the account system raises `Changed` and the title is rebuilt (signed in). Failure: message under the button, fields outlined red for wrong credentials |
| Forgot your password? | The existing reset form (uGUI card), with the typed email carried over |
| Sign Up | The Registration screen (`Docs/REGISTER_SCREEN.md`) |
| Back | Closes the gate: returns to the title (same as Esc, which `SidMenu.Back` already handles) |

Validation before anything is sent: empty email, no `@` (see deviations), malformed email, empty password. Server errors are the
account system's own messages (`SidFirebase.Friendly`): wrong credentials, no connection, too many tries, suspended account, etc.
`SidAccount.Notice` (e.g. "You've signed out. See you soon!") is shown in the same place in blue.

### States

Buttons: Default / Hover (lifts, thicker lip) / Pressed (pushed onto the lip) / Focus / Disabled and Loading. Fields: Default / Hover /
Focus (blue outline, 2 px bigger all round, as in the frame) / Error (red) / Busy. Back, Forgot and the eye have hover, pressed, focus.

### Responsive layout

The form is a 500 px column centred in the left half; the picture is one full-screen "cover" image (the cream half covers its left
half, as in the frame) and the two portraits are positioned as percentages of the screen. Verified at 1920x1080, 1280x720, 1366x768,
2560x1080, 1024x768, 1280x1024, 960x540, 800x600 and 3840x2160 (no clipping, no overlap, form inside the left half).

## What stays as before

Forgot password, Choose a nametag, "Accounts aren't set up" and "Signing you in…" are still the
uGUI card (`SidAccountUI.Gate`); only the sign-in form is replaced. Account logic (`SidAccount`, `SidFirebase`) is untouched.
`SidAccountUI.SignInCard` is now only a fallback and is no longer reached from the title.

## Visual comparison with the reference "New"

The 1920 x 1080 render of the screen was compared pixel by pixel with the reference (`Tools/compare_login.ps1`):

| Region | Mean difference (0-255) | Pixels off by more than 24 |
|---|---|---|
| Whole screen | 0.97 | 0.79 % |
| Right half (painted harbour) | 0.64 | 0.01 % |
| Grandma / grandpa portraits | 1.47 / 0.69 | 0.03 % / 0.01 % |
| Back | 1.64 | 3.9 % |
| Fields (labels + boxes) | 4.5 / 2.4 | 7.0 % / 3.0 % |
| Log In / Sign Up buttons | 3.6 / 7.8 | 6.3 % / 9.4 % |
| Heading, Forgot link, "Don't have…" | 19.3 / 11.4 / 5.7 | text, see below |

Layout: every box sits on the frame's coordinates to the pixel (Back 254,225 72x24; fields 230,450 / 230,556 500x54; Forgot 550,618;
Log In 230,672 500x56; Sign Up 395,813 170x54; portraits 1209,594 and 1608,484). The remaining differences are anti-aliasing of the
glyphs and corner pixels. Images: `Docs/login-screen/` (reference, implementation, side by side, diff, states, errors, resolutions).

## Deviations from the approved design / missing assets

| Item | What was done |
|---|---|
| Heading typeface | The face used in "Welcome Back, Neighbor!" was not named. It matches Fredoka SemiBold in weight, width and line spacing (41 px, 52 px lines), so the project's Fredoka is used; the one visible difference is the "B", which has a small notch in Fredoka. Supply the font and swap the `url(...)` in `.login-title`. |
| Quicksand | Not in the project. Static Medium (500) and Bold (700) were cut from the OFL variable font (Google Fonts) with fontTools and added with the licence. Every Quicksand line measures 16 px against the frame. |
| Icons | Back arrow and eye were not supplied as files; they are redrawn from the frame at 4x (`icon-back.png`, `icon-eye.png`). The **eye-off** icon (password visible) is new: the frame shows only one state. |
| "Username or Email Address" | The label is kept as designed, but the account system signs in with **email + password only** (Firebase). A nametag typed in the field is refused with "Please log in with the email address you signed up with. Nametags can't be used to log in yet." Signing in by nametag needs a server-side lookup that does not exist. |
| "Keep me signed in" | The old card had this switch; the frame has none. The screen uses the stored preference (`SidAccount.Remember`, on by default), so signed-in sessions are remembered as before. |
| Error / notice line | Not in the frame. A single line under Log In (it does not move anything), red for errors, blue for notices such as "You've signed out". Fields turn red for wrong credentials. |
| Loading | Not in the frame: the button reads "Logging in…" (pulsing), is dimmed, and the form is locked. |
| Hover, pressed, focus | Not in the frame; they follow the title's buttons (lift, thicker lip / pushed down, blue ring). |
| Underline of the links | Drawn as a border (USS has no underline); thickness and colour match the frame within a pixel. |
| Text size setting | Settings > Graphics > Text size scales windows; the login screen stays at the design size so it keeps matching the frame. |
| Wording of "Don't" | The frame uses a typographic apostrophe, so does the screen. |

## Tests

Run with the Hub editor (see `Docs/TITLE_SCREEN.md`; the portable one cannot run batch mode here):

```
Tools/run_unity_on_d.ps1 -UnityPath "C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe" -Graphics -NoQuit `
  -Method SidneyHarbor.Editor.SidTitleScreenRunner.Run `
  -ExtraArgs -sidneyLoginScreenAudit,<folder>,-sidneySaveDir,<dir>,-sidneyLoginStandalone
# in the real town scene (integration checks), signed out:
  -Method SidneyHarbor.Editor.SidTitleScreenRunner.RunInGame -ExtraArgs -sidneyLoginScreenAudit,<folder>,-sidneySaveDir,<dir>,-sidneyRequireAccount
Tools/compare_login.ps1 -Reference <New.png> -Candidate <folder>/panel-1920x1080.png -Out <folder>
```

| Run | Result |
|---|---|
| Standalone panel (`SidLoginScreenAudit`) | 253 checks, 0 failures |
| In the town scene, signed out | 261 checks, 0 failures |

Covered: content and wording; layout against the frame (to the pixel) and at 1920x1080, 1280x720, 1366x768, 2560x1080, 1024x768, 1280x1024, 960x540,
800x600, 3840x2160 (inside the screen, no overlap, form in the left half, text fits); button states (default, hover, pressed, focus, disabled);
field states (focus grows 2 px, error); typing, masking, eye toggle; validation (empty, nametag, malformed email, empty password) and error
clearing; the **loading state and a real sign-in attempt** with a non-existent account against the live account server ("That email and password
don't match. Check them and try again.", both fields outlined); in the game: the title sits underneath, Back, the title's Log In button, Esc,
Forgot your password? (email carried over) and Back to sign in, Sign Up (Create account form) and its Sign in tab, a failed login keeps the screen.

**Not verified (cannot be done headless):**
- A *successful* login (no test account was created or used; `SidAccountTest` does this end to end against Firebase with throwaway accounts and
  was updated for the new screen, but not run, because it creates and deletes real accounts on the live project).
- Real mouse hover and clicks and real keystrokes in a window (the audit drives the same events from code: navigation submit, class mirrors of
  :hover / :active, values set directly). Please click through it once in the editor.
- Look of the screen over the live title (batch mode has no Game view); it is a separate full-screen panel above the title, so it does not depend on it.
- `SidTitleScreenAudit` was updated for the new screen but not re-run (the title audit's screenshot step waits on a Game view). (`SidAgeAudit` has since been removed with the date-of-birth window; see `Docs/REGISTER_SCREEN.md`.)

## Modified and new files

Modified:
- `Assets/Sidney/Scripts/Game/SidMenu.cs`: builds the login screen instead of the sign-in card
- `Assets/Sidney/Scripts/Game/Account/SidAccountUI.cs`: `GateEmail`, `ShowRegister`, `ShowForgot` hand-offs
- `Assets/Sidney/Scripts/Game/Account/SidAccountTest.cs`, `SidTitleScreenAudit.cs` (and `SidAgeAudit.cs`, later deleted): drive the login screen instead of the old card
- `Assets/Sidney/Editor/SidTitleScreenRunner.cs`: `RunInGame` (town scene in Play Mode)

New:
- `Assets/Sidney/Scripts/Game/SidLoginScreen.cs`, `SidLoginScreenAudit.cs` (+ `.meta`)
- `Assets/Sidney/Resources/UI/Login/`: `SidLogin.uxml`, `SidLogin.uss`, `SidLoginTheme.tss`, `avatar-grandma.png`, `avatar-grandpa.png`, `icon-back.png`, `icon-eye.png`, `icon-eye-off.png` (+ `.meta`, folder `.meta`)
- `Assets/Sidney/Resources/Fonts/Quicksand-Medium.ttf`, `Quicksand-Bold.ttf`, `Quicksand-OFL.txt` (+ `.meta`)
- `Tools/compare_login.ps1`, `Docs/LOGIN_SCREEN.md`, `Docs/login-screen/` (screenshots, comparison, audit logs)

Unchanged: `SidAccount`, `SidFirebase`, and everything else in the account system. Nothing has been committed.
