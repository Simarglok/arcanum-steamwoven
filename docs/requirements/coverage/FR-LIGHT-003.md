# [FR-LIGHT-003](../lighting-time.md#fr-light-003) — Hourly ambient color scheme

Status: Partial — in the viewer

## Implemented

The scheme by id from the module data through the content stack, 24 outdoor/indoor pairs, strict parsing with a typed refusal; works on 78 of the 80 map-mode interiors, outdoors and in the cave; 2 interiors are drawn without light (`MapNotCatalogued`; a sector older than the scheme word takes the map default, ARC-RENDER-4653), but since ARC-WORLD-057 they have a session with the module clock;

animated light ART and the 0x40 flag have been read since ARC-DATA-039.

ARC-UI-1737: the player's brightness (OH1, 0–9) is the final colour multiply 1.0 + 0.1 × value over the whole picture, interface and fades included, hidden at 0 (today's picture byte for byte); checked by the options smoke's pixel comparison.

## Left

Two interiors that are not in the module's map list are drawn without light; no transfer leads to them (no issue).

Reservation: the night look and the rounding are not compared with the original's.

## Documents

[Lighting](../../rendering/area-lighting.md), [light sources](../../rendering/area-lighting.md#sources-and-load-phases-arc-data-027)
