# [FR-ITEM-005](../items-economy.md#fr-item-005) — Equipment and slot legality

Status: Implemented

## Implemented

Wield rules in the source order (checked against the exe, EQ1–EQ14), replacement and unwielding in the session; best items and wielding the kit of a ready-made hero at start (ARC-WORLD-034); with the settings file's `auto switch` line on (off by default; the options window's Auto Switch Weapons line writes it, ARC-COMBAT-1738) the hero's weapon that a hit wore out, an attack with no ammunition and a weapon an NPC's strike dropped, destroyed or broke is replaced at once by the best weapon left for the struck target (ARC-COMBAT-1720, ARC-COMBAT-1738, PI5; the hero's self-hit, spell, trap and script strikes not built);

the player wields and unwields items with the paper doll buttons in the inventory window (ARC-UI-015) and by dragging with the mouse between the 10×12 grid and the doll slots; a displaced item goes to the first free cell and stays on the cursor, the room and weight checks on rearranging are as in the original (ARC-UI-019, IW10–IW15);

any item of the hero can be dropped onto the hero's cell (drop script, the no-drop flag, junk pile, decay; ARC-UI-025, IW16); the quantity window asks how many units of an ammunition stack to drop or how much gold and ammunition to take from a dead NPC (ARC-UI-029, QW1–QW6); an NPC in the viewer fights and defends with what is worn on it in the session: the best-items record after restock, given and created items (by prototype), without taken-off, dropped, destroyed and broken ones;

the NPC's firearm level is read from its tech skill, as in the exe (ARC-WORLD-106, NF1); the hero in the viewer is drawn in the worn body armor: its type and palette from the item's use art, without armor — underwear (ARC-WORLD-112, checked against the exe BA1–BA6).

An item in the hero's grid and in a junk pile takes as many cells as its art in the inventory (ARC-UI-055, checked against the exe, 0x461780).

A game-made item of the hero (`made:`, no row in the map data) takes its wield, use, heal, lockpick, spell and state values from its prototype, and does not stay without them after being taken from a body or crafted (ARC-DEV-305, B36, B01; regression — the stage `inv-carry`).

The same prototype reads are done for the other places where an item was looked up only by the map row: the picture of a dropped made item (by hero and NPC), item sounds and the sound of a hit on the worn made armor of an NPC (ARC-DEV-315, one helper `AreaMadeItems` in `Arcanum.World`; tests `AreaMadeItemsTests` and `AreaNpcSessionWearTests`).

NPCs and companions show the body armour, weapon and shield they wear now (ARC-RENDER-4174, -4176), the hero's gold is dragged and thrown (ARC-UI-094), the quantity window asks in barter and for junk piles, and an item that enters or leaves an NPC's list makes the NPC wield its best items again (ARC-WORLD-1284, ARC-AI-1139).

## Left

None.

The body art has no helmet, gloves, boots, rings or medallion in the original's files either.

An item with spells refuses without a spell host of the map.

Evidence: `EquipmentStateTests`, `EquipBestTests`, smoke stage `worn-light`.

## Documents

[Equipment](../../world/equipment-runtime.md), [body armor art](../../world/equipment-runtime.md#body-armour-art-arc-world-112), [inventory window](../../rendering/terrain-viewer.md#inventory-window-pickup-and-loot-arc-ui-004)
