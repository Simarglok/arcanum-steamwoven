# [FR-TRAVEL-001](../world-travel-runtime.md#fr-travel-001) — Town-map and world-map build different routes

Status: Partial — in the viewer

## Implemented

The world-map route by the exe (ARC-RES-068) is implemented in the rules (ARC-WORLD-056, `WorldRoute`, `WorldJourney.AddWaypoint`): up to 30 points, a buffer of 5,000 steps by sectors, a straight step, a sector check (`WorldTravelSectors`: blocked by a script; its own file passes; otherwise a terrain block), a detour by search in a 16 × 16 window, binding a point to a known area.

In the viewer (ARC-UI-048) points are placed by clicking the map, the route is drawn, a refusal shows message 601.

The list of areas and an instant teleport to any of them exist only in debug mode (ARC-DEV-050, not gameplay): it does not change the session's rules and known areas.

Without debug mode the map window is in the original's look (ARC-UI-073, mode 5 window, WM1–WM94): the `mapmain` background, a 2000 × 2000 picture from 64 tiles of the module (`worldmap/smallmapchunks*.bmp`), buttons and a compass in their places, scrolling by arrows and the compass, Home centers on the party, a click places a point, icons of the party, areas and route points;

since ARC-UI-083 area names in the original's font, sector fields under the pointer, the area description and button hints in the message window, the "whole continent" view (buttons zoom and whole, Z, a click zooms in), the `Nav_Cvr` cover; since ARC-UI-085 choosing, binding and deleting points as in the original;

since ARC-UI-084 a player in a sector with a town map opens it (view 2: `townmap/` tiles, the whole map by `[w:1]`, fog, the party icon; WM65–WM94); debug mode keeps a diagnostic panel.

Town map (ARC-UI-092): up to 6 points (messages 610 and 611), the path check as in the original (WM110–WM125: closer than 32 cells by axes, the PC walk plan), deleting by Delete and the right button, Travel leads the PC to the first point like a click on the ground and then in turn (ARC-DEV-311, ARC-DEV-322, WM133–WM139: in both modes without a switch the route is one run of the goal table with a walk to each point; any failure or another action aborts the whole route, a click on the ground or the stick overwrites only the last point, and a second Travel doubles the route; the original's frame stack overflow is not reproduced, the ninth point is dropped);

the PC's companions are drawn on it (ARC-UI-093, WM81), town notes are added by pointing at a sign with the map flag and are drawn by icon 143 (ARC-UI-103, WM127), are kept in the session and saved (`story.townNotes`, schema 81, ARC-UI-104) (cells opened by walking exist since ARC-WORLD-122: schema 75, `RevealTownMapCell`);

(the pen is unreachable in the original, WM126; in Steamwoven the town map pen is turned on by `Q`, single-line text input, empty text deletes the note, ARC-UI-106; the same pen works in the map view and the continent view (ARC-UI-110, WM132): each view has its own list of notes in the session, `story.mapNotes`, schema 82).

The world-map point list as in the original (ARC-UI-085, WM95–WM104): a press chooses a point or places a new one, dragging only scrolls the view at the edge, release binds to a known area, the right button and Delete remove the chosen or the last one; deleting a middle point in Original leaves its steps in the route (WM97, switch `DeletedWaypointKeepsSteps`), in Steamwoven the route is replanned.

The right button in the continent view removes a point as in the window (ARC-UI-105, WM130; icon sizes measured, WM129); the world-map window is drawn by HD interface frames on premultiplied canvases, the `worldmap` smoke takes the HD pack with `ARC_AREA_WORLDMAP_HD_VERIFY=1` (ARC-UI-126); the world-map smoke runs after the map chain and counts areas learned in a dialog (ARC-DEV-320).

## Left

The points of a kept route cannot be taken back where no journey can start ([#6970](https://github.com/Simarglok/arcanum-steamwoven/issues/6970)).

## Documents

[World map in the viewer](../../rendering/area-map-mode.md#world-map-arc-ui-048), [world-map window](../../ui/original-windows.md#world-map), [ledger WM1–WM125](../../research/ledger/ui-audio.md#world-map-window-arc-ui-073), [travel rules](../../world/world-map-travel-runtime.md), [world-map travel](../../research/world-map-travel.md#route-wt5wt8)
