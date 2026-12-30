# [FR-SCENE-012](../scene.md#fr-scene-012) — The visual area does not substitute for a physical blocker

Status: Partial — in the viewer

## Implemented

The T0 step data is built from terrain, objects, walls and portals separately from the picture; the passability overlay shows the assessor's verdicts (ARC-RENDER-008).

Changes after T0 are taken into account for doors and windows in map mode (ARC-WORLD-051: the step takes their state from the session, NPCs read the same, ARC-DEV-209) and for destroyed or disabled containers and scenery (ARC-WORLD-065).

## Left

An object other than an NPC that is moved after the map load keeps the offsets of its data (NPCs are done: [#5144](https://github.com/Simarglok/arcanum-steamwoven/issues/5144)).

## Documents

[Step data](../../world/area-step-assessment.md), [overlay](../../rendering/passability-overlay.md)
