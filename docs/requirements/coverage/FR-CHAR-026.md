# [FR-CHAR-026](../characters-skills.md#fr-char-026) — Life state and action restrictions

Status: Partial — in the viewer

## Implemented

HP, fatigue, death, knockout, injuries, poison, healing, resurrection (ARC-COMBAT-002; the heal application 0x4B58C0 reread in the exe, HL4); healing by skill removes HP damage, a scar and one injury (ARC-SKILLS-005); in the viewer the hero's attack kills and stuns NPCs, fallen ones are drawn, the sheet is closed for a dead hero.

ARC-SCRIPT-1481: a script's heal poison (action 128, the food use script 30282) lowers the poison level through the session's heal (the stat setter's write).

Bodies decay after a game day (ARC-WORLD-1158), a script's heal poison with a negative amount raises the poison (ARC-SCRIPT-1593), and a stunned, paralysed, petrified or unconscious hero refuses walks and attacks (`HeroClickRules`, the stage `hold-hero`).

## Left

Reservation: which windows a stunned hero may still use is not compared with the original's (no issue).

## Documents

[Life](../../world/life-state-runtime.md), [hero attack](../../world/hero-attack-runtime.md)
