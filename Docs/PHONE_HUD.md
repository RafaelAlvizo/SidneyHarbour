# Phone and HUD (UI Toolkit): implementation report (SH-051)

The game has a new in-game **Phone** and a new **HUD**. Both are built with Unity UI Toolkit from the approved interactive prototype
(React + motion, `Phone-prototype`, run with `npm run dev` at http://localhost:5173/) and, for **Add Friends**, from the approved design
frames: the empty state, the search results ("Gojo-sa") and the request sent with the green banner "Friend request sent successfully!
To Gojo-Satoru223". The phone replaces the old tabbed phone for everything the design covers. The HUD replaces the old clock, coins and
goal cards and restyles the minimap.

## How it is built

| Piece | File |
|---|---|
| One UI Toolkit surface for the HUD, the phone, its pages and banners (panel 1920 x 1080, sort order 11, above the uGUI canvas) | `Assets/Sidney/Scripts/Game/Phone/SidPhoneScreen.cs` (core, HUD, banners, checks API) |
| The phone, its home screen and the in-phone apps (Call My Car, Wallet) | `Phone/SidPhoneScreen.Home.cs` |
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
and come back when it closes. The Phone button morphs between "Phone · P" and "Close · ESC".

## The HUD

| Piece | Where | Shows |
|---|---|---|
| Quest card | top left | the current goal (Mystery Club case, choosing a home, your job), or with no goal "N chores left today: click to go to your chore board"; the card steps away when there is neither. While it shows the chores line the card is a button (it takes the pointer only then, and tints under it): a click takes the player into their own home through the front door's fade, walks them to the chore board and opens it (`SidChoreBoardSpot.GoToBoard`). In a car, or with no home yet, a message says why not. The red badge counts the goal plus today's chores still to do |
| Clock | top right | the time with the sun picture |
| Minimap | bottom left | a white rounded frame (240 px), a red pin for you, the camera cone, a small N disc; slides out with the HUD. A click on it opens the Map screen, as M does |
| Phone button | bottom right | "Phone · P"; "Close · ESC" while the phone is up |
| Banners | bottom centre (top of the phone while it is up) | "Your car has arrived!", "You waved at …", "Friend request sent successfully!", notes |

The coins and weather pieces are gone (the Wallet app shows the coins). Chips such as the decorating and bed chips, the Mystery Club card,
the voice chip and the key hints moved to clear the new pieces. The rooms with a fixed view (Morning Tide, Saanich Motors, The Stitchery,
The Harbour Lights, the Library, the arcade and the department store) put their **Exit** beside the Phone button, on its row
(`SidHUD.CornerButton`).

The pieces slide away with the design's motion when the phone opens or the Town Overview starts. Anything else that takes the screen
(photo mode, a window, the pause menu, a scene) removes them at once, so nothing of the HUD stays over it. The HUD only reads the clock
and the goal four times a second, and nothing on it animates at rest.

## The phone

Six apps show for now. **Quests** and **Store** are hidden until they have screens of their own; putting them back is two entries in
`Apps` (`SidPhoneScreen.Home.cs`), and `TapApp` still handles them (Quests opens the Journal, Store shows "Shops are in town").

| App | Does |
|---|---|
| Inventory | the Inventory page: tabs All, Food, Yarn, Furniture, Decor; a 6-column grid with a ring that glides; the item's picture, category, count, description and value; **Decorate** and **Place Item** work at home |
| Wallet | Harbour Bank: your coins counting up, Buy Coins (a note: coins are earned in town), Send (opens the bank's transfer screen, where the daily bonus waits for the ATM), Recent Activity (your last four purchases) |
| Friends | the Friends page: Online Friends (count, A-Z / Z-A), cards with Wave and Join / Invite; Friend Request with Accept and Decline |
| Add Friends | the Friends page with the Add Friends window open: search by username (results after a short pause, two letters or more), send a request, the green banner |
| Call My Car | "Deliver your car to your current location?", where you are, Summon Car (the car drives off, the phone closes, the car is called) or why it cannot come |
| My Profile | opens the profile screen |

## Keys

| Key | Does |
|---|---|
| P | opens or closes the phone (was People; People and friends are in the Tab panel and the chat) |
| I | opens the Inventory page |
| J | Journal (unchanged) |
| M (or a click on the minimap) | the Map screen; on the phone, M closes the phone, except while you type in a search |
| Esc | closes Add Friends first, then the page or app, then the phone |

## Checks

`LocalToolData/phone-run.ps1 -Build` builds the player and runs the audit (1280 x 720; `-Height 660` for a shorter window). It starts a
new game and checks the HUD, every screen, the buttons, Back / Home / Close / Esc, the banners and that the HUD comes back. Then it shows
the prototype's people and bag (`SidPhoneScreen.Demo`) for the screens that need friends and items. It writes `checks.txt` and a picture
of every screen into `LocalToolData/<Name>`.
