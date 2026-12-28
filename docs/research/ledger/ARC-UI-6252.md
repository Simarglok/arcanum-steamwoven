# A refused give in the loot window (ARC-UI-6252)

2026-12-28, F1: the decompiled C read by one reader, nothing run. Source: [#6252](https://github.com/Simarglok/arcanum-steamwoven/issues/6252). It continues [NT2, WE4](items.md) and
[R5773-1 to R5773-4](ARC-UI-5773.md). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6252-1 | insert check 0x466510 (weight 0x461410, 0x461370, stat 0x4B0490, room 0x4664C0 → 0x4675A0) | **A critter:** the weight first (code 1, only when the total is above the carry weight; worn items count), then Technophobia (a PC only), then the room (code 2) in 10 × 12 cells. **A container, a junk pile too:** the room alone, 10 × 96 cells. No test asks whether the critter is dead: a body is weighed as when it lived. A key for a critter with a key ring skips weight and room; gold and ammunition whose prototype the holder has skip the room, not the weight. | Original, built (`AreaLootMoves`). Not read: whether a spell effect that death leaves lowers a body's strength |
| R6252-2 | drag 0x574EB8 → 0x575360 → 0x5788C0 → 0x578EA0 → 0x461CA0 | The transfer script (32), the no-drop flag (0x466DA0), the insert check, in this order; no other script runs before a refusal. A lifted item never left the hero (item flag 0x10 only), so a refusal moves nothing and a worn item stays worn. A taken cell is no refusal: the item then goes to the first free place. | Original, built; the released cell: [R6489-1](ARC-UI-6489.md) |
| R6252-3 | right release 0x574262 to 0x574430 (check at 0x57431D) | The insert check comes first, before the lift, script 32 and the no-drop flag: a no-drop item that is also too heavy reads 101 here and 111 on a drag. | Original, built, coins and ammunition with the whole stack too |
| R6252-4 | message 0x4673F0 → 0x460630 → 0x550750 | The player reads line 100 + code of `mes\item.mes` in the message window (101 weight, 102 room, 111 no-drop) with that window's sound 3004; no floating text. A refused drag then plays the item's put-down sound; a refused right release plays nothing more; 8158 is not asked for. | Original; the message is built, the item sounds between holders are built by ARC-UI-6260 ([R6260-2](ARC-UI-6260.md)) |
| R6252-5 | release on a slot of the body's doll 0x574B76 to 0x574EAE | The wear test 0x464D20 with the body as the wearer (its refusal is silent), a taken slot puts the item back; an empty one takes the path of the drag, where the weight still refuses and the room does not. | Original, built ([R6489-3](ARC-UI-6489.md)) |

Before the change the give passed a check that accepts everything. A player meets the refusal at a body that carries much, or with a large item and a full grid.
