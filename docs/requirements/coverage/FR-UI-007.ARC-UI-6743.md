# [FR-UI-007](FR-UI-007.md), ARC-UI-6743

In the launcher Cancel of every installation asks first, each choice is stored when it is made, Reset keeps the stored game folder, and the pages of the chosen layout exist as a model without Godot ([launcher](../../rendering/terrain-viewer.md#launcher-screen-arc-ui-014)). Evidence: `LauncherInventoryTests`, `LauncherModelTests`, `LauncherSettingsTests`, the launcher self-test. The screen that draws the pages is [#6744](https://github.com/Simarglok/arcanum-steamwoven/issues/6744). The status does not change.
