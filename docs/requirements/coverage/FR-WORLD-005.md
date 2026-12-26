# [FR-WORLD-005](../world.md#fr-world-005) — Base sector data and its changes

Status: Partial — in the viewer

## Implemented

`.sec` of all five versions; `Rules\map.patch` is applied to mobile objects at every map open, as in the original (ARC-DATA-028, checked against the exe; `script N 0` under Steamwoven clears the slot, switch MP7, ARC-DATA-037); session changes (taken items, companion cell, NPC life) are a map-local layer on top of T0;

the scripts of a map's own sector files run on entry, and their slot is kept in the session (ARC-SCRIPT-017); since ARC-WORLD-081 the scripts of the main-map window's template sectors run the same way (plant generator 30285: herbs at the marker within 10 cells of the hero, created items in the session, schema 48; in Steamwoven at most 6 at the marker, in Original without a limit, checked against the exe PG1–PG13).

## Left

The original's own sector difference files (`.dif`) are neither read nor written: the session keeps the changes instead.

A script or event that changes terrain, a roof piece or a stationary light has no store (no issue).

## Documents

[Map catalog](../../world/map-catalog.md), [map.patch](../../world/map-patch.md), [map-local changes](../../world/game-session-runtime.md#map-local-changes), [template-sector scripts](../../research/template-sector-plants.md), [template-sector plants](../../world/template-sector-plants-runtime.md)
