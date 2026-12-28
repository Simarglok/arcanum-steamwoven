# [FR-SCENE-002](../scene.md#fr-scene-002) — Each static object gets a verifiable chain to the frame

Status: Implemented

## Implemented

The chain instance → prototype → ART → frame → palette for every object; ART names and fallbacks (`art/missing.dat`, `badart.art`) as in the original (ARC-DATA-023, checked against the exe); failures carry an index.

The frame of animated scenery (fire, torches) changes on the original's cycle on whole maps and main-map windows (ARC-RENDER-035, checked against the exe AS1–AS7).

A scenery whose art a script's change art number changed is drawn from the new art in place of its T0 body (ARC-SCRIPT-1735, ledger [AN1–AN9](../../research/ledger/scripts.md#change-art-number-arc-script-1735-e5-a-tail): the session's object art field, frame 0, only when an ART file names the id; smoke stage `object-art`).

Scenery fire damages by the target's run (ARC-DEV-144, S9c: goal 77 — 3 fire, other burning — 1 ordinary damage); The loop of a changed scenery's new art (ARC-RENDER-1781, ledger [AAR1–AAR6](../../research/ledger/world.md#an-animated-scenery-whose-art-changed-arc-render-1781)): several frames animate, one frame is still, the old art's loop stops (smoke stage `object-art`);

its hover and pick shape are those of the art it shows ([#5782](https://github.com/Simarglok/arcanum-steamwoven/issues/5782), smoke stage `object-art`). a door, window or container takes a new art closed, drawn from the art id with the session's frame, the open lid included (ARC-SCRIPT-1778, ledger AD1–AD5); an item takes a new ground and flight art only (ARC-SCRIPT-1779, ledger AN10–AN12; the inventory art is another field and stays).

The loop's ambient sound plays (ARC-RENDER-1126).

## Left

A unique NPC takes no new art: no installed script asks for it (ARC-SCRIPT-1780).

Reservation: the art names of tile scenery are a source reading (F0, MA8).

## Documents

[Map plans](../../world/whole-map-plans.md), [ART gaps](../../research/whole-map-art-gaps.md), [animated scenery](../../rendering/area-map-mode.md#animated-scenery-arc-render-035)
