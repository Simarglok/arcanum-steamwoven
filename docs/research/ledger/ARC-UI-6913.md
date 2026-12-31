# The right button on the game bar with a target cursor open (ARC-UI-6913)

2026-12-31, F1: one reader, the functions read in the decompiled C of the retail 1.0.7.4 executable; nothing run. Source: [#6913](https://github.com/Simarglok/arcanum-steamwoven/issues/6913), found by [R6910-3](ARC-UI-6910.md).
Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6913-1 | button module 0x538220; window filters 0x51E790; bar handler 0x54C8E0 (twin 0x54B5D0); 0x57E8D0; game view 0x54DE50 | The bar's buttons answer only the left button and the pointer's moves. The bar handler gives a right release to 0x57E8D0 alone, which without a drag does not consume it. So it reaches the game view, which closes the cursor of modes 1, 2, 16 and 18 wherever the pointer is. | Original, built in both rule modes: a right press on the bar passes its release on (`PassBarRightButton`), at first for the cursor only; without a cursor [R6917](ARC-UI-6917.md) |
| R6913-2 | drag start 0x57E5D0; release 0x57E8D0 | The start of a drag asks for no mode, so a drag may begin with a cursor open. A release that ends the drag of a spell or a skill, on a slot or off it, is consumed, as is an item's on a slot: the cursor stays. An item let go off the slots is not consumed ([R6526-1](ARC-UI-6526.md)), so there the cursor closes too. | Built; an item's drag let go off the slots over the bar closes the cursor since [R6917-5](ARC-UI-6917.md) |

What a right click on the bar does while a target cursor is open, on the hero's turn:

| Place | Original | Here |
| --- | --- | --- |
| Filled hotkey slot, spell or skill of an open pane, slot of the weapon's pane | the press starts a drag, whose end leaves the cursor (an item off the slots: see R6913-2) | the same |
| Empty slot, button, clock, message window and its scroll areas, plain strip | the cursor closes | the same |
| Hotkey window, message popup and compact gauges of the hidden bar (F10) | the cursor closes | the same |
| Follower's portrait | the cursor closes and the menu opens (R6910-3); an open menu closes and the cursor stays | the same, unchanged |
| Wheel | no right button; the bar handler does not read it | unchanged |

On another participant's turn the cursor stays everywhere. The black beside the picture is no part of the original's screen, so a click there does nothing.
