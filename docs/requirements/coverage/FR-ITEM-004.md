# [FR-ITEM-004](../items-economy.md#fr-item-004) — Keys, rings and item access actions

Status: Partial — in the viewer

## Implemented

Step data count locked doors as an attempt to open without a key (ARC-RES-049); keys and rings are drawn (ARC-DATA-020); the lock-picking skill unlocks, locks and jams doors and containers in the session lock state, lockpicks lower the difficulty (ARC-SKILLS-006, checked against the exe, PL1–PL7; in the viewer, map doors; and since ARC-UI-1127 containers of the map: armed lockpicks on a container walk to it and pick its lock).

ARC-WORLD-123 (checked against the exe, KY1–KY5): a key item that the hero takes (pickup, loot, an item from a dialog) merges into the hero's key list (the same that ARC-UI-081 shows in the keys tab), and the check for opening a door or container reads that list by the key-lock matching rule (id 1 opens everything and is opened by any key);

The witnesses of lock-picking are built (ARC-AI-2084); an NPC picks a lock through the session with its own skill and lockpicks or none (ARC-COMBAT-1776, the AI host's pick-locks attempt on a lock the scene names);

ARC-DEV-185 (MIG13 S12e): lockpick picking — goals 33 (skill 14) → 67 of the goal table (approach to the door, turn, attempt at a safe point of the frame);

ARC-DEV-319 (MIG14 S9d): a picking in progress is saved together with the approach to the door.

Containers are picked too (`PickContainer`), and keys that are bought or looted join the hero's list.

A follower's key items open a door and a container for the hero and the whole party, in both rule modes (ARC-WORLD-5755, ledger R5755-1).

## Left

A key ring is no item: it cannot be taken, and a key is never loose, given or dropped ([#6249](https://github.com/Simarglok/arcanum-steamwoven/issues/6249)). A filled ring in map data refuses its window's inventory; no installed map has one ([#6250](https://github.com/Simarglok/arcanum-steamwoven/issues/6250)).

The hero plays no lock-picking animation (no issue, FR-CHAR-019).

## Documents

[Step data](../../world/area-step-assessment.md#whole-maps-arc-world-018), [first house](../../research/first-building-evidence.md), [lock picking](../../world/pick-locks-runtime.md), [keys](../../world/inventory-runtime.md#key-items-arc-world-123)
