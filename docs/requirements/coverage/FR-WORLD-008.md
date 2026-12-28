# [FR-WORLD-008](../world.md#fr-world-008) — An endpoint fires by world state, not by the screen

Status: Partial — in the viewer

## Implemented

A jump point and a tile script fire on the cell the actor entered, in step order (also with several steps per frame), and use fires on an object within 2 cells (since ARC-DEV-174, S11b: a click on such an object is the hero's goal 38 `ag_use_object` in the goal table: node 1 writes the range, node 2 checks `distance <= 2` or leads the hero by goal 8 into range, node 4 asks for the use, which is applied at a safe point of the frame);

one transition at a time.

Tile scripts fire for the player, for companions following the player (ARC-SCRIPT-046) and for NPCs led by the AI host: step, discard, route transfer (ARC-DEV-206, stage `npc-tile`); companions discarded by the AI host too (ARC-DEV-298); float line (23) in tile scripts (ARC-DEV-298, stage `tile-ghost`: Brego's ghost in the cave);

for guests from another map (steps and arrival cell), for the jump of a catching-up companion and its transfer to a waypoint too (ARC-DEV-328, ledger TG9), and for a carried follower whose body row lies outside the shown window, such as Virgil recruited elsewhere on the main map: the party's template row answers the run's host (ARC-SCRIPT-2788), and a refusal names the failed clause (row, type or map);

for a former companion's return to its home map (the saved "teleported" marker, schema 86: the cell script fires when the map opens) and for the arrival cell of the player itself after a map change, a world-map landing and a teleport on the same map too (ARC-DEV-351; on the same map the jump point and the teleport of the arrival cell ask for nothing, as in the original, where a request during a change of place is rejected; on a map change they fire);

they also fire for a creature created by script action 52 or one that appeared from a dropped creature item (ARC-DEV-402; location notice on creation: ARC-DEV-371, slice E1-c3, ledger TG9 and PG14, stage `script-critters`; the script runs after the whole launch, not inside the action).

## Left

Nothing known: the tile script of a summoned creature (ARC-MAGIC-053) and of the companions of a teleport on the same map (ARC-SCRIPT-2959) runs.

## Documents

[Transitions in map mode](../../rendering/area-map-mode.md#map-transitions-arc-world-031)
