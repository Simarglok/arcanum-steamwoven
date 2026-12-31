# [FR-LIFECYCLE-002](../ui-media-lifecycle.md#fr-lifecycle-002) — Save, list, overwrite, delete and preview

Status: Partial — in the viewer

## Implemented

The save list by the original's rules (ARC-UI-010, checked against the exe, SL1–SL8): the auto slot F7 "Auto-Save" and numbered slot0000..9998 (a new one is the largest number +1, refusal at 9999), the list "the auto slot first, then the newest first by file date", save and load windows from the palette with a description, details (hero, level, location, game time) and a 468×300 preview as in the original, overwrite and delete with confirmation, the auto slot is not deleted, F8 loads the newest save;

the original's messages in the message window (ARC-DEV-168, SL9–SL11): F7 writes "saving" and "saved" (hints, not stored), a load (F8, the window, the last save) writes a stored record of success or failure, the save window a record of success or failure; atomic writing of the snapshot (ARC-WORLD-011), in map mode its own folder (ARC-WORLD-038);

a save on the main map outside the shown sector window loads with the window moved to the save's cell (ARC-WORLD-120); F7 with the theft window open (ARC-DEV-323, SL12): the window does not take the key, the first of the two lifted modes closes the window, then the save goes (a theft in progress is saved).

The save and load windows have the original's look, list rows, picture, details, scroll bar and lens (ARC-UI-062, -067, -3510, -3511).

## Left

F7 does nothing over the world map, logbook, sheet, schematics, reading and sleep windows; the original closes the world map and saves, the others are not read ([#6918](https://github.com/Simarglok/arcanum-steamwoven/issues/6918)). Over the inventory family it saves ([FR-UI-003](FR-UI-003.ARC-UI-6914.md)).

## Documents

[Save list](../../world/game-session-runtime.md#save-list-arc-ui-010), [windows](../../rendering/terrain-viewer.md#save-list-arc-ui-010), [save slot](../../world/game-session-runtime.md#save-slot-arc-world-011), [quick save in map mode](../../rendering/area-map-mode.md#quick-save-arc-world-038)
