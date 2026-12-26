# [FR-CHAR-001](../characters-skills.md#fr-char-001) — Creating a PC with initial attributes

Status: Implemented

## Implemented

Start as one of the 12 pre-made heroes (`--hero NAME`): PC prototype, level reset to 1, race, gender, alignment, effects, main-menu flag (ARC-WORLD-015, ARC-WORLD-027); the auto-level scheme spends the 5 starting points (ARC-WORLD-036).

New character from the main menu (ARC-UI-030, checked against the exe NW1–NW6): the "New Character" window makes a PC from the shared prototype 16066 (human, male, level 1, all primary attributes 8, 5 points); Accept starts the game with that character with the chosen race, gender, background, name and portrait (ARC-UI-033), without the main-menu flag.

Character editor in creation mode (ARC-UI-034, checked against the exe CM1–CM8): Accept in the new-character window opens window 14 on a draft character session, the 5 starting points are spent and returned on the attribute, skill and spell pages until the character starts; Accept or Enter starts the game, replaying the recorded purchases on a new session (the editor is closed after them), Cancel or Escape returns to the new character, as in the original.

The opening shop with the starting money and items and barter with the shop map's merchant exist (ARC-UI-036, ARC-UI-038, FR-CHAR-007).

Evidence: the smoke stages `premade` and `menu`.

## Left

Reservation: a run without a hero (a developer command) keeps a diagnostic profile.

## Documents

[Starting hero](../../world/starting-hero-runtime.md), [character creation](../../research/character-creation-evidence.md), [pre-made heroes](../../research/starting-hero-evidence.md), [new-character window](../../rendering/terrain-viewer.md#new-character-window-arc-ui-030), [editor in creation mode](../../rendering/terrain-viewer.md#character-editor-in-creation-mode-arc-ui-034), [ledger CM1–CM8](../../research/ledger/character.md#character-editor-in-creation-mode-arc-ui-034)
