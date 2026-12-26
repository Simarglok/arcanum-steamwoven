# [FR-WORLD-013](../world.md#fr-world-013) — Changed map state survives leaving and returning

Status: Partial — in the viewer

## Implemented

The session's map-local layer survives leaving, returning and a quick save: taken items are not drawn, killed NPCs lie down, LF, NPC reaction and agreement, the companion's cell; T0 seeds for up to 200 maps.

Doors and containers broken by an attack (ARC-COMBAT-008: a destroyed door, a broken window, a spilled container, broken scenery and traps) are kept in the session, as are the NPC items dropped by a critical hit (ARC-COMBAT-009, they lie on its cell); the viewer hides destroyed and disabled objects, draws broken scenery and traps with their destruction ART, and spilled, dropped and placed items on their cell (ARC-RENDER-033; it does not draw the ART of a broken window);

Object directory (ARC-DEV-084, MIG6a): one "where is the object" query over all stores (`QueryObject`, `QueryObjects` (test seam)), the ids of a junk pile and a blood stain are no longer reused after dispersal and decay (schema 60); NPC and container lists, hero lists, placed and given-out items, junk piles and blood stains are moved to directory records (MIG6d-1..3, ARC-DEV-088, ARC-DEV-090, ARC-DEV-091), the other stores (ammo, weight, the "taken" mark) stay by kind;

scenery and eye-candy objects created from a prototype are map-local state (ARC-DEV-347, schema 85); transferring an item from the list of an NPC of another map (a companion carried from its home map: negative IN and theft) — ARC-DEV-087 (MIG6e), the item's origin is the map of its seed.

## Left

A busted window's art is not drawn (no issue, FR-SCENE-008).

The scripts of a corpse or container whose seed is another map's refuse the transfer (no issue; the installed cases are not counted).

The original's `.dif` is replaced by the session.

## Documents

[Session state](../../world/game-session-runtime.md#map-local-changes), [session inventory](../../world/inventory-runtime.md), [object directory](../../architecture/object-directory.md)
