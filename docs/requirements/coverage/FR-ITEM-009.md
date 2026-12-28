# [FR-ITEM-009](../items-economy.md#fr-item-009) — Item use, effects, consumables and charges

Status: Partial — in the viewer

## Implemented

Healing item: use on a critter (self, NPC) through a healing skill check, charges (field 0xD5: −1, −5 on a critical failure below expert), destruction at 0, charges in the snapshot (schema 31), 4 AP in a turn-based round (ARC-SKILLS-005, checked against the exe HL1–HL5); throwing an item from the game cursor (ARC-UI-063, ARC-COMBAT-023; an ammunition stack in part, ARC-UI-086);

the inventory window uses any item of the hero in the original's order (0x462CC0, ARC-UI-025, IW16–IW17): right click or the "Use" button — on the hero, the Use icon — without a target (with Shift — on the hero); scroll check, the use script, item magick through the spell host, reading, healing, consumption of food and scrolls, 4 AP in the hero's own turn of the round;

a target cursor for an item with the "needs a target" flag (ARC-DEV-365, slice T-g of the RES-104 audit, [IA1–IA16](../../research/ledger/items.md#item-aiming-and-use-with-a-target-arc-res-113)): the Use icon without Shift opens interface mode 16 with a target mask per IA3 (the slot 0 spell, an object or cell for a trap device, any object for an item without a spell), a left press chooses the target like the spell cursor, a right press cancels;

use on an object immediately or by goal 39 (come up close, then use) by the spell's range and the "no ranged use" flag (IA8), on a cell — use on a cell (0x462FC0, IA12: without the scroll check and the use script, a trigger without a target) or goal 41 for a trap device (IA9, IA11); smoke stage `item-aim`.

Since ARC-SCRIPT-1481 the inventory use passes the hero as the use's target (the script's extra object) and the use script of a food item (the generic magic potion 30282, 729 placed items) runs: it reads the eater's hit points, fatigue and poison, destroys the item and heals (get hit points 107, get fatigue points 108, heal poison 128 in set S43; ledger [VT1–VT8](../../research/ledger/scripts.md#vitals-commands-and-the-food-use-script-arc-script-1481));

an NPC of the shown map that eats runs it through the AI host's item use (ARC-SCRIPT-1590, ledger VT10: the NPC is the triggerer, the target the extra object, its own list loses the food).

Since ARC-UI-1127 (slice E8-g) a healing kit aimed at another critter walks next to it (goal 39, the heal skill's range 1; the original starts the heal skill goal 33, which hero skill runs do not model for skill 10) and the session's heal runs on it at the goal's last node, so a follower or an NPC is healed through the same check, uses and 4 action points as the hero (smoke stage `item-aim`, step 6);

the item cursor on an item in the inventory window (the inventory bit of the mask) picks an item of the hero's own window and applies the use to it (ARC-MAGIC-1128).

Trap devices are placed (FR-ITEM-016), the Recharge component runs (ARC-MAGIC-1146), and hotkeys use items.

## Left

An item with a spell used with Shift on a target beyond the spell's range works from afar, the original does not use it ([#6302](https://github.com/Simarglok/arcanum-steamwoven/issues/6302)); within the range both use it at once.

The hero plays no use or healing animation (no issue, FR-CHAR-019).

## Documents

[Healing](../../world/heal-runtime.md)
