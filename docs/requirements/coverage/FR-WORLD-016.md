# [FR-WORLD-016](../world.md#fr-world-016) — Safe transition error boundary

Status: Partial — in the viewer

## Implemented

A transition to a map that cannot be opened refuses at once with a reason (`DESTINATION_NOT_OPENED_IN_MAP_MODE`); a load failure before publication returns the source map with the same session; a quick load checks everything before replacing the session (ARC-WORLD-038).

The change-of-place request rules refuse on a map that cannot be opened before any write and before the screen fade (ARC-DEV-112, GI7); with ARC-DEV-113 a transfer to another map is written into the session only after the destination map is loaded, so a load failure leaves the session on the source map together with the companions (decision CD6; the time advance already made by a fade-and-teleport stays, as in the original).

## Left

No rollback once the new scene is published (no issue); the return to the source map after a failed load has no smoke (no issue).

## Documents

[Transitions in map mode](../../rendering/area-map-mode.md#map-transitions-arc-world-031), [quick save](../../rendering/area-map-mode.md#quick-save-arc-world-038)
