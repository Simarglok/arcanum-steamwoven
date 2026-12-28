# [FR-ITEM-003](../items-economy.md#fr-item-003) — Stacks and partial quantity

Status: Partial — in the viewer

## Implemented

Ammunition stacks in hero and NPC lists merge by prototype, are spent one unit at a time and are transferred in parts between hero and NPC (ARC-WORLD-066, ARC-WORLD-071); NPC gold in piles with partial transfer, the hero's gold is a coin counter and a pile in the hero's grid with its own cell (ARC-UI-090, checked against the exe HG1: in the original it is an item of type 8 in the hero's list), which appears with the first coin (when the grid has no free place for it the new pile lies on the hero's tile and the coins do not reach the hero, ARC-WORLD-1132, HG1/NT1) and disappears with the last, is moved across the grid and dropped to the ground through the quantity window with pickup back into gold (ARC-UI-091, HG4) and thrown from the cursor like a stack (ARC-UI-094);

a stack weighs `weight × count / 4`, gold 0 (ARC-WORLD-085).

The windows show the unit count; the quantity window (as in the original, checked against the exe QW1–QW6) asks how many units of an ammunition stack to drop and how much gold or ammunition to take from a dead NPC, a container or a junk pile (the rest stays in the pile, ARC-UI-1328); "take all" takes stacks whole (ARC-UI-029);

the barter asks it for an ammunition stack in both directions (ARC-UI-3343), and a companion's window for coins, its own and the hero's (ARC-UI-6453, R6453-1).

Gold and ammunition are taken, dropped, thrown, and traded in parts through the quantity window (ARC-UI-094, -1328, -1414, -3343).

Gold and ammunition dropped on a tile where other items lie join the stack of their kind in the junk pile (ARC-WORLD-5774, R5774-1).

The hero gives gold and ammunition to a body, a container or a junk pile in the loot window, after the question how many (ARC-UI-5773, R5773-2).

Evidence: `LootGiveStackStateTests`, `JunkPileStackMergeStateTests`, `JunkPileStackTakeStateTests`, `HeroGridStateTests`, smoke stages `loot-worn` and `barter`.

## Left

The loot window asks how many when the hero takes a stack; the original takes it whole ([#6251](https://github.com/Simarglok/arcanum-steamwoven/issues/6251)).

## Documents

[Ammunition](../../world/inventory-runtime.md#ammunition-arc-world-066), [NPC gold](../../world/inventory-runtime.md#npc-gold-and-transfers-arc-world-071), [weight](../../world/inventory-runtime.md#weight-and-encumbrance-arc-world-085), [quantity window](../../world/inventory-runtime.md#stack-drop-and-the-quantity-window-arc-ui-029)
