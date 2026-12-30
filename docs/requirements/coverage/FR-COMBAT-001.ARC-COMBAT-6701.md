# [FR-COMBAT-001](FR-COMBAT-001.md), ARC-COMBAT-6701

When the hero under attack may not leave combat mode, the key R, the Combat button and the right release show line 24 of `mes\intgame.mes` in the message window, as the original does (0x54EBF0, ledger [VC59](../../research/ledger/combat.md)). The gamepad keeps telling it beside its prompts. No rule of the fight changed. Tests: `AreaCombatRoundTests`; the smoke stages `ai` (the three inputs) and `pad-turn`. The status does not change.
