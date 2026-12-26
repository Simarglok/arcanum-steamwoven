# [FR-ITEM-011](../items-economy.md#fr-item-011) — Durability, breakage and repair

Status: Partial — in the viewer

## Implemented

Durability rules (ARC-WORLD-053): maximum and current durability, the damage setter, two-step breakage (broken, then removed), what a broken item blocks (wielding, sale, schematics; use — no, TC9), the PC sale price accounting for damage, the repair price with the TC7 switch and the item side of repair;

the session stores the state of every item of the kit, PCs and seeds on any map (schema 22), a worn item is taken off when it breaks; verified in the exe by two readers (DU1–DU8) and on 798 prototypes.

The hero's Repair skill fixes the hero's own item by the original's rules: the roll changes nothing, a share of effectiveness, loss of hp_adj by training, a master fixes the broken, fate — a full repair (ARC-SKILLS-007, checked against the exe, RP1–RP5; in the viewer "Repair" in the inventory window);

the window of the item under the cursor shows the durability of a weapon, armor and an item with flag 0x20 by session state, a broken item without a line (ARC-UI-108, OH12–OH18).

The item repair window and the item identify window of the dialog replies `ri` and `ii` (ARC-UI-1731, ledger IS1–IS7): the talk ends and a diagnostic list opens over the hero's items; the first click quotes an item (identify 100; repair by the NPC's training and the TC7 price), the next pays and does it (the NPC's forced Repair run, the identify mark);

the original's stale-price slip is the Original setting; the original look and the generated lines are built (ARC-UI-1765, IS8–IS11).

Combat calls them through the wear of armor and weapons (ARC-COMBAT-007, in the viewer too) and the hero's hit on an item on the ground (ARC-COMBAT-008), and damage without an attacker (script 60/138, a spell, cell burning, a trap, acid on a worn item) breaks an item on the ground and one worn by an NPC or the hero by the same durability step without a schema change (ARC-COMBAT-025, OD16; an item in a backpack, container and junk pile is not touched by the area).

The bust sounds and scripts run (ARC-RENDER-1126, ARC-SCRIPT-4206), and a trader or a follower repairs for money in the original's window (ARC-UI-1731, -1765).

## Left

A broken item keeps its whole picture in the inventory (no issue).

The repair button inside the barter window does not offer the paid repair (no issue; the dialog's repair reply does).

An attack breaks no wall: no attack reaches that branch in the original.

## Documents

[Item durability](../../world/item-durability-runtime.md), [technology research, durability](../../research/technology-evidence.md#item-durability-fr-item-011), [equipment](../../world/equipment-runtime.md), [technology item scripts (ARC-RES-112)](../../research/ledger/technology.md)
