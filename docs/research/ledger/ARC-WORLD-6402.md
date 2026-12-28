# The gold handle of a critter a monster generator made (ARC-WORLD-6402)

2026-12-28, one reader, the exports only (decompiled C; the disassembly of 0x406010, 0x4658E0, 0x462930, 0x40BBF0 and part of 0x467860), F1, no oracle run. Source: [#6402](https://github.com/Simarglok/arcanum-steamwoven/issues/6402).
It goes on from [R6391-6](ARC-WORLD-6391.md) and [GH1 to GH13](items.md#a-critters-gold-handle-that-names-another-stack-arc-res-2088).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6402-1 | object copy 0x406010 | The copy's gold handle (0xE8) and ammunition handles (0xE9 to 0xEC) are the generator's, word for word. The items are copied into the copy's list with only their parent set anew: no insert (0x466640, 0x4617F0) runs, so nothing sets the handles. Right after the copy they name the generator's stacks, and the copied stacks only lie in the list. | Original; confirms R6391-6 |
| R6402-2 | creation finish 0x442260, restock 0x463C60 | A copy with an inventory source (0xEF) is restocked inside its creation: the clear 0x463B30 destroys every item without item flag 0x2000, which empties the handles (0x467860), and the source's coins make a new stack the handle then names. Such a copy shares nothing. No installed generator item has flag 0x2000. A copy without a source keeps the generator's handles. | Original |
| R6402-3 | finder 0x4647D0, amount 0x464780, spend and add 0x464830 | A sharing copy reads, pays and receives through the generator's stack. A spend of all of it destroys that stack and clears the generator's handle, not the copy's; a copy made later has no gold and an empty handle. | Original |
| R6402-4 | insert 0x466640, its search 0x462930, removal 0x467860 | Gold put into the copy's list merges into the copied stack and returns before the handle is written, so it repairs nothing. The copied stack leaving the list as a whole clears the handle, a part taken from it does not; the next gold is then the copy's own. | Original; the early return is read from the C only |
| R6402-5 | installed data | `GeneratorSubstituteCensusRealDataTests`: of the 10 generators with a gold handle 5 have no source, all on the main map with a cap of 1: prototypes 17096, 17098, 17100 (two) and 17102. The one with an arrows handle (17139) has none either. | Data |
| R6402-6 | map flush 0x410070 → 0x4064B0 → 0x40BBF0 | At a save and at a map change a handle whose object is destroyed (0x1) and not extinct (0x800000) becomes empty; one on a living object is kept. This limits GH7 and GH10 ("never repaired", "no code clears it") to a living stack or the time before a flush. | Original |

## What is built

`AreaCreatedCritters` tells the session of each generator copy without a source (`GameSessionOwner.AttachGeneratorCopyGold`), and the session notes the gold pile the copy lists. With `ItemRuleProfile.StaleGoldHandleSharesStack` (Original)
the copy's gold is the generator's stack as long as that pile is in the copy's list. Steamwoven reads the copy's own list, as before (GH8).
Coins the hero puts into the body of such a copy (ARC-UI-6393) follow the handle too: in Original they go to the generator's stack, the pile in the window does not grow and they cannot be taken back there (0x464830); in Steamwoven they join the copy's own pile.

At the Ashbury merchant (17096) the chest's coins move at the barter open (0x572640) to the stack the handle names: in Original to the generator's, where they stay after the merchant's death, in Steamwoven to the merchant's own.

## Limits

- **After a load the sharing starts again when the copied gold was looted and the copy received gold later.** The noted pile is not saved; the first gold pile in the copy's list is taken for the copied one. The same holds for a copy that was made without gold (its generator's stack was spent) and received some later: it then reads the spent stack, no gold. Coordinator's decision 2026-12-28: no save schema step for five generators of one map.
- A spent stack reads as no gold at once; the original shows its last amount until the next flush (GH9, R6402-6). Coins the copy receives after that lie in its list as piles of their own and are still not read, where the original merges them into the copied stack (after a flush) or loses them (before).
- A copy on another map than its generator keeps the handle while the generator's map is attached; the original's becomes empty (FM7).
- The ammunition handle is not modelled. An NPC the hero does not lead spends no ammunition (0x4B65D0), so the one installed copy shows no difference by shooting.
