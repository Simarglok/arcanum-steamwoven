# [FR-UI-007](FR-UI-007.md), ARC-DEV-6658

The launcher's HD pack row installs the HD (pack, fonts and baked kit) from one archive made on another of the player's devices: checked whole before anything installed changes, pack and kit exchanged together, HD On after it (`HdArchive`, `HdArchiveInstaller`, `LauncherHdArchive`; unit tests, the launcher self-test, one real archive on the Mac). The install on a Windows device is an [owner check](../../project/owner-rechecks/ARC-DEV-6658.md). The status does not change.
