# [FR-PRODUCT-002](FR-PRODUCT-002.md), ARC-GPAD-6626

The gamepad interface needs no setting: it is there from the first press or clear push of a pad, never for one that only lies plugged in or drifts inside its deadzone ([how it is built](../../input/controller-schemes.md#foundation-in-the-viewer-arc-gpad-1374-merged-parts)). A new game begun with the pad starts turn-based while the player never chose the mode ([rule](../../input/controller-schemes.md#which-fight-a-new-game-starts-with-arc-gpad-6626)). Evidence: `ControllerFoundationTests`, `ViewerSettingsConfigTests` and, on original data, the smoke stage `pad-start`.

## Left

The steps for a person are in [the owner's check](../../project/owner-rechecks/ARC-GPAD-6626.md); the check on the device is [#6628](https://github.com/Simarglok/arcanum-steamwoven/issues/6628).
