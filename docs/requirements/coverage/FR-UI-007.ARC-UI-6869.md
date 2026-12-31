# [FR-UI-007](FR-UI-007.md), ARC-UI-6869

Every hardware, button and schematic art of the interface census has a kit part the owner accepted, and every kit part without a picture has a reason ([census](../../ui/steamwoven-interface-census.md), tables `docs/ui/steamwoven-kit-accepted.tsv` and `docs/ui/steamwoven-kit-not-made.tsv`). `tools/steamwoven_ui/kit/production_check.py` fails when a part or an art has neither. Nothing the player sees changes and the status does not change.

## Left

No picture is left to draw. The rings under a hovered creature are not wired to the HD pack's frames ([#6872](https://github.com/Simarglok/arcanum-steamwoven/issues/6872)). Lettering for other languages waits for them ([#3314](https://github.com/Simarglok/arcanum-steamwoven/issues/3314)).
