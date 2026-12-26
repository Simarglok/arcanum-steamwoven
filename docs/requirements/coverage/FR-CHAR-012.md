# [FR-CHAR-012](../characters-skills.md#fr-char-012) — Character sheet and resistances

Status: Partial — in the viewer

## Implemented

The sheet on `C`: name, race, gender, level, experience, points, alignment, aptitude, HP and fatigue, attributes, resistances (checked against the exe, CS1–CS7); skills page: 16 skills in the original's four groups with training, level, the key attribute hint and the description from `mes\skill.mes`, "+" and "−" buttons through the session point pool (ARC-UI-009, checked against the exe, SP1–SP8).

With the game folder the sheet in the original's layout (ARC-UI-075, CHW1–CHW9): window 22 `char_maint` on the bottom strip (ARC-UI-127), portrait, the hero's age line, aptitude and alignment scales, four tabs; pages of skills, technology (+ and − of degrees, ARC-UI-076) and spells (ARC-UI-077), the refusal texts of `charedit.mes` (ARC-UI-078), area hints;

the read-only NPC sheet by the c-e dialog reply (ARC-UI-088) with the portrait of a follower it leads or the icon of its flags and race (ARC-UI-1791, [CHW25](../../research/ledger/character.md#character-sheet-original-look-arc-ui-075)); the fourth tab lists the schemes of `userlevelname.mes` and `gamelevelname.mes` in the original's layout with its scroll bar, a press on a row writes the hero's scheme (ARC-UI-1742, [ALP1–ALP15](../../research/ledger/character.md#character-sheet-scheme-page-arc-ui-1742));

the NPC sheet shows its scheme name and scrolls the list without choosing.

The portrait clash rule (ARC-UI-2444, -2492), the resistances under the effect lists (ARC-UI-1145, ARC-MAGIC-1658) and a follower's sheet from its menu (ARC-UI-1736) are built.

## Left

The NPC sheet has no follower cycle arrows ([#3364](https://github.com/Simarglok/arcanum-steamwoven/issues/3364)).

Without the game folder the sheet is a diagnostic list (project).

## Documents

[Character sheet](../../rendering/terrain-viewer.md#character-sheet-arc-ui-007)
