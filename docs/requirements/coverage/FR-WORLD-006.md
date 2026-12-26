# [FR-WORLD-006](../world.md#fr-world-006) — Interior and cave topology

Status: Implemented

## Implemented

Transitions of any map from data: jump points, use teleports, tile scripts (`MapTransitions`, ARC-DATA-025); in map mode transitions inside a map and to another map work (ARC-WORLD-031), and use transitions behind conditions run their script (ARC-SCRIPT-015), as does every tile and sector script the player enters (ARC-SCRIPT-017);

the Crash Site cave is a separate map (ARC-WORLD-009).

Evidence: `QuestScenarioScriptTriggersRealDataTests` and the smoke stage `transfer`.

Since ARC-SCRIPT-3530 and the context census no installed tile or sector script line is outside its host's set.

## Left

Reservation: cases no installed script reaches are parked under [#4718](https://github.com/Simarglok/arcanum-steamwoven/issues/4718).

## Documents

[Transitions](../../world/map-transitions.md), [transitions in map mode](../../rendering/area-map-mode.md#map-transitions-arc-world-031), [transitions research](../../research/world-transitions.md)
