# [FR-PRODUCT-003](../content-product.md#fr-product-003) — Independent camera, follow and controlled zoom

Status: Implemented

## Implemented

Follow/Manual, LT/RT zoom and exact 1/2/3× steps, saved zoom; on the main map at a far zoom an overview of the terrain in type colors is visible beyond the window (ARC-RENDER-034).

The view scrolls as the original's and the Home key centres it (ARC-UI-100, -101, ARC-INPUT-1122); under the HD option the world zoom is a launcher choice (ARC-UI-3059).

A map load, a landing or a window that centres the view does it once; a mouse walk after it does not move the view, as in the original (0x433640, ARC-INPUT-6383).

Evidence: the smoke stage `hover` and the camera tests.

## Left

Reservation: there is no free camera away from the hero, as in the original.

The view on walks with a gamepad is [#4868](https://github.com/Simarglok/arcanum-steamwoven/issues/4868).

## Documents

[WORLD zoom](../../rendering/terrain-viewer.md#world-camera-zoom-arc-gpad-004)
