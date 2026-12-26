# [FR-CHAR-003](../characters-skills.md#fr-char-003) — Permitted race and gender combinations

Status: Implemented

## Implemented

The race and gender table and the gender-button gate are researched (ARC-RES-025, ARC-RES-027).

`CharacterCreationRules` rules (ARC-UI-030, checked against the exe NW2–NW5): eight races, women only for the human, elf, half-elf and half-orc; the race buttons cycle through the valid races, both gender buttons switch the gender where the race allows; changing race or gender resets the background;

the effects of the race (64 + race) and of the woman (330) are on the session hero.

A gender button on a race without women still resets the background in the original (NW4): an Original switch, Steamwoven does not reset.

Armor on the hero's body (ARC-WORLD-112); the body by race and gender is drawn since ARC-UI-039 (HB1).

Evidence: the `CharacterCreationRules` tests and the smoke stage `menu`.

## Left

None.

## Documents

[Character creation](../../research/character-creation-evidence.md#new-character), [ledger NW1–NW6](../../research/ledger/character.md#new-character-window-arc-ui-030), [new-character window](../../rendering/terrain-viewer.md#new-character-window-arc-ui-030)
