# [FR-CHAR-018](../characters-skills.md#fr-char-018) — Training levels and the Educator background

Status: Partial — in the viewer

## Implemented

The training-setting rule for both families (ARC-SKILLS-001): only one tier up, lowering and the same tier without this rule, the minimum level 0/1/9/18 by effective level (checked against the exe, SR1–SR3; oracle F3); the training of the five combat skills is counted in attack and defense (FA7–FA9);

the dialog action `tr` trains the hero by this rule, `et` checks level ≥ 9 and training (ARC-SKILLS-004); the dialog's trainer reply `t:` sells the first tier for gold (ARC-SCRIPT-1150, ledger DTR1–DTR9).

`map.patch` training words are applied at map open (ARC-DATA-028).

The Educator background (51) raises each direct follower's training to one tier below the hero's in the skills in which the hero is an expert or a master, after each training the hero gets and after each new level; a follower needs the tier's own skill level, no tier that counts is lowered, and what was learned stays when the follower leaves and in the save (0x4C2950, SR11, ARC-SKILLS-5772).

## Left

The original's network message of the training setters is not sent (single player only).

## Documents

[skill rules](../../world/skill-rules-runtime.md), [Skills](../../research/skills-evidence.md), skills task plan (S1, S4, S16), [skill gates](../../scripting/dialog-conversation-runtime.md#skill-gates-arc-skills-004)
