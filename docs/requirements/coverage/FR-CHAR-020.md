# [FR-CHAR-020](../characters-skills.md#fr-char-020) — The character's magick-technology aptitude

Status: Implemented

## Implemented

Aptitude is shown on the sheet; the attack resolver applies the technology refusal and magic cancellation; setting technological skill points returns the tech points change (ARC-SKILLS-001, checked against the exe); buying and returning a discipline degree in the session editor change tech points and aptitude (ARC-TECHNOLOGY-002).

The technological skill buttons (ARC-UI-009) and spell buttons (ARC-MAGIC-008) in the sheet change tech and magick points, and with them the aptitude on the sheet; in the creation-mode editor (ARC-UI-034, technology page — ARC-MAGIC-043) the same pages let a new character choose an aptitude from the first points.

Discipline degrees are bought and returned on the technology page of the sheet (ARC-UI-076, TD7, TD8) with the same tech points change.

ARC-MAGIC-028: the sector modifier is read from the sector file (metadata word 1, 24 nonzero sectors of the Arcanum module, −20..40) and the ±4 magick point rules for the Day, Night, Sky and Nature Mage backgrounds in `CharacterStatContext`;

ARC-MAGIC-031 connects the hero: the sheet, the stats page, the inventory, carried weight, equipment, the spell host and the healer's help read the sector modifier and the tile under the hero (from the map window), the hero's background and the hour from the session clock.

NPCs, the kill log and the combat values read the sector's adjustment too (ARC-WORLD-3975, -5002, -5055, -5056).

Evidence: the smoke stage `tech-craft` and the aptitude oracle.

## Left

None.

## Documents

[skill rules](../../world/skill-rules-runtime.md), [Character sheet](../../rendering/terrain-viewer.md#character-sheet-arc-ui-007), [attack resolver](../../world/attack-resolver-runtime.md), skills task plan (S1, tech points), [editor in creation mode](../../rendering/terrain-viewer.md#character-editor-in-creation-mode-arc-ui-034)
