# [FR-LIGHT-004](../lighting-time.md#fr-light-004) — Empty hours and verifiable interpolation of scheme data

Status: Implemented

## Implemented

Empty hours are gaps, inner ones are filled by strict interpolation between anchors, the edges 0 and 23 are mandatory.

Evidence: the `LightSchemeParser` tests of the Data project.

## Left

The original's behaviour with several gaps and after a reload is deliberately not reproduced (project policy).

## Documents

[Lighting](../../rendering/area-lighting.md)
