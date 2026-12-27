# [FR-LIFECYCLE-004](FR-LIFECYCLE-004.md), ARC-DEV-6399

The `launcher` line also holds whether the launcher looks for a newer published build when it opens (`lookForUpdates`, on by default, stored at once; [updates](../../rendering/terrain-viewer.md#launcher-screen-arc-ui-014)). An update of the game touches neither the settings nor the saves. The status does not change.

Evidence: `LauncherSettingsTests`, `LauncherUpdateSourceTests`, `LauncherUpdateExchangeTests`, `LauncherUpdateScreenTests`, the launcher self-test.

## Left

The first update on a Windows device is the owner's to try.
