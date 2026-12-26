# [FR-NAV-006](../world-travel-runtime.md#fr-nav-006) — A trap is detected, avoided, disarmed or triggered

Status: Partial — in the viewer

## Implemented

Script traps and a trap spot before use in the dispatcher; hidden traps are read without ART (ARC-DATA-020); the trap flag of an object's use script is passed into the strike on the object (ARC-COMBAT-011).

Trap rules and state in the session (ARC-WORLD-076, checked in the exe, TT1–TT10): the trap test, who knows it, the detection gate, the "detected" mark, disarming and the device, the run of built-in scripts 30000..30007 (victim square, self-removal), triggering on use, step and strike; the mark and the removal are saved as map changes (no new schema).

Effects of the built-in scripts (ARC-WORLD-107, checked in the exe, TT11–TT16): spell 30000 without a caster, damage 30001/30003..30006 by type (normal, fire, electricity, poison) through the damage step, the player as the damage source for a player's trap, the search for the "shooter" 30002, the spell of the high byte after damage.

Viewer (ARC-WORLD-110): a trap on use (container window, use script) triggers or is detected before the script, the check of the next cell before a step (0x427110, a detected trap aborts walking, EX20), a step onto a trap (0x4305D0) triggers and stops walking; a removed trap no longer runs the script.

ARC-DEV-260 (OD4, OD15): a strike that brought a trap, container, door, scenery or item to 0 durability, or damage without an attacker, runs the object's trap and its script BUST (a hero's melee strike with the hero as the source, ranged and damage without an attacker without a source, without a detection attempt).

ARC-DEV-295/296: spell and player-trap damage pays the pool share and the kill reward, the floating text and the death line.

ARC-WORLD-1805 (TT20): a door's use script that teleports the hero queues the transfer and the door opens as the script's answer says (the four installed teleporting doors are used through the use node, not as transfer triggers); no installed door or window use script starts a conversation;

ARC-WORLD-1837 (TT20): an NPC opener's teleport of itself (a free NPC, a cell of the shown map) is a request in the session's one slot and the AI host stands it on the cell at the next ping;

ARC-WORLD-2039: a free NPC's teleport to another map moves its record (ledger TT20: the NPC leaves the shown map; its arrival's presentation on the destination map is the visitor path of every companion of another map, ARC-WORLD-2522, test `A_free_npc_a_script_teleported_to_another_map_stands_on_the_destination_as_a_visitor_the_group_runs`), a follower and a mixed run are kept refused as unreachable in the installed scripts;

ARC-WORLD-2038: a dialog script's, a deferred call's and a heartbeat's teleport (44, 102) of the hero or an NPC is a request the host records after the run applied (the hero's queued as the map transfer);

ARC-WORLD-2261: a talk's dialog script that teleports the hero before its dialog action keeps the teleport (the original's dialog action ends the run, the ping applies the request at the next frame with the dialog open, a change of map ends the dialog); viewer smoke `talk-teleport`.

ARC-WORLD-2358: a deferred call whose run starts a conversation applies and opens it at the viewer's next frame, and a tile or sector script's hero teleport together with a conversation is no longer refused (a `ByTalkScript` transfer taken a frame after the dialog opens); a teleport of an NPC with the conversation stays refused.

ARC-WORLD-2382: such a call that changed its local flags or counters before the dialog action stores them in the speaker's use slot through the shown map's use host (point 1, 0x447282), and is left unapplied whole only where no use host answers or the speaker has no use slot.

ARC-MAGIC-057 (E6-a, spot half, [SP1–SP2](../../research/ledger/technology.md#spot-trap-roll-arc-magic-057)): the hero rolls the spot trap skill for every unknown trap on the next tile (the walk check) and on every use or step that meets a trap (the spell flag 0x100 still spots without a roll): the shared check, the master's second roll, no spot of a magical trap below expert;

ARC-MAGIC-1189 (E6-a, spot remainders, [SP2](../../research/ledger/technology.md#spot-trap-roll-arc-magic-057)): the roll's item modifier (the powered shield, name 2866, worn at location 1005 with charges of ammunition type 2: an aptitude at or below 0 is the modifier, negative a bonus; the light at the trap is ARC-WORLD-1149's);

an NPC's or a companion's step checks its next tile and rolls the NPC's own spot trap skill for a trap it does not know (a companion led by the PC marks what it spots, so the player knows it; a free NPC knows every trap the PC did not place and marks none); a spotted trap blocks the step.

ARC-SKILLS-1156 (E6-a, disarm half, [SP3](../../research/ledger/technology.md#spot-trap-roll-arc-magic-057), smoke stage `disarm`): the hotkey bar's Disarm traps entry arms the skill cursor and a left press on a known trap (a trap object, a trapped chest, door or scenery) rolls the hero's disarm skill: 4 action points in a round, the shared check with the trap object's difficulty (field 308), the master's third roll, then success removes the trap, an expert's critical success also puts its device in the pack, a critical failure sets it off;

an unknown trap is no target, a right press cancels. the walkers' meetings are logged.

ARC-WORLD-1581 (TT18): the hero's own door use (the use node of goal 12, after its action points) meets the door's trap with the hero as the triggerer, as a trapped container's open does; a spotted or fired trap ends the run with the door shut.

ARC-WORLD-1668 (TT18): the same node then runs the door's own use script for the hero and for an NPC or companion opener (an ordinary trap script included; a script that skips the default ends the run), the node's 2 action points are re-read as correct for a door, and the `door-close` smoke ends with a trapped door.

A spotted trap is drawn and a spotted trapped carrier plays its mark, also after a load (ARC-RENDER-4881, -4885); the follower with the better score disarms (ARC-COMBAT-1777); a door use script's teleport and conversation are queued (ARC-WORLD-1805).

A script trap the hero lays on the ground meets every walker, the spot and the disarm as a map trap does (ARC-TECHNOLOGY-5459).

Routes of the hero, companions and NPCs go round a trap the walker knows when the detour costs less (ARC-WORLD-5470).

## Left

A disarm press works from any distance (no issue; the original's walk is not read).

## Documents

[Trap state](../../world/trap-state-runtime.md), [dispatcher](../../scripting/scr-dispatcher-runtime.md), [dispatcher study](../../research/scr-event-dispatcher.md), [damage to objects](../../world/object-damage-runtime.md)
