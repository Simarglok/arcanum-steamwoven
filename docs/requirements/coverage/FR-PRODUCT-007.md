# [FR-PRODUCT-007](../content-product.md#fr-product-007) — Late image improvements have separate boundaries

Status: Partial — in the viewer

## Implemented

Normal maps and a dynamic light term tried as an experiment (ARC-RES-1978, night cities ARC-RES-2007, walk cycle, Steam Deck estimate and Godot-native lights ARC-RES-2000) and its best variant shipped as a part of HD (ARC-RENDER-2060, ARC-RENDER-2076, ARC-UI-2174: on exactly with HD, one launcher row with the interface art, Legacy byte-identical; ARC-RENDER-2175: a gate keeps world sprites and terrain Legacy under HD even with a sprite pack, dormant behind `ARC_HD_WORLD_SPRITES=1`);

soft shadows, fog, weather, particles, water and smoother day/night are not started.

Status raised by ARC-RES-5366: one of the improvements, the relit look, is played with HD on (smoke stage `relight`).

## Left

The relit look's tuning is [#2208](https://github.com/Simarglok/arcanum-steamwoven/issues/2208) and [#3454](https://github.com/Simarglok/arcanum-steamwoven/issues/3454).

Soft shadows, fog, weather, particles, water and smooth day and night are not planned (no issue); HD world sprites are out of the plan (owner decision 2026-11-15).

## Documents

[Relighting experiment](../../research/relighting-experiment.md), [HD interface art methods](../../rendering/hd-interface-art.md)
