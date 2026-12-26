# [FR-CHAR-018](../characters-skills.md#fr-char-018) — Training levels and the Educator background

Status: Partial — in the viewer

## Implemented

The training-setting rule for both families (ARC-SKILLS-001): only one tier up, lowering and the same tier without this rule, the minimum level 0/1/9/18 by effective level (checked against the exe, SR1–SR3; oracle F3); the training of the five combat skills is counted in attack and defense (FA7–FA9);

the dialog action `tr` trains the hero by this rule, `et` checks level ≥ 9 and training (ARC-SKILLS-004); the dialog's trainer reply `t:` sells the first tier for gold (ARC-SCRIPT-1150, ledger DTR1–DTR9).

`map.patch` training words are applied at map open (ARC-DATA-028).

## Left

The Educator background's teaching of the followers (0x4C2950, SR11) is not built (no issue).

## Documents

[skill rules](../../world/skill-rules-runtime.md), [Skills](../../research/skills-evidence.md), skills task plan (S1, S4, S16), [skill gates](../../scripting/dialog-conversation-runtime.md#skill-gates-arc-skills-004)
