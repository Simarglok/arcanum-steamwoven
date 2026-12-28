# [FR-SCENE-006](../scene.md#fr-scene-006) — Overlap uses a consistent depth order

Status: Partial — in the viewer

## Implemented

Order by Y, X and ranks inside a cell, deterministic; walls in front of the actor fade by the original's check (ARC-RENDER-011); roofs cover what is under them (ARC-RENDER-022).

## Left

A faded wall under a faded roof is drawn translucent, the original leaves it out ([#6486](https://github.com/Simarglok/arcanum-steamwoven/issues/6486)). That a wall behind a nearer wall, a corner post or a door can cover the hero is as in the original ([R5784-1](../../research/ledger/ARC-RES-5784.md)).

The tie-break of equal ranks is a project policy, not the original's (no issue).

Reservation: the picture is not compared with the original's.

## Documents

[Area mode](../../rendering/area-viewer.md), [wall fade](../../rendering/terrain-viewer.md#actor-anchor-and-wall-fade-arc-render-011), [roofs](../../rendering/roofs.md)
