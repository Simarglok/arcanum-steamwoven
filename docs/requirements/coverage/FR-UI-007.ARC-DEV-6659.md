# [FR-UI-007](FR-UI-007.md), ARC-DEV-6659

The launcher remembers the folder of the HD archives, looks there for a newer one in the background and offers it by the same button; a file that is only in the cloud is named and never opened ([launcher](../../rendering/terrain-viewer.md#launcher-screen-arc-ui-014)). Evidence: `HdArchiveLookTests`, `LauncherHdArchiveScreenTests`, `LauncherSettingsTests`, the launcher self-test. The Windows device is an [owner check](../../project/owner-rechecks/ARC-DEV-6659.md). The status does not change.
