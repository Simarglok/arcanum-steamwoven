# [FR-SCRIPT-002](../story-social-ai.md#fr-script-002) — Conditions, branching, actions and managed SCR state

Status: Partial — in the viewer

## Implemented

Strict SCR reader and admission by sets S1–S13 (S7 admits 342 scripts whole), execution with a budget of 1000 lines, rules X3/X7/X8/X10; sound actions (ARC-SCRIPT-040); skill commands (ARC-SKILLS-009, set S11, checked against the exe SX1–SX6): the skill level of an object (action 47; in the viewer with a session hero) and a request to use an item with a skill (action 79, request only), S11 admits 683 scripts whole;

any script and dialog by number through the content stack (ARC-SCRIPT-011); script call, object variables, object assignment and object type (set S12, ARC-SCRIPT-018); the story state number in the session, quest, map mark, rumor and reputation from scripts (set S13, ARC-SCRIPT-019); the conditions "is identified" and "is rewielding", adding and removing an effect, call-ex, the script's magick-tech adjustment and eye candy (set S14, ARC-SCRIPT-042, session item events only);

random number, a scenery loop in the neighborhood (10 cells, in Original the first 100 objects), object creation and a counter with an index above 3 (set S15, ARC-WORLD-081, checked against the exe PG1–PG13; in the viewer in use, tile and sector scripts; ARC-DEV-371, E1-c3: object creation also makes a creature from a creature prototype with the encounter flag 0x20000, PG14, stage `script-critters`);

"switch state" (the "off" flag) and "kill" without a killer (set S16, ARC-WORLD-114, checked against the exe PM1–PM3; in the viewer only for NPCs of the shown map, from heartbeat scripts and, since ARC-SCRIPT-2248, from use, placed, dying and combat-point scripts; ARC-SCRIPT-2585: the lights of a scenery a script toggled follow its flag, ledger OT10).

The neighborhood of the PC and the NPC in actions and in the call-ex of a dialog point (set S17, ARC-SCRIPT-047, checked against the exe TG4, TG5); the conditions "is dead" and "is off" by the list rule SG6, "distance between" and "change faction" (set S18, ARC-SCRIPT-049, checked against the exe HW1–HW4; in the viewer in the heartbeat set; ARC-WORLD-1436: an NPC the map data stores off and a heartbeat switched on is on for every reader: the live step overlay holds its cell, the residency, the placement census and a carried follower's row read the session's flag change).

A "floating line" above objects and an object's "area" by `Area:` from the maplist (set S19, ARC-SCRIPT-050, checked against the exe FL1–FL5, GA1–GA3, ML1); in the viewer conversations also admit the conditions of S4, "is dead", "is off" and a random number through the shown-map use host, 115 of 180 dialog scripts are admitted from line zero (was 52).

Tile scripts understand call-ex, "destroy" and "stop attack" (set S20, checked against the exe TD1–TD3, ARC-SCRIPT-052): at the altar Virgil himself starts talking to the hero (1328 → 1324, node 250), 829 of 3 012 tile scripts work (was 684).

Global variables (operand kind 1, 0..1999, 32 bits without a mask) and the hero's variables and flags (kinds 5 and 6: the object in the high 16 bits of the operand, the index in the low ones, a non-PC reads as 0, a write is ignored; a flag write spreads over a word of 32 flags, like GF, X10) are read and written through the session stores in set S21 (ARC-DEV-100, checked against the exe GV1–GV4): Dernholm's heartbeat 1015 is admitted.

The PC cells are kept by the PC object itself (ARC-DEV-265, SA14: fields 272 and 273 of each PC): the second PC in a run has its own arrays, the session stores only the hero's arrays, a write to another PC is dropped.

The arrays themselves lie in the hero's record and are saved in its section (ARC-DEV-266, schema 79, the step 78 → 79 carries them over unchanged).

The action "get a stat" (33, set S22, ARC-DEV-157, checked against the exe GS1–GS4; bug B23): the value is taken from the session hero (stats 0..7, aptitude 16, level 17, alignment 19), intelligence above 4 reads as 1 with the "dumb" background 55, 74, 75; for an NPC and other stats the run ends as "not modeled" (in the viewer this is a refusal, nothing is applied);

loops over "all" and "any" nearby are admitted in tile and sector scripts (the list is empty without a carrier, PG3; bug B20, 45 scripts admitted additionally: 1 244 of 2 399 from line zero), but script 2768 (Brego's ghost) is stopped by action 61 "cast on an object" (the set does not admit it).

ARC-DEV-298 and ARC-DEV-241 admitted it whole;

ARC-DEV-338 (B53): spell 216, which script 2768 casts on a ghost without a caster (action 61), starts with an event after 2 ms, and its eye candy (the ghost picture) is now emitted and drawn by the viewer (see FR-MAGIC-007).

ARC-DEV-309 (B21): script print lines (action 24) go to the message window with the record type from the script (4, 5, 6, and ARC-SCRIPT-1118: 1, 2, 3 and 12; checked against the exe, PW1–PW5, PY1–PY4; types 0, 7–11 and 13 are not done, they draw junk or need descriptions of number 0 only).

Actions that pass a request to a host object (MIG13 S14, sets S25–S30, ARC-DEV-231, 233, 234, 236, 241, 243, ledger GT154–GT197): "walk" and "run to" (69, 74), "animation" (62), "heal fatigue" (76), "steal coins" (115), "lie down" (93), six cast actions (48, 61, 118, 121, 122, 136), "damage" (60, 138) and "heal hit points" (75);

they are executed by the shown-map use host (`AreaUseScriptHost`).

By the missing systems survey (code checked 2026-11-10, survey) set S30 admits 76 of 142 actions and 16 of 53 conditions.

Set S31 (ARC-MAGIC-029, slice MT21a, checked against the exe: [SC1–SC6](../../research/ledger/scripts.md#spell-conditions-and-the-spell-mastery-action-arc-magic-029-mt21a)) adds the conditions "has a body spell" (14), "under the effect of a spell" (35), "knows a spell" (48), "has a school" (49) and the action "give school mastery" (112): 77 of 142 actions and 20 of 53 conditions;

the interpreter is ready, and ARC-MAGIC-030 (slice MT21b, [SC7–SC9](../../research/ledger/scripts.md#spell-conditions-and-the-spell-mastery-action-arc-magic-029-mt21a)) provides the hosts (use, tile, sector, heartbeat, death and dialog scripts) that answer the questions (`IScrSpellQueries`) and write mastery for the hero and the NPCs of the shown map;

of the 46 installed scripts with these commands only a few are admitted whole (the rest run into other commands).

ARC-SCRIPT-1165 (E5-c, slice of the [script census](../../research/script-refusal-census.md), set S34, checked against the exe [SQ1–SQ14](../../research/ledger/scripts.md#story-and-time-commands-arc-script-1165-e5-c)): the conditions daytime, global quest state, rumor known, rumor quelled, obj has blessing and obj has curse and the actions set quest global state, add and remove blessing and curse, quell rumor, give quest XP, grant one fate point, set PC quest unbotched and the four clock actions (day, hour, minute and hours since startup) are admitted by the viewer's use, tile, sector, heartbeat, dying and dialog sets and applied to the session (`AreaScriptStory`, `IScrStoryQueries`);

the run reads its own changes back; 96 installed scripts use them, S34 admits 52 of those whole (the others hold commands of other slices), and the item-event host and the received message and sound of a blessing or an unbotched quest are not done.

ARC-SCRIPT-1164 (E5-b, set S37, ledger WO1–WO13): the world-object commands set lock state (53), create item (66), toggle open or closed (88) with obj is open (36), toggle sector blocked (106) with sector is blocked (45), toggle monster generator (110) with monster generator disabled (46) and touch art (123) run in the use, tile, sector, heartbeat and dying hosts (117 installed scripts use the 13 commands of the slice, S37 admits 84 whole);

the blocked sector list is kept in the session and the world-map route refuses a blocked sector;

ARC-SCRIPT-1279 (ledger WO14–WO18): transfer item (41), set written start (94), destroy item named (126) and toggle item inventory display (127) are applied by the same hosts (the session's named-item move and destroy and its item fields, schema 94; the hosts' sets now admit 39, 69, 35 and 77 of the 117 scripts), except a transfer between two holders neither of which is the hero and a move or destroy of an item with scripts, which leave a run unapplied (WO17).

ARC-SCRIPT-1163 (E5-a, set S36, ledger NS1–NS8): the NPC state actions critter disband (22), set and adjust reaction (30, 31), the day and night standpoints (45, 46, 140, 141) and change script (99) run in the use, tile, sector, heartbeat and dying hosts (270 installed scripts use the nine, S36 admits 208 whole);

ARC-SCRIPT-1735 (ledger [AN1–AN9](../../research/ledger/scripts.md#change-art-number-arc-script-1735-e5-a-tail)): change art number (59) is applied by the same hosts as the session's object art field and drawn for a scenery and, ARC-SCRIPT-1779 ([AN10–AN12](../../research/ledger/scripts.md#change-art-number-arc-script-1735-e5-a-tail)), for an item's ground and flight art, ARC-SCRIPT-1826 ([AN18](../../research/ledger/scripts.md#change-art-number-arc-script-1735-e5-a-tail)) also for a carried, made or script-created item (the hosts' sets now admit 85, 168, 98 and 214 of the 270 scripts; a door, window and container take the new art closed with their lock fields kept (ARC-SCRIPT-1778, AD1–AD5); a trap or unique NPC target refuses the run (no installed run reaches a unique NPC: ARC-SCRIPT-1780, AN16–AN17, a `RealData` census), a critter class changes nothing; the original writes an indoor floor tile's art there, an exe bug no installed use was found to reach, fixed in both settings, ARC-RES-1782, AN13–AN15);

the dialog host does not hold the nine.

ARC-SCRIPT-1481: set S43 adds get hit points (107), get fatigue points (108) and heal poison (128) and the use set holds them with heal, destroy of the item in use and the magick-tech adjustment, so the food use script 30282 is admitted and runs for the hero and, since ARC-SCRIPT-1590, for an NPC of the shown map that eats (ledger [VT1–VT8](../../research/ledger/scripts.md#vitals-commands-and-the-food-use-script-arc-script-1481)).

ARC-SCRIPT-1733 (CS1–CS10, [ledger](../../research/ledger/scripts.md#critter-state-and-social-conditions-arc-script-1733-group-crq-of-the-script-census), set S53): the critter-state and social conditions obj met PC before (10), obj is invisible (15), obj has surrendered (25), obj is in dialog (26), obj can see obj (28), obj can hear obj (29), obj is invulnerable (30), obj is undead (38) and prowling (51), with obj is animal (37) and obj is in combat (31), are admitted in the use, placed, tile, sector, heartbeat, dying, combat-point and dialog-talk sets and answered from live state (spell and object flags, the session's reaction, danger and concealment records, the AI host's sight and hearing checks);

the census set S53 admits 50 more scripts on 212 more sites than S52.

ARC-SCRIPT-1773 (CS4–CS6, CS11): obj is in dialog answers for the PC and every non-NPC object from the session's open conversation slot (the dialog layer's PC slot, 0x567400), and obj can see obj and obj can hear obj answer with the hero as the observer (its drawn facing from the viewer, its conditions from its life state; a prowling target and the hero toward itself still stop the run), no new set;

ARC-SCRIPT-1863 (CS17) checks installed scripts on the real data (opt-in): 2602 asks can see toward the PC and 1130 asks in dialog of the PC, each follows the host's answer.

ARC-SCRIPT-1771 (CS12–CS16, set S54): obj has bad associates (11, the hero's party followers on the shown map: summoned, not an animal, not a stray NPC, object flags 0x102 clear; the followers of a follower are not walked), obj is monster of type (19, the monster number of the base art, field 0x18) and obj is within range (34, the tile distance of the object's location and a point) are admitted in the same sets and answered from live state;

the census set S54 admits 8 more scripts on 8 more sites than S53 (obj is within range frees seven roots and obj is monster of type one, each alone; obj has bad associates frees its roots only together with the polymorph and shrink conditions of E4-g).

ARC-SCRIPT-1772 (CQ1–CQ8, set S56, same ledger section): the getters get social class (38), get origin (39) and get faction (89) answer an NPC's fields (0 for any other object), and toggle invulnerability (57, the object flag 0x400000 through the session, for the hero and an NPC) and rename (92, the NPC's name number as the object field `npc.name`) are applied by the use host;

the damage and targeting rules do not read the invulnerable flag yet (#1832).

ARC-SCRIPT-1842 (#1322, ledger TI6): make follow (21) runs in the heartbeat and dying sets with any leader (the session's join under the PC or an NPC standing on the shown map, 0x45DE90 force 1), and the thrown item's follow takes an NPC leader too; the scripts' leader query (condition 18) answers an NPC leader as the session holds it.

ARC-SCRIPT-2965 (ledger FL4, FL6, FL7): a float line's DLG action string runs for the floated object in the dialog host before the run's own slot write (`lf`, `lc`, `gf`, `ru`, `qr`, `gv`/`pv`/`pf`, `ss`; local flags and counters only for an object with a dialog-point script, and the run's end store of its own changed attachment wins, as in the original);

the installed attached scripts that float a line with an action string are 1071, 1116, 1952 and 2017.

ARC-SCRIPT-3208 (ledger FL8, FL9): the string's `re` and `qu` run too in the dialog host, and the use host runs a string that changes only the reaction; operations no installed float line holds stay refused.

ARC-SCRIPT-3565: use ammunition units, set auto level scheme, start schematic UI, use item with skill (for the cases built) and the destroy of a type-17 trap object whose script becomes 0 are applied by the one applier for the use and dialog hosts; the item, thrown-item and slide hosts were left open.

ARC-SCRIPT-3567: the session item host admits play sound on, play sound scheme, the readings, fade and end game, and hands those and play sound (silent before) up to the same applier;

ARC-SCRIPT-3586: it also admits create object, toggle sector blocked, start schematic UI, use ammunition units and set auto level scheme and hands them up the same way;

ARC-SCRIPT-3597: it admits every other object-state action the use host applies and hands those up too (the census fell from 331 to 321 refused contexts; destroy of the item of an insert-item run is #2593);

ARC-SCRIPT-3598: it admits use item with skill and both teleports of the hero or an NPC and hands them up (ARC-SCRIPT-3602: the use host's own item use queues the hero's teleport of a use script too; ARC-SCRIPT-3603: a script's teleport of the hero waits for no interface-mode window, and a change of map closes them, ledger IV58-IV63; ARC-SCRIPT-3630: nor for the Esc menu, the options screen or the save and load windows, which stay up, ledger IV64-IV69);

ARC-SCRIPT-3645: the slide host's run is checked and applied by the shown map's use host, ledger IV71 (the thrown-item host's effects go through the use host since ARC-SCRIPT-3587, ledger IV70; since ARC-SCRIPT-3646 the item's own flags are written back, it may destroy itself and a sound or eye candy on it has a place, ledger TZ1–TZ10; the later actions of a thrown run name the critter its transform made, ARC-SCRIPT-3657; it calls scripts and changes slots, ARC-SCRIPT-3658, ledger TZ11–TZ16; limits #3659, #3668, dialog #3670);

ARC-SCRIPT-3599: a save applies what item moves handed up before it captures, and the save writers refuse a session that still holds it.

ARC-SCRIPT-3526: one query interface for every host; a dialog script reads the PC's stats, containers and portals through it, and adds and removes effects.

ARC-SCRIPT-3894: get stat answers the PC's gender and race and an NPC's primary stats, aptitude, level, alignment and race.

ARC-SCRIPT-3974: get stat answers the damage bonus of the PC and of an NPC (ledger GS8–GS10).

ARC-SCRIPT-3892: the use host's NPC and object event points run the interpreter's whole set but transform object and get skill (ledger TZ40–TZ44; limits #3914, #3915, #3916).

ARC-SCRIPT-3527: no script is refused whole: a command outside a host's set fails its own line and the run goes on with the next one (ledger SLL1–SLL6), and computed gotos run.

ARC-SCRIPT-4058: a question a host cannot answer fails its line alone too (ledger UQ1–UQ5).

ARC-SCRIPT-2323: the focus kind every item in the vicinity runs, so the detonator's use script sets off the plastique around its user (ledger KV1–KV6). "open the town map" (action 113, set S24, UF1–UF4, ARC-DEV-205) in the viewer's use, tile and sector sets marks the town map as opened whole in the session (schema 71);

the town map window with fog by opened tiles exists (ARC-UI-084, ARC-WORLD-122); "destroy" of an object runs its destroy point script first (point 2, `RunDestroyPoint`, TQ25; 0 keeps the object) and a destroy of the hero's companion is applied (ARC-SCRIPT-4119); Object creation by prototype (ARC-DEV-347, slice E1-a of the missing systems plan): the session creates and destroys scenery and eye-candy objects (`scenery:n`, `eyecandy:n`, schema 85);

ARC-SCRIPT-1166 (E5-e, set S40, [PG15](../../research/ledger/scripts.md)): loop break (20) ends the run's loop and goes on after the loop end the empty-list search finds; the use, tile and sector, heartbeat and dying sets hold it (of the 22 installed scripts that carry it, 12 are admitted whole by S40);

call script at (55) stays refused (one line no run reaches).

ARC-SCRIPT-1294 (E4-g, set S42, RM5–RM6): stop spell on object (130) interrupts the first active run of the spell that holds the object (cast host `StopSpellOnObject`); the placed, heartbeat and dying sets hold it, of the 4 installed scripts that carry it S42 admits 3 whole and the placed and dying sets 1 each.

ARC-SCRIPT-1734 (E4-g, set S55, SC18–SC20, WE11–WE13): obj is polymorphed (12), obj is shrunk (13) and obj has mirror image (16) read bits 0x20000, 0x80000 and 0x40000 of the spell flags through `IScrSpellQueries`, and play spell eye candy (104) and stop script eye candy (124) are handed on as eye candy requests;

the use, placed, dying, heartbeat, talk and combat-point sets hold the conditions, the use, placed, dying, combat-point and heartbeat sets the actions (of the 60 installed scripts that carry one of the five the use set admits 21 whole, the placed 28, the dying 30), and the viewer shows play spell eye candy since ARC-SCRIPT-3901 (ledger WE14, WE15).

ARC-SCRIPT-1828 (stop script eye candy, action 124, ledger [WE12a](../../research/ledger/scripts.md)): the same hosts hand its stop on in action order and the viewer takes the first run of the entry off the object, of the 22 installed scripts that use it 21 being admitted whole by the use and placed sets and all 22 by the dying set since ARC-SCRIPT-2041 (set S60, the focus kind every portal in the vicinity, ledger [PV1–PV7](../../research/ledger/scripts.md#the-portal-vicinity-focus-kind-arc-script-2041-the-loop-of-the-ground-rune-tile-scripts));

ARC-SCRIPT-2248 (ledger [OT1–OT9](../../research/ledger/scripts.md#toggle-state-in-the-use-set-arc-script-2248-the-ground-rune-tile-script-2221)): the use, placed, dying and combat-point sets admit toggle state (56), so script 2221 runs whole in the use and placed sets too (22 of 22); the host applies it to an NPC of the shown map and, since ARC-SCRIPT-2324 (ledger OT8, OT9), to a scenery of the shown map (the off flag read by the view as gone, by the vicinity lists and by `IsSwitchedOff`; the NPC scripts 1179 and 2407 loop over the sceneries around them), and refuses a portal or container (no installed script toggles one from an attachee) and a scenery's lights stay on;

ARC-SCRIPT-2319 (set S61, the focus kinds every one and anyone in the group, the triggerer's direct followers and the triggerer, ledger [GF1–GF8](../../research/ledger/scripts.md#the-group-focus-kinds-arc-script-2319-everyone-and-anyone-in-the-group)): the combat-point, placed and talk sets run ten more installed scripts on 61 more placed sites (among them 1160, 2350, 2506, 2507, 1749), ARC-SCRIPT-2326 (set S63, get armor (32) storing the armour part of the object's current art id, and the group kinds in the list conditions such as is undead (38), ledger [AR1–AR8](../../research/ledger/scripts.md#get-armor-and-the-group-in-list-conditions-arc-script-2326)): seven more installed roots run whole on 110 more placed sites, among them the three kind-14 roots 2232, 2234 and 2239 under the talk set;

ARC-SCRIPT-2342 (the armour of a session-dressed NPC and of a polymorphed critter, AR8; ARC-SCRIPT-2351: an NPC whose map-data body armour was taken off, a take, steal, loot or break, answers 0), ARC-SCRIPT-2322 (set S62, the focus kinds every and any container in the vicinity, 17 and 18, ledger [CV1–CV7](../../research/ledger/scripts.md#the-container-vicinity-focus-kinds-arc-script-2322-every-and-any-container-in-the-vicinity)): the use, placed, dying, combat-point and heartbeat sets admit them, so 8 more attached roots on 10 sites are admitted whole;

ARC-SCRIPT-2335 (ledger [IV1–IV8](../../research/ledger/scripts.md#the-item-sets-world-commands-arc-script-2335-point-21-insert-item-container-vicinity-name-and-change-art-number), no new numbered set: the item set S14-item stays inside the widest set): the item set (point 21, insert item) also admits loop for (18 to 20), the looped-object and container vicinity focus kinds (10, 17, 18), the name condition and change art number, answered by the shown map's use-script host and applied in the move's own revision, so the three temple display-case scripts 2992 to 2994 run whole (6 of the 28 point 21 rows on the shown maps, 3 before; ARC-SCRIPT-2346 (ledger [IV9–IV12](../../research/ledger/scripts.md#the-item-sets-toggle-state-arc-script-2346-the-off-flag-of-an-item)): the item set also admits toggle state (56) of an item of the move (the attachee in the installed scripts): the item's off flag is the object field `obj.off` (no schema step), applied in the move's revision and saved, and the inventory view leaves an off item out of its lines and grids as the original's window paint does, so the installed point 21 rows that only toggle their attachee run whole; taking the Finger of Mannox, the Glass Key or the Eye of Kraka-tur no longer refuses the pickup), ARC-SCRIPT-2347 (ledger [IV13–IV17](../../research/ledger/scripts.md#the-item-sets-read-commands-arc-script-2347-point-21-insert-item-quest-state-object-type-assign-object-is-dead-generator-test)) adds the quest state condition (6), obj is dead (22), monster generator disabled (46), assign object (15) and get object type (34) to the item set;

ARC-SCRIPT-2374 (ledger [IV18–IV21](../../research/ledger/scripts.md#the-item-sets-quest-writes-arc-script-2374-point-21-set-pc-quest-state-and-give-quest-experience)) adds set PC quest state (16) and give quest experience (63), applied in the move's own revision (several experience awards a move planned in order over the hero as the earlier ones left it and under the effect list the earlier runs left, the last one may raise a level and passes its level-up messages and follower step to the host, ARC-SCRIPT-2394; quest reads that see the run's earlier writes, ARC-SCRIPT-2410), 24 of the 28 point 21 rows run;

ARC-SCRIPT-2376 (ledger [IV25–IV27](../../research/ledger/scripts.md#the-item-sets-critter-and-scenery-vicinity-kinds-arc-script-2376-point-21-insert-item)) adds the scenery and critter vicinity kinds (15, 16, 8, 9) around the item's own tile and keeps call script in, 26 of the 28 rows;

ARC-SCRIPT-2375 (ledger [IV28–IV31](../../research/ledger/scripts.md#the-item-sets-story-state-rumor-and-rename-arc-script-2375-point-21-insert-item); ARC-SCRIPT-2408, IV32–IV33: the item finders, held and wielded item conditions and the dialog's item tests read the renamed number) adds get and set story state (42, 43), set rumor (50) and rename of an item of the move (92: the item's own name number, `item.name`), also applied in the move's revision (the set rumor and rename scripts 1103, 1566, 1573 are admitted whole), 27 of the 28 rows;

ARC-SCRIPT-2378 (ledger [IV32–IV35](../../research/ledger/scripts.md#the-item-sets-toggle-monster-generator-arc-script-2378-point-21-insert-item)) adds toggle monster generator (110), applied to the session's generator table in the move's revision, and ARC-SCRIPT-2426 (ledger [IV36–IV39](../../research/ledger/scripts.md#the-item-sets-distance-between-arc-script-2426-point-21-insert-item)) adds distance between (71), which the run's host adapter answers from the host's locations (an object it cannot place refuses the move), and ARC-SCRIPT-2432 (ledger [IV40–IV43](../../research/ledger/scripts.md#the-item-sets-change-script-arc-script-2432-point-21-insert-item)) adds change script (99): a looped critter's attachment slot is kept as the critter's map changes in the move's revision (any other object refuses the move), so the last row (script 2103) is admitted: 28 of the 28 rows;

ARC-SCRIPT-2320 (set S65, the focus kinds every follower and any follower, the triggerer's direct followers, ledger [FK1–FK7](../../research/ledger/scripts.md#follower-focus-kinds-arc-script-2320)): the use, placed, heartbeat, combat-point, dying and talk sets admit them through the use host's group answer (the hero's party followers, an NPC leader's session followers), so the 10 installed scripts on 23 placed sites that only these kinds refused run whole;

the item event host (point 21) admits them since ARC-SCRIPT-2336 (ledger FK8; its one site, script 1239, still stops on the scenery vicinity kind, #2376);

ARC-SCRIPT-1815 (ledger [HPS1–HPS6](../../research/ledger/scripts.md#the-heartbeat-set-scenery-object-variable-assign-object-and-float-line-arc-script-1815)): the heartbeat set also admits the focus kinds every scenery in the vicinity and object variable, assign object and float line, so the main map's script 2231 (21 sites of point 19, the only heartbeat that stops a script eye candy) runs whole, and 7 of the 60 spell-state scripts, 160 of the 270 NPC-state scripts and 31 of the 79 attack scripts are admitted by the heartbeat set;

get reaction stays refused there (no host answer).

ARC-SCRIPT-2397 (ledger [IV18–IV22](../../research/ledger/scripts.md#off-flag-of-an-item-doll-barter-dropped-and-thrown-items-arc-script-2386)): the map data's own off bit counts on the ground (draw, pick, attack target, NPC pickup lists) and an NPC's throw of an off item is refused (the goal fails);

exe reads of the PC's thrown item, the merchant restock, the flag word in the saves and the pickup starter.

A float line's action string with `re`, `qu`, `mm`, `in`, `$$`, `co`, `jo`, `et`, companion or kill operations, generated text, or in the use host (tile, heartbeat, use points) leaves the run unapplied (issue #3208).

No installed line is outside its host's set (`MaxFailingLineContexts = 0`, ARC-SCRIPT-2955); that is admission, not proof that every run succeeds.

## Left

The headless check of every quest and scene is the completability epic ([#4341](https://github.com/Simarglok/arcanum-steamwoven/issues/4341)).

Commands and object groups no installed script reaches are parked under [#4718](https://github.com/Simarglok/arcanum-steamwoven/issues/4718); scenery and eye candy made by action 52: parked ([#2964](https://github.com/Simarglok/arcanum-steamwoven/issues/2964)).

Variables and flags of a second player: deferred ([#3868](https://github.com/Simarglok/arcanum-steamwoven/issues/3868)).

## Documents

[SCR admission](../../scripting/scr-program-admission.md), [dispatcher](../../scripting/scr-dispatcher-runtime.md), [template sector plants](../../world/template-sector-plants-runtime.md), [script content](../../scripting/script-content.md), [SCR census](../../research/scr-census.md)
