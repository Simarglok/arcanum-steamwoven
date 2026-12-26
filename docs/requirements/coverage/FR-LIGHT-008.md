# [FR-LIGHT-008](../lighting-time.md#fr-light-008) — Sector stationary light sources

Status: Partial — in the viewer

## Implemented

The sectors' light records from the strict snapshot, light ART through `art/light/light.mes`, OFF, DARK, tint; a grid for terrain, object color for bodies, a wall gradient; on the installed game 76 interiors and the cave are lit (ARC-DATA-039: animated light ART is read with all its frames; since ARC-RENDER-031 it is animated: a frame every 1000 / fps ms with a frame shift; the 0x40 "no shadow" flag is admitted).

## Left

A saved change of a stationary light and the light of a neighbouring map are not modelled (no issue).

Reservation: the pace of animated lights and the rounding are not compared with the original's.

## Documents

[Cave and sector light](../../rendering/area-lighting.md#cave-ambient-and-stationary-sector-lights-arc-render-012), [light on all maps](../../rendering/area-lighting.md)
