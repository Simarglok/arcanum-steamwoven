# [FR-SCENE-008](../scene.md#fr-scene-008) — A door/portal is drawn from its own data and state

Status: Partial — in the viewer

## Implemented

Doors are drawn in map mode with the frame from the T0 data (ARC-DATA-020); since ARC-WORLD-051 the door state is kept in the session, a door opens by a step or a click, closes by a click and is animated with the frames of its ART (1000 / fps ms per frame, LK10, LK11); a door destroyed by an attack is kept in the session, is not drawn and does not hold a step (ARC-COMBAT-008, ARC-WORLD-065).

The hero's keys (ARC-WORLD-123, `heroKeys`) and its followers' (ARC-WORLD-5755) open a lock; a walking NPC opens a door (ARC-DEV-209).

## Left

A window broken by an attack keeps its whole picture: its busted art is not drawn (no issue).

The key ring is no item ([#6249](https://github.com/Simarglok/arcanum-steamwoven/issues/6249), FR-ITEM-004).

## Documents

[Map mode](../../rendering/area-map-mode.md#what-it-does), [first house](../../research/first-building-evidence.md)
