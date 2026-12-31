# F7 over the inventory family and the dialog (ARC-UI-6914)

2026-12-31, F1: one reader, the functions read in the decompiled C and the listing of the retail 1.0.7.4 executable; nothing run. Source: [#6914](https://github.com/Simarglok/arcanum-steamwoven/issues/6914), found by [R6910-2](ARC-UI-6910.md).
Prose and addresses only. It completes [SL1 and SL12](ui-audio.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6914-1 | mode change 0x551A80, leave cases of 4, 8, 10, 11, 19 and 20; inventory close 0x573440; main loop 0x401834, 0x40183B | Popped to mode 0, every one of these modes runs the inventory close. No leave can refuse, and the F7 branch looks at neither pop's result, nor at the save's. So F7 closes the own inventory, barter, loot, steal, identify and repair windows and saves. | Original, built in both rule modes: `QuickSaveClosesWindow` names the six modes. Before only the steal window |
| R6914-2 | 0x551A80 (loop at 0x551E52); 0x57BFF0, 0x57A1A0, 0x571C80 | Over a window, a spell or skill cursor (1, 2) goes with the window in the first pop; an item cursor (16) or the quantity question (13) goes in the first, the window in the second. The save always runs in mode 0. The openers read pop the stack before they push, so no deeper stack was found (not every opener was read). | Original, built: the window's close takes what stands over it |
| R6914-3 | put-back 0x575770, 0x575930 | An item in the hand goes back to the holder it was lifted from before the save, a ware to its merchant. For the own inventory the second pop does it, for the others the first, after the window's close. | Match: here a lifted item never leaves its holder until it is dropped. Open in the original: the last item of a junk pile in the hand, whose pile the close destroys first; here the item stays in the game |
| R6914-4 | 0x573440, kind 1; quantity question 0x5788C0 | A barter has no goods waiting for payment: each drop is priced and moved at once. The close does nothing to the merchant. Only an open question is dropped, and nothing moves. | Match: F7 ends the window as its own close does, so no rule-mode switch is needed |
| R6914-5 | dialog hook 0x64C6CC, handlers 0x54C8E0 and 0x54B5D0, dialog keys 0x5680A0 | A talk takes every key but the releases of Escape and O, also while it awaits a reply. F7 does nothing: no save, no message, the talk goes on. A barter opened from a talk has ended the talk (0x572510), so there F7 saves. This answers [SV8](../original-save-in-flight.md) Q1. | Match, unchanged |
| R6914-6 | main loop 0x401560, F7 branch; 0x4B6D70, 0x4B6D80, 0x549760 | The refusals come before the pops: a dead hero (silent), then in a round another participant's turn (note 5065). A refusal closes nothing, except an open world map, which closes before the turn test. | Original, built for F7 over a window and over the world: before, F7 saved on another's turn. The viewer's own refusals (a load, a map change) close nothing either |
| R6914-7 | 0x573440; 0x468180, 0x463540 | Loot: a container's lid closes with its sound and a junk pile with one item or none dissolves, before the save. Goods left stay. A body gets none of this. | Match: `EndInventory` does the same |

The barter handler's own test of its partner (0x5746F4) could take F7 when the partner is gone; the window would then already be closed by the tick before it (inferred), so it is not modelled.

The gamepad's quick save (project: a line of the in-play menu, which closes the inventory family when it opens) now also closes a target cursor over the world.

Not read for F7: the logbook, sheet, schematic, reading and sleep windows; not built: these and the world map ([#6918](https://github.com/Simarglok/arcanum-steamwoven/issues/6918)).
