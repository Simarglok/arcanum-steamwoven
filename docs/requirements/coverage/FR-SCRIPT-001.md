# [FR-SCRIPT-001](../story-social-ai.md#fr-script-001) — Events and the role of the script initiator

Status: Partial — in the viewer

## Implemented

SCR dispatcher (`RunObject`, `RunTile`, `RunSector`) with slot selection, trap spot and slot writing (ARC-SCRIPT-008); the viewer runs SAP_DIALOG and the item insert script on pickup and search; item events on transfer (ARC-SCRIPT-041, checked against the exe IE1–IE7): "take" before the insert check, "give" on the recipient (the initiator is the holder, the item is the additional object), "remove" and "insert" in the original's order;

skip default on "take" and "give" leaves the item, while the flag writes and the script's lines are applied; wield and unwield in the session (ARC-SCRIPT-042, checked against the exe WE1–WE7): wield off, "remove", "insert", wield on in the original's order, rollback of both items when the insert check refuses, hero effects and changed item script slots are saved (schema 42);

by the trigger audit 92 of 98 "wield" attachments and 91 of 92 "unwield" are admitted (ARC-SCRIPT-042 had 42 of 56 pairs); the first heartbeat and the NPC heartbeat from the AI tick in the viewer (ARC-WORLD-114, the narrow set S2 + "switch state" and "kill"; this is how unselected ready heroes die on Crash Site);

a tile script in map mode also runs on the step of a companion following the hero, the initiator is the companion (ARC-SCRIPT-046, checked against the exe TR3), and the dialog action of a tile or sector script and of the script it called opens the hero's conversation with an NPC (checked against the exe X11): at the wreckage on Crash Site Virgil starts talking this way (script 1695 → 1696).

The NPC heartbeat can call a dialog point through call-ex (set S17, neighborhood of the PC and the NPC, dialog gates checked against the exe TG3–TG6, ARC-SCRIPT-047): at the start of a new game Virgil's conversation (1100 → 1324) opens by itself, without input.

The heartbeat set understands the conditions "is dead", "is off", "follows", "is named" and "has reputation", the actions "distance between", "call script through" and "change faction" (set S18, checked against the exe HW1–HW4, ARC-SCRIPT-049): 81 of 141 heartbeats and all 23 first heartbeats are admitted, the conversations of Wheel Clan 2700, the Void 1130, Arronax 3081 and Vollinger's cellar 2106 also open by themselves, and an NPC's new faction is saved and read by reaction, greeting, barter and AI;

the object's script attachments (slots of dialog, use and heartbeat points: script number, local flags, counters) are fields of the object itself in the session, one record per object, it moves with the object to another map and is saved in `objects.state` (ARC-DEV-096, MIG8, schema 66; an item created by the session from a prototype (by an object-creation script) reads the prototype's script array until something is written into it, and the first write copies all the prototype's points onto the item, ARC-DEV-097, MIG8 slice 2, SA2–SA4; the prototype source is attached everywhere the viewer builds, carries or restores a session (including after loading a save), not only when a script creates an item, ARC-DEV-099; global variables (2000) and the hero's flags and variables are session stores, saved in the `scripts` section (ARC-DEV-098, MIG8 slice 3, GR29, SA13, SA14, schema 67); the interpreter reads and writes them in set S21 (ARC-DEV-100, MIG8 slice 4, checked against the exe GV1–GV4) in the viewer's dialog and use hosts, including heartbeat, and in item events (ARC-DEV-152: the writes of one move are visible to its following runs and applied with it; without a hero the hero writes are dropped); DLG lines check and write them with the conditions and actions GV, PV and PF (ARC-DEV-152, checked against the exe DG1–DG4; the installed dialogs have 1285 GV operations in 32 files, no PV and PF). ARC-SCRIPT-3526: while the shown map's use-script host answers, the dialog and deferred-call runs admit the interpreter's whole command set (173 refused contexts left of 303; [TZ37–TZ39](../../research/ledger/scripts.md#the-query-service-and-the-talk-host-at-the-interpreters-whole-set-arc-script-3526)). The points of combat start and end (13 to 16), will-KOS (22), hit, critical hit, unlock, raise, the caught thief and leader killing run (ARC-AI-1530, ARC-SCRIPT-2820, -2821, -2858, -1167), beside dying (12) and taking damage (23). The points and their hosts are in the [dispatcher contract](../../scripting/scr-dispatcher-runtime.md).

## Left

Nothing known: the tile script of a summoned creature (ARC-MAGIC-053) and of a companion moved by a teleport on the same map (ARC-SCRIPT-2959) runs.

## Documents

[SCR dispatcher](../../scripting/scr-dispatcher-runtime.md), [dispatcher research](../../research/scr-event-dispatcher.md), [trigger conditions](../../research/script-trigger-conditions.md)
