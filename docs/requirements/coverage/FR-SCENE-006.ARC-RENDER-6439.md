# [FR-SCENE-006](FR-SCENE-006.md), ARC-RENDER-6439

Of several effects on one object the parts lie in the order of the places they took in the object's lists, in both rule modes, as in the original ([R6439-1 to R6439-4](../../research/ledger/ARC-RENDER-6439.md)). `AreaPartOrderTests` and `AreaEyeCandyHostTests` check it, stage `walked-offset` checks it on the canvas.

## Left

The places are not saved, so after a load two effects on one body can swap (R6439-4).
