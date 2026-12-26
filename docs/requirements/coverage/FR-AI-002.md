# [FR-AI-002](../story-social-ai.md#fr-ai-002) — Threat detection and handover to combat mode

Status: Partial — in the viewer

## Implemented

Danger states and their setter, target search within the perception radius (ARC-RES-039, ARC-RES-054); hostility, kill-on-sight, defense, target choice, the enemy list and target capture (ARC-RES-057, stage A3); flight, surrender and retreat (ARC-RES-058, stage A4); execution of AI actions: attack, approach, flight, following and AP costs (ARC-RES-066, stage A6);

companions in combat: joining or a complaint, attack and stop orders, cleanup after combat (ARC-RES-067, stage A7); in the viewer the hero's companions join the hero's combat and hit its enemies (ARC-WORLD-115, host I9), and out of danger they heal the hero with a healing item through the healing skill tier (ARC-WORLD-116);

an aggressive spell of the hero or an NPC reports the attack to the target's AI before its effect, at any distance (ARC-DEV-281); knockback (goal 43) pushes the host's companions (ARC-DEV-285) and the hero (ARC-DEV-287, reading ARC-DEV-286); a hit on the hero ends its dialog (ARC-DEV-271); an NPC in COMBAT_FOCUS on an object that is no critter (a trap's shooter object, ARC-TECHNOLOGY-1619) walks to it, attacks it with the session's object attack and drops the focus when the object is busted or gone (ARC-AI-1636, ARC-AI-1755: the spell choice for an object focus, [VB2-2 gap d](../../research/ledger/npc-ai.md); the viewer smoke stage `npc-object` runs it on the town's real scenery or container, ARC-AI-1757);

its swing draws the object's own art and flags (flag 0x80: the low attack) and a blow on a bed that holds a sleeper strikes the sleeper, pulled out of the bed, with -30 (ARC-AI-1756), the hero too when he rests in it (the rest window stays open, ARC-AI-1939), and the hero's own blow on an occupied bed pulls the NPC out and strikes it with -30 the same way (ARC-COMBAT-1942);

script and dialog points: AI hooks, SCR conditions and actions over the AI state, dialog refusals in combat, the "NPC fighting" switch (ARC-RES-070, stage A8); an NPC's transition to combat mode exists in the session (ARC-COMBAT-004); NPC links (combat target, who it flees from, who hit last, the enemy list) are fields of the object record with the map on which they were written (ARC-DEV-095, MIG7d, schema 65);

Original erases a link to an object that went to another map when the map is opened again, Steamwoven keeps it (GQ7 B, the switch `OpeningMapNullsLinksToLeftObjects`); the AI parameter slots of flight, hostility and combat distance were read and named (ARC-WORLD-077, slice I1), the rules over them are below (slices I3–I5);

stealth of the hero and companions (saved), the stealth margin for the observer's sight and hearing check and the walk in stealth (ARC-SKILLS-008, checked against the exe, ST1–ST6; in the viewer "Prowl" in the palette).

Pure awareness functions over explicit facts: perception distance, forward view, sight and hearing with a refusal reason, the cost of a sound line (walls, doors, soundproofing; the switch AW13 for the corner step), the clear-shot test, the stealth margin from the common skill check; a synthetic sight, hearing and stealth matrix (ARC-WORLD-078, slice I2; checked against the exe, AW1–AW6, AW13, AW17, AW18).

The NPC's danger state in the session (schema 38): reading the state and the setter in the order of the original's rules, focus, who it flees from, who hit last, the enemy list (adding a team, removing with filling the hole), target capture and the permission to attack; entry and exit hooks of combat as typed events;

leaving combat mode removes the capture; the switches CL4 and FO14 (ARC-WORLD-079, slice I3; checked against the exe, CL4, CL10, HS18).

Hostility and target rules over explicit world facts: the target check, kill-on-sight, defense, "upset" with reason codes, the target scan (50 creatures, sort keys, helping an ally, revenge for a killed one), the choice between two targets and a choice from the enemy list with marked rolls, the danger update decision, the reaction to an attack, the steps of the attack event, the order of witnesses and the witness rule;

in the session peace and the end of attack (the "do not attack" flag, leaving the group removes it), recording "who hit" and teams into the enemy lists, the choice from the enemy list on the session generator; the NPC's reaction reads the session's enemy list; the switches HS9, AW16, SP16, FO7, FO8 (ARC-WORLD-080, slice I4; checked against the exe, HS1–HS21, AW16).

Morale rules over explicit world facts: "whether to flee" with reason codes and group sums (each member by its own level), weighing the reaction to an attack, the step of the flee spell, the transition from flight to surrender and the flight target, the end of surrender, the end of flight, the start of retreat (a 1 in 20 roll) and the decision on its move, the retreat of the victim's allies after the PC is killed;

in the session the step of the flee spell, executing flight (surrender through the setter), the end of flight, retreat bits and the kill notification records, and since ARC-AI-1134 the kill notification at an NPC's death (the dead NPC's combat focus := its killer, the victim stops fleeing, the allies of its faction near a hero killer start backing off; ledger DY7–DY8);

the SpellFlee bit (schema 40) and since ARC-AI-3608 the viewer's AI host choosing a fleeing NPC's flee-list spell or item on the danger update's FLEE path; the switches MR3, MR7, MR9 (ARC-WORLD-082, slice I5; checked against the exe, MR1–MR16).

The AI executor over explicit world facts: perform (move check, retreat run, cast/item/skill through the world, following or the schedule out of combat, start of retreat, grenade or attack in combat, flight, surrender), the start gate and the starters of attack, flight, following and spreading out, the goal machine (a stack of 8 goals, a limit of 100 nodes, the end step) with the goals of attack, attack attempt, combat approach, near and far step (EX9, EX20), flight and withdrawal (flight line, NO_FLEE, EX12), run to a cell, following, approach by step and by run and a 1 s pause without a path;

the round's AP costs and the deferred cost (switch EX6); reason codes for the overlay; in the session writing NO_FLEE forever and its reading by the setter (schema 45) (ARC-WORLD-086, slice I7; checked against the exe, EX1–EX23).

Support and magic decisions (ARC-WORLD-088, slice I8, half of the decisions; checked against the exe, SP1–SP21, global lists — by oracle F3): ten action lists with the order of equal values by the original's quicksort (U1), building a creature's list (items or spells by fatigue and combat mode, the identification rule, 200 entries), the Original cache (SP11), a picker with refusal codes 1..8 and immediate item use (SP18 fixed in both settings), the healing ladder (P4, SP17), spell choice in combat (P7), the flee spell, search for items on the ground (P1, SP21), grenade (SP15), AI redirection (P3; no installed spell sets `MinIQ:`, probe `--ai-redirect-census`);

in the session the bits "look for ammunition, weapons, armor" (schema 47) and the redirection record.

NPC action goals (ARC-WORLD-089, slice I8b; checked against the exe, AG1–AG16): cast through the cast host (goals 26/82 and attempts 27/83: start, turn, roll, release or projectile, end of the run), item use (goal 39 and the use itself 0x462CC0 at a cost of 4 AP per EX4), skill (goal 33 with approach and attempts 34, 86, 67), throw (goal 37), pickup (goals 15/16) and their starters;

perform starts cast, item and skill, a grenade throw and a thrown weapon; an attack goal with a vanished target is removed without the end step (AG2).

Companions in combat (ARC-WORLD-091, slice I9; checked against the exe, FO1–FO19, FO18–FO19 by this task): the companion rule (join, capture a target, hit an item or complain with a line by reason and −5 to the reaction toward the leader) and notifying direct companions in array order, combat orders of attack, stop and curse, the lines "taunt" and "on the verge of death" with marked rolls (FO16, FO17 fixed in both settings);

in the session the record of the companion rule (capture, focus, complaint).

The first fight in the AREA viewer (ARC-WORLD-092, slice I10, first part; checked against the exe, AH1–AH4): the host implements the world of hostility, morale and the executor, the attack event of the hero and NPCs (noise witnesses, the PC victim's response: combat mode, recording "who hit" and teams, reaction), the danger update through the setter, the start of an attack puts the attacker and the PC target into combat mode (node 5 of goal 19), the NPC approaches in real time and hits through the NPC hit in the session.

ARC-WORLD-2116: the attack event tells the followers of any leader, an NPC's too (0x4A9B80, the array of that leader), through the follower rule ([NLD7](../../research/ledger/npc-ai.md#npc-leaders-in-the-ai-host-built-arc-world-2116)).

NPCs fight in melee, with bows, firearms, thrown weapons, boomerangs, grenades and spells, in real time and in a round, flee, surrender, call for help and pull a sleeper out of bed; skills, potions, scrolls and wands are used; attacks play from the NPC's own ART (ARC-RENDER-4176, ARC-COMBAT-4061).

## Left

An NPC's casting effect and its skill animation are not drawn (no issue, FR-MAGIC-012, FR-CHAR-019).

## Documents

[AI plan](../../research/npc-combat-ai-plan.md), [AI host in the viewer](../../world/ai-host.md), [AI executor](../../world/ai-executor.md), [AI action goals](../../world/ai-action-goals.md), [AI support and magic](../../world/ai-support.md), [awareness](../../world/ai-awareness.md), [danger state](../../world/ai-danger-state.md), [hostility and targets](../../world/ai-hostility.md), [NPC morale](../../world/ai-morale.md), [companions in combat](../../world/ai-followers.md), [core of the AI loop](../../research/npc-ai-core-loop.md), [hostility](../../research/npc-ai-hostility.md), [morale](../../research/npc-ai-morale.md), [execution](../../research/npc-ai-execution.md), [scripts and dialog](../../research/npc-ai-script-surface.md)
