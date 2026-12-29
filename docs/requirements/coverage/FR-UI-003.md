# [FR-UI-003](../ui-media-lifecycle.md#fr-ui-003) — Window modes, dialogue and transition between actions

Status: Implemented

## Implemented

Modal windows of conversation, inventory, character sheet, log, schematics (ARC-TECHNOLOGY-005), world map (ARC-UI-048) and barter (ARC-UI-050: the `b:` answer ends the conversation and opens the window with the interlocutor, BT7); the transition to a conversation from a click.

The original's interface mode stack (SA36–SA45): a Godot-free `InterfaceModeStack` in `Arcanum.World` (ARC-DEV-108, MIG16 S1); the viewer keeps one stack, the conversation, barter, world map, log, inventory (own, loot, theft), sheet, schematics and reading windows open and close through it, and the windows' modality and the cursor are read from it (ARC-DEV-109, MIG16 S2);

the targeting and overlay modes are also on the stack: spell (1), skill (2, pickpocket), item (16, lockpicks), quantity choice (13) and a follower order (18); the cursor is taken only from the stack, and the item in hand is returned by those mode exits where the original does it (ARC-DEV-110, MIG16 S3);

input by the stack as in the original in both modes (ARC-DEV-111, MIG16 S4, owner decision D9): clicks on the world and order keys read the stack, Esc opens the menu in any mode and closes under it only the inventory family, the other windows and targeting modes stay and Continue returns to the same mode, the windows do not handle Esc themselves, the key of another window or a panel button replaces the open one (a dialog refuses), digits choose a slot with a window open, the world map and a dialog refuse a dead and an unconscious hero;

the `inv-ui` stage (SM23); the camera scrolls under a dialog (mode 3 without a scroll intercept) and in no other mode with a window, regardless of another participant's turn (ARC-DEV-200), a cursor on the outermost pixel of the window scrolls the view like the arrows, by the same mode table (ARC-UI-099);

the step as in the original: 20 pixels horizontally and 10 vertically (24 and 12 diagonally), no more often than once per 16 ms (ARC-UI-100), the view does not move from the hero farther than ±80·d × ±40·d pixels, d = Perception / 2 + 3 tiles, and can always return (ARC-UI-101), a right click on the top or bottom panel closes the world map, log, character sheet, schematics and book window, but not over the window itself (ARC-DEV-201);

the world map scrolls itself with the arrows (in mode 5 the view under it does not move), as in the original by window polling: 20 pixels every 10 ms, both diagonals, the left key stronger than the right and the top stronger than the bottom; the other two paths of the original (the main loop hook, 40 pixels, and key records) give different speeds and are not reproduced (ARC-UI-073, WM18–WM21);

the mode stack is not saved, as in the original (owner decision, ARC-UI-102); the openers replace the open window whoever calls them: a script's reading and schematic window, a script's, the hero's talk goal's and a heartbeat's dialog open over an open window other than a dialog, and a request for the window that is open closes it (ARC-UI-1125);

a script's reading or schematic window asked for over an open dialog ends the dialog (its leave case, nothing resumes) and opens at once (ARC-UI-1467).

ARC-GPAD-1374: a prompt strip at the bottom of the screen, over every open window, names the pad or touch in hand with its glyph family and is empty for the mouse and keyboard (no scheme has prompts of its own yet).

A spell or item with the inventory bit opens its cursor (mode 1 or 16) over the hero's own inventory window, which picks the target (ARC-MAGIC-1128); the item and spell cursors and the armed lockpicks ask the 4 action points at their start as the original does (only in a turn-based round, on the hero's own subturn; a refusal opens no mode, ARC-INPUT-1123), the skill cursors ask none (the disarm press charges them);

ARC-UI-2771: the stored window mode applies at start (fullscreen by default on a first start; F11 and the launcher's window line store the choice, Escape does not, ARC-UI-6650) and on macOS fullscreen is the exclusive mode, so the Dock and the menu bar stay hidden ([viewer](../../rendering/terrain-viewer.md#launcher-screen-arc-ui-014)).

The barter window switches followers (ARC-UI-1120), and Escape acts on the key's release (ARC-INPUT-1124).

Evidence: smoke stage `inv-ui`, `AreaMainMenuTests`.

## Left

None.

Parts of the viewer such as the palette and the error report stay flags outside the window stack.

## Documents

[Mode stack](../../architecture/interface-modes.md), [Conversation](../../scripting/dialog-conversation-runtime.md#area-viewer-integration-project-diagnostic), [inventory window](../../rendering/terrain-viewer.md#inventory-window-pickup-and-loot-arc-ui-004), [barter window](../../rendering/terrain-viewer.md#barter-window-arc-ui-050), [world map window](../../ui/original-windows.md#world-map), [Controller schemes experiment](../../input/controller-schemes.md) (epic #1371).
