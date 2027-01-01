# Whose cost the spell hint of a character sheet tells (ARC-UI-6959)

Source: [#6959](https://github.com/Simarglok/arcanum-steamwoven/issues/6959). It completes [SG2](magic.md) and [CHW22, CHW24](character.md). Read on 2027-01-01 in the exports (decompiled C of each function, for 0x55AE70 also its disassembly; no oracle, nothing run). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6959-1 | sheet's hint post 0x55AE70 (spell ids 2000 to 2998) | The sheet does not use the bars' post 0x5507E0. It fills a type-8 entry itself: the spell, and as the critter the one the sheet shows (0x64E010, 0x64E014, set by the open 0x5597C0), then posts it by 0x550750. | F0, original (implemented: `SheetSpellEntry`) |
| R6959-2 | the bars' post 0x5507E0 | Its type-8 entry holds the local PC (0x40DA50). Its callers are the bars (0x54B5D0, 0x54C8E0, 0x550150, 0x57C3F0), none of the sheet. | F0, original |
| R6959-3 | draw 0x5529C0 case 8 | Cost (0x4B1660), upkeep and its period (0x4B16C0) are asked for the critter of the entry: double for a dwarf, the mastered college halves the cost and doubles the period. The minimum willpower (0x4B1760) belongs to the spell and is the same for everybody. | F0, original |

So the original tells the cost of the one whose sheet is open, in both rule modes here; no switch. What an odd cost in the mastered college reads is [MG2](magic.md#magic-arc-res-043-load-map-arc-res-040).
