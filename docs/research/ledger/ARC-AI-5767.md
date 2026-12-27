# The healing item of an NPC (ARC-AI-5767)

2026-12-27: read from the decompiled exports of the retail 1.0.7.4 executable for [#5767](https://github.com/Simarglok/arcanum-steamwoven/issues/5767), one reading (F1); nothing run. It continues HI1, HI2, SP2 and AK1 to AK3 ([NPC AI](npc-ai.md)),
IA15 ([items](items.md)) and SX3 to SX8 ([skills](skills.md)).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5767-1 | who heals whom (0x4A8940, 0x4A8AA0, 0x4AC350, 0x4350F0) | Out of danger the heal step takes the healer itself, its leader and the leader's other followers in turn, each below 90 %, and starts the skill goal 33 with the healing item, not goal 40. | Original; built since ARC-WORLD-116: a companion heals the hero and another companion |
| R5767-2 | the search (0x4C91F0, 0x462760, 0x45F650) | The healer's own list first, then the list of its substitute container (field 0x126) for an NPC with no leader at most 20 tiles from it; the first generic item with flag 0x8. No test asks whether the goods are for sale. The heal step, the healer's menu of a talk (0x419830), a talk's skill reply (0x416C10) and the skill service (0x419CB0) all use this search. | Original, both modes; the container built by this task |
| R5767-3 | the use (0x42A2A0, 0x4C7160 case 10) | Neither the attempt nor the heal asks who holds the item. It loses 1 use, 5 on a critical failure below expert, and at 0 it is destroyed (0x43CCA0) where it lies: **a shopkeeper uses up its own goods**. | Original, both modes |
| R5767-4 | installed data (`NpcHealingItemCensusRealDataTests`) | Two healing item prototypes: 15199 with 10 uses and 15226 with 60. 55 NPCs have a substitute container, all within 20 tiles; 16 of the containers hold a healing item at the start and get one again from their inventory source. None of the 16 holds one itself, and all may use the skill (HI2). They stand in Shrouded Hills (2), Dernholm, Black Root (2), Tarant (3), Ashbury (2), Caladon (2), Stillwater, Roseborough, Qintarra and the Wheel Clan; the main map's by the nearest world area. | Data |
| R5767-5 | goal 40 with the heal skill (0x462CC0, 0x4352C0, 0x428E10) | The item use of a healing item starts it. An NPC gets there only with an item of its AI lists (IA15), and neither healing prototype can be one: no valid-AI-action flag, no spell, no charges. Script action 79 names only pick locks (SX8). | Not reached; [#6328](https://github.com/Simarglok/arcanum-steamwoven/issues/6328) |

**Where a player meets it:** a shopkeeper of R5767-4 that was hurt and is out of danger again heals itself with the salve or kit it sells; the item has fewer uses afterwards and is gone from the shop after its last one.

**Not the original's:** an item the player bought between the healer's choice and its gesture is not used from the player's pack, nor one whose container was broken in that time from the ground; the original would use it there.
