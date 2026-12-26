# [FR-SCENE-001](../scene.md#fr-scene-001) — The scene accounts for each source type separately

Status: Implemented

## Implemented

The map snapshot accounts for terrain, facades, statics, walls, portals and roofs separately; every entry is a visible element or a typed status; Crash Site outdoors and all 80 interiors publish a full snapshot; the main map does so in windows along the same path (ARC-RENDER-024; the census ARC-RENDER-027 publishes all 81 maps without a failure).

The grasses of generator 30285 of the template sector are created and drawn since ARC-WORLD-081 (created items on the ground, at most 6 per marker in Steamwoven); objects created during play: items, junk piles, blood pools, projectiles and, since ARC-DEV-347 (E1-a, schema 85), scenery and eye-candy objects by prototype (the session creates, deletes and saves them; the viewer draws scenery and selects it as a junk pile, prototypes that are transparent to clicks are not selected); creatures by prototype, by a script, a generator, an encounter or a Summon (ARC-DEV-359, -371, ARC-WORLD-1157, -1159, ARC-MAGIC-053).

## Left

Reservation: the main map holds a 3×3 window with a ring around the actor; past it only a terrain overview is drawn (ARC-RENDER-034), which the original's fixed view never shows.

A wield asks the art file test for an NPC (ARC-RENDER-5131) and for the hero (ARC-RENDER-5417).

## Documents

[Map plans](../../world/whole-map-plans.md), [Area loader](../../world/area-loader.md), [ART gaps](../../research/whole-map-art-gaps.md), [created scenery](../../architecture/object-directory.md#e1-a-created-scenery-and-eye-candy-objects-arc-dev-347)
