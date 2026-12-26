# [FR-WORLD-011](../world.md#fr-world-011) — Exact arrival and readiness of neighboring sectors

Status: Implemented

## Implemented

The actor stands exactly on the authored arrival cell if the step data allows it (the original places without a check, W9), otherwise by the map start rule; the camera is on the actor; the map is loaded before the first frame; on the main map a 3×3 window with a ring around the arrival sector is loaded before the first frame (ARC-RENDER-024).

The original's sector cache (16 slots with LRU) is held by the session separately (ARC-DEV-104), and its 3×3 preload after a change of the hero's place is a step of the request (ARC-DEV-114).

Evidence: the smoke stages `transfer`, `stream` and `roundtrip`.

## Left

Reservation: the arrival window is loaded as a whole, not sector by sector.

## Documents

[Transitions in map mode](../../rendering/area-map-mode.md#map-transitions-arc-world-031)
