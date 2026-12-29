# [FR-UI-003](FR-UI-003.md), ARC-GPAD-6601

The screens of the pad can ask how likely an action is before it is made: picking a lock, disarming, picking a pocket and planting (and being noticed), healing, a stake, a blow, a throw, a spell being resisted, and what a repair mends and costs (`ActionChances`, `SessionSpellCaster.ResistChance`). The answer is counted by the rule of the attempt over all its rolls and takes nothing. The screens that show it are issues of epic [#6417](https://github.com/Simarglok/arcanum-steamwoven/issues/6417).

Evidence: `ActionChanceRulesTests`, `ActionChancesStateTests`, `SessionSpellCasterResistMagickTests`.
