# [FR-NAV-004](../world-travel-runtime.md#fr-nav-004) — A path segment limit does not become the limit of the whole target

Status: Partial — in the viewer

## Implemented

Segments of 8 steps with replanning up to the goal; search in a 64×64 cell window; a goal farther than the search window goes by a corridor through the whole source (ARC-WORLD-042; a corridor leg the local request cannot find is walked on the corridor's cells, not on the straight line, ARC-DEV-2100), a long path on the main map goes by its windows.

Since ARC-WORLD-060 checked against the original (LR1–LR8), since ARC-WORLD-073 the route is the original's walk: a common path request with item drop-out, budget min(4·d+5, 200) for each plan, a straight-line retry for the PC, the attack approach as in the exe (AP1–AP7).

A corridor beyond 32 cells is a rule mode switch (ARC-WORLD-072: in Original a click beyond 32 cells does not move, LR4/LR7); outside combat NPCs do not obstruct the path in both modes (owner decision 2026-10-21), stopping before the last step of a segment is a switch (in Original it is on), since ARC-WORLD-074 the hero passes through the cell of an NPC and a companion outside combat;

since ARC-WORLD-075 so does a companion outside combat (in Original after stopping before a creature it builds the path again, LR10–LR11), companions in the viewer join the hero's combat (ARC-WORLD-115).

## Left

A click is a goal only inside the loaded window of the main map (no issue; a far town-map travel goes by its waypoints).

A burning tile or a known trap adds no cost to the route (no issue).

## Documents

[Click route](../../world/click-route-runtime.md), [path study](../../input/arcanum-pathfinding-study.md)
