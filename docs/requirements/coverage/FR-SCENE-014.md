# [FR-SCENE-014](../scene.md#fr-scene-014) — Opening and closing a door are consistent with passability

Status: Partial — in the viewer

## Implemented

A door in the step data is resolved as the player's attempt to open it on T0: an open, broken or unlocked door passes; a jammed, held and always-locked door without a key blocks; leaving a building through a locked door is as in the original (ARC-RES-049).

Since ARC-WORLD-051, in map mode a door opens by a step through it or a click and closes by a click, and steps and the route take its current state in the session into account (ARC-WORLD-050, [contract](../../world/lock-state-runtime.md)).

Since ARC-DEV-138 (MIG13 S7) a door change is its own goal run on the animation list ([GT38–GT51](../../architecture/goal-table.md#the-s7-read-of-the-executable)): opening frame by frame (goal 70, the door is passable from the first frame), after 1.5 s a check of the opening (goal 72: in a round and with a live character or NPC on the door cell, closing is postponed by another 1.5 s), then closing frame by frame (goal 71);

the Esc pause stops the run; a door held by magic cannot be closed.

Since ARC-DEV-176 (S11d) a click on a door is the hero's goal 38 in the goal table: it leads the hero within range 2 (goal 8), turns into goal 11 (open) or 49 (close) and then into 12 or 50, which starts the door's own run; 2 action points for opening are charged in the use node; a click with lockpicks taken stays the previous intent (the skill is S12).

The hero's keys (ARC-WORLD-123, the `heroKeys` list in the session) are read by the open attempt; Since ARC-DEV-209 (MIG14 S3) NPCs open a closed door on their path the same way as the hero, by GT49: goal 11 with a 50 ms delay, then 12 and door run 70 (headless `QuestScenarioNpcDoorRealDataTests`); the NPC's route and step check read the live door state of the session.

Door runs are saved in the save since ARC-DEV-208 (MIG14 S2).

The unlock script of a door runs at its open attempt (ARC-SCRIPT-2860), a trapped door meets its trap (ARC-WORLD-1581) and an NPC's own keys open an always locked door (ARC-AI-4171), and a follower's keys open doors for the hero (ARC-WORLD-5755).

## Left

The key ring as an item ([#6249](https://github.com/Simarglok/arcanum-steamwoven/issues/6249), FR-ITEM-004).

## Documents

[Step data](../../world/area-step-assessment.md#whole-maps-arc-world-018), [ledger: leaving through a locked portal](../../research/ledger/world.md#leaving-a-building-through-a-locked-portal-arc-res-049)
