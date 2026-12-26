# [FR-CHAR-014](../characters-skills.md#fr-char-014) — Development points for a level-up

Status: Implemented

## Implemented

Level recalculation, one point per level and two for every fifth, cap 56, the level-50 branch; points on the sheet; the auto-level scheme spends them; the player spends them on skills with the sheet buttons (ARC-UI-009).

The player spends points on attributes, hit points and fatigue, skills, technology degrees and spells on the sheet pages (FR-CHAR-015, FR-CHAR-016); the player chooses the hero's auto-level scheme on the sheet's fourth tab (ARC-UI-1742) and in the creation editor's fourth tab, where the press is part of the replayed draft (ARC-UI-1792, ALP8).

Evidence: `PointPoolStateTests` and the smoke stage `tech-craft`.

## Left

None.

## Documents

[Experience](../../world/experience-runtime.md), [auto-level](../../world/advancement-runtime.md)
