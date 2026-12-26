# [FR-CONTENT-002](../content-product.md#fr-content-002) — Resource and patch priorities are set by a verified profile

Status: Partial — in the viewer

## Implemented

The original's source order (tig.dat, game folder, `arcanum*.dat`, `data/`, module, `.patch0..9`), load phases (`ContentPhase`, checked against the exe); prototypes only from base sources.

## Left

The runtime records and the first-open flag of the original's content stack are not modelled (no issue; nothing in the installed game needs them).

## Documents

[Resource order](../../research/content-precedence.md), [lighting sources](../../rendering/area-lighting.md#sources-and-load-phases-arc-data-027)
