# [FR-ITEM-015](../items-economy.md#fr-item-015) — Stealing and planting an item

Status: Partial — in the viewer

## Implemented

The hero's pickpocketing (ARC-SKILLS-010, checked against the exe PP1–PP11): skill start (refusal of a petrified target and of self, string 525 for "no pickpocket" and mechanical ones, looting of the dead, the window in steal mode only with visibility), one attempt per drag (4 AP in turn-based combat, a common skill check against the victim's perception), success transfers gold up to 100, ammunition up to 20, the rest whole (through the ARC-WORLD-071 transfers), planting back, detection of a failure (a critical always, an untrained one by a 1..20 roll against perception, a master when planting never), a lowering of the thief's alignment after the theft, fate of kind 8;

a caught thief: the victim's script at point 11, the leader check and an AI attack event; in the viewer the "Pick pocket" palette, a window with Steal/Plant buttons on any map; with the game's art, the steal window in the original's look, where an attempt is dragging an item between grids or a right click on an item (ARC-UI-065, IW35–IW36);

a theft in progress is saved together with the approach (ARC-DEV-321, MIG14 S9e); an NPC thief steals gold by script action 115: a skill check against the victim's perception, up to 100 coins, a caught thief — the victim's script and an attack event (ARC-DEV-234, ARC-DEV-246, MIG13 S14l).

Stealing does not set flag 0x8000 "stolen" on the item (PP10); the check on sale to a fence already exists (BT3).

An item with the no-drop flag does not move in a steal or a plant: the attempt fails without being noticed, and the status line shows the refusal (message 111; ARC-WORLD-1283, PP3, NT2).

The steal window and its attempts are goal runs (ARC-DEV-184, -186, -323), the pane's button and the hotkey bar arm the cursor (ARC-UI-1113), a worn item can be stolen (ARC-DEV-1338), a companion carried to another map is a victim there as at home (ARC-WORLD-5730) and its items keep their own text, icon, sound, ground art and price there (ARC-WORLD-5810), the "item stolen" message of the hero is built (ARC-AI-5088), and an NPC thief's caught script runs (ARC-SCRIPT-2858).

Evidence: smoke stage `pickpocket`, `PickPocketStateTests`, `NpcPickPocketStateTests`.

A critter a spell or a script created is a victim as well (ARC-WORLD-5877).

The hero's coins are planted like any item: min(coins, 100) into the victim's one gold pile, without asking how many (ARC-SKILLS-5776, R5776-1, `PlantCoinsStateTests`).

Under the Original rules the cursor on a body opens it from where the hero sees it, without a walk; in Steamwoven he walks up to it (ARC-SKILLS-6728, [R6718-5](../../research/ledger/ARC-WORLD-6718.md), smoke stage `pickpocket`).

## Left

NPC thieves take only gold, as the installed scripts ask (PP15).

The missing animation is FR-CHAR-019's.

## Documents

[Pickpocketing](../../world/pick-pocket-runtime.md), [NPC gold and transfers](../../world/inventory-runtime.md#npc-gold-and-transfers-arc-world-071)
