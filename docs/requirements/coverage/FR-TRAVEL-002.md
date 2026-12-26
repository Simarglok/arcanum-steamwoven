# [FR-TRAVEL-002](../world-travel-runtime.md#fr-travel-002) — Travel changes the game time and reveals known areas

Status: Partial — in the viewer

## Implemented

The rules by the exe (ARC-RES-068) are implemented (ARC-WORLD-056): a path step every 62 ms, an hour of game time per sector, opening an area within its radius at each step, landing with binding to an area; the PC's known areas and the last opened one are in the session (schema 28).

The original's differences A1–A4 are rule mode switches.

In the viewer (ARC-UI-048) travel opens areas and moves the session clocks by a jump (game and animation time together, TL26); since ARC-DEV-127 (MIG12 S8) a step is an event of the session's real domain (the first after 50 ms, then every 62 ms of real time, `travel.step`), the frame step drives it, and it fires while the map is open (it is not a pause, game time goes between jumps too; Escape opens the menu over the map, and steps follow its pause, ARC-DEV-126) (smoke: Crash Site → Shroud Hills, 43 h, 2654 ms of real time);

the dialog action `mm` marks an area known in the same session, and the condition `ar` reads it from there (ARC-DEV-191, WT2).

The journey ends in a random encounter when its roll fires (ARC-WORLD-1159).

It starts only when the hero's running actions can be interrupted, and the hero's maintained spells end then and between segments (ARC-MAGIC-059).

## Left

No travel music (no issue, FR-WORLD-014).

A journey under way is not saved, as in the original.

## Documents

[World map in the viewer](../../rendering/area-map-mode.md#world-map-arc-ui-048), [travel rules](../../world/world-map-travel-runtime.md), [ledger WT1–WT13](../../research/ledger/world.md#world-map-travel-arc-res-068)
