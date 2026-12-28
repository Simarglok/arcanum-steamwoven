# The shop chest of a merchant a monster generator made (ARC-WORLD-6391)

2026-12-27, one reader, the exports only (decompiled C, the disassembly of 0x45F650), F1, no oracle run. Source: [#6391](https://github.com/Simarglok/arcanum-steamwoven/issues/6391), owner report 2026-12-27 20-17-42.
It goes on from [GS5](npc-ai.md) (the copy), [BT4 and BT11](items.md#merchant-stock-arc-world-090) (the substitute container) and [RK3 and RK9](items.md#merchant-restock-arc-world-093) (the restock).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6391-1 | object copy 0x406010, tail 0x4421A0, unmark 0x4BA720 | Every field the generator stores is copied, a reference field (its handle block) word for word. Only the parent field of the copied items is set anew. Nothing on the way writes field 0x126, so the copy names the generator's own container. | Original |
| R6391-2 | substitute container 0x45F650 | The tests in order: an NPC, no leader, field 0x126 set, at most 20 tiles (the larger axis difference) between where both stand now. Not asked: the NPC's death, object flags, whether another NPC names the container. So all copies of one generator share one chest, its stock and its gold. | Original |
| R6391-3 | restock 0x463C60, object list 0x440B40 (mask 0x5E2F88) | The merchant search lists no object that is destroyed (0x1) or off (0x2), and does list a body. A generator is off, so it never answers for its chest; its copy does. The first NPC found decides: a dead one or one the PC leads ends the search, nothing is restocked and the event is not queued again until the next window open. | Original |
| R6391-4 | death 0x45DA20, destroy 0x43CCA0 | Neither reads or writes field 0x126 and neither touches the container: a death leaves the chest, its stock and its gold for the generator's next copy. | Original |
| R6391-5 | teleport preparation 0x4D3D60 | The only writer of field 0x126 found by its number: a teleport, also one on the same map, sets it to nothing (NI7, FM6). A setter with a computed field number (0x452E40) was not followed. | Original; not modelled, below |
| R6391-6 | object copy 0x406010, gold finder 0x4647D0 (GH1) | By R6391-1 the copy's gold handle (0xE8) and arrows handle (0xE9) still name the generator's own stacks, not the copied ones (an inference from the copy; the finder is GH1). | Original, confirmed and built: [R6402-1](ARC-WORLD-6402.md) |

## What is built

`AreaInventoryHost.Substitute` answers the container of an NPC; for a generator's copy it is the one of the generator the session keeps for the copy (`SessionCreatedObject.Summoner` with a slot mark), looked up in the held map when it is asked.
Nothing is saved for it, so a save made before the change has the chest at once and the schema does not change. The exception is a copy made before ARC-WORLD-1526 (2026-11-13): it names no generator and has no chest until the generator makes the next one. The barter window, the dialog's item conditions, the AI's healing item and the restock search all read it.
`AreaRestockHost.Merchant` leaves out an NPC that is destroyed or off and looks at the session's critters first, the newest before the older (an object is added at the head of its sector's list).

## Installed data

`GeneratorSubstituteCensusRealDataTests` (`DAT_ROOT`): of 27 generators two name a substitute container, both on the main map, five tiles off: prototypes 17096 (chest source 78) and 17139 (the herbalist of Shrouded Hills, chest source 5).

- Both have a cap of 1, so two living copies of one template never stand at a shop: unreachable in the installed data. A body beside its living successor is reachable; the successor is found first until the map is loaded again (last limit).
- Neither has an inventory source of its own and no other NPC names either chest.
- The copy's row carries every stored field of the generator (GS5). What the copy's one-row map does not derive again are the references: the substitute container (2 generators, this task), the gold handle (10) and the arrows handle (1).
- `QuestScenarioGeneratorMerchantRealDataTests`: the made herbalist offers the 27 items of the chest and has its 1143 gold and its buy list. The window shows the chest's items in place of her own (BT4), not beside them.

## Limits

- R6391-5 is not modelled for any NPC: one that was teleported and stands within 20 tiles of its chest again keeps it here.
- R6391-6 shows in the Original setting `StaleGoldHandleSharesStack` only: built by [#6402](ARC-WORLD-6402.md).
- After a load the original lists the created critters by object slot, the older first while the slots are fresh ([VL10](scripts.md)), so a body can be found before its living successor and that one restock is lost. Ours keeps the newest first after a load too, the order VL10 chose for the project. The sector order of VL3 is not applied here: the session's critters come before the map's.
