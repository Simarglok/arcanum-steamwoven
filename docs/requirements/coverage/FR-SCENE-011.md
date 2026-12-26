# [FR-SCENE-011](../scene.md#fr-scene-011) — The roof hides/fades over the interior area without losing the hit/occlusion context

Status: Partial — in the viewer

## Implemented

A roof hides when the actor enters, fades by the wall check, covers the tiles and objects under it and blocks the click (ARC-RENDER-022); a body is covered by the tile it stands on now, so an NPC the AI host walked out of a roofed house is drawn and one that walked in is hidden (ARC-WORLD-2792, smoke `npc-roof`).

The original has no roof-hiding rule for a container inside a house (ARC-DEV-330, RF11): a container under a drawn roof is not selected from outside and is selected when the hero stands in that roof's band (the viewer follows this in both modes).

## Left

The original's saving of the roof state is not read (no issue).

Reservation: the picture is not compared with the original's.

## Documents

[Roofs](../../rendering/roofs.md#viewer-arc-render-022)
