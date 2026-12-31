# [FR-SOCIAL-004](FR-SOCIAL-004.md), ARC-MAGIC-6897

A familiar that waits, is sent away, dies or is destroyed frees its caster, the hero or an NPC, to cast Familiar again, as the original's removal 0x45E040 does through 0x459EA0 ([XR10](../../research/ledger/spell-runs.md); `FollowerSpellFlags`; `FamiliarAgainTests`, the opt-in `FamiliarRecordRealDataTests`). The creature carries its own NPC flag, so it makes no bad associate for a script. A save made before is mended on load.
