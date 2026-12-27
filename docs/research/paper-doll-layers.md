# The inventory paper doll: body, layer order, places

Status: **Research**, work item ARC-UI-4410 ([#4410](https://github.com/Simarglok/arcanum-steamwoven/issues/4410)), 2026-12-28. It gathers what the ledger
already held ([IW14, IW20–IW25](ledger/ui-audio.md#inventory-window-art-arc-ui-051), [R6179-1 to R6179-5](ledger/ARC-UI-6179.md)) and what was read for it: the
hero's own inventory window (mode 0) of the retail 1.0.7.4 `Arcanum.exe`. One reader in the exports, no oracle (F1); two facts about the pictures were looked up in
the installed data and are marked so. Requirement: FR-UI-007. No production code changes.

## Answer

**There is no body.** The original draws no figure under the worn items, neither one for the hero's sex and race nor a common one. The doll is an empty grid in the
window's background; on it lie the pictures of the worn items, each in its own fixed slot, and a silhouette cover in each empty slot. Verdict for the whole page:
in the original.

## Body

- The background routine 0x5782D0 reads the window's mode (0x683464) and, for barter only, 0x681100. It gets no critter, so sex, race, body type and worn armour cannot
  enter. Modes 0, 5 and 6 always give interface art 223 (`PDoll`).
- Installed data: art 223 shows wood, the frame of the round view, the name plate, an empty grid and two pits for the ratings. No figure is painted on it.
- In mode 0 neither the redraw 0x576520 nor the open 0x5727B0 draws the hero's own art or portrait. The portrait code (0x553D10, 0x4CE470, 0x4CE680) serves modes 1 to 6.
- The hero is seen only in the round view at the top left, which is a copy of the game picture.

## Layer order

The redraw 0x576520 in mode 0, from the lowest layer to the highest:

| # | Layer | Address |
| --- | --- | --- |
| 1 | background 223 at (0, 0) | 0x5765A0 |
| 2 | pack frame 221 at (358, 0), beside the doll | 0x576B89 |
| 3 | the lines weight, encumbrance, speed | 0x576CEC, 0x576D87, 0x576DE7 |
| 4 | damage value, armour value | 0x576EBB, 0x576EF8 |
| 5 | the five counts: gold and four kinds of ammunition | 0x576F9F |
| 6 | drop box, use box | 0x577054, 0x5771AC |
| 7 | the hero's items in the order of his item list, grid and worn items mixed | 0x577284..0x577831 |
| 8 | covers of the wear slots that drew no item, in slot order | 0x5778BE |
| 9 | round view: the copied game picture, then its ring, art 233 | 0x551080, called at 0x57829D |

- A worn item in step 7: the fill of the weapon slot when the weapon is too heavy (0x577401), the picture (0x5774D7), the line with the minimum strength over it (0x577583).
- Not drawn in step 7: an item on the cursor (item flag 0x10), items at the locations 2000..2009 and items with flag 0x2 of field 0x13.
- The round view is switched on by the open after its own redraw (0x550DA0, called at 0x57336F) and is drawn again after each redraw of the game view (0x558110).
- An item in the hand is the mouse cursor (0x5755A0), always with its **inventory** picture (field 0x5D), also when it was taken off the doll.

## Places

A worn picture is centred in its slot ([R6179-1](ledger/ARC-UI-6179.md)); a cover lies at the slot's corner. The table is 0x5CAC58, in window pixels:

| Location | Slot | x, y | Size | Cover |
| --- | --- | --- | --- | --- |
| 1000 | helmet | 151, 107 | 64 × 64 | 241 |
| 1001 | ring 1 | 247, 107 | 32 × 32 | 246 |
| 1002 | ring 2 | 279, 107 | 32 × 32 | 247 |
| 1003 | medallion | 247, 139 | 64 × 32 | 245 |
| 1004 | weapon | 23, 170 | 96 × 128 | 249 |
| 1005 | shield | 247, 171 | 96 × 128 | 248 |
| 1006 | armour | 119, 171 | 128 × 160 | 244 |
| 1007 | gauntlets | 55, 107 | 64 × 64 | 243 |
| 1008 | boots | 150, 331 | 64 × 64 | 242 |

The slots of gauntlets and weapon share one row, y = 170 (x 55 to 118); no other two overlap. Installed data: of the glove pictures only number 2504 (Chain Gloves) reaches that
row, with three pixels.

## Which picture

- A weapon (type 5) has its worn picture in field 0x71, armour (type 7) in field 0x97; any other item is drawn with its inventory art, field 0x5D (0x577443..0x577464).
- The file name comes from 0x4EC290. The id's place bits choose the list (0x504490): 0 `item_ground.mes`, 1 `item_inven.mes`, 2 `item_paper.mes`, 3 `item_schematic.mes`. The line is the
  id's number, plus 20 × (subtype + 50 × item kind), plus 20 × (5 × coverage + 10) for armour with a coverage.
- The lookup gets the item's id only: the wearer's sex, race and size change nothing. Wearing an item does not rewrite the fields.

## The client

The client draws the same: background 223 without a body, the worn pictures, the covers. One difference: it draws slot by slot, so the three pixels of the Chain Gloves lie over the cover of
an empty weapon slot instead of under it ([#6459](https://github.com/Simarglok/arcanum-steamwoven/issues/6459)). Known before: the line with the minimum strength
([#6331](https://github.com/Simarglok/arcanum-steamwoven/issues/6331)).

## Not read

When the button library redraws the window's buttons (sort 340, 676, 677) relative to this redraw. None of them covers a wear slot.
