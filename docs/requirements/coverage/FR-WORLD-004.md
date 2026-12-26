# [FR-WORLD-004](../world.md#fr-world-004) — World continuity when crossing a sector edge

Status: Partial — in the viewer

## Implemented

The map is loaded with all core sectors into one chart; the actor walks across sector borders (9 sectors outdoors, up to 79 in an interior) over the same step data.

On the main map the window shifts with the actor since ARC-RENDER-024, and walking holds its goal across shifts (smoke stream; walk smoke to Shrouded Hills — 72 shifts, ARC-WORLD-042).

The AI host is not recreated on a shift (ARC-DEV-119, MIG9 S5c): it receives the scene of the new window (`Rebind`), goal runs and NPC positions are kept; a window move keeps the music (scheme player, voices and followed sector stay) and the view's place (ARC-RENDER-3129, SN39).

## Left

A window shift waits while a transition, an approach, combat mode or an open panel lasts (project policy, no issue).

The hitch of a shift: [#3458](https://github.com/Simarglok/arcanum-steamwoven/issues/3458), [#5116](https://github.com/Simarglok/arcanum-steamwoven/issues/5116).

## Documents

[Step data](../../world/area-step-assessment.md#whole-maps-arc-world-018), [map mode](../../rendering/area-map-mode.md)
