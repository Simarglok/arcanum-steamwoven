# [FR-WORLD-007](../world.md#fr-world-007) — Explicit entrance/exit endpoints and direction

Status: Implemented

## Implemented

An endpoint with the destination map and cell from the data of any map; a return exit only by its own record; 151 unconditional cross-map paths on the installed game.

The guards of conditional use transitions are evaluated by their script (ARC-SCRIPT-014, SG1–SG6; in the viewer ARC-SCRIPT-015).

A script's loops, calls, focus groups and teleport run on the use, tile, sector, heartbeat and dialog hosts (`ScrAdmission`; the context census refuses no installed line), and an exit whose cell is blocked is approached from a usable cell (ARC-WORLD-4588).

Evidence: the smoke stages `transfer`, `roundtrip` and `talk-teleport`, `QuestScenarioMapChangeRealDataTests`.

## Left

Reservation: the refusal of a script or door transfer after its handoff has no origin fallback, not reached by the installed data (parked, [#5232](https://github.com/Simarglok/arcanum-steamwoven/issues/5232)).

## Documents

[Transitions](../../world/map-transitions.md), [cave](../../research/cave-transition-evidence.md)
