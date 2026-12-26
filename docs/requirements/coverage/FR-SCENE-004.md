# [FR-SCENE-004](../scene.md#fr-scene-004) — Static images are tied to the coordinate and the frame hotspot

Status: Implemented

## Implemented

Instance coordinate, offsets and frame hotspot; portals by the wall hotspot rule (shift 40/20 and mirror).

Evidence: the headless map census `AreaMapCensusRealDataTests` opens every map through this placement.

## Left

Reservation: the portal hotspot rule is a source reading (F0) and the general placement is not checked in the executable.

## Documents

[Area mode](../../rendering/area-viewer.md), [portals](../../rendering/area-map-mode.md#what-it-does)
