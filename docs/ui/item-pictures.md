# HD item pictures: the census

Status: **Research**, work item ARC-RES-6176, first part of the preparation of the epic
[#6175](https://github.com/Simarglok/arcanum-steamwoven/issues/6175). No picture is drawn before the owner's word.

## The table

[`item-pictures.tsv`](item-pictures.tsv): UTF-8, tab-separated, LF, one header line, one row per number of `art/item/item_inven.mes` and
`art/item/item_paper.mes`, sorted by set (`inventory`, then `paper`) and number. Read the columns by name; new ones are only added at the end.
An empty cell is written `-`; a list is separated by `,` (items by `; `).

| Column | Meaning |
| --- | --- |
| `number` | the message number of the table (the key the item art id gives, `schematic_items.art_key`); the same number is the same item in both sets |
| `set` | `inventory` (`item_inven.mes`) or `paper` (`item_paper.mes`, the worn picture) |
| `file` | the ART file in `art/item/`, as the table writes it |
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
