# [FR-ITEM-001](../items-economy.md#fr-item-001) — Item ownership, containers and moving

Status: Partial — in the viewer

## Implemented

Session inventory: pickup from the ground, looting a dead NPC, the dialog `IN`, the item-insert script (ARC-SCRIPT-013), the "take", "give" and "remove" scripts on transfer (ARC-SCRIPT-041); the recipient's transfer script (point 32) on the hero's give into an NPC or container (ARC-SCRIPT-2827; the drop script (point 5) on a critter's critical, arm-hit and spell weapon drops, ARC-SCRIPT-2853; the remove-item script (28) on destroy item named, the hero's used-up item and an NPC's deleted list item, ARC-SCRIPT-2854, and the spell path's spent scroll or food, ARC-SCRIPT-2881; the restock clear, a body's inventory walk and the piles a move empties run it too, ARC-SCRIPT-2879; the last item of a dissolving junk pile ARC-SCRIPT-2899 and an item destroyed inside a pile ARC-SCRIPT-3266, the stacks a spend empties, the hero's coins paid to an NPC, the whole-stack drop and throw and the assembly's components ARC-SCRIPT-2900 (script take-gold action #3255), the invulnerable items a script destroy of an NPC or container takes out ARC-SCRIPT-2880, the invulnerable items a created critter's destroy drops ARC-SCRIPT-2903; the NPC's critical drop of a worn item runs its wield-off and remove-item scripts since ARC-SCRIPT-2856 and the hero's since ARC-SCRIPT-2886, the NPC's worn items taken out by a script destroy's or a created critter's destroy walk, destroy item named, a body's walk and a restock clear run wield-off (25) before remove-item since ARC-SCRIPT-2885 (the summoned critter's full walk at its end and its death, destroyed items too: ARC-SCRIPT-2948); ARC-SCRIPT-2857: a holder's transfer script is no gate of a new pile, stack or restock item, as in the original, whose created objects have no parent; their get and insert-item scripts are #2887, and those of an item the script create-item action or a follower's disarm puts into an NPC's list ARC-SCRIPT-2912, and of a created object the hero receives (a new ammunition stack from a take, the hero's first gold pile from a take or the dialog's gift, a created item or trap device) ARC-SCRIPT-2910, and those of the incoming created ammunition object that merges into a stack, a restock line's or the script create-item action's, ARC-SCRIPT-2909; a gold or ammunition move onto an existing pile or stack and a restock's coins onto a persistent pile create no object and run none);

a refused new pile or stack of a move into an NPC or a container (skipped get script, refused insert check) lies on the holder's tile with the coins or units out of the giver (ARC-SCRIPT-2911; hero's ammunition stack #3232, created item #3233); the insert-item script (21) on the source pile of a gold or ammunition move, the destination as triggerer (ARC-SCRIPT-2855: takes, barter open and payment, steal, ammunition to an NPC, junk piles, the merge of a declined split throw; NPC steal and the dialog's follower payment: #2882);

the window on `I`; the loot, steal and See Contents windows lay the holder's grid out again at their open, as the original's open does (ARC-RES-1410, [XR16 (g)](../../research/ledger/spell-runs.md#magic-audit-executable-reads-arc-dev-357)); the store of NPC inventory changes by NPC identity (ARC-WORLD-055: added created items, removals; looting and `IN` see them; schema 29; checked against the exe NI1–NI7);

works on any map in map mode; the T0 view of owners (ARC-DATA-012; an item with the inventory flag that no list names does not block the seed of the town window and lies apart as "detached", as in the original it is unreachable, ARC-DEV-085); the contents of a container broken by an attack lie on the ground in its cell and can be picked up (ARC-COMBAT-008);

the store of the hero's items put on the ground (ARC-WORLD-059, schema 32, checked against the exe PI1–PI6): a critical drop puts them on a cell chosen by the original's rules (ARC-COMBAT-010, DC1–DC8), pickup returns them to their list, the viewer draws spilled, dropped and placed items on their cell and picks them up by click (ARC-RENDER-033);

ammunition stacks in hero and NPC lists (ARC-WORLD-066, schema 34, checked against the exe AM1–AM7): merge by prototype on pickup, looting, `IN` and NPC restock, units spent with the stack removed at zero, the windows show the unit count.

NPC gold in piles with partial transfer, transfer of a hero item into the list of a live NPC and back (a transferred kit item or a picked-up one returns to its own list), transfer of ammunition units between hero and NPC (ARC-WORLD-071, schema 39, checked against the exe NT1–NT4).

A created item keeps its magick-technology complexity in all moves: in the hero's list, on the ground, in an NPC's list and in the save (ARC-WORLD-083, schema 41, checked against the exe MC1).

Looting a dead NPC also takes worn items (ARC-DEV-202, checked against the exe WL1–WL3: Take all and transfer do not check "worn", removal takes the item off; taking off by the "unwield" script 25 goes through the script node; item effects on taking off are not modeled).

Taking into the hero's list checks room in the 10×12 grid (ARC-DEV-333, B48, checked against the exe WE4, WE10): pickup, looting, Take all, purchase and theft refuse when there is not enough room, the item stays in the source, Take all moves what fits and leaves the rest in the body, a crafting product without room lands on the cell, a stack that merges with an existing one needs no room (stage `loot-room`);

the dialog `IN` runs the same check, and an item the insert check refuses (room, weight, Technophobia) does not fail the conversation but lies on the hero's tile, in a junk pile when items lie there, with its decay timer, as the original's `IN` does (ARC-WORLD-1131, checked against the exe 0x415BA0; the transfer script's skip default is not routed this way).

The session object catalog (ARC-DEV-084…091, MIG6): one ID space, one path for creation and deletion, hero, NPC and container lists, piles and puddles — records found by entity.

The no-drop item flag (0x20) refuses every whole-item transfer between holders at the original's remove check (0x466DA0, after the recipient's transfer script and before the insert check; a worn item with the flag too): loot of a body, container or junk pile, a take from a living NPC, the hero's give and sale, and the dialog's `IN` (which then lays the item at the hero's feet, as the original does, NT2, VP5, ARC-WORLD-1283);

the refusal carries item.mes 111 (`InventoryMutationResult.PcMessage`) and the windows show it in their own wording; a kit or made item's flag comes from its prototype (`AttachItemNoDrop`).

A ground item the hero took and gave on to an NPC (a companion in the exchange window) or that an NPC took stays off the map's drawn ground and is no pickup target after a map change and a window move: the host hides every seed ground item the session's ground no longer lists (ARC-WORLD-3122, smoke stage `take-return`).

`AddItemToNpc` and `RemoveItemFromNpc` call the schematic crafter (ARC-TECHNOLOGY-006) and the spell-item expenditure of the NPC (`SessionSpellCasterItems`), barter, trader restock (ARC-WORLD-094, ARC-WORLD-096) and the ARC-WORLD-071 transfers go by their own session paths; with ARC-DEV-175 (S11c) a click on an item on the ground is the hero's goal 15 `ag_pickup_item` in the goal table (the hero walks to the item's cell by goal 8 with range 0, like an NPC, then goal 16 takes the item; read this way in the exe, GT131–GT137), and a click on a body, container or junk pile is goal 81 from S11b (range 1, then the loot window);

the action is applied at a safe point of the frame, the former "walk and take" (`_inventoryAfterRoute`) is gone; the Alt action outside combat (0x4445A0, ARC-INPUT-1946) moves a loose item or a dead NPC's body within one tile onto the hero's tile and moves nothing from farther away; A click on a container is verified by the stage `container-click` (ARC-DEV-299, B23, town window `--sector 1409,1314`, 27 containers): 13 open the loot window (all 4 trash cans, prototype 3075, among them), locked ones refuse without a window, one container is unreachable (no standing cell nearby), 8 stand in houses under a drawn roof and cannot be picked by click (7 of them are locked, so looting loses only the safe; per RF10 the original also picks nothing under a drawn roof pixel; whether the hero next to a container fills the roof above it is not read: open, handed to a separate task, read 0x439D30).

ARC-WORLD-1288 (VP6, VPG3, 2026-11-12): an NPC that drops a weapon (item type 5) or an armour item (type 7) through the session's drop (a critical's drop, an arm hit's, a spell's weapon block) gets LOOK_FOR_WEAPON or LOOK_FOR_ARMOR on its danger record (saved by the snapshot); any other item type and the hero's drop set none.

An item's ground art can be changed by a script's change art number (ARC-SCRIPT-1779, [ledger AN10–AN12](../../research/ledger/scripts.md#change-art-number-arc-script-1735-e5-a-tail)): the number within its type's range, kept by the item's identity in the saved object field `obj.art`, carried with the item between holders and maps and drawn on the ground and in flight (ARC-SCRIPT-1826: also for an item of another map's data carried here and for a made or script-created item, whose record `made:n` follows it, ledger AN18);

the inventory art and the paper doll stay, as in the original.

An NPC and a container take the original's weight and grid room test (ARC-UI-2571, ARC-UI-5163, `AreaAiHost.GridInsertCheck`), and generated gold lies in containers.

An item given in the loot window is refused by a body that cannot carry it and by a body, container or junk pile without a free place; it stays with the hero, who reads the line of `item.mes` (ARC-UI-6252, [ledger](../../research/ledger/ARC-UI-6252.md)).

It lies on the released cell when it fits there, and a body wears what is released on a fitting empty slot of its doll (ARC-UI-6489, [ledger](../../research/ledger/ARC-UI-6489.md)).

An item the hero cannot take there stays with the holder and the hero reads the line too (ARC-UI-6490, [ledger](../../research/ledger/ARC-UI-6490.md)).

## Left

## Documents

[Session inventory](../../world/inventory-runtime.md), [items on the ground](../../world/inventory-runtime.md#placed-items-arc-world-059), [drop cell](../../world/inventory-runtime.md#drop-cell-arc-combat-010), [items on the ground in the viewer](../../world/inventory-runtime.md#ground-items-in-the-viewer-arc-render-033), [inventory window](../../rendering/terrain-viewer.md#inventory-window-pickup-and-loot-arc-ui-004), [T0 inventory](../../world/area-inventory-view.md)
