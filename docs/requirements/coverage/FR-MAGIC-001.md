# [FR-MAGIC-001](../combat-magic-tech.md#fr-magic-001) — Spells and technological effects have loadable definitions

Status: Implemented

## Implemented

The reader `Arcanum.Data.Magic` (ARC-MAGIC-001, ARC-MAGIC-002): all 223 records of `rules\spelllist.mes` into immutable records — the rows +1..+4 (all the fields of the definitions table), the target areas of row +0 and 1009 effect components (25 types with typed data), the names and texts of `mes\spell.mes`, the type names of `rules\magictech.mes`;

files from the base sources of the init phase; strict and "as in the original" modes with typed refusals; the parse is verified in the executable by two readers (SR1–SR16, SC1–SC12); a census of the components on the installation.

The visual effects table `rules\SpellEyeCandy.mes` (ARC-MAGIC-017): six records per spell, parse keys and defaults, the eye candy art id and the `_F`/`_B`/`_U` files, a check of the parts; checked against the exe (EC1–EC6), census on the installation.

All component types the installed records use have a handler (FR-MAGIC-007).

Evidence: the opt-in spell census of ARC-DEV-356 and `TechCensusRealDataTests`.

## Left

None.

The strict reading refuses the installed file because of 44 texts the original does not read either (documented).

## Documents

[Record format](../../formats/spell-records.md), [eye candy format](../../formats/spell-eye-candy.md), [Magick research](../../research/magic-core-evidence.md), [combat data census](../../research/combat-data-census.md), [Magick implementation plan](../../research/magic-implementation-plan.md)
