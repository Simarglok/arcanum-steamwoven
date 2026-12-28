# [FR-UI-007](FR-UI-007.md), ARC-RENDER-3085

At a fractional scale the pack's frames in the strips and item windows, once at rest, are drawn from copies made for their exact place on the screen, one texel per device pixel, so they are not filtered a second time ([page](../../rendering/terrain-viewer.md#direct-frame-warm-up-arc-render-3095)). Item pictures, press areas and the scales 1 and 2 are as before. The headless self-test holds the rule. The status does not change.
