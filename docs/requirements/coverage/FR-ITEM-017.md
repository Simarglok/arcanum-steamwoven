# [FR-ITEM-017](../items-economy.md#fr-item-017) — Found and unlockable technology schematics

Status: Implemented

## Implemented

Schematic data in `Arcanum.Data.Technology` (ARC-TECHNOLOGY-001): the texts of `mes\tech.mes` (names and descriptions of disciplines and degrees, messages 88/89), the catalog `rules\schematic.mes` + `mes\schematic_text.mes` — records of 7 lines, up to three alternatives, ranges of learned/found/stubs, the schematic's discipline, the full list of learned ones, page selection and the stub of an empty tab, the number of a learned schematic;

TC6 and TC11 are rejected in both modes; verified in the exe by two readers (SD1–SD6, F2) and on the installed game (56/62/8); schematic knowledge (ARC-TECHNOLOGY-003): the tabs of learned (the first "stored degree" records by discipline) and found ones (PC only, by the product's discipline from field 0x61), registration of a subtype 5 document in the session (a known one — 88, the document stays; a new one — added, the document destroyed, 89; the TC8 switch), the list of found ones in the snapshot of schema 23;

checked against the exe (SK1–SK4) and on 68 notes; the tabs of learned and found ones are shown by the schematics window in the viewer (ARC-TECHNOLOGY-005) Scripts and the training dialog grant schematics too.

The Medical Arachnid made from schematic 5040 is the working one in both rule modes ([DF8](../../formats/data-fixes.md#schematic-products-df8), ARC-TECHNOLOGY-6774).

Evidence: `SchematicKnowledgeStateTests`, `ScrSchematicTests`, `WrittenSchematicRealDataTests`, `SchematicProductFixTests`, `QuestScenarioCraftedArachnidRealDataTests`.

## Left

None.

An NPC reads no schematic (no issue; no installed case is known).

## Documents

[Technology research](../../research/technology-evidence.md#learned-and-found-lists), [schematic data contract](../../formats/schematics.md), [schematic knowledge](../../world/schematic-knowledge-runtime.md), [schematics window](../../world/schematic-window-runtime.md)
