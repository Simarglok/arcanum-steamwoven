# [FR-LIGHT-005](../lighting-time.md#fr-light-005) — Hourly scheme application

Status: Implemented

## Implemented

The hour's pair is applied discretely by the whole game hour; the revision changes only when the hour or the scheme changes; the viewer recomputes after every clock change.

Evidence: `AmbientLighting` tests and the smoke stage `sleep`, which holds the hourly change while a rest runs.

## Left

Reservation: the hour change is watched by the frame, not by the original's hourly event; the player sees the same step.

## Documents

[Lighting](../../rendering/area-lighting.md)
