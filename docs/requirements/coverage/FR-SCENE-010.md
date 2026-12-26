# [FR-SCENE-010](../scene.md#fr-scene-010) — The roof is read, drawn and keeps its piece topology

Status: Partial — in the viewer

## Implemented

Roof blocks of any map with frames and tints (ARC-RENDER-021), the rules for pieces, fills and fades checked against the exe (RF1–RF7); roofs are drawn in map mode (ARC-RENDER-022, smoke `tulla interior`); main-map windows read roofs (ARC-DATA-036) and draw them along the same map-mode path (ARC-RENDER-024).

## Left

The fill and fade state right after a load is not traced in the original (no issue).

The pinned Crash Site regression profile has no roofs; the game opens the main map window, which has them.

## Documents

[Roofs](../../rendering/roofs.md)
