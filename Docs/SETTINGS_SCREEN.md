# Settings screen (UI Toolkit)

The Settings screen of the title and of the pause menu, rebuilt from the approved Design frames (Audio, Graphics, Controls,
Accessibility) with UI Toolkit. It replaces the uGUI "Settings" window that `SidMenu.ShowSettings` used to build; the phone's
**Settings** tab still shows the old uGUI panel (`SidMenu.SettingsPanel`), see "Not changed".

## How it is built

| Piece | What it does |
|---|---|
| `Assets/Sidney/Resources/UI/Settings/SidSettings.uxml` | The card (1323 x 906): green header, the four section tabs, dashed dividers, the scrolling list, Reset / Close / Apply. |
| `.../SidSettings.uss` | Every size, colour, font and state, measured from the reference pictures (numbers in the comments). |
| `.../SidSettingsTheme.tss` | Unity's default runtime theme (the USS restyles everything used). |
| `.../icon-*.png`, `chevron-*.png`, `dash-*.png` | Section icons and chevrons lifted from the reference pixels (white masks tinted by the USS), and the dashed dividers. Rebuild: `python Tools/build_settings_icons.py`. |
| `Assets/Sidney/Scripts/Game/SidSettingsScreen.cs` | Builds the rows (sections, sliders, selectors, switches) from `SidSave.Settings` and applies each change at once. |
| `Assets/Sidney/Scripts/Game/SidMenu.cs` | `ShowSettings` now creates `SidSettingsScreen` (named "Modal Settings", over the painted harbour on the title, over a shaded town when paused). Esc, Close and `HidePause` still go through `CloseSettings`. |
| `Assets/Sidney/Scripts/Game/SidSettingsScreenAudit.cs`, `Tools/compare_settings.py` | The acceptance audit and the pixel comparison. |

The panel is a 1920 x 1080 reference scaled like the rest of the UI (match 0.5), sorted above the uGUI canvas (20), so it
covers the pause menu and the HUD. The card sits where the frame has it (53 px from the top of a 1080 px frame) and shares the
slack above and below in the frame's 53 : 121 ratio.

## What every control does

All changes are **live** and kept in `SidSave.Settings`; **Apply Changes** and **Close** (and Esc) both save the file and call
`SidGame.ApplySettings`, as the old window did when it closed. **Reset Settings** needs a second press within three seconds
("Click to confirm") and then sets every setting shown here back to a fresh install's value (name, id, friends and the settings with
no row are left alone).

**Audio** (one list that scrolls; the two Audio reference pictures are its top and its end)

| Row | Setting | Applied |
|---|---|---|
| Music | `music` | `SidAudio.ApplySettings` + `SidRadio.SettingsChanged`, heard at once |
| Effects | `sfx` | at once; a click plays when the pointer is released so the level is audible |
| Ambience | `ambience` | at once |
| Harbour Radio (In Town-wide music) | `radioOn` (Off / On) | `SidRadio.SettingsChanged` |
| Volume | `micGain` (0..2 shown as 0..100 %) | read live by `SidVoice` |
| Microphone | `micDevice`: Default + the connected devices | `SidVoice.UseDevice`; the list is redrawn when a device is plugged in or out |
| Voice chat mode | `openMic`: Push to talk / Open mic | live |
| Voice chat in online sessions | `voiceOn` | live |
| Microphone Volume | `micGain` again (see deviations) | live |
| Sensitivity | `micSensitivity` | live |
| Players Voices | `voice` | `SidVoiceSpeaker.ApplySettings` |

**Graphics**: *Quick Setup* (Low = Gentle + 30 FPS, Medium = Balanced + 60 FPS, High = Beautiful + 60 FPS; any other combination reads
**Custom**, as in the design), *Frame Rate* (30 / 60 FPS, `fps`), *Graphics Quality* (Low / Medium / High, `quality`), *Invert Camera*
(`invertY`). All go through `SidGame.ApplySettings` (v-sync / frame cap, shadows, LOD, lights).

**Controls**: *Mouse Sensitivity* (`mouse`, 0.2..2), *Always Jog* (`alwaysRun`).

**Accessibility**: *Minimap* (Off / Turns / North up, `showMinimap` + `minimapNorthUp`), *Font Size* (Small 0.8 / Default 1.0 / Large 1.2 /
Extra Large 1.4, `textScale`, applied through `SidUI.Scale`), *Reduce Motion* (`reduceMotion`), *Subtitles for Voices* (`subtitles`).

Controls: sliders are dragged or clicked, the arrows step by 5 % (held, they repeat), Left / Right / Home / End work on a focused
track; selectors step with the arrows (wrapping) or by pressing the value; switches toggle on press; Tab walks the controls,
Ctrl+Tab / Page Up / Page Down (on a tab) walk the four sections; the mouse wheel scrolls the Audio list.

States: normal / hover / pressed / focus (blue outline) / disabled (faded) / selected (tabs). Disabled is used for a slider's end
stops, a selector with a single choice (for example Microphone with no microphone connected) and the step past the last choice.

## Deviations from the approved design (please review)

1. **Typos in the design were corrected**: "Minipam" is written **Minimap**, "Always Jow" is **Always Jog**. "Harbour Radio (In Town-wide
   music)" is kept exactly as drawn. Say so if Design wants any of them back.
2. **Volume and Microphone Volume are one setting.** The design has both (Microphone group and Voice Chat group); the game has a single
   microphone gain. Both sliders edit `micGain` and stay level. Design should say if one of them is meant for something else.
3. **Settings that have no row in the design are no longer in this screen**: Fullscreen (Alt+Enter and the phone's Settings tab still
   have it), First-person view (the C key still switches), the voice range when hosting, "Hear myself" and mic mute (all still in
   the old Voice chat window, reachable from the phone's Settings tab), and the in-screen note about text size. Key bindings are not part of
   the design either; the pause menu's **Controls** button still lists them.
4. **Apply Changes** is always shown as designed (blue, enabled). Changes are already live, so it saves and shows "Applied!" for a moment.
5. **Reset Settings** asks for a second press (the label becomes "Click to confirm" for three seconds). Not in the design; it protects
   against a stray click.
6. **Font Size** changes the game's text (windows, HUD) but not this card, which is a fixed layout.
7. **The scroll bar's thumb** is sized by the real content, not drawn at the picture's length; its track stops 70 px above the bottom of the list as
   in the design.
8. **Backdrop**: the painted harbour on the title (as in the frame); over the town (pause menu) a 55 % shade, so the game is not replaced by a
   picture.
9. The card is 1323 x 906 as in the pictures; the design's tall Audio picture (1170 px) is the same list unscrolled.
10. The step buttons, section icons and chevrons were reproduced from the reference at 1:1 (the design ships no icon files), so they are crisp
    at 1080p and slightly soft when the panel is scaled up.

## Not changed

* The phone's **Settings** tab (`SidMenu.SettingsPanel`, uGUI) and the Voice chat window (`SidVoiceSettings`) still work as before.
* The pause menu's **Controls** (key list), `SidSave` / `sidney_settings.json`, `SidGame.ApplySettings` and the audio systems.

## Testing

Audit: `SidSettingsScreenAudit` (flags `-sidneySettingsScreenAudit <dir> -sidneySaveDir <dir>`; add `-sidneySettingsStandalone` for an
empty scene). Run in batch with the Hub editor:

```
powershell -File Tools/run_unity_on_d.ps1 -UnityPath "C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe" -Graphics -NoQuit `
  -Method SidneyHarbor.Editor.SidTitleScreenRunner.Run -ExtraArgs "-sidneySettingsScreenAudit","C:\sidset\audit","-sidneySaveDir","C:\sidset\save","-sidneySettingsStandalone"
python Tools/compare_settings.py C:\sidset\audit <out folder> <audio scroll offset>
```
(`.RunInGame` and no `-sidneySettingsStandalone` audits it inside the town scene with the real title, Esc and audio sources.
Paths must contain no spaces.)

Results (2 Dec 2026):

* Standalone: **248 PASS / 0 FAIL**, zero runtime errors (`Docs/settings-screen/standalone-audit-checks.txt`): the layout of
  every element against the frame (the card, header, tabs, dividers, rows, controls, footer, all four sections, the Audio list at the top
  and at its end), colours sampled from the render, the text of every row, every control's effect on `SidSave.Settings`, states,
  Apply / Close / Reset, the file saved and read back, and nine window shapes (1920x1080, 1280x720, 1366x768, 2560x1080, 1024x768, 1280x1024,
  960x540, 800x600, 3840x2160: card inside the screen and centred, nothing spills out of the list, every text fits).
* In the town scene (real title, Esc, real audio sources): **259 PASS / 0 FAIL** (`Docs/settings-screen/in-game-audit-checks.txt`): Settings opens as "Modal Settings" over the painted harbour with the title stepping aside, the real effects source follows the Effects slider at once, Music moves while the screen stays open, Esc closes it and saves the change, and the title comes back.
* Pixel comparison with the reference cards (mean difference per channel, 0-255; the picture behind the card excluded):
  Graphics 1.19, Controls 0.84, Accessibility 1.09, Audio top 3.07 (the slider fills differ because the audit leaves its own test values;
  the Microphone selector is faded because the build machine has no microphone), Audio scrolled to its end 5.76 (same reasons, plus the
  scroll bar thumb length). Side by side and difference pictures: `Docs/settings-screen/comparison/`.
* Pictures of every state and of the nine resolutions: `Docs/settings-screen/states/`, `Docs/settings-screen/resolutions/`.

Not verified: a real microphone (the audit machine has none), a real mouse and keyboard in a window (pointer events are sent by the audit),
and the pause-menu path (the same code, opened from a started game; the audit opens it from the title).

## Modified files

New: `Assets/Sidney/Resources/UI/Settings/*` (uxml, uss, tss, 6 icons, 2 dividers), `Assets/Sidney/Scripts/Game/SidSettingsScreen.cs`,
`Assets/Sidney/Scripts/Game/SidSettingsScreenAudit.cs`, `Tools/build_settings_icons.py`, `Tools/compare_settings.py`,
`Docs/SETTINGS_SCREEN.md`, `Docs/settings-screen/*` (references, implementation, comparison, states, resolutions, audit log).
Modified: `Assets/Sidney/Scripts/Game/SidMenu.cs` (`ShowSettings` builds the new screen; `OpenSettingsForAudit`).
