# [FR-SCENE-006](FR-SCENE-006.md), ARC-RENDER-6433

The underlay of an effect is drawn under every body of the view, its foreground over every body and its background right before its owner, in both rule modes, as the original numbers them ([R6433-1 to R6433-4](../../research/ledger/ARC-RENDER-6433.md)). Stage `walked-offset` checks it on the canvas, `AreaPartOrderTests` the order itself.

The order of several effects on one object: [ARC-RENDER-6439](FR-SCENE-006.ARC-RENDER-6439.md).
