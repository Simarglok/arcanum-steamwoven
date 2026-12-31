## ARC-UI-6650 — the game stands in real fullscreen on Windows (2026-12-29)

On the ROG Ally X with Windows 11. The launcher has a new line beside the rules: "Window: Fullscreen / Fullscreen (Windowed) / Windowed".

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Open the launcher (hold Shift while the game starts) and look at the line "Window". | It says what the last game stored. If "Windowed" is chosen there, choose "Fullscreen (Windowed)" once: the window fills the whole screen at once, without the title bar and without the taskbar. | open |
| 2 | Press Play, then quit and start the game again. | The game stands in fullscreen both times, in the launcher, the main menu and the game. | open |
| 3 | In the game press Alt+Tab (or the Armoury Crate button), open another program and come back. | The game covers the whole screen again; no title bar, no taskbar. | open |
| 4 | Minimise the game with Win+D or Win+M and open it again from the taskbar. | As in step 3. | open |
| 5 | On the launcher's Play page press Escape twice, then go back to Play and press it. | The first Escape goes to Quit, the second shows the title bar; after Play the game is in fullscreen again, and so is the next start. | open |
| 6 | With a second monitor attached choose it in the launcher and press Play. | The game covers the whole second monitor. | open |
| 7 | Choose "Fullscreen" and repeat steps 2 to 4; open the Command Center over the game in both kinds of fullscreen. | The whole screen in both kinds. Say which one works better with the handheld's own menus. | open |
| 8 | Go through the three choices of the line with the pad. | The window changes at once each time. | open |

If the title bar or the taskbar is in sight in any step, send the newest file of `%APPDATA%\Arcanum Steamwoven Game\logs`: its lines with
`mode=` say the mode, the place and the size of the window, the screen and its scale.
