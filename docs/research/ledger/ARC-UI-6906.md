# The right release and the keys in the order and skill cursors (ARC-UI-6906)

2026-12-31, F1: one reader, the functions read in the decompiled C of the retail 1.0.7.4 executable; nothing run. Source: [#6906](https://github.com/Simarglok/arcanum-steamwoven/issues/6906), found by [R6892-2](ARC-UI-6892.md).
Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6906-1 | game view 0x54DE50, mode 18; 0x56B280, 0x551A80 | The right release pops the mode and does nothing else: no order, no end of combat mode or concealment, no turn of the hero. The right press does nothing. It comes after the turn test at the head of the function, so on another participant's turn the cursor stays. The hero's life is not asked. | Original, built in both rule modes (`RightReleaseClosesTarget`). The release on a portrait reaches the game view too ([RB4](ui-audio.md#right-button-in-the-game-view-arc-res-1109)), so it closes the cursor and opens the menu; with the menu open the strip (0x56A9D0) closes it and keeps the release, and the cursor stays |
| R6906-2 | game view 0x54DE50, mode 2; 0x57A1A0 | The same for the skill cursor, which also forgets the skill's user. No goal ends. | Original. Pick pocket had the same fault and is repaired; disarm traps already closed at the right press |
| R6906-3 | game view 0x54DE50, mode 18; main loop 0x401560 | The mode takes F1 to F6 (the order goes out, the cursor stays) and one key without a letter (199, Home); the number row runs its hotkey before the mode is asked. No key closes the cursor itself. A key that opens a window or another cursor replaces it, and F7 (0x41) pops twice before it saves. | Original, built: the project's rule that any key closes the cursor is gone; F7 closes it |

The gamepad's B leaves the choice as before (a control of the project).
