# [FR-WORLD-003](../world.md#fr-world-003) — Loading and eviction of neighboring sectors

Status: Partial — in the viewer

## Implemented

Main-map windows around any sector (3×3 and a ring, ARC-DATA-032), generation of sectors from terrain templates (ARC-DATA-031): generated sectors are drawn, walked and lit in the window (map smoke in the fully generated sector (1384, 239)); the original's 16-sector cache with LRU and 3×3 preload is researched (ARC-DATA-030, checked against the exe).

The session's sector cache model as pure rules without a call (ARC-DEV-102, MIG9 S2): 16 slots, eviction of the lowest age, an eviction history of 32 entries, the fold decision (no entry, a different game day, or at least 3000 ms), checked against the exe.

In the viewer the window follows the actor (ARC-RENDER-024): 16 cells beyond the central sector (`StreamMargin`), the window around the actor's sector is loaded in the background and replaces what is shown in one publication, with the session and companions (smoke stream).

The window's inventory seed is marked as window-scoped: an item the hero takes outside the window does not block the binding, and the row of the earlier seed is kept (ARC-COMBAT-024, smoke dead-window).

The session holds the residents of the open map (all mobile objects of the map, RL1) with an index by sector and answers a request for the residents of any sector, loaded or not (ARC-DEV-103, MIG9 S3).

The session holds the sector cache of the open map and folds a loaded sector (ARC-DEV-104, MIG9 S4): every non-destroyed NPC of the sector gets an immediate AI tick, with a wake-up mark when there is no entry or the sector has been absent for 3 s or more; folding across midnight after a short absence is a bug of the original (CX7), kept under the Original setting.

The viewer opens the residency and the cache of the whole map when it builds the AI host, preloads 3×3 sectors around the hero and touches the hero's view square every frame.

Whole maps open a residency (74 of 80 interiors on the installed game; the other six have no inventory seed) and so does the main map (below); on a whole map with more touched sectors, a far NPC of an unloaded sector now finishes its tick chain until a touch folds its sector (as in the original, RL16, RL17).

The main map opens a residency (ARC-DEV-118, MIG9 S5b): the whole list of its 7399 mobiles is read from the aggregate with map.patch applied (World, `WholeMapMobileRows`; bound of 16 384 rows), the sector cache is opened at the size of the map, and a window shift does not reset the cache.

A sector terrain port (`ISectorTerrain`, `ContentSectorTerrain`: rows and walkability of one sector from the content stack), a chart of loaded sectors (`LoadedSectorChart`) for the AI host: the window's sectors are given from its own data, the others are read in the background (about 2.5 s per sector).

Waypoint steps and standing-point steps at a marked tick work since ARC-DEV-117 (S4b); emptying the cache before a teleport-spell request or a world-map landing, and the 3×3 preload after a change of the hero's place, are called by the session (ARC-DEV-114, MIG11 S3); the sector eviction history is saved in the save and restored (ARC-DEV-106, MIG9 S6, schema 68, checked against the exe, CX10, CX11): the save puts an entry with the save time on every loaded sector, loading hands the history to the cache, so a sector from the save is not folded with a mark after loading;

writing a save entry into the live history is a bug of the original, kept under the Original setting.

The window load runs on a worker and its cost was cut (ARC-RENDER-3414, ARC-WORLD-3459, -4984, -5149, ARC-RENDER-3458, -5115).

## Left

The main-map window is loaded and replaced as a whole; the swap still holds the main thread for a moment ([#3458](https://github.com/Simarglok/arcanum-steamwoven/issues/3458), [#5116](https://github.com/Simarglok/arcanum-steamwoven/issues/5116)).

Six whole maps without an inventory seed have no resident rows (no issue).

The light hour the session keeps per sector is not drawn: the view is lit by the clock hour (no issue).

## Documents

[Main-map windows](../../world/whole-map-plans.md#window-plans-arc-data-032), [generated sectors](../../world/map-catalog.md#generated-sectors-arc-data-031), [main-map streaming](../../research/main-map-streaming.md)
