# [FR-ITEM-016](../items-economy.md#fr-item-016) — Traps and placeable devices as item actions

Status: Implemented

## Implemented

Trap devices read in the exe (ARC-TECHNOLOGY-010, TP1–TP8, F2): use of an item with flag OGF_IS_TRAP_DEVICE before the script and charges, placing on an object or cell (the device is spent, marker files 4067/4069, NPC alarm for record 176), the "Traps" event after 88 000 ms of game time and the launch of a record without a source on the cell;

15154 and 15193 are such bombs with a timer (DVD1 — not a data fix), 15100 and 15120 are script traps.

The trap-script mark on an object exists since ARC-COMBAT-011.

Map traps as session state and in the viewer are covered in row FR-NAV-006 (ARC-WORLD-076, ARC-WORLD-107, ARC-WORLD-110: the test, the detection gate, disarming and the device, built-in scripts 30000..30007 with effects, triggering on use, on the player's step and on a hit, ARC-DEV-260; trap damage pays a share of experience, ARC-DEV-295, ARC-DEV-296).

A device is placed on an object or a tile: the timer bombs go off after 88 s (ARC-WORLD-124), a script trap goes onto a door or chest without a script (ARC-WORLD-125) and fires at its use; the trap shot 30002 flies (ARC-TECHNOLOGY-1635).

A script trap laid on the ground (15100, 15120) goes off once under whoever steps on its marker, the hero and its companions included, can be spotted by a free NPC and is disarmed by the hero or a follower; it waits through a save and a map change (ARC-TECHNOLOGY-5459, LT1–LT5); it is drawn, named and ringed under the pointer as a trap, and an explosion or a spell damages it until it goes off with no victim and is gone (ARC-TECHNOLOGY-5471, LT6, LT7).

## Left

An NPC lays no device: none in the AI data (IA15).

## Documents

[Trap devices](../../research/ledger/technology.md#trap-devices-arc-technology-010), [devices](../../world/tech-devices-runtime.md), [trap state](../../world/trap-state-runtime.md), [placed devices](../../world/trap-device-runtime.md)
