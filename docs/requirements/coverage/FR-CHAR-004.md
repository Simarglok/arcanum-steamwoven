# [FR-CHAR-004](../characters-skills.md#fr-char-004) — Picking a portrait by race and gender

Status: Implemented

## Implemented

The portraits of the pre-made heroes are marked (ARC-RES-025).

The `PortraitCatalogue` reader (ARC-DATA-045, checked against the exe PO1–PO10): `portrait\gameport.mes` (required) and `portrait\userport.mes` (optional) from the base sources, IDs 1000+ are game portraits and 1..999 user ones, the path of the small and large image with a fallback from `_b.bmp` to `.bmp`, eligibility by the first three letters (race and gender code, `ANY`, `NPC` for NPCs), first/last/next/previous search without wrapping, creation buttons with wrapping, the first portrait after a race or gender change, a different NPC portrait with the player's portrait.

Installed original: 78 portraits, 4 for each of the 12 player race and gender pairs, 30 for NPCs only, no user file.

New-character window (ARC-UI-033, NW9): the portrait buttons cycle through the portraits of the pair with wrapping, a race or gender change takes the first suitable one, Accept starts the game with the chosen portrait; the hero's portrait (field 0xE7) is stored in the session (schema 56), for a pre-made hero from the prototype.

With ARC-UI-068 the window in the original's layout draws the large portrait (MW18, MW27).

Evidence: the `PortraitCatalogue` tests and the smoke stage `menu`.

## Left

The portraits of a network player's character are deferred with the network game.

## Documents

[Character creation](../../research/character-creation-evidence.md#pre-made-heroes), [verification log](../../research/ledger/character.md#portrait-catalogue-arc-data-045), [NW7–NW9](../../research/ledger/character.md#new-character-name-and-portrait-arc-ui-033)
