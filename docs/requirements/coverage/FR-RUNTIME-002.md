# [FR-RUNTIME-002](../world-travel-runtime.md#fr-runtime-002) — Actor goals control actions and interruptions

Status: Implemented

## Implemented

Host goals: route to a cell, approach to an object, attack with an approach to range, companion following; the stick and quarantines interrupt the route.

With MIG13 S2 (ARC-DEV-131) the pure rules of the original's single goal table are merged in without a caller: 87 goal types and their descriptors (priority, no-interrupt, carry, counted), interrupt levels 0–6 against the current goal, a table of 216 runs (descriptors, queues by first and by all runs, run interrupt, all runs of an owner and sweeps, kill, insert at the bottom, in-place destination shift, count of significant goals) and the start rules (gate, duplicate, levels, refusals).

With MIG13 S3 (ARC-DEV-132) the session holds the table: start, interrupt, kill and queries go through it, the first step is placed after 5 animation-clock units, the next after the frame delay ×8 from the current clock value, each run end removes its step by slot and number, a map change ends all runs at level 6;

the table and steps were not saved in S3 (schema 70; runs are saved since MIG14, see below).

With MIG13 S4 (ARC-DEV-134) NPC goals are runs of the session table: the AI host starts them in the table (and from inside the AI tick pass), the frame step gives their urgent steps to the host, and the single world stepper (`GoalStepper` in `Arcanum.World`) drives their nodes through the interpreter of the AI executor (26 goals), the limit of 100 nodes, the ends and the idle restart;

priorities are taken from the descriptors, `RunOf` and `AnimationRunning` read the table.

With MIG13 S5a (ARC-DEV-135) AI host interrupts are a table rule, not a reset: a goal start goes with the plan of its starter (level 3 for walk, run, follow, attack, throw and divergence, for the others the goal's priority), a run whose current goal has priority 4 or 5 refuses the interrupt and is kept, a no-interrupt goal stays, the end nodes of each end outside the stepper run once without the approach hook, the idle restart and the action point charge;

the tick's long path and the companion's catch-up interrupt at level 4, the companion's leaving at 5, destroying an object kills the runs; a round start is a sweep of the session table at level 3 and an interrupt of the participants' runs; the AI pre-check is the priority of the main run (the overlay is not the main one);

an overflowing table is bypassed by the stepper head (the flag does not clear on map change, as in the original); the long path and NPC transfers ignore the interrupt answer, as in the original; the second pass of the end nodes (Q2) is read — distinguishable only at the return of a thrown hero item (goal 37).

With MIG13 S5b (ARC-DEV-136) the round goes by the table: the session calls the round callback "all significant animations finished" (0x4B7080) after each slot release after which there are no significant goals (a significant goal is priority at least 2, without the no-interrupt flag and not "not counted"; the call is per released run, the stops of a round start do not call it), the callback feeds the stall detector (the same participant twice in a row with the same points is a forced spend) and asks for a turn-based combat event (after 2 ms, one in the queue);

`CompleteCombatActions` became the event handler (0x4B7150) and observes nothing; the viewer no longer asks for the event every frame.

A goal run in a round for a non-current participant gets its first frame after 1 animation-clock unit instead of 5 (TL41); the table's start gate refuses the six gated starters (walk, run, follow, attack, throw, divergence) for a non-current participant; the checks of an equal goal and the executor aliases (attack, follow, throw) read all NPC runs.

ARC-DEV-137 (MIG13 S6): NPC stun 57, knockdown 62, get-up 63 and death 31 are table runs (the session starts them from the NPC life step, the AI host steps the nodes by ART, the stun count decreases by 3 per skipped round turn, the attack goal preparation raises the NPC with the real goal 63; checked against the exe, GT26–GT37).

ARC-DEV-272: the end of a run at the hero (a table step) and the end of an NPC push call idle restart 0x4B4320 (the hero's and NPC's fidget is a notification, no ART is drawn).

With MIG13 S7–S13 doors became table runs (ARC-DEV-138), the spell projectile and the item projectile (ARC-DEV-139, 140), NPC knockback (ARC-DEV-141; companions and the hero — ARC-DEV-285 and 287, the read ARC-DEV-286), scenery loops and effect overlays (ARC-DEV-142..144), and for the hero — walking and turning (ARC-DEV-145..150, 163), talk, use, pick up and door by click (ARC-DEV-169, 174..177), attack (S12a, ARC-DEV-181), throw (S12b, ARC-DEV-182), spell (S12c, ARC-DEV-183), pickpocket (S12d, ARC-DEV-184) and lock picking (S12e, ARC-DEV-185), stun, knockdown and death (S13a and S13c, ARC-DEV-187, 189; "hold" is read in ARC-DEV-188);

tails: the hero's Shift attack (ARC-DEV-270), a hit on the hero ends the dialog (ARC-DEV-271), the hero's idle restart (ARC-DEV-272), the NPC ranged attack, arrow flight, ammunition, line-of-fire redirection (ARC-DEV-273, 282, 283, 284).

With MIG14 (ARC-DEV-208 and 210: the run table and spell runs, schemas 72 and 73; ARC-DEV-288..290, 317..319, 321; schemas 80–84, now 87) the runs of the active map are saved: projectiles and spells, the hero's walking, turn and states, his attack, throw, spell with a queue, talk, use, pick up, lock picking and pickpocketing (a loaded run is rebuilt from the saved cell).

The hero's stun, knock-down, death, fidget, skills, item uses, throws and casts are runs of the table, saved with it (ARC-DEV-187, -189, -208, -318, -319, ARC-COMBAT-4099).

Evidence: the goal rule tests, `QuestScenarioSavedRunsRealDataTests` and `QuestScenarioHeroKnockdownRealDataTests`.

## Left

Reservation: two bridges stand in for a round's callback of an idle hero (`AreaCombatRound`), with no visible difference.

## Documents

[Click route](../../world/click-route-runtime.md), [hero attack](../../world/hero-attack-runtime.md), [goal table](../../architecture/goal-table.md) With MIG13 S14a (ARC-DEV-231) scripts start goals: the actions "walk to" (69) and "run to" (74) are requests to the AI host, which starts goal 7 or 55 (movement gate, the found move is retargeted in place, the run flag at encumbrance below 4);

executable read GT154–GT167.

The other actions (animation 62, fatigue recovery 76, pickpocketing 115, spells, attack stop and "lie down") are the next slices.

With MIG13 S14b (ARC-DEV-233) also "perform animation" (62: goals 0, 60 and 51 with the read GT168–GT182) and "heal fatigue" (76: through the session life step, the get-up by the state starter) as script requests.

Pickpocketing 115, casts, attack stop and "lie down" are the next slices.

With MIG13 S14c (ARC-DEV-234) "steal 100 coins" (115) starts the thief skill goal 33 if the victim has at least 100 coins; the coin transfer itself in goal 86 for an NPC is not ready yet.

With MIG13 S14e (ARC-DEV-236) "lie down" (93) interrupts the NPC's runs at level 4 and puts it into the fall pose; script casts (48, 61, 118, 121, 122, 136; ARC-DEV-241, S14f) go through the caster without cost with the flags "free" and "no resistance" and start the NPC spell goal; a cast on behalf of a PC (ARC-DEV-244, S14h) goes through the same caster entry and plays the hero spell goal in the viewer, like a click (queued under a playing cast; a check refusal is silent);

damage actions (60, 138) and HP healing (75) are executed for the PCs and NPCs of the current map (ARC-DEV-243, S14g; without an attacker, without armor and difficulty, 138 without resistance; damage to doors and containers is not ready); fire damage wears out the torso armor by 10 and a led PC that fell below 20 % gets the "near death" line (ARC-DEV-245, S14i; the line is only in the log, the victim's point 0x17 script cancels the script's damage (ARC-DEV-254, S14j); since ARC-DEV-261 (S14m) it is asked also by hero and NPC strikes, NPC throws, spell damage, burning, traps and the collision at knockback (a script veto cancels the damage step; kill, poison, acid and strike rebound do not ask)).

Gold theft by an NPC thief (action 115, goals 33 → 86) takes up to 100 coins from a PC or NPC by the check of its own thief skill; a noticed failure runs the victim's script (point 11) and an attack event (ARC-DEV-246, S14l; the thief's alignment and the "stolen" mark are not modeled).

A grenade thrown by an NPC (a universal item by the AI grenade step) flies as a projectile to the target and at the end of the flight starts the item event "attacks place" with the thrower as the parent (ARC-DEV-258, S14n); a grenade thrown by an NPC explodes and destroys itself, like a hero's grenade (an NPC's lying item from its list is known to the cast host, ARC-DEV-262); the throw check against the hit creature and the item's own strike are not ready yet.
