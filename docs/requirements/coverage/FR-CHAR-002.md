# [FR-CHAR-002](../characters-skills.md#fr-char-002) — Name and completing character creation

Status: Partial — in the viewer

## Implemented

Name validation and the buffer are researched (ARC-RES-025).

The name field of the new-character window (ARC-UI-033, checked against the exe NW6–NW9, `CharacterNameRules`): starts with message 500 (23 bytes), a click clears the field and remembers the text, input of any byte from 0x20 appended up to 22 bytes, Backspace, Enter (an empty field gets message 500), a click outside the field (an empty field gets its previous text);

Accept refuses with message 506 on a name equal to message 500; the name is stored in the hero session as bytes (`SetHeroPlayerName`, schema 56) and shown in the status lines.

With ARC-UI-069 the name of a pre-made hero (prototype field 0x10E, MW21) arrives in the session hero at start (the name in the save information).

## Left

The name field has no cursor keys, Delete, Insert or paste into the middle (no issue; the original's field is not read for them).

## Documents

[Character creation](../../research/character-creation-evidence.md#new-character), [ledger NW7–NW9](../../research/ledger/character.md#new-character-name-and-portrait-arc-ui-033), [new-character window](../../rendering/terrain-viewer.md#new-character-window-arc-ui-030)
