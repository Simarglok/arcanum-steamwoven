# [FR-SCENE-013](../scene.md#fr-scene-013) — Scene obstacles are connected to the directed-step assessment

Status: Partial — in the viewer

## Implemented

The T0 step data of all maps the viewer opens, and the live actor layer (the PC and companions block each other), go into the route and movement.

The object state changed after T0 is recomputed for doors and windows in map mode (ARC-WORLD-051, ARC-DEV-209) and for destroyed or disabled containers and scenery (ARC-WORLD-065).

## Left

The step assessment does not see the blocking pieces a spell creates (Wall of Force, Wall of Stone; no issue, FR-SCENE-012).

## Documents

[Step data](../../world/area-step-assessment.md), [live actors](../../world/companion-follow-runtime.md#live-actors-over-t0-evidence-terrain-viewer-core)
