# Phone and HUD (UI Toolkit): implementation report (SH-051, updated to Day's design in SH-073)

The game has a new in-game **Phone** and a new **HUD**. Both are built with Unity UI Toolkit from the approved interactive prototype
(React + motion, `Phone-prototype`, run with `npm run dev` at http://localhost:5173/) and, for **Add Friends**, from the approved design
frames: the empty state, the search results ("Gojo-sa") and the request sent with the green banner "Friend request sent successfully!
To Gojo-Satoru223". The phone replaces the old tabbed phone for everything the design covers. The HUD replaces the old clock, coins and
goal cards and restyles the minimap.

## How it is built

| Piece | File |
|---|---|
| One UI Toolkit surface for the HUD, the phone, its pages and banners (panel 1920 x 1080, sort order 11, above the uGUI canvas) | `Assets/Sidney/Scripts/Game/Phone/SidPhoneScreen.cs` (core, banners, checks API) |
| The HUD's Menu, Quest and Phone tiles, the clock, and "Close ESC" in the corner | `Phone/SidPhoneScreen.Hud.cs` |
| The HUD's Town View tile and "Back to Me" (uGUI, beside the minimap's canvas) | `SidHudView.cs` |
| The Quests window (Home Tasks, Town Tasks) | `Phone/SidPhoneScreen.Quests.cs` |
| The Town Tasks' rules: progress, rewards, the daily reset | `Phone/SidTasks.cs` |
| The phone, its home screen and the in-phone apps (Call My Car, Wallet) | `Phone/SidPhoneScreen.Home.cs` |
| Help: its two buttons | `Phone/SidPhoneScreen.Help.cs` |
| The full-screen pages' shell (drop, bounce, lift) and the Inventory page | `Phone/SidPhoneScreen.Pages.cs` |
| The Friends page (Friends, Friend Request) and the Add Friends window | `Phone/SidPhoneScreen.Friends.cs` |
| The prototype's components (buttons, alt buttons with key caps, tabs, avatars, flags, icons) | `Phone/SidPhoneKit.cs` |
| The prototype's springs and tweens (`motion.ts` presets: phone, pop, reveal, glide, soft, drop) | `Phone/SidPhoneMotion.cs` |
| One door to either phone (`SidPhone.Open/Close/IsOpen`) | `Phone/SidPhone.cs` |
| The older tabbed window, kept for Map, Journal, Jobs, Mystery and Actions | `SidPhoneTabs.cs` (was `SidPhone.cs`) |
| Styles, design tokens and theme | `Assets/Sidney/Resources/UI/Phone/SidPhone.uss`, `SidPhoneTheme.tss` |
| Icons, app pictures, tiles (drawn from the prototype's SVG and PNG assets) | `Resources/UI/Phone/*.png`, made by `Tools/art_scripts/art/make_phone_ui.py` |
| Acceptance audit | `Phone/SidPhoneAudit.cs` (`-sidneyPhoneAudit <folder> -sidneySaveDir <dir>`), run by `LocalToolData/phone-run.ps1 [-Build] [-Height 660]` |

The animations follow the prototype's presets one by one: the phone rises with the `phone` spring, app icons pop in with a stagger, apps
grow out of their icon, pages drop in from above with the `drop` spring (k 150, c 17) and their content reveals on the second bounce, and
they lift away (0.36 s) after the content leaves (0.16 s). The HUD pieces slide toward their own edges with a stagger when the phone opens
and come back when it closes.

## The HUD

The final frame and its components: `pause-menu/reference/sh073-hud.webp` and `sh073-hud-components.png`.

| Piece | Where | Shows |
|---|---|---|
| Menu | top left | opens the pause menu (`PAUSE_MENU.md`) |
| Quest | right of Menu | opens the Quests window. Pointing at it unrolls what to do next: the current goal (Mystery Club case, choosing a home, your job) as a "Story Quest", or the next open task (one or two lines in a 380 px pill; a longer goal widens it). When there is something new to do it unrolls by itself for six seconds: the words alone, with the badge on the pill's corner. The red badge counts the goal, the rewards waiting to be claimed and today's open tasks. It is put away inside shops |
| Clock | top right | the time with the sun picture |
| Minimap | bottom left | a white rounded frame (240 px) round the design's painted town (`img-minimap.png`, the same bounds as the Map screen), a red heading arrow for you, your home, car, goal and destination, and the M key; slides out with the HUD. A click on it opens the Map screen, as M does |
| Phone | bottom right | opens the phone, as P does |
| Town View | left of Phone | opens Town view; there it becomes "Back to Me ESC" and the rest of the HUD is away |
| Banners | bottom centre (top of the phone while it is up) | "Your car has arrived!", "You waved at …", "Friend request sent successfully!", notes |

A button is an 82 px tile with a white rim: it rises 2 px under the pointer with its picture 16 % larger and its name in a bubble (under Menu, over Phone and Town View), and sinks 3 px when pressed. The HUD
has no coin count (the Wallet app shows the coins). Chips such as the decorating and bed chips, the Mystery Club card,
and the voice chip moved to clear the new pieces. The line of key hints that the first two days showed in the street is gone, as in the final frame; Town view keeps its own. The rooms with a fixed view (Morning Tide, Saanich Motors, The Stitchery,
The Harbour Lights, the Library, the arcade and the department store) put their **Exit** beside the Phone button, on its row
(`SidHUD.CornerButton`).

The pieces slide away with the design's motion when the phone opens or the Town Overview starts. Anything else that takes the screen
(photo mode, a window, the pause menu, a scene) removes them at once, so nothing of the HUD stays over it (the pause menu first takes the picture it shows, blurred, behind itself). The HUD only reads the clock
and the goal four times a second, and nothing on it animates at rest.

## Quests

A 1200 x 924 card over the blurred town (`SidPauseBlur`), opened by the HUD's Quest button. Q and E (or a click) change the list; Esc, its
Close button or "Close ESC" in the corner shut it.

| List | Rows | Rewards |
|---|---|---|
| Home Tasks | today's chores from the chore board (`SidChores`) | paid as each chore is done, and the bonus with the last one, as before: a done row says "Claimed" |
| Town Tasks | use the bank (15), drive 2 blocks (15), play 2 different arcade games (30), summon your car twice (10), finish 2 jobs (25) | claimed in the window, with 25 more for all five |

**Go** leads to the task: a chore takes you home to the board with it started, the bank and the arcade are marked on the map, the car's two
tasks open Call My Car, and the jobs one the job list. Both lists reset with the game's day; a Town reward left unclaimed waits at the top of
the next day's list. Progress is kept in the save (`SidState.townTasks`, `townRewards`). The amounts are in `SidTasks.Town`.

## The phone

Eight apps, in the design's order. One button under the screen reads **Close Phone** on the home screen and **Back** inside an app. Nothing
stands beside the home screen (the welcome card and the card about the P key were removed in SH-079).

| App | Does |
|---|---|
| Store | says that the shops are in town (it has no screen in the design yet) |
| Inventory | the Inventory page: tabs All, Food, Yarn, Furniture, Decor; a 6-column grid with a ring that glides; the item's picture, category, count, description and value; **Decorate** and **Place Item** work at home |
| Wallet | Harbour Bank: your coins counting up, Buy Coins (a note: coins are earned in town), Send (opens the bank's transfer screen, where the daily bonus waits for the ATM), Recent Activity (your last four purchases) |
| Friends | the Friends page: Online Friends (count, A-Z / Z-A), cards with Wave and Join / Invite; Friend Request with Accept and Decline |
| Friends > Add Friends | a window over the page: search by username (results after a short pause, two letters or more), send a request, the green banner |
| Call My Car | "Deliver your car to your current location?", where you are, Summon Car (the car drives off, the phone closes, the car is called) or why it cannot come |
| My House | the houses you own, with a picture each and the current one marked: pick another and **Use This House** builds it on your lot (it is already paid for). New houses are not sold here: the card under the list says to buy one at Harbour Homes Realty, and **Get Directions** marks the way (SH-087, `SidPhoneScreen.House.cs`) |
| My Profile | opens the profile screen |
| Help | two buttons drawn like the apps: **Command controls** opens the controls window; **Play game tutorial** saves the game and plays Summer's tutorial from its first slide in the town you are in. Finish or Skip Tutorial puts you (and your car) back where you were. In a car, on a boat or during a shift a note says what to do first |

## Keys

| Key | Does |
|---|---|
| Q, E | in the Quests window: Home Tasks, Town Tasks |
| P | opens or closes the phone (was People; People and friends are in the Tab panel and the chat) |
| I | opens the Inventory page |
| J | Journal (unchanged) |
| M (or a click on the minimap) | the Map screen; on the phone, M closes the phone, except while you type in a search |
| Esc | closes Add Friends first, then the page or app, then the phone |

## Checks

In batch mode, with the editor closed (about 10 minutes; folders without spaces, a new save folder each time):

```powershell
Tools/run_unity_on_d.ps1 -UnityPath <Unity.exe> -Graphics -NoQuit -Method SidneyHarbor.Editor.SidTitleScreenRunner.RunInGame -LogDir LocalToolData/SH073 -LogName phone.log -ExtraArgs @('-sidneyPhoneAudit','C:\sidphone\audit','-sidneySaveDir','C:\sidphone\save1','-sidneyClickMove')
```

It starts a new game and checks the HUD (places, sizes, the pointer), the Quests window (both lists, claiming once, the reset, Go), every
phone screen, Back / Close / Esc, the banners and that the HUD comes back. Then it shows the prototype's people and bag
(`SidPhoneScreen.Demo`) for the screens that need friends and items. It writes `checks.txt` and a 1920 x 1080 picture of every screen.
Add `-sidneyPhoneAuditHelp` to look only at Help and the tutorial it starts. The pictures of Help's two buttons come from Firebase
Storage ([MEDIA.md](MEDIA.md)); `-sidneyPhoneAuditMedia storage|kept|local|none` checks where they came from.

While **Play Tutorial** (SH-072) runs, the HUD tiles stay away and nothing counts towards the Town Tasks. Three slides (SH-085) bring a piece of the HUD up to show where it is: the minimap (for the Map), the **Quest** button and the **Phone** button, each alone, and none of them can be pressed there.

The page behind Add Friends is blurred with UI Toolkit's own filter, whose shader (`Hidden/UIR/GaussianBlur`) must stay in the project's
Always Included Shaders: the editor always has it, a built game only then.
