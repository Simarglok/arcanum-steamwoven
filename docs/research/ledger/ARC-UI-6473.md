# The character sheet's hover texts (ARC-UI-6473)

Source: [#6473](https://github.com/Simarglok/arcanum-steamwoven/issues/6473). It carries the pointer's rest of [R6452-1](ARC-UI-6452.md) to the sheet. Read on 2026-12-28 in the exports (decompiled C, the event branches also in the disassembly, no oracle). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6473-1 | sheet 0x55A5C0, skills 0x55D3A0 with 0x55D6F0, tech 0x55D940, spells 0x55DC60; text 0x55AE70 | The entering of a button or a region only stores its text number. Mouse event 7, the pointer's rest, writes the text; the four callbacks are the only callers of 0x55AE70. Each further rest writes it again, with no test for a text already shown. The event reaches the sheet and the visible page wherever the pointer is. A text refused by the three seconds of [ML2](ui-audio.md#interface-bars-arc-ui-018) or by an open pane is dropped; the next rest tries again. | F0, original in both rule modes (implemented: `AreaCharacterSheetPanel.TellRest`) |
| R6473-2 | leave of the same callbacks, 0x550720 | Leaving takes the text away at once, going straight onto another region too. | F0, original (implemented) |
| R6473-3 | button library 0x538220 | A held button dragged onto another region is neither left nor is the other one entered: a rest there writes the held button's text again. Dragged onto nothing it is left. The library has one list of buttons for all windows. | F0, original (implemented within the sheet and within a page; a button held from the sheet onto its page, or back, counts here as dragged onto nothing, so the text goes) |
| R6473-4 | + and −: 0x55A5C0, 0x57ACD0, 0x57AEB0, 0x589A20, 0x589AF0, 0x57C540, 0x57C670 | A step taken clears the text after the refresh (0x550720); with the pointer still it stays away until the next move and rest. The tech and spell buttons are made anew by the step, and the number of the text belongs to the place, so the control now under the pointer has the same text. | F0, original (implemented; the menu's editor did it before, [ML10](ui-audio.md)) |
| R6473-5 | the same buttons, destroyed by the step (0x537CE0, 0x5387D0) | The library forgets the pointer's button without a leave. If the first move after the step already lands on nothing, the text of the old place comes at the rest, over nothing. | F0, original; a technical slip without effect on play, not repeated in either mode |
| R6473-6 | page tab (0x55A5C0 → 0x55B150 → 0x551160 → 0x552960) | The press draws the last stored message again, or the hovered world object's text; the tab's own text comes back with the next move and rest. The skill group tab (0x55BD10), the disciplines and the colleges leave the shown text alone. | F0, original; here the page tab's text stays too until the pointer leaves it |
| R6473-7 | follower arrows, close rectangle 0x551000, schemes page 0x55DF90 | No hover text. | F0, original (as here) |

## The other windows with hover texts

| Window (function) | The text comes | It goes |
| --- | --- | --- |
| Inventory, loot, barter: items (0x573850 → 0x57CCF0) | at the rest, only when the item under the pointer is another one and nothing is dragged | leaving an item does not clear it |
| Inventory: the info button pairs (0x573850) | entering; a press writes it again | no clear in the branch |
| Logbook section tabs (0x53F350) | entering | at once |
| Schematics: buttons, disciplines, component slots (0x56D530) | entering | at once |
| World and town map: buttons (0x5618B0) | entering | at once |
| World and town map: a note or place (0x5618B0 → 0x550770) | the move, once for each new note | the move off it |
| Menu windows (0x546EE0) | entering, only buttons that have a text | at once |
| Follower portraits (0x56A9D0 → 0x553BE0) | entering | at once |
| World object (0x54DE50) | at the rest | at the next rest |

A text of an entering that the three seconds refuse is lost until the next entering. The character editor of a new game is the sheet itself (0x5597C0 mode 3). The windows here do the same: the inventory's items wait for the rest, the logbook, the map and the menus write with the entering. The schematics window wrote its text again on each move; with this task it writes once, with the entering.
