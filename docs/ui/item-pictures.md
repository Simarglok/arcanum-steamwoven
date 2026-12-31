# HD item pictures: the census

Status: **Research**, work item ARC-RES-6176, first part of the preparation of the epic
[#6175](https://github.com/Simarglok/arcanum-steamwoven/issues/6175). The owner accepted the look on the pilot on 2026-12-27 ([recipe](item-picture-recipe.md)).

## The table

[`item-pictures.tsv`](item-pictures.tsv): UTF-8, tab-separated, LF, one header line, one row per number of `art/item/item_inven.mes` and
`art/item/item_paper.mes`, sorted by set (`inventory`, then `paper`) and number. Read the columns by name; new ones are only added at the end.
An empty cell is written `-`; a list is separated by `,` (items by `; `).

| Column | Meaning |
| --- | --- |
| `number` | the message number of the table (the key the item art id gives, `schematic_items.art_key`); the same number is the same item in both sets |
| `set` | `inventory` (`item_inven.mes`) or `paper` (`item_paper.mes`, the worn picture) |
| `file` | the ART file in `art/item/`, as the table writes it (4064: its real name) |
| `kind` | kind of item: `sword`, `dagger`, `armour-plate`, ... |
| `group` | the drawing group (one issue each); `-` when nothing is drawn |
| `make` | `draw` (a drawing of its own), `size` or `recolour` (made from `master` by a rule), `same` (the same picture as `master`, nothing to do), `none` (not needed) |
| `master` | `set:number` of the picture it is made from, else `-` |
| `width`, `height` | pixels of the first frame; `-` when the file is missing |
| `palettes` | the palettes the file holds |
| `palettes_used` | the palettes the met items use; the first is drawn, each further one is a recolour of it |
| `size` | `S`, `M`, `L` of an armour or garment, else `-` |
| `wearer` | who wears it: `male`, `female`, `any`, else `-` |
| `partners` | the item's other pictures as `set:file` (`inventory`, `paper`, `ground`, `schematic`) |
| `items` | the prototypes that use it: `number name`; at most six, then `+N` |
| `reach` | can the player meet the item: `yes`, `no-user` (no user found), `unsure` |
| `reason` | why: the strongest source found |

The table is made by [`item_census.py`](../../tools/steamwoven_ui/items/item_census.py) from the installed game, in about 15 seconds and with the same
result each time; it needs only Python, the sheets also Pillow:

```sh
python3 -B tools/steamwoven_ui/items/item_census.py table  --game "$GAME" --out docs/ui/item-pictures.tsv
python3 -B tools/steamwoven_ui/items/item_census.py check  --game "$GAME"            # is the tracked table what the game gives
python3 -B tools/steamwoven_ui/items/item_census.py summary                          # the numbers of this page
python3 -B tools/steamwoven_ui/items/item_census.py lists  --out DIR                 # the list of each group's issue
python3 -B tools/steamwoven_ui/items/item_census.py sheets --game "$GAME" --out DIR  # contact sheets, never into git
```

## Result

| | Inventory | Worn | Together |
| --- | ---: | ---: | ---: |
| Numbers in the table | 712 | 415 | 1,127 |
| Different file names | 652 | 369 | |
| **To draw** (`draw`) | 528 | 177 | **705** |
| Made by a rule from another picture: `recolour` | 13 | 5 | 18 |
| Made by a rule from another picture: `size` | 31 | 26 | 57 |
| Further colours by palette, made by a rule | 43 | 31 | 74 |
| The same picture as another number (`same`) | 17 | 122 | 139 |
| Not needed (`none`) | 123 | 85 | 208 |

Most worn pictures of helmets, boots, gloves, rings, amulets, shields and plate armour are the inventory picture itself. Of the 705 drawings 118
have a long side of at most 32 px, 215 of 33 to 64, 280 of 65 to 128 and 92 more (the largest 234).

**Images.** Measured on the schematic drawings #4240 (2026-12-26, provenance records of its 44 batches): 77 images for 23 pictures, 3.3 a picture,
and 5 refusals among 82 requests; this includes the search for the style. The same rate gives about 2,300 images for 701 drawings; at 2 a picture,
if the pilot settles the style first, about 1,400. Several small items in one image
([#6177](item-picture-recipe.md#several-items-in-one-picture)) make it less: 589 images for one round. The share of the weekly limit was not
measured there; the pilot has to.

## Can the player meet it

A bounded reading of the installed data, one answer per picture with its strongest reason. Read are: the objects of all 1,680 sectors and
12,723 mobile files of the 81 maps (all records read to their last byte), 1,423 prototypes, the stock lists of `InvenSource.mes` that a
placed, encountered or scripted critter or container carries (rate above 0), the critters of `wmap_rnd.mes`, the backgrounds, the items the executable
makes itself (`BUILT_IN`), the schematic table, the actions of 2,399 scripts and the dialogs.

- `yes` (918): placed on a map, in a met stock list, on an encounter, in the new hero's kit, the product of a learned schematic or of a found one
  whose paper is met, or made by a script that something met carries or calls. One picture has no prototype of its own: 7000, the key ring that holds a key,
  which the client sets instead of the empty ring's 7001 ([R6249-5](../research/ledger/ARC-WORLD-6249.md)).
- `unsure` (1): 9135, the noise maker decoy: the product of a found schematic whose paper nothing gives. It is drawn last in its group.
- `no-user` (208), kept in the table with the reason: 84 pictures of broken items (numbers from 10000: neither the original's name function 0x4EC290
  nor the client asks for them), 95 that no prototype and no placed item uses, 29 used only by items that nothing gives.

Limits: what a script makes is counted when the script is carried or called by a literal number, whether or not its line is reached; seven
actions make an object whose number is computed. The scripts of the dialog lines and `change art number` (action 59) are not followed.
Dialogs make no item: `IN` with a negative name hands over one that exists. Of the 128 names
the dialogs hand over, 125 are on a met item; 5664, 5666 and 5681 are on none, and no picture depends on them. Items on the maps "Network Test" and "Multi2" alone would be `unsure`; there are none.

The list misspells the file of 4064 (elixir of hypnotic suggestion, a found schematic's product): it says `i_elixir...`, the archive holds
`i_elixr...`. The row names the real file; the client and the tools correct this one name and look for no similar ones
([ledger](../research/ledger/ARC-UI-6299.md)).

## How the game draws them

Read from the client's code; the original's side from the ledger ([IW22](../research/ledger/ui-audio.md), HK18).

| Where | Picture | Code |
| --- | --- | --- |
| Inventory grid, loot, container, steal, barter, identify, repair | inventory | `AreaInventoryGridArea` (`src/Arcanum.Godot/Items`) |
| Worn on the doll, the hero's (own size) and the partner's (two thirds) | worn for weapons and armour, as the original ([ARC-UI-6179](../research/ledger/ARC-UI-6179.md)), else inventory | the same, `AreaItemIcons.WornFrame` |
| Held item | inventory; outside the window as the game cursor, at the original's size | the same, `ViewerCursor` |
| Quick slots | inventory when both sides are at most 32 px, else the icon of the item's type (interface art) | `AreaItemIcons.Icon` |
| Schematic window, the ingredients | inventory | `TerrainViewerAreaSchematicArt` |
| Quantity pane | worn, only gold and the ammunition kinds | `TerrainViewerAreaQuantityPane`, `QuantityIcons` |

- **Place.** The picture is centred in its cells of 32 x 32 or in the doll's slot, and only made smaller when it is larger than its place; on the partner's doll it is always two thirds of its size. An item's
  cells come from the size of its original inventory picture ((pixels - 1) / 32 + 1 a side), so an HD picture must not be measured for them.
- **Scale.** The windows are drawn at `min(W / 800, H / 600)`: 1.28 at 1024 x 768, 1.8 at 1920 x 1080, 2.4 at 2560 x 1440, 3.6 at 3840 x 2160.
  The original is drawn with the nearest filter, the HD picture with the smooth one.
- **Master.** The item tool ([recipe](item-picture-recipe.md)) makes 4 px per original pixel, a whole number so that the frame stays exact (the kit has 3.6):
  an item of 32 x 32 is 128 x 128, the largest (232 x 234) 928 x 936. At 2560 x 1440 it is drawn at 0.6 of that, at 1920 x 1080 at 0.45.
- **Marks.** Nothing is drawn over the picture: no mark for hexed, magickal or unidentified items (the item window colours the name), no
  count. A broken item's picture is multiplied by pure red in the two grids (red stays, green and blue go to 0;
  [R5763-1](../research/ledger/ARC-UI-5763.md)), an HD picture too, so a pack needs no picture of its own for it. Under it lie the dark red fill of a weapon too heavy for the hero and the fill of the item chosen for a service. The schematic window
  shades an ingredient when the skill is too low. The colour variant is the palette in the item's art id, bits 4 and 5.
- **HD.** With the HD option on every place of the table above draws the HD pack's picture of the item's file and palette where the pack has one, in the original's rectangle; without one, or with HD off, the original
  ([how](../formats/hd-pack.md#item-pictures-arc-ui-6180), [installing](../workflow/hd-pack.md#item-pictures-arc-ui-6180)). The system's cursor (an item held outside the windows) keeps the original's size, so there the HD picture is only smoother.

## Rules of the table

- `same`: every pixel equal in the first palette.
- `recolour`: measured (one size, outlines equal to 99.5 %, light and shade correlated by 0.80 or more), then looked at. Twelve of the measured rows have
  a sign, an emblem, an ornament or another weave of their own and are `draw`.
- `size`: only the pairs of the tracked list [`item_rules.tsv`](../../tools/steamwoven_ui/item_rules.tsv). Many garments are one rendering, mirrored,
  scaled and cut off. `item_batch.py sizes` makes one size from the other by rule and measures the result; 96 of 121 pairs from a larger to a smaller
  size passed, and 92 of them were confirmed side by side. The other four show another sign, stars or another cut. The largest size is the master.
- A master may itself be made from another, so follow `master` to a `draw`. The `draw` lines of `item_rules.tsv` are the exceptions seen by eye.
- What no rule makes is `draw` in the same group: the small robe has a hood, the white suit and the dresses have their relatives' outline but other light,
  the college amulets one rim with 16 signs. The relative is the reference.
- The same file under another number, or in the worn set, is drawn once; its colours are collected at the master.

## Groups in the order of work

38 groups of 15 to 30 pictures, each an issue under #6175, started one after another by the coordinator now that the pilot's look is accepted. The order is set by hand from how
often a kind lies on the maps and in the stock of placed critters and containers (objects placed plus holders of each item): potions, herbs and food 2,418,
money, ammunition and papers 2,276, medicines 881, machine parts 1,556, daggers and thrown weapons 1,204, gems 1,362, chemicals 1,189, rings and amulets 1,733, down to
suits 124, pistols 131, rifles 73 and grenades 14. Moved forward are the daggers and the jackets, which the first hours show; quest items (single pieces) and the kinds a
refusal is likely for stand last. An item's inventory and worn picture, its sizes and its variants are always in one group. The
contact sheets are in the image archive of ARC-RES-6176 as `ARC-RES-6176-<group>.png`.

| Order | Group | Issue | Pictures | Draw | By a rule | Palette colours | Refusals to expect |
| ---: | --- | --- | ---: | ---: | ---: | ---: | --- |
| 1 | `potions-food` | #6181 | 30 | 28 | 2 | 0 | the poison bottles and the wine and brandy labels |
| 2 | `money-papers` | #6182 | 20 | 20 | 0 | 0 | the ammunition (bullets, charges) |
| 3 | `medicines-1` | #6183 | 24 | 24 | 0 | 0 | the poisons, venom and hallucinite by name |
| 4 | `medicines-2` | #6184 | 23 | 23 | 0 | 0 | the poisons, venom and hallucinite by name |
| 5 | `machine-parts` | #6209 | 28 | 28 | 0 | 0 | the gun parts (chassis, chambers) |
| 6 | `daggers-1` | #6185 | 22 | 22 | 0 | 0 | blades: seldom, when named as an item on a table |
| 7 | `daggers-2` | #6186 | 22 | 22 | 0 | 0 | blades: seldom, when named as an item on a table |
| 8 | `jackets` | #6193 | 23 | 11 | 12 | 0 | - |
| 9 | `gems` | #6212 | 19 | 19 | 0 | 0 | - |
| 10 | `chemicals` | #6211 | 22 | 22 | 0 | 0 | black powder, nitroglycerin, saltpeter, fertilizer and acids by name: describe the vessel only |
| 11 | `rings-amulets-1` | #6199 | 20 | 20 | 0 | 6 | the necromantic signs with a skull |
| 12 | `rings-amulets-2` | #6200 | 20 | 20 | 0 | 2 | the necromantic signs with a skull |
| 13 | `materials-traps` | #6210 | 19 | 19 | 0 | 0 | the traps |
| 14 | `leather-1` | #6189 | 16 | 9 | 7 | 0 | - |
| 15 | `leather-2` | #6190 | 16 | 10 | 6 | 12 | - |
| 16 | `robes-dresses` | #6194 | 24 | 22 | 2 | 26 | the barbarian clothes and dresses, if a body is drawn: the garment lies empty |
| 17 | `swords-1` | #6187 | 16 | 15 | 1 | 4 | blades: seldom |
| 18 | `swords-2` | #6188 | 16 | 16 | 0 | 5 | blades: seldom |
| 19 | `bows` | #6204 | 24 | 24 | 0 | 0 | seldom |
| 20 | `chain-1` | #6191 | 20 | 14 | 6 | 16 | - |
| 21 | `chain-2` | #6192 | 16 | 13 | 3 | 0 | - |
| 22 | `maces-1` | #6202 | 16 | 16 | 0 | 0 | - |
| 23 | `maces-2` | #6203 | 15 | 15 | 0 | 0 | - |
| 24 | `axes-1` | #6205 | 15 | 15 | 0 | 0 | blades: seldom |
| 25 | `axes-2` | #6206 | 16 | 16 | 0 | 0 | blades: seldom |
| 26 | `helmets-boots` | #6196 | 28 | 27 | 1 | 0 | - |
| 27 | `shields-gloves` | #6197 | 25 | 24 | 1 | 3 | - |
| 28 | `plate` | #6198 | 23 | 11 | 12 | 0 | - |
| 29 | `devices` | #6213, 7000 in #6825 | 18 | 18 | 0 | 0 | the lockpicks by name |
| 30 | `swords-2h` | #6207 | 26 | 26 | 0 | 0 | blades: seldom |
| 31 | `staffs` | #6208 | 16 | 16 | 0 | 0 | - |
| 32 | `suits` | #6195 | 24 | 5 | 19 | 0 | - |
| 33 | `pistols` | #6201 | 26 | 25 | 1 | 0 | firearms: refused alone, passed on a sheet with a second item (1 of 20 refused) |
| 34 | `rifles-1` | #6214 | 20 | 18 | 2 | 0 | firearms: likely; set aside at once for another service |
| 35 | `rifles-2` | #6215 | 20 | 20 | 0 | 0 | firearms: likely; set aside at once for another service |
| 36 | `curios-1` | #6216 | 19 | 19 | 0 | 0 | the eyeballs, skulls and the carcass |
| 37 | `curios-2` | #6217 | 18 | 18 | 0 | 0 | the eyeballs, skulls and the carcass |
| 38 | `explosives` | #6218 | 15 | 15 | 0 | 0 | explosives: likely, by name and by look; set aside at once for another service |
