# The right release and the keys in every target cursor (ARC-UI-6910)

2026-12-31, F1: one reader, the functions read in the decompiled C of the retail 1.0.7.4 executable, 0x551A80 and the head of 0x54DE50 in the disassembly; nothing run. Source: [#6910](https://github.com/Simarglok/arcanum-steamwoven/issues/6910), found by [R6906](ARC-UI-6906.md).
Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6910-1 | game view 0x54DE50, modes 1, 2 and 16; 0x57BFF0, 0x57A1A0, 0x571C80 | Armed lockpicks are mode 16, as every aimed item. In all three modes the right release alone closes the cursor, and does nothing else: no end of combat mode, concealment or a goal, no turn, no message. The right press does nothing. The turn test comes first, so on another participant's turn the cursor stays. The hero's life is not asked. | Original, built in both rule modes: one method for every cursor (`RightReleaseClosesTarget`). Before, the lockpicks did not close, and the spell, item and disarm cursors closed on the press and on another's turn too |
| R6910-2 | game view 0x54DE50; bar handler 0x54C8E0; 0x54FCF0, 0x579FA0, 0x57BC70; main loop 0x401560 | No key closes a cursor by itself. Mode 16 takes none, not even F1 to F6 and Home; modes 1 and 2 take these, mode 1 Alt too. R switches combat mode and the cursor stays. The number row first leaves the open mode, for an item, a spell and a skill (except a repair), and the choice then opens its cursor anew. An empty slot or a hero who cannot act changes nothing. F7 leaves the mode after its refusals and before the save. | Original, built: any key closed the lockpicks and the item cursor before. A worn item, prowling and a spell without a target from the number row close the cursor as well. Not built: F7 over an inventory window, with or without a cursor over it ([#6914](https://github.com/Simarglok/arcanum-steamwoven/issues/6914)) |
| R6910-3 | inventory window 0x573850; strip 0x56A9D0; game bar | The branch does not ask where the pointer is. A right release beside an item of the inventory window, on a portrait with no menu open or on the game bar is not consumed and closes the cursor. | Built for the window, the world beside it and the portrait. On the bar the release is lost, as the strips stop the mouse: [#6913](https://github.com/Simarglok/arcanum-steamwoven/issues/6913) |
| R6910-4 | mode change 0x551A80 | Leaving mode 1 or 2 pops a second time, so the inventory below a spell cursor closes with it; below mode 16 it stays. Pushing a mode over 1 or 2 ends in the same second pop, which takes the new mode off at once. | Original; the first half was built (SA38). It corrects [R6892-4](ARC-UI-6892.md): Walk or Attack over a spell or skill cursor does not leave mode 18 open. Steamwoven closes the other cursor first |

The cursors after this task, the same in both rule modes:

| Cursor | Mode | Right click, hero's turn | Right click, another's turn | Key that opens nothing |
| --- | --- | --- | --- | --- |
| Spell | 1 | closes | stays | stays |
| Pick pocket | 2 | closes | stays | stays |
| Disarm traps | 2 | closes | stays | stays |
| Lockpicks | 16 | closes | stays | stays |
| Item with a target, scroll | 16 | closes | stays | stays |
| Follower's Walk or Attack | 18 | closes | stays | stays |

The gamepad's B closes every cursor on any turn, and its choice of a target stays open under a slot that chooses none (controls of the project). Not read: the callees of the menu 0x541740 and of the Fate window 0x56FC70. The double pop was not seen in a running game.
