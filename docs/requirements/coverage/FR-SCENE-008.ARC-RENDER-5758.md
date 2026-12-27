# [FR-SCENE-008](FR-SCENE-008.md), ARC-RENDER-5758

A window broken by the hero, an NPC or a spell is drawn from its busted art at once, after a map change and after a load, as in the original (R5758-1 to R5758-3; `AreaBrokenWindowTests`, `QuestScenarioBrokenWindowRealDataTests`, smoke stage `object-art`). A window whose busted file the installed game lacks, most of them grilles, is drawn from `art/badart.art`, a dot of 1 x 2 pixels, also as in the original.

## Documents

[Ledger](../../research/ledger/ARC-RENDER-5758.md), [object damage](../../world/object-damage-runtime.md)
