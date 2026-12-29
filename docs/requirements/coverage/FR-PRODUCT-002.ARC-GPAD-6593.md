# [FR-PRODUCT-002](FR-PRODUCT-002.md), ARC-GPAD-6593

A press on an object goes by the object's key (`AreaObjectPress`): the mouse finds the key under its pointer and acts as before, and a device without a pointer has the same press and may ask what it would do ([contract](../../world/click-route-runtime.md#a-press-on-an-object-by-its-key-arc-gpad-6593)). No gamepad action calls it yet, so the status does not change. Evidence: `AreaObjectPressTests`, smoke stages `press-key` and `press-ladder`.
