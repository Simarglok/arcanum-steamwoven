# [FR-DIALOG-001](../story-social-ai.md#fr-dialog-001) — Starting a conversation with a suitable participant

Status: Implemented

## Implemented

Left click on an NPC → `ObjectClickRequest` → the hero's goal 21 `ag_talk` in the goal table (ARC-DEV-169, S11a: talks from a distance of less than 5 cells, that is no farther than 4, otherwise goal 8 leads the hero to a cell next to the NPC, then the check runs again; the last node 0x42AF00 asks for a dialog, the window opens at a safe point of the frame) → SCR entry through the dispatcher → conversation;

NPCs of any map in map mode (182 NPCs on 34 interiors, 50 start a conversation, ARC-WORLD-032); every conversation opens the NPC reaction slot in the session and closes it on any exit, like the start and end of a dialog in the original (ARC-WORLD-043, checked against the exe); a hit on the hero closes the hero's dialog before the hero enters combat mode (ARC-DEV-271, GT140).

A dead NPC with the "spoke with the dead" flag (spell 56, ARC-DEV-304, GT216–GT218): a click leads to a conversation (goal 21), not to a search (goal 81), the "can speak" check (0x4AD800, head) answers 0; the dialog point of a dead NPC runs its script only with file flag 0x8 (the conversation host's `DialogState` answers "dead"), otherwise the default run (generic greeting, ARC-DEV-324, GT220–GT222: a line above the NPC, the window does not open; for a corpse this is NPC line 1500..1599 — the NPC's own record 12014 or the NPC lines file, without `g:` and without a dialog file);

without the flag the corpse is searched, and a click for a conversation does nothing.

Left button on a hero companion's portrait is also a conversation (ARC-DEV-280, B33; stage `companion-click`, ARC-DEV-263).

A critter created at run time (a monster generator's copy, a script's critter) that holds a dialog script is a speaker too (ARC-SCRIPT-4626, `AreaConversationHost.AdmitCreated`; synthetic test and opt-in real-data herbalist check, no native click stage).

A talk click with Shift sets the no-walk flag instead of running (ARC-AI-1137, GT122): within 4 cells it talks, farther the run ends silently with no step, as the original does.

A target that dies during the approach (or a body with spell flag 0x2000000 reached by talk) stays the goal's target as in the original (ARC-AI-1320): the hero walks on to an adjacent cell, node 5 runs the body's dialog script (point 9, the hero as triggerer, effects apply), a dialog action ends at the start callback with no window, and the default greeting is the empty line (the body's old bubble goes, no sound, no turn);

with spell flag 0x2000000 the existing spoken-with-dead talk is unchanged.

The greeting is a text bubble the NPC turns with (ARC-UI-2027, -2029, -2055).

Evidence: smoke stages `door-talk`, `talk-teleport` and `please-move`.

## Left

None that a player notices: the tail of the "can speak" check (0x4AD800) is not modelled (no issue), and a generic greeting without a voice is not a line of the journal (no issue).

## Documents

[Conversation](../../scripting/dialog-conversation-runtime.md), [dialogs in map mode](../../rendering/area-map-mode.md#dialogs-arc-world-032)
