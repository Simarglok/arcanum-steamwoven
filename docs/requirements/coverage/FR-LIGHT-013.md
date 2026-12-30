# [FR-LIGHT-013](../lighting-time.md#fr-light-013) — A separate Remastered visual profile

Status: Partial — in the viewer

## Implemented

The game has a relit look, a normal derived per sprite pixel and a dynamic point-light term for the map's and the carried lights: it is on exactly when the HD option is on, and Legacy is byte-identical with HD off. It began as the experiment ARC-RES-1978.

Tried on the night cities Tarant and Ashbury too (ARC-RES-2007).

ARC-RENDER-2060: the best variant (night-weighted) is a part of the one HD option (ARC-RENDER-2076 folded the separate HD lighting row into it; ARC-UI-2174 made HD one launcher row, Off/On, with the interface art and fonts).

**ARC-RENDER-2064:** in that look the four wisp kinds (the glowing-orb creature in four palettes, prototypes 28471–28474) glow softly in the sprite's tone, keyed by prototype and carried with the creature; Legacy is pixel-identical (stage `relight` with `ARC_RELIGHT_WISP_SHOTS=1`).

Owner decision 2026-11-15 (#2173, #2001 settled): go for the night-weighted look under the HD option (HD = interface + fonts + relit lighting), no-go for daylight and de-light;

**ARC-RENDER-2207:** the relit light list reads the animated lights at their animation pose (the object lights and lit eye candy were in it already), the 32-light cap and the view culling are recorded as decided ([area lighting](../../rendering/area-lighting.md#relit-look-light-sources-cap-and-culling-arc-render-2207));

a wisp's glow is a presentation difference of our own, the original lights nothing round a wisp; world frames stay 1x under the HD option (owner decision 2026-11-15; no HD world pack is planned, the N-times shader path is dormant and covered by the lab twin only, ARC-RENDER-2063).

**ARC-RENDER-2175:** a gate keeps it so even when a pack holds `sprite` or terrain-chunk entries: under HD every world frame draws Legacy (`WorldDormant`) while interface frames, fonts and the relit look still run; the old path returns only with the developer variable `ARC_HD_WORLD_SPRITES=1`.

**ARC-RENDER-2208:** the look has its own numbers for each surface kind and each kind of light source (`RelitTuning`): the original light keeps its brightness, the look adds relief ([area lighting](../../rendering/area-lighting.md#relit-look-numbers-by-surface-and-light-source-arc-render-2208)).

The relit ground has no seam and no flat normal at the borders of the terrain chunks and of their light-channel layers (ARC-RENDER-3451; stage `relight` with `ARC_RELIGHT_SCENE=seams` compares it pixel by pixel with the same ground as one texture on any lit map, ARC-UI-6762).

Status raised by ARC-RES-5366: the relit look ships in the game under the HD option (smoke stage `relight`), so the profile is no longer research only.

## Left

The Steam Deck run ([#2297](https://github.com/Simarglok/arcanum-steamwoven/issues/2297)).

A wisp made at run time does not glow (no issue).

## Documents

[Relighting experiment](../../research/relighting-experiment.md), [Decisions](../../architecture/decisions.md)
