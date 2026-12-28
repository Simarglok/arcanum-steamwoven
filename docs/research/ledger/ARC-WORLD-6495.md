# When a junk pile of the map's data dissolves (ARC-WORLD-6495)

2026-12-28, F1: the decompiled C read by one reader, nothing run. Source: [#6495](https://github.com/Simarglok/arcanum-steamwoven/issues/6495). It confirms [JP4, JP5, JP7, JP9](items.md) for an
item that was given to the pile and continues [R6254-1](ARC-WORLD-6254.md). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6495-1 | decay event 0x467FC0 → destroy 0x43CCA0 → removal 0x466E00, 0x467860 → dissolve 0x463540; close 0x573440 → 0x4ED6C0 → 0x463540 | The dissolve asks the holder's description (3023) and its item count (field 0x3B) only: neither who made the pile nor how an item came into it. No item: the pile is destroyed. One item: it is taken out, the pile destroyed, the item dropped on the pile's tile (0x466E50), which starts two new days. The removal calls it when decay is on (0x5E87E4 = 0) and no container window is open (0x5E8800 above 0); the decay event waits a minute while one is. | Original, built in both modes for the piles of the map's data: after a decay (`FireItemDecay`), at the close and after an NPC's pickup (`DissolveMapJunkPile`), whether the last item is the map's or a given one, coins and ammunition included |

Limits: the remove-item script (28) of the item that decays in such a pile is not run (that of the item the pile releases is). An item that leaves the pile with no window open by another way than a
decay or an NPC's pickup leaves it standing until the next close or decay. A pile stays, too, while its last item has no ground record (a made key, a summoned or undisplayed item, or a given item
in a session without a hero) and while a budget of the session (held or created items, map changes) is full; after a decay nothing reports that, and the next close tries again.
