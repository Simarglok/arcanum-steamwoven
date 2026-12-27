# [FR-WORLD-014](../world.md#fr-world-014) — Transition from the world map to the local world

Status: Partial — in the viewer

## Implemented

The main map (2000×2000 sectors, templates, cache) and transitions are researched; main-map windows are loaded in data and opened in the viewer (ARC-RENDER-024).

The translation of a world-map pixel into a place (0x561800) and the landing place bound to an area (0x5649F0) are implemented by the exe ([ARC-WORLD-056](../../world/world-map-travel-runtime.md), [WT6, WT12](../../research/ledger/world.md#world-map-travel-arc-res-068)).

In the viewer (ARC-UI-048) the `W` key on the start map opens the world map (a diagnostic panel in debug mode and without a game folder; the window in the original's form is at the end of the cell): the end of the path loads the main map around the landing place, with the session and companions; with ARC-DEV-115 (MIG11 S4) the landing is a change-of-place request of the hero (caller WorldMapLanding, flag 0x20): the session builds the move list and writes the hero, and loading the window around the place puts the hero on an admitted cell.

With a game folder the world map is a window in the original's form (ARC-UI-073: art 138, a 501 × 365 view onto a 2000 × 2000 picture, scrolling, area markers with names, continent view and zoom ARC-UI-083, town map with fog and walked cells ARC-UI-084, ARC-WORLD-122, waypoints ARC-UI-085, ARC-UI-092, ARC-UI-105, town-map notes ARC-UI-103, ARC-UI-104 and the Steamwoven pen `Q` in the form of a map, continent and town ARC-UI-106, ARC-UI-110, schema 82);

on another map `W` opens only in debug mode or when the hero stands in a sector with a town map.

Random encounters stop a journey (ARC-WORLD-1159, FR-TRAVEL-003). It plays the original's travel music, and no NPC acts while it runs, as with the original's hidden party (ARC-UI-5757). Its start ends the followers' fights and every end of it lets them attack again ([#6313](https://github.com/Simarglok/arcanum-steamwoven/issues/6313)).

## Left

A journey under way is not saved, as in the original.

Reservation: parity with the original is not observed side by side.

## Documents

[World map in the viewer](../../rendering/area-map-mode.md#world-map-arc-ui-048), [travel rules](../../world/world-map-travel-runtime.md), [main-map streaming](../../research/main-map-streaming.md), [transitions](../../research/world-transitions.md)
