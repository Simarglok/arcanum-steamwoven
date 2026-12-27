# The keys on another combatant's turn (ARC-UI-6444)

Source: [#6444](https://github.com/Simarglok/arcanum-steamwoven/issues/6444). It continues [R6368](ARC-UI-6368.md), [CT6](combat.md), [GB12 and IB6](ui-audio.md#interface-bars-arc-ui-018) and [HK8](spell-runs.md#hotkey-bar-arc-ui-022). Read on 2026-12-28 in the exports (one reader, decompiled C, no oracle: F1). Prose and addresses only. "Refused" below: another participant than the PC, a companion too, has the turn of a running round (0x4B6D70, 0x4B6D80, 0x40D9F0).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6444-1 | bar handlers 0x54B5D0 and 0x54C8E0, behind their turn test | Refused: the typed C, I, L, F, S, R, T, W and Return (either case, at the press), the releases of K and M, the aim cursor's refresh on comma, period and slash, and the quantity window's keypad digits, Backspace, Delete and Return. No sound and no message: the key travels on, but neither 0x54DE50 nor the main loop 0x401560 has a branch for it. | Original (implemented in both rule modes: `HandleBarKeyOnAnothersTurn`, `OriginalWorldKeyboard.BarFilterTakes`) |
| R6444-2 | windows' filters: inventory 0x573850, sheet 0x55A5C0, logbook 0x53F350, schematics 0x56D530, sleep 0x57B710 | None handles its own letter or Escape: the toggle that closes the window is the bar filter's, behind the test. So a window open when the turn passes stays, and its key neither closes it nor changes it for another. The mouse still closes the sheet, logbook, schematics and map (0x551000, no turn test). | Original (implemented) |
| R6444-3 | before the test or outside it | The typed Space (0x4B6D20: during a round it turns the turn-based setting off); the typed A (0x57DC60); Escape (0x541180, the limited menu); O (0x541180, options); F8, F10, F12 and the arrows. Space also closes the Fate window by its own filter (0x56FE70). | Original (they answer as before) |
| R6444-4 | tests of their own | 1 to 0, F1 to F6 and Home (0x54DE50) are refused; E (0x56F9B0) and F7 (0x401560) ask for the PC's own turn themselves. | Original (already so) |

Differences left:

- **Return in an open message line.** The original leaves the line open and takes no text until the PC's turn; here the line closes when the turn passes.
- **A map note's typing.** It is refused in the original (0x566F00); here an open note still takes text. The world map does not open in a round (0x4B3D90), so no play was found that reaches it.
- **The aim keys** (comma, period, slash): only the cursor's refresh is refused in the original; here the held key is read when the PC attacks, which waits for the turn anyway.
- **Space over an open Fate window**: by static reading the one keystroke closes the window and turns the turn-based setting off; here it only closes the window, on any turn.
