# [FR-COMBAT-011](../combat-magic-tech.md#fr-combat-011) — The combat interface shows the mode, AP and the queue

Status: Partial — in the viewer

## Implemented

Combat mode and Fatigue in the status line, the attack cursor, the hit outcome; the hit chance and penalty icons in the combat panel when pointing at a creature in combat mode (ARC-UI-124).

In a turn-based round the 20 action-point lamps (points left, the previewed action's cost, the shortfall; three running lights on another participant's subturn, CH2–CH5) with the cost the action under the pointer previews (CH14), and the list of the round's participants with the current one marked, in the Steamwoven rule mode only (ARC-UI-1114).

The lamps and the end-turn button have the original's art and places (ARC-UI-1888), and the hidden bar has its compact action-point gauge (ARC-UI-3928).

## Left

The lamps preview no cost of an item, spell or skill on the cursor (no issue, 0x557370).

The original shows no queue (CH6).

## Documents

[Hero attack](../../world/hero-attack-runtime.md), [combat mode in the viewer](../../rendering/terrain-viewer.md#combat-mode-arc-combat-004), [action points and turn order](../../rendering/terrain-viewer.md#combat-action-points-and-turn-order-arc-ui-1114)
