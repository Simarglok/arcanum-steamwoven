# [FR-CHAR-013](../characters-skills.md#fr-char-013) — Experience accumulation and level thresholds

Status: Implemented

## Implemented

Experience for quests and the dialog action `xp` (quest-level n experience, ARC-DEV-178, DAC9) and for hits and kills (the hero's attack) in the viewer with `--hero`, and in the session also for damage from spells and traps set by the hero (ARC-DEV-295, XP13; showing the new-level messages for them in the window is ARC-DEV-296);

difficulty, `xpgain` effects, progress, checked against the exe (XP1–XP12); the XP3 switch of Original mode (ARC-WORLD-033); the new-level message in the message window (a history of ten) with sound 3005 per the exe (OL27–OL28, ARC-UI-046), the D6 switch (points before or after the cap 56; owner decision 2026-10-21: Steamwoven after, Original before).

Kills by spells and traps pay too, with the level-up messages (ARC-COMBAT-2874, ARC-DEV-296), and the script action that grants quest experience runs (ARC-SCRIPT-2374, -2394).

Evidence: the smoke stage `life` and `QuestScenarioScriptTriggersRealDataTests`.

## Left

None.

## Documents

[Experience](../../world/experience-runtime.md), [hero attack](../../world/hero-attack-runtime.md), [Orders and loyalty](../../research/companion-orders-loyalty-evidence.md), [new-level messages](../../rendering/terrain-viewer.md#level-up-messages-arc-ui-046)
