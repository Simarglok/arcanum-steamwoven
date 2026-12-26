# [FR-LIFECYCLE-004](FR-LIFECYCLE-004.md), ARC-DEV-6063

The `launcher` line also holds the player's [balance options](../../world/rule-modes.md#rule-options) (`rules.options`): experience of fights, experience of quests and the price merchants ask. They act with the Steamwoven rules only, at once and in every game; no save holds them. The status does not change.

Evidence: `RuleOptionsTests`, `RuleOptionStateTests`, `LauncherSettingsTests`, `AreaBarterTests`, `AreaQuickSaveTests`.

## Left

A window for them: [#6064](https://github.com/Simarglok/arcanum-steamwoven/issues/6064).
