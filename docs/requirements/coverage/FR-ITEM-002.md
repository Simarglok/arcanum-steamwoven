# [FR-ITEM-002](../items-economy.md#fr-item-002) — Weight, capacity and overload consequences

Status: Partial — in the viewer

## Implemented

Hero weight in the session (ARC-WORLD-085, checked against the exe WE1–WE9): item weight (gold 0, ammunition `weight × count / 4`, the magical weight adjustment by the hero's strength), total weight of the hero's list including worn items, carrying capacity `500 × ST`, overload tier 0..6 (`QueryHeroCarry`);

the insert check refuses "too heavy" on pickup, looting, `IN`, scripts, taking from an NPC, crafting before the technophobia check, then by room in the grid (ARC-DEV-333, see FR-ITEM-001); item weights are stored in the session (schema 44); in the viewer, a refusal to pick up a heavy item; the consequences of overload (ARC-WORLD-087): speed effects 158, which slow the walk (ARC-WORLD-5458), the fatigue timer, a message on tier change, no running from tier 4, the WEA1 switch;

in the viewer, the running ban and the message; the inventory window shows the total weight, the overload tier with its threshold and the speed (ARC-UI-051), the window of the item under the cursor shows a weight line (ARC-UI-108).

An NPC has a carry weight and its overload timer (ARC-MAGIC-1651, ARC-UI-2571).

## Left

Key rings have no weight ([#6249](https://github.com/Simarglok/arcanum-steamwoven/issues/6249), FR-ITEM-004).

## Documents

[Weight and overload](../../world/inventory-runtime.md#weight-and-encumbrance-arc-world-085), [consequences](../../world/inventory-runtime.md#encumbrance-consequences-arc-world-087)
