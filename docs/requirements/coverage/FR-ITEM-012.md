# [FR-ITEM-012](../items-economy.md#fr-item-012) — Lifetime of dropped items

Status: Partial — in the viewer

## Implemented

The original's decay event (kind 25, game time, saved; ARC-WORLD-062, checked in the exe by two readers, ID1–ID9): every drop to the ground — critical drops of the hero and NPCs and the contents of a broken container — disappears after two game days if not picked up; pickup and removal cancel the event;

the flag 0x20000 (`NoDecay`) protects an item; a crafting product that did not fit into the inventory (ARC-WORLD-070) is created on the tile rather than dropped, and does not decay, as in the original (ID9); on another map the event waits for its activity.

Junk piles (ARC-WORLD-063, checked by two readers, JP1–JP8): every drop goes through the original's placement — the item lands in a pile on a tile where there is room (a 10 × 96 grid, the first free cell), or together with the items lying there forms a new pile; a broken container drops items starting from the last, so two or more make a pile;

an item swept into a new pile keeps its time, one thrown into a pile starts the two days anew; loot from a pile, dissolving on closing the window or on decay (one item remains — it is dropped again with a new timer), a snapshot of schema 46.

In the viewer a pile is drawn with the art of prototype 3043, opens in the loot window, while the window is open decay is postponed by a minute; events fire through the event pump.

Piles of the map's data take, give and dissolve as the session's do (ARC-DEV-310, ARC-AI-1486), and the remove-item scripts run on a sweep (ARC-SCRIPT-2879, -3281).

An item given to a pile of the map's data decays in two days too, and a taken one loses the event (ARC-WORLD-6254, R6254-1).

Gold and ammunition join the stack of their prototype in the pile, by a drop and as a new pile gathers the loose items (ARC-WORLD-5774, R5774-1, R5774-2).

An item with an insert-item script goes into the pile as any other and runs its script there, with the pile as the triggerer (ARC-WORLD-6247, R5774-1, R6247-1).

Evidence: `JunkPileInsertScriptTests`, `AreaPileInsertOriginalTests`, `JunkPileStackMergeStateTests`, `ItemDecayStateTests`, `JunkPileStateTests`, `MapJunkPileStateTests`, `MapPileDecayStateTests`, smoke stage `junk`.

## Left

A junk pile of the map's data does not dissolve when an item in it decays, nor at the close with a given item in it ([#6495](https://github.com/Simarglok/arcanum-steamwoven/issues/6495)).

An item with a get script lies beside a new pile, but no installed item has one ([#6248](https://github.com/Simarglok/arcanum-steamwoven/issues/6248)).

## Documents

[Item decay](../../world/inventory-runtime.md#item-decay-arc-world-062), [junk piles](../../world/inventory-runtime.md#junk-piles-arc-world-063), [items on the ground](../../world/inventory-runtime.md#placed-items-arc-world-059), [assembly, differences](../../world/schematic-assembly-runtime.md#differences-from-the-original)
