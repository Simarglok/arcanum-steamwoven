# [FR-ITEM-008](../items-economy.md#fr-item-008) — Identification, name, description and examination

Status: Implemented

## Implemented

The displayed name as a function of the original's examination (key, unidentified item, unfamiliar NPC); the name under the cursor (ARC-UI-005), in the inventory window; the name and weight of a taken item are not lost when the main map window is moved (ARC-DEV-314, B01) and after a fresh load of a save where the item was taken in another window (ARC-DEV-354);

an NPC's name depends on whether the NPC remembers the hero (0x45F970, ARC-DEV-172), and is read the same way in barter and in the theft and looting lines (ARC-DEV-297); the examine script (point 0) runs on every description of an object (ARC-DEV-326, B18), for an item the session made too (ARC-SCRIPT-1119), for an item under the pointer in the barter window and for the dialog's speaker at its start (ARC-UI-1120, HK25), for a follower under the pointer on his portrait (ARC-UI-1281, HK26);

the window under the cursor: item lines after the name — strength, technology, weight, charges, durability (ARC-UI-108), for a creature level, reaction, stealth, alignment (ARC-UI-109), for a portal, container and scenery a fourth line (ARC-UI-107).

An item the map instance makes hexed and magickal over a plain prototype (the Hexed Dagger of Bessie Toone's mine) keeps its hexed mark and unknown description in the session's weight row (schema 109, ARC-WORLD-4191), so away from its map it still shows its unknown name and blue until identified and orange after.

The identify window of the `ii` reply (ARC-UI-1731, IS1–IS4): an NPC identifies a hero's item for 100 gold (the original look with the NPC's generated line, ARC-UI-1765, IS8–IS11; a diagnostic list behind a switch).

The Identify answer for an NPC opens its read-only character sheet (ARC-UI-1127, the Read Aura case of [Identify](../../world/spell-cast-host.md#identify-arc-magic-032)).

Unidentified and hexed items keep their state in the save (schema 109).

Evidence: `SessionSpellCasterIdentifyTests`.

## Left

None.

The original has no separate examination panel either: the description is drawn in the message window.

## Documents

[MES and names](../../formats/mes-reader.md), [hover tooltip](../../rendering/terrain-viewer.md#hover-tooltip-and-action-cursor-arc-ui-005)
