# [FR-ITEM-014](../items-economy.md#fr-item-014) — Merchant assortment and its refresh

Status: Partial — in the viewer

## Implemented

Trader stock (ARC-WORLD-090, checked against the exe BT11): the stand-in container of an NPC without a leader within 20 tiles is shown and restocked in the barter window instead of the NPC's list; on opening, the container's gold goes to the trader, all items of the trader and the container are identified;

a purchase takes from the container, a sale puts into it (the coins are with the trader); the buyer check tries the container's purchase list second; the item identification flag in the session (schema 50); the restock event in the session (ARC-WORLD-094); in the viewer (ARC-WORLD-096, exe RK9) opening barter schedules a restock of the stand-in container (or of a trader without a container), opening the loot window schedules the searched holder, and the restock host provides the screen check, the trader search in an area of the window size, the permanence flag and reading of sets;

smoke on wheel clan: a container on screen is carried over, off screen it is refreshed through the trader.

Restock (ARC-WORLD-093 rules, exe RK1–RK9; ARC-WORLD-094 event `inventory.restock`, schema 51; ARC-WORLD-096 viewer): the loot window in the viewer opens on dead NPCs, junk piles and (ARC-WORLD-101) containers, steal mode does not schedule a container; the game window for the screen check is the whole viewer view at its scale, and the search area is the viewer window size without scale;

generation of containers with flag 0x200 (ARC-WORLD-098 rules, exe RK10–RK14: a seed from the hero's race, gender, background and name and from the container's place, the original's generator `OriginalRandom`) runs in the session (ARC-WORLD-100): on first opening in loot mode (`GenerateContainerOnce`, RK12) and by the restock event;

generated containers are saved (schema 55), their source and flag are cleared, so they are no longer restocked; after its restock an NPC wields the best items (ARC-WORLD-103, exe RK15: 0x463E20 calls 0x4654F0 by the rules WB1–WB8 without a target), and the session stores what it wears (schema 57), over the inventory places from the map data;

direct restock without event checks (ARC-UI-038, exe OS8: the opening shop restocks the trader and its chest, a trader without its own source is only cleared) — `RegenerateInventory`; a container with flag 0x200 that breaks before its first open is generated first (ARC-WORLD-1301, VPG6: without the host's seed facts only the stored items spill; generated gold piles are destroyed, the ground holds none);

a companion dismissed on a map other than its home is scheduled and restocked there as at home (ARC-WORLD-5892);

what was sold into a container is spilled with the rest when it breaks (ARC-WORLD-1306).

The coins of a set are generated, the open lid is drawn, and a restock runs the remove-item scripts (ARC-SCRIPT-2879).

## Left

One set of 123 has a shape that is not read (set 94), so its holder keeps its list; a set line that names a key gives none (no issue, both).

## Documents

[Barter](../../world/barter-runtime.md), [BT11 ledger](../../research/ledger/items.md#merchant-stock-arc-world-090), [RK10–RK14 ledger](../../research/ledger/items.md#generated-once-containers-arc-world-098), [LW1–LW4 ledger](../../research/ledger/items.md#container-loot-window-arc-world-101), [RK15 ledger](../../research/ledger/items.md#npc-best-items-after-a-regeneration-arc-world-103)
