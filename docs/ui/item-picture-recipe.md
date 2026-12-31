# HD item pictures: the recipe

How a group of item pictures is drawn, from the list to the owner's sheet ([#6177](https://github.com/Simarglok/arcanum-steamwoven/issues/6177), epic [#6175](https://github.com/Simarglok/arcanum-steamwoven/issues/6175)). The tool is `tools/steamwoven_ui/items/item_batch.py`; its input is the [census table](item-pictures.md) of the item pictures, read by column names.

Status: the pilot [#6219](https://github.com/Simarglok/arcanum-steamwoven/issues/6219) is drawn (18 pictures), 15 more are made by rule, and the owner accepted the look for all item pictures on 2026-12-27 ([decision](../architecture/decisions.md)). All 14 items are accepted, the old gears after they were drawn again. The client draws them from the HD pack ([ARC-UI-6180](../formats/hd-pack.md#item-pictures-arc-ui-6180)).

## The look

As in the original: a full-colour painted picture with the same light and material, but crisp. Not a pen drawing like the [schematic records](steamwoven-interface-trd.md#schematic-constructor-as-built-arc-ui-4229), and nothing smooth like plastic. The [look rules](steamwoven-hd-playbook.md#look-rules-of-2026-12-25) hold.

Rules learned with the schematic drawings, all of them in the prompt template `tools/steamwoven_ui/prompts/item/`:

- **Name the item first.** The name comes from the game; `words.json` holds a better `subject` and the `details` to keep where the name says too little. Look at every picture of the item before writing them. The tool refuses an item without a name.
- **Examine the item in the game before drawing it**: the text a character says about it in the dialogs (`.dlg`), the text and the drawing of its schematic, and the pictures of its components. The owner refused the first rings because this was skipped: the bright field on the charged ring 2703 is a capacitor, and the signs on the ring 2702 are the letters G and B.
- **Jewellery follows real pieces of the time** (about 1850 to 1900): collets with a wall, beaded rims, enamel over an engraved ground. Photos are only looked at; none goes into a request or into git.
- **The material is seen in the strokes and in the surface.** Every kind of item has its sentence (scratches along a blade, rings with dark gaps, weave and folds). Words such as smooth, quiet or clean bring the plastic look back.
- **Light and dark first, the surface second.** The first sheet of the pilot asked for strokes alone and came back blotched, one thick daub on every material. The template now asks for the original's large light and dark first, and for a surface weaker than it.
- **Mail needs a sample, not words.** Two prompts that named round rings still gave knitted loops. Every item of the list `mail` in `words.json` now gets the reference `RINGS`, a piece of mail drawn by rule (`ring_sample`), and the first picture made with it has real rings. The list is made by eye: the census kind `armour-chain` also holds open nets and a jacket of straps, and the chain gloves are `gloves`.
- **The glints of mail are raised by rule.** Drawn rings are smaller than the glints of the original, so at the size of the game their average is dull. `raise_glints` multiplies the light units of the mail and gives 70 % of the light that is missing to the original's; all of it turned the brightest strokes white. The holes stay black, cloth and straps stay as they are. This holds for every item of the list `mail`.
- **A small item keeps the original's small detail, not a simplified form.** The owner refused both first gears for this: the prompt had called them "a toothed wheel", and the painter made one plain disc of what are two parts with a black gap. Before writing the `details` of an item under 56 units, look at the original enlarged twice, by whole pixels and softly (bicubic): the soft one shows the parts, the hard one the colours. Then list the parts with their widths against each other, every coloured patch and every white glint with its place, and what the shape is not (no thorns, no plain disc).
- **Look at every palette before writing the words.** The signs on the blade of the enchanted sword exist only in its other palettes; the prompt had named them for the first one.
- **One light from the upper left**, light and dark where the original has them.
- **A step of one original pixel is no shape**, and the original's dark edge pixels are no outline.
- **Every material has its own edge and its own light.** The owner refused a cardboard box that looked like a brass cube and a sugar sack with cut-out edges. Name the material and what it is not ("thin cardboard, not metal, no bright line along an edge"); cloth gets a seam, corner ears, loose threads and a soft, uneven outline, cardboard folded, rubbed and slightly dented edges. For an old thing look at photographs of real ones first. Fibres drawn all one way turn cardboard into brushed metal.
- **A sign that stands twice on an item is the same sign.** The tin 4048 carries one picture on its side and, lying in perspective, on its lid; words on the lid were refused.
- **A blade has even edges that taper to the point.** Say so in the `details`: the painter follows the original's coarse steps as notches and blunt tips. A lacquered or painted handle stays matt, with only the few pale points of the original.
- **What the frame cuts off gets a natural end.** Where the original's outline is straight only because its frame or its coarse pixels end there, the drawing ends as the thing would (a leaf tip, a cork), inside the same frame. The owner refused a coca leaf cut straight.
- **The painter invents letters.** An item whose original shows writing has `"text": "blank"` in `words.json`: the painter leaves the place empty (the empty plate of the tea 4074 is named in its `details`). See [Writing](#writing).
- **A refusal by moderation is set aside at once**: no second attempt and no other wording (owner decision 2026-12-26). The owner lifted this only for named pictures: on 2026-12-28 for seven of #6367 ([the wording that passed](#the-wording-that-passed)); on 2026-12-29 for one more request for each of the four refused inventory pistols of #6201 and each refused rifle and heavy gun of #6214 and #6215 ([firearms](#firearms-beside-an-accepted-item)), for one more for each of twelve refused bows, axes and gun parts, and for up to two more for the rifle 210 and the worn bow 161 ([lessons](#groups-drawn)).

## Steps of a group

1. `inbox --list LIST.tsv --group G --batch ARC-UI-N-NAME` writes the batch: only rows with `make` = `draw`. Read the prompts and look at the references; missing `details` go into `words.json`, then build the batch again under a new name.
2. Run it once with the [batch runner](../workflow/toolchain.md#steamwoven-codex-batch-runner-arc-dev-3001). A batch made with `--hold REASON` is refused by the runner until the `hold` line is taken out of its `batch.json`.
3. `refused --batch B` sets every refused picture aside, at once.
4. `build --batch B` cuts the results into masters and writes the numbers. A failed check is named with its number; look at the picture before drawing it again.
5. `variants --list LIST.tsv --masters DIR --group G` makes the further palettes and the rows `recolour` and `size`, each after its master. What fails is drawn on its own; a master with a failed check fails everything made from it. Rows `same` need nothing.
6. Worn pictures of the same item come after the inventory ones: `inbox --accepted DIR` shows the painter the accepted inventory picture, so both views stay one item.
7. `sheet --list LIST.tsv --masters DIR --only SET:N[:PALETTE],... --out SHEET.png`: 5 to 10 items, ORIGINAL and NEW large and as the game draws them at 2560x1440, on the inventory's own cells. The original is drawn by the nearest pixel, as the client does today; the new one linear like the kit, which [#6180](https://github.com/Simarglok/arcanum-steamwoven/issues/6180) has to do too. A failed check stands on the sheet in red.

## References of a picture

The ORIGINAL is the shape: the game's picture enlarged by whole pixels at its place on the flat ground, on a canvas of a size the generator really returns. The others show only the make: the accepted new picture of the other view, the accepted HD schematic drawing (or the game's own one), the worn or inventory picture, the picture of the workshop window. Left out are:

- a ground picture that serves several items (most do) or is smaller than the picture itself;
- the picture of the workshop window where it shows another item (`workshop_pictures_of_other_items` in `words.json`; nine of the 29 swords have the picture of another sword, by the number of the table);
- a workshop drawing that shows another item or other details of it (`drawings_of_other_items` in `words.json`, from [#6174](https://github.com/Simarglok/arcanum-steamwoven/issues/6174)).

The ground is green, and magenta for an item that is green itself. More than 1.5 % of the pixels leaning to the ground's colour decides it. 15 of the 701 pictures to draw, most of them dark plate, lean a little to both; `inbox` names them.

Every picture also gets `soft.png`, its original enlarged smoothly: the hard one shows the colours, the soft one the parts.

## Several items in one picture

Allowed for an item whose both sides are **at most 56 units: up to six in one picture** (3 x 2 on 1448 x 1086, at least 6 source px a unit, a fifth of the cell stays empty). Everything larger has a picture of its own. So has every weapon, ammunition, explosive, trap and broken item of any size: moderation refuses a whole picture, and one refusal would take five other items with it. The exceptions are the refused bows, axes and gun parts of #6367 ([the last try](#groups-drawn)) and a firearm, which goes [beside one accepted item](#firearms-beside-an-accepted-item); two grenades (9141, 9143) were also asked for with an ore in a second cell, and both passed.

`item_batch.py study` measured the layout on items drawn by rule (four shapes, each checked for shape, outline, colour, dark line and fine detail):

| Items in the picture | Item, units | Source px a unit | Moved by 0 to 6 % of its side | Moved by 12 % | Fine detail kept |
| --- | --- | --- | --- | --- | --- |
| 1 | 28, 56 | 33, 16 | passes | passes | 0.96 to 0.97 |
| 4 | 28, 56 | 15, 7 | passes | passes | 0.95 |
| 6 | 28, 48, 56 | 13, 8, 6 | passes | passes | 0.92 to 0.95 |
| 12 | 28, 36, 56 | 10, 8, 5 | passes | 36 units: neighbours touch, refused | 0.92 to 0.96 |

So the cut and the resampling are not the limit up to six. The study cannot say how well a generator paints a small cell: the pilot's sheet of six is as close to the originals as its single pictures (`colour` 0.9 to 2.3 against 0.8 to 2.2), so six stay; twelve were not tried.

In the census of 2026-12-26 the 701 pictures to draw make 589 images this way.

## From the result to the master

A master has 4 px a unit and exactly the original's frame, so the place, the cells and the click area do not change. The steps of `build` (`item_core.py`):

1. **Cut**: loose parts go to the cell that holds most of them; touching items refuse the sheet. The kit's fit tool takes the ground off and leaves a soft edge ([fit tool](steamwoven-interface-trd.md#asset-kit)).
2. **Fit**: size, place and a small stretch are found by the outline first and light and dark second; one resampling. More than 15 % of size or shift, or other proportions, fails.
   `build --inside` (`seat`) draws an item whole that runs over the frame by the width of the original's rim, at most 5 units at one end: only the last 12 units there (at most a third of the side) are drawn together, `drawn_in` in `metrics.json` says by how much (left, right, top, bottom), the rest keeps the fit, so a point, a pommel or a knob is not cut straight. For blades and other long weapons.
3. **Colour**: one smooth shift to the original's colour over about 1.5 units, never pixel by pixel (3 units left small items flat). The brightest places are lifted to the original's. A cast of the ground on dark steel is taken off before the cut (`cast` is the share of the item it changed; `build` prints it, and such a picture is looked at, because a patch of the ground painted into the item would turn grey and pass), and a fringe of the ground's colour after it; so is a green, cyan or violet tint that the original does not show within two units. Mail goes its own way (`match_mail`): light by a factor over about 2 units, so the holes of the rings stay black, more contrast, and no see-through specks where the original is solid; smooth plates, cloth and straps of such an item go the common way.
4. **Outline and shadow**: the original's pictures have a dark rim one pixel wide, mixed with black, and no drop shadow. The rim belongs to the shape (the master fills the whole silhouette) but not to the look: it hardly counts in the colour, no line is drawn, and a dark line in the result fails. No shadow is added either.
5. **Checks**, all in `metrics.json`:

| Number | Meaning | Limit |
| --- | --- | --- |
| `misfit` | share of the shape more than one unit off the original's | 2 % |
| `outline_p95` | distance of the outlines, 95th percentile, both ways | 1.25 units |
| `clipped` | share of the drawing the frame cuts off | 2 % |
| `colour` | mean CIE76 over 1.5 units, the rim left out | 5 |
| `rim` | light of the outermost unit against the next two | at least 0.45 |
| `detail_ratio` | fine detail against the original enlarged smoothly | at least 1.2; 0.75 when the original itself has more than 12 |

The limits come from the 18 pictures of the pilot: `misfit` at most 0.1 %, `outline_p95` 1.0, `colour` 2.3, `rim` at least 0.5, `detail_ratio` 1.3 to 2.7. An original that is all contrast by itself has the lower limit: four of the pilot, of which two need it (old gears 0.88, the slanting worn sword 1.04).

## Writing

The owner refused invented letters on 2026-12-27. Writing on a label, letter or paper is real English, spelled correctly, from the game's own texts where it has them, with the maker the game names. The places of the lines, print or handwriting and their strength are those of the original.

The words are set after the painting with `tools/steamwoven_ui/items/item_lettering.py` in free-licensed fonts (SIL OFL 1.1, one Apache 2.0; `fetch` gets them into the ignored `item-fonts/`, their hashes are fixed in the tool). `clear` takes painted marks off, `letter` sets the lines: a `quad` lays them on a slanting label, a `Drum` bends them round a tin or a bottle ([below](#writing-on-a-round-side)), and the ink takes the light of the paper and is worn in places; a line that loses more than a tenth of its ink at the edge of the label or beside the item is refused; one lost letter of a long line is not. Check at 4x: spelling, no letter cut or at an edge, no seam where marks were taken off. Compare the strength at the size of the game: a heavy font looks darker than the original's marks, a thin one disappears.

### Writing on a round side

The owner sent back two tins whose words stood straight on a bent label (2026-12-28). A row of letters on a round side follows the arc of the rims at its height, and the letters get narrower towards the outline. `Drum(centre, radius, sag, lying)` does both: read a few points off the drawn rim or label edge above and below the words, `measure_sag` gives the two arcs from them, and the places of a line are those of the picture on the drum's axis. An upright tin seen from above has rows whose middle hangs lower; on a lying one (`lying=True`) the columns bow like its rings. Show the owner the row with the rim's arc laid beside it.

`sheet --notes FILE.json` prints a line under an item, for example the text used.

## One drawing, several pictures

- **Palettes.** The change between the two palettes is taken from the original's pixels round each place, those of the master pixel's own colour first, so a border stays sharp. Checked on 62 variants of the game with the original enlarged as the master: all pass, the largest colour distance is 1.5. Signs that only another palette shows are found in all palettes of the item together and drawn as strokes; a few lone green pixels, slips of the original's palette, are left out; green that is drawn stays. A palette without colour (silver) gives a picture without colour.
- **Another picture as a recolour.** The rows `recolour` of the census were made once from the originals and looked at: 18 stay, twelve with a sign, an emblem or another weave are drawn. The check compares outline and mean colour only, so a wrong sign or texture passes it: look at every new pair before it becomes a rule.
- **Sizes.** Many garments of the game are one rendering, mirrored, scaled and cut off. The rule finds how the other size lies in the master, cuts along that size's own outline and gives it its colours. `item_batch.py sizes` tries it on the game's originals: 96 of 121 pairs from a larger to a smaller size pass. A sign or an ornament can be wrong and still pass, so each pair was looked at; 92 are confirmed in [`item_rules.tsv`](../../tools/steamwoven_ui/item_rules.tsv), which the census reads. The largest size is the master: made smaller, it keeps all its detail.

## A refused picture from its twin

The worn and the inventory picture of an item are often one rendering, turned, mirrored and seen a little from the side. When moderation refuses one and the other is accepted, `item_batch.py twin` tries the refused one without a generator ([#6367](https://github.com/Simarglok/arcanum-steamwoven/issues/6367)); each item takes a few seconds:

```sh
python3 -B tools/steamwoven_ui/items/item_batch.py twin --list docs/ui/item-pictures.tsv --only paper:153 --accepted DIR --out DIR
```

1. **Is it one drawing?** The two originals are laid over each other by a turn with a slight perspective, from 24 directions, plain and mirrored. It is one drawing when they overlap by at least 0.85, the outlines are at most 1.25 units apart (95th percentile) and the far side is not under 0.65 of the near one. Otherwise only the numbers are written: the picture waits for another service. Do not loosen the limits; a stretched twin shows a guard from the wrong side.
2. **One resampling** of the accepted master through that turn, moved and sized a little so that a pommel or a guard ends inside the frame.
3. **The light is the original's own.** A highlight does not turn with the item: the twin's broad light is taken off and the original's put in, the strokes stay. The first way, a plain shift of the colour, left lit wood and steel black; the mean colour did not see it, so `went_dark` counts such units (limit 2).
4. **Look at what the twin cannot show**: the end of a pommel, a ring seen from another side, the colours of small parts. Where the turn bends a straight part, lay the parts of the painter's full-size result one by one at their places in the original, each with one resampling, and say so on the sheet.

| Refused picture | Outlines, units | Without a generator |
| --- | --- | --- |
| stiletto, inventory 53 | 0.75 | made from the worn 53 |
| finely crafted dagger, inventory 54 | 0.75 | one drawing by its outline, but the turn alone gave a tilted, arched guard and brown streaks on the blade, so a script of the task put it together from the parts of the twin at its full size: blade, grip with rings, middle of the guard, its end, stones and claws, each through a turn of its own |
| Mystic Great Sword, worn 153 | 0.56 | made from the inventory 153 |
| Sword of Sickness, worn 142 | 1.76 | not the same drawing: guard and pommel ring are seen from another side |
| hexed dagger, worn 46 | 2.25 | not the same drawing: open rings of the guard and gold lines on the blade, which the inventory picture does not show |
| Azram's star, worn 26 | 2.06 | not the same drawing: strong perspective, the far side is half the near one |
| bladed boomerang, worn 21 | 3.69 | not the same drawing: other bend, wavy grain, a star of light on the tip |

In the game, chosen by the owner on 2026-12-28: 53 and 153 from the twin; 21, 26, 46, 54 and 142 from the painter, with the new wording below.

### The wording that passed

The owner asked on 2026-12-28 for a few more tries with the painter, with a prompt that says it is an asset for a fantasy game. This was the first exception, for seven pictures of #6367; the later ones are [guns](#firearms-beside-an-accepted-item) and [the last try](#groups-drawn). The rule for every other refusal stands. All seven were drawn at the first request with the new wording, **0 refusals in 8 requests**; the eighth was for the shape of the stiletto 53, whose blade tapered too much. One run of seven does not show whether the words or chance did it: the old prompt also named a fantasy video game, and each picture had been refused only once.

The first paragraph of the prompt became:

```text
This is an art asset for a fantasy role-playing computer game: a small 2D inventory icon, repainted at a higher resolution in the style of the game's own icon. The game is set in an invented 19th-century world of steam engines and magic, with elves, dwarves and wizards. The icon shows one fictional piece of the hero's equipment as a still-life prop, lying alone on a plain flat background: no people, no hands, no scene, no fight, no blood, nobody uses it. It is only a picture for the game's equipment screen.
```

- **The item's words stay true**: a dagger is called a fantasy dagger, a sword a fantasy sword, the star is said to be made for throwing. Nothing is passed off as another thing, misspelled or hidden.
- **Left out** are the words of harm in the refused texts: "stiletto", "cruel", "claw", "needle-like", "needle-thin", "throwing star", "barb", "sharp tip". The parts are named plainly: handle, crosspiece, knob, end. The surface sentence was softened too ("nicks in the edge" became "small dents of age"), for 21 also shortened. The refused prompts never held the proper names of the items, apart from the word "stiletto". Those of 21, 46 and 54 held none of these words of harm and were refused all the same.
- **It does not carry firearms** ([what does](#firearms-beside-an-accepted-item)): on 2026-12-29 the first five pistols (inventory 121, 128, 131, 133 and worn 129, #6201) were asked for with this wording and all five were refused as `illicit`, though each was called an old piece as in a museum case. The pilot's inventory revolver 126 had passed with the old prompt.
- **The rest** of the prompt (the roles of the references, geometry, light, look, edge, ground) and the references themselves were the same.
- **Local repairs after it**, colour and light only: green taken off the crown of 54, the glow of 21 made to fall off softly, with the original's lower ray instead of a thin mark.

### Firearms: beside an accepted item

Three ways were tried on 2026-12-29, one request a picture, the first paragraph above in all of them. A gun was always called by its name in the game and, except the Flame Thrower 213, a fantasy game prop in its own words; 213 has no entry in `words.json` and was drawn with the general words of its kind.

| Way | Passed |
| --- | --- |
| alone, no context sheet (pistols, [#6201](https://github.com/Simarglok/arcanum-steamwoven/issues/6201)) | 0 of 5 |
| alone, with the context sheet (rifles and heavy guns) | 4 of 20: 4 of 16 in the inventory view (214, 216, 206, 209), 0 of 4 worn |
| beside one accepted item, with the context sheet, without the game's workshop drawing | 19 of 21 |

- **The context sheet** is one reference with eight accepted pictures of the same game under the caption "Inventory icons of a fantasy role-playing game". The prompt names its role: other items of the same game, not to be drawn, no shape, part or colour is taken from them.
- **Beside an accepted item** (the owner's choice, first a trial of three requests, 3 of 3 passed): one picture of two cells, the gun and one accepted item (watch 9050, amulet 2801, necklace 2821) with its own original. A worn gun stands at the left, a long inventory gun lies above the item, so it still gets 6 or 7 source px a unit, against 10 alone; no loss was seen at 4 px a unit. The second item is thrown away unless it is better than the accepted one; none was.
- **What helped is not known.** The workshop drawing went out at the same time as the second item came in. Alone with the context sheet, inventory guns passed 2 of 11 times with the drawing, 0 of 1 with the workshop window picture and 2 of 4 without either; all four refused worn ones had it. The samples are small.
- **Nothing is hidden**: the second item is a true item of the game and the gun keeps its name.
- **A refused gun got one more request**, by the owner's decision and only this way: 5 of 7 passed (worn 208, 214, 216, inventory 213, 219). The other two, both views of 210, were made in the last round of [#6367](https://github.com/Simarglok/arcanum-steamwoven/issues/6367).
- **The refusal of a pair names both**: `item_batch.py refused` sets the accepted second item aside too; take its row and folder out of the list again.
- **Ask for one view, make the other**: most guns are one rendering in both views, so [the twin](#a-refused-picture-from-its-twin) gave the other picture, refused ones included, from a drawn one. Not one rendering: 213, 214, 216, 219 and 222; there each view took a request of its own.
- **A magenta ground leaves red and blue on dark metal.** Take the cast off before the twin is made, or it is copied.

## An edge outside the outline

The HD pack keeps ink up to one original pixel outside the original's outline, block by block of 4 x 4 picture pixels. What lies further out is cleared at the import, so a slanted edge gets a stair and a thin tip a blunt end. The import refuses a picture where that shows
([rule](../formats/hd-pack.md#item-pictures-arc-ui-6180), [#6635](https://github.com/Simarglok/arcanum-steamwoven/issues/6635)). Measure an accepted master, and bring its edge inside:

```sh
python3 -B tools/steamwoven_ui/items/item_batch.py edge --list docs/ui/item-pictures.tsv --only inventory:9096 --masters DIR
python3 -B tools/steamwoven_ui/items/item_batch.py edge --list docs/ui/item-pictures.tsv --only inventory:9096 --masters DIR --out OTHER_DIR [--reach 34]
```

- **What it says**: `cleared` pixels, the longest `step` in picture pixels (4 or more is refused) and `seen`, the largest patch of screen pixels that changes at 2560x1440 on a dark cell.
- **What it does**: each patch outside pulls the surface round it inwards by a smooth shift, one resampling of the master, nothing cut off and nothing painted. The result goes through the usual checks; a surface squeezed to under half its width fails.
- **Look at it.** The pull is as narrow as it can be, which bends a long even edge: the collars of the jackets 2026 and 2029 became wavy and needed `--reach 34`, the sleeve 2171 and the worn mail 2074 took 14.
- A fitted edge is a new picture: the owner sees it (accepted, installed, new) before it replaces an installed one.

## A picture the owner made elsewhere

The Golden Idol of Kree (inventory 9095), which moderation had refused, came as a finished picture that the owner made in another image service ([#6651](https://github.com/Simarglok/arcanum-steamwoven/issues/6651), 2026-12-29). A script of the task turned it into the master by local steps only; no generator was asked and nothing was repainted or added.

- **The source**: a JPEG of 864 x 1152 on green, 8.16 source px a unit. It lay on the original's outline, but had kept the square steps of its pixels and the dark rim along the whole edge.
- **The ground**: the share of green gives the shape. The green that the JPEG leaves near the edge is held to the larger of red and blue there, and no colour is read from the outermost pixels.
- **The steps**: the signed distance to the edge is smoothed with a kernel of 1.6 units that keeps thin parts (twice the smoothed field less the field smoothed again). 1.1 units left waves on the mane and the right side; 2.2 passed too, but moved the outline further (`outline_p95` 0.75 against 0.5).
- **The dark rim**: a smooth shift of one unit, fading inwards, draws the surface under the rim out to the new edge, so no line is painted over.
- **The colour stays the owner's**: no pull to the original's.
- **Result**: `misfit` 0, `outline_p95` 0.5, `colour` 4.1, `rim` 0.8, `detail_ratio` 1.83, no pixel cleared by the import's rule.

## Files

All below the ignored `local/steamwoven-ui/` of the main checkout, never in git:

| What | Where |
| --- | --- |
| batch: prompts, references, `layout.json`, the originals | `inbox/<batch>/` |
| results and their records | `outbox/<batch>/` |
| masters and `metrics.json` | `work/<TASK>/...` with `--out`, by default `work/<TASK of the batch>/item-pictures/<batch>/` |
| refused pictures, one folder each, and `list.tsv` | `work/ARC-UI-6175/other-service/` |
| accepted masters in the game | the HD pack, `interface/items/pictures/`, put there from `archive/<TASK>/final/` only as [this section](../workflow/hd-pack.md#item-pictures-arc-ui-6180) says |
| every image of the task, the accepted ones as `final` | `archive/<TASK>/` ([image archive](steamwoven-hd-playbook.md#how-a-look-is-approved)) |

In git are only text files: `words.json`, the template and the pilot's list.

## The pilot

Drawn in the night to 2026-12-27 (local time) from `tools/steamwoven_ui/prompts/item/pilot.tsv`: 14 items, 18 pictures in 13 requests, and 15 more pictures by rule. The column `why` gives the reason for each choice.

- **Requests**: 14, one of them a repeat (the sheet of six, after the template was corrected).
- **Second round** for the owner's choice: four more requests, the mail again (twice in the grid, once worn) and the sheet of six with new words for paper, gold and the gear. The worn mail came out up to two units too narrow at one side and was brought to the outline by a smooth shift, with a script of the task.
- **After the choice**: mail, scroll, ring and potion of the second round and everything else of the first are the accepted set; the gears went into a third round of their own, two requests with two versions in each picture. The words listed every patch and glint, the painter also saw the original enlarged softly, and fine rust, pits and chips were added by a script of the task; the owner took that version.
- **Moderation** refused one: the worn revolver. The revolver in the grid, the grenade and the bullets passed. The worn one was made without the generator, from the new grid picture mirrored and turned by 106 degrees, and passes the checks. This was done by a script of the task; it is no command of the tool and was tried on this one weapon only.
- **Price**: the 14 requests took the five-hour limit from 57 to 77 % and the weekly one from 36 to 39 %, with no other picture batch running: about 1.4 % and 0.2 % a request (the weekly figure is rough, whole percents). About 650 requests for the 589 images need some 9 to 11 full five-hour windows and one to two weekly limits.

## Groups drawn

Accepted pictures are kept as `final` in `archive/ARC-UI-6181/`, `archive/ARC-UI-6184/`, `archive/ARC-UI-6187/`, `archive/ARC-UI-6189/`, `archive/ARC-UI-6192/`, `archive/ARC-UI-6194/`, `archive/ARC-UI-6195/`, `archive/ARC-UI-6196/`, `archive/ARC-UI-6199/` (with those of #6200), `archive/ARC-UI-6201/`, `archive/ARC-UI-6202/` (with #6203 and #6204), `archive/ARC-UI-6205/`, `archive/ARC-UI-6206/`, `archive/ARC-UI-6208/`, `archive/ARC-UI-6209/`, `archive/ARC-UI-6211/` (chemicals, materials and traps), `archive/ARC-UI-6213/`, `archive/ARC-UI-6216/` (with those of #6217), `archive/ARC-UI-6218/` (with those of #6214 and #6215) and `archive/ARC-UI-6367/` (refused ones, whatever their group), those of the pilot in the archive of the pilot, and go into the [HD pack](../workflow/hd-pack.md#item-pictures-arc-ui-6180) right before the merge.

| Group | Pictures | Writing set after the painting |
| --- | --- | --- |
| Potions, herbs, food ([#6181](https://github.com/Simarglok/arcanum-steamwoven/issues/6181)) | 30: 28 drawn (4028 and 4079 by the pilot), 2 by rule | wine 4031, water 4051, tea 4074, absinthe 4075 |
| Money, ammunition, papers, books ([#6182](https://github.com/Simarglok/arcanum-steamwoven/issues/6182)) | 28: 20 drawn (1020 and 5000 by the pilot), 8 manuals show the picture 8004 | newspaper 8006 (one picture for the papers of Tarant and Vendigroth, the title is THE TARANTIAN), schematic 8007, note 8008, telegram 8009, deed 9156 |
| Medicines and tonics, part 1 ([#6183](https://github.com/Simarglok/arcanum-steamwoven/issues/6183)) | 24, all drawn: 23 here, 4044 with part 2 ([#6184](https://github.com/Simarglok/arcanum-steamwoven/issues/6184)), and here the elixir 4064 of part 2 | oil 4016, aqua vitae 4032, cologne 4034, blood pills 4036 |
| Medicines and tonics, part 2 ([#6184](https://github.com/Simarglok/arcanum-steamwoven/issues/6184)) | 24: 23 drawn here, 4064 with part 1 | quinine 4047, rheumatism cure 4052, migraine cure 4053, tincture of arnica 4054 |
| Daggers, part 1 ([#6185](https://github.com/Simarglok/arcanum-steamwoven/issues/6185)) | 22: 20 drawn, the worn 45 from the worn 44, the worn 46 refused, drawn in #6367 | none |
| Daggers, part 2, and thrown weapons ([#6186](https://github.com/Simarglok/arcanum-steamwoven/issues/6186)) | 22: 18 drawn, four refused and made in #6367 | none |
| One-handed swords, part 1 ([#6187](https://github.com/Simarglok/arcanum-steamwoven/issues/6187)) | 16 and a second colour of 4: 15 drawn, the inventory 79 from the inventory 64, the colours by rule | none |
| One-handed swords, part 2 ([#6188](https://github.com/Simarglok/arcanum-steamwoven/issues/6188)) | 16: 74 by the pilot in three colours, 14 drawn; a second colour of the inventory 72 by rule | none |
| Two-handed swords ([#6207](https://github.com/Simarglok/arcanum-steamwoven/issues/6207)) | 26: 24 drawn, the worn 142 and 153 refused and made in #6367 | none |
| Chain mail, part 2 ([#6192](https://github.com/Simarglok/arcanum-steamwoven/issues/6192)) | 16: 10 drawn, 6 by rule or script | none |
| Plate armour ([#6198](https://github.com/Simarglok/arcanum-steamwoven/issues/6198)) | 23: 3 by the pilot, 7 drawn, 13 by rule or script | none |
| Jackets and undershirts ([#6193](https://github.com/Simarglok/arcanum-steamwoven/issues/6193)) | 23: 11 drawn, 12 by rule | none |
| Robes, dresses, barbarian clothes ([#6194](https://github.com/Simarglok/arcanum-steamwoven/issues/6194)) | 24 and 26 further colours of the robes: 2 by the pilot (dress 2167), 19 drawn, 3 by script, the colours by script | none |
| Suits ([#6195](https://github.com/Simarglok/arcanum-steamwoven/issues/6195)) | 24: 5 drawn, 19 by rule or script | none |
| Helmets, hats, glasses, boots ([#6196](https://github.com/Simarglok/arcanum-steamwoven/issues/6196)) | 28: 2419 by the pilot, 26 drawn, the worn-out boots 2609 from the boots 2605 | none |
| Shields and gloves ([#6197](https://github.com/Simarglok/arcanum-steamwoven/issues/6197)) | 25 and three further colours of 2510: 24 drawn, 2506 and the colours by rule or script | none |
| Leather armour, part 1 ([#6189](https://github.com/Simarglok/arcanum-steamwoven/issues/6189)) | 16: 9 drawn, 7 by rule | none |
| Leather armour, part 2 ([#6190](https://github.com/Simarglok/arcanum-steamwoven/issues/6190)) | 16 and a second colour of 12: 10 drawn, the rest by rule | none |
| Chain mail, part 1 ([#6191](https://github.com/Simarglok/arcanum-steamwoven/issues/6191)) | 20: 4 by the pilot, 7 drawn, 9 by rule or script; a second colour of the pilot's four, three more of the four magic ones | none |
| Machine and gun parts ([#6209](https://github.com/Simarglok/arcanum-steamwoven/issues/6209)) | 28: the gear 9027 by the pilot, 25 drawn; the gun chassis 9045 and the broken flintlock 9117 refused at first, drawn in [#6367](https://github.com/Simarglok/arcanum-steamwoven/issues/6367) | none |
| Gems, ores, essences ([#6212](https://github.com/Simarglok/arcanum-steamwoven/issues/6212)) | 19, all drawn; the essences 9187 and 9188 show the crystal ball 9082 | none |
| Chemicals ([#6211](https://github.com/Simarglok/arcanum-steamwoven/issues/6211)) | 22, all drawn | Monroe's Cleaner 4027, Doolittle's Glyceride 4041, ammonia 4043, Nimm's tincture 4046, unknown compound 9170 |
| Materials and traps ([#6210](https://github.com/Simarglok/arcanum-steamwoven/issues/6210)) | 20: 19 drawn; the Vendigrothian sheet metal 9169 shows the mithril 9058 | none |
| Pistols ([#6201](https://github.com/Simarglok/arcanum-steamwoven/issues/6201)) | 26: the revolver 126 by the pilot (both views), 19 drawn by the painter, 5 made by a script from another picture of the group: both views of 129 (from 128), the inventory pictures of 134 and 135 (from the worn ones) and of 132 (from 128, with the surface of the worn 132) | none |
| Devices and keys ([#6213](https://github.com/Simarglok/arcanum-steamwoven/issues/6213)) | 17, all drawn; the key 6000 was in the pilot already and is drawn a second time. The ring that holds a key, 7000, in [#6825](https://github.com/Simarglok/arcanum-steamwoven/issues/6825), with the accepted empty ring 7001 shown to the painter | none |
| Staffs ([#6208](https://github.com/Simarglok/arcanum-steamwoven/issues/6208)) | 16, all drawn: 8 staffs in both views | none |
| Maces and hammers, part 1 ([#6202](https://github.com/Simarglok/arcanum-steamwoven/issues/6202)) | 16: 14 drawn, the worn 102 by script from the worn 101, the worn 109 from its twin | none |
| Maces and hammers, part 2 ([#6203](https://github.com/Simarglok/arcanum-steamwoven/issues/6203)) | 15, all drawn | none |
| Bows ([#6204](https://github.com/Simarglok/arcanum-steamwoven/issues/6204)) | 24: 14 drawn, the worn 165 and the inventory 163 from their twins; refused at first and drawn in [#6367](https://github.com/Simarglok/arcanum-steamwoven/issues/6367): inventory 160, 161, 164, 166, 170 and worn 170; the worn 164 by script from its inventory picture; the worn 161 refused twice and then drawn there | none |
| Axes, part 1 ([#6205](https://github.com/Simarglok/arcanum-steamwoven/issues/6205)) | 15: 12 drawn, the inventory 85 by script from the inventory 81; the inventory 80 and the only picture of 84 refused at first, drawn in [#6367](https://github.com/Simarglok/arcanum-steamwoven/issues/6367) | none |
| Axes, part 2 ([#6206](https://github.com/Simarglok/arcanum-steamwoven/issues/6206)) | 16, all drawn | none; no word is seen on the Harrow 95 in the original, so it has none |
| Rings and amulets, part 1 ([#6199](https://github.com/Simarglok/arcanum-steamwoven/issues/6199)) | 20 and further colours of 2707 (2) and 2708 (1): 2701 by the pilot, 18 drawn, the medallion 2805 and the colours by script | the letters G and B of the signet ring 2702 |
| Rings and amulets, part 2 ([#6200](https://github.com/Simarglok/arcanum-steamwoven/issues/6200)) | 20 and two further colours of 2824: 2821, 2822 and 2824 drawn, the medallions 2806 to 2820, the diamond necklace 2825, the worn 2821 and the colours by script | none |
| Quest items and curios, part 1 ([#6216](https://github.com/Simarglok/arcanum-steamwoven/issues/6216)) | 19: 17 drawn; the Golden Idol of Kree 9095 refused, made later from [the owner's own picture](#a-picture-the-owner-made-elsewhere) ([#6651](https://github.com/Simarglok/arcanum-steamwoven/issues/6651)); the statue of the goddess Geshtianna 9124 not asked for, by the coordinator's decision, installed later by the owner from a picture of their own | none; the title of the painting 9077 is not in the picture |
| Quest items and curios, part 2 ([#6217](https://github.com/Simarglok/arcanum-steamwoven/issues/6217)) | 18, all drawn | none; two worn grey rows on the matchbook 9173 stand for its words, which cannot be read at that slant |
| Grenades and explosives ([#6218](https://github.com/Simarglok/arcanum-steamwoven/issues/6218)) | 15: 9119 by the pilot, 14 drawn; the ores 9061 and 9063 of #6212 drawn anew beside a grenade | none |
| Heavy guns, part 2 ([#6215](https://github.com/Simarglok/arcanum-steamwoven/issues/6215)) | 20: both views of 213, 214, 216, 219 and 222 drawn, 218 and 221 drawn in the inventory view, worn 215, 217, 220 drawn, the other views from the twin | none |
| Rifles, part 1 ([#6214](https://github.com/Simarglok/arcanum-steamwoven/issues/6214)) | 20: worn 201, 204, 205, 207, 211 and inventory 206, 209 drawn, their other views from the twin, both 212 as a recolour of 206, 208 drawn worn at the second request, its other view from the twin; inventory 210 refused twice and then drawn, the worn 210 by script from it ([#6367](https://github.com/Simarglok/arcanum-steamwoven/issues/6367)) | none; the carving on the stock of 201 cannot be read in the original |

Common to the first three groups:

- **Requests**: one a picture, a second only for a clear defect. Moderation refused none, the poisons, the wine and the bullets included.
- **Price**: the five-hour limit was shared with other picture batches, so no price of one request can be read from it.
- **Repairs by script of the task**, no command of the tool: tone pulled to the original's, black scraps of its rim taken off the outline, a straight cut made round.

Medicines and tonics, part 2: moderation refused none; three were drawn again after the owner's remarks (tin 4048, cardboard box 4053, sugar sack 4055), the sack twice.

Daggers and thrown weapons:

- **Moderation refused six of 44 pictures**, and no rule is seen in which: in the inventory the stiletto 53 and the finely crafted dagger 54, whose worn pictures passed; worn the rusty dagger 45, the hexed dagger 46, the bladed boomerang 21 and Azram's star 26, whose inventory pictures passed. All have a picture now ([how](#a-refused-picture-from-its-twin)).
- **The worn 45 was made without the generator**: in the original it is the drawing of the worn 44, turned and rusted, so it was made from the new 44 by a script of the task, and its sheet said so. Look for such twins before giving a refused picture up ([how](#a-refused-picture-from-its-twin)).
- **The kite sword 58 has two blades**, as in the original: the worn picture shows waves drawn with light and shade, the steps of the inventory picture are only its pixels, so that blade is straight (owner decision 2026-12-27).

Swords:

- **Moderation refused two of 58 pictures**, the worn Sword of Sickness 142 and the worn Mystic Great Sword 153; their inventory pictures passed. Both were made in #6367 ([how](#a-refused-picture-from-its-twin)).
- **The picture of the workshop window shows another sword** for nine numbers (`workshop_pictures_of_other_items` in the words): it is no reference there.
- **Ends at the frame**: the originals run into it. The points and pommels are complete by `build --inside`, never cut.
- **Glow is light**: the filament sword 61 and the charged sword 62 lie on a black or olive patch in the original. There the brightness is the opacity, so both miss the outline check on purpose.
- **One hilt in several swords**: the worn 62, 64 and 79 have the same hilt in the original, pixel for pixel. The painter gave 62 another one, so it was taken from 64 by a script of the task. Compare such twins before the sheet.
- **Do not read more into grey steps than they show**: the plates under the guard of the magick great sword 152 were drawn as feathers because its words said so; they are smooth steel with a notched edge (owner decision 2026-12-27).
- **Thin ochre threads** along the edge of a steel blade, seen only enlarged, took the original's hue by a script (65, 72, 152).

Leather armour and chain mail:

- **Order**: the large worn picture first, then the inventory picture with it as the reference `ACCEPTED`, then the smaller sizes and the other colours by rule. The inventory picture has a layout of its own (side of the buckles, band of ornament): the words describe it from the original, or the painter copies the worn one.
- **Moderation** refused none. 29 requests for the three groups; the inventory picture of the magick leather 2054 took three.
- **Magic mail is plain mail**: 2066 and 2067 are the renderings of 2060 and 2061 in the original with another panel, sign and stars, so they were made from the accepted plain mail by a script of the task, in all four palettes.
- **A texture the painter does not give** was added by scripts of the task and named on the sheet: the raised grain of the dark hide 2058 (drawn as scratches at first), the scales of the dragon hide 2049, the pebble grain of the mystic leather 2055, the black net under the straps of 2052 to 2054. A mesh of the net is open only where the original is open.
- **Second colours need two curves**: one light-to-colour curve for the whole picture left blue in the buckles and orange seams; leather and trim were told apart by their hue and each got its own.
- **Copper and gold cords on mail** turn grey when the picture is pulled to the original's colour; their own colour was put back after it.

Chain mail part 2, plate and jackets:

- **Moderation** refused none; 29 requests for 28 drawn pictures.
- **A small part keeps every small detail of the original**: the painter gave the gear clasp of the oiled mail 2070 a simpler middle than the game's, so it was redrawn by a script of the task and made 2071 with it.
- **A lace drawn by a script looks like a flat pretzel**: the bows of 2022, of the inventory 2025 and of the inventory 2031 are the painted bow of the worn 2028, scaled and coloured.
- **Glints cut off at a ceiling turn flat**: bright spots are pressed together softly, with the mean of the picture kept.
- **Emblems and signs on plate** are taken off or put on by a script after the recolour: 2136 is the plate 2086 without its emblem; 2128, 2130 and 2131 are 2126 with the light, stars and signs of their own.

Robes, dresses, barbarian clothes and suits:

- **Moderation** refused none; 26 requests, one of them a repeat because the picture came back with another aspect.
- **White cloth**: a weave laid evenly over the picture turns the near white places grey, though the mean light is right, and the cloth reads as sackcloth at game size. The threads fade out towards white, and light and deep slits are measured place by place, not over the whole picture (robe 2100).
- **The gate for fine detail** (1.2 of the enlarged original) is missed by 18 of the 48 pictures of the group #6194, all of them robes, 14 of them further colours (0.84 to 1.16; the four drawn ones 1.08 to 1.19). A coarser weave passes it and looks like sackcloth; the owner accepted them with the red line on the sheet. A script of the task that makes pictures must write the failures of the check into `metrics.json`: one that left them out showed the colours as passed.
- **Robes in other colours**: the tool's palette rule left hard patches in the lights of the cloth, so they were made with light-to-colour curves, cloth and trim apart.
- **Specks of the original can be meant**: the pinkish spots on the shirt of the worn brown suits (2163, 2168, 2169) were taken out as slips of the palette and came back as soft stains on the owner's word. Name such specks on the sheet before taking them out.
- **One rendering, several items**: the worn robe 2100 is the worn 2102 without its red, with the cuffs of its own drawing; the barbarian sets 2143 and 2144 are 2142 with another mail.

Helmets, hats, glasses, boots, shields and gloves:

- **Moderation** refused none; 52 requests for 50 drawn pictures (up to four more in a batch cut off by a time limit and run again). The boots 2604 were drawn twice because the embroidery was too poor, the chain gloves 2504 because their rings could not be told apart.
- **Say the size of the rings**: "very small rings" gave the chain gloves a crackle without rings. "About twelve rings side by side across the sleeve and three across a finger" gave mail that reads as mail. The owner still refused it: lacy, with black holes. The accepted mail was laid by a script from the rings of the accepted shirt 2060, made smaller, with dark metal between them and the light of the original by place; the cuffs stay as painted.
- **"Corroded iron" came as a honeycomb** on the plates of the shield 2300; the plates were calmed and got irregular pits by a script of the task.
- **A ripple is not a hair line**: the dark fans of the shield 2303 were drawn as hair lines with pin heads. A script of the task made them anew, only inside the fans, so that the edges of rays and petals stay as painted. Its first version, straight steel ribs, the owner refused as another pattern. The accepted one has rows of small steel plates on both sides of a black axis, with width, length and lights measured in the mean of all the fans of the original: average the repeats of a pattern before naming it. For 2303 and 2504 `words.json` keeps the words that were drawn, not the accepted pattern: change them before a new request.
- **Round shields** follow the steps of the original's pixels: the radius of the outline was smoothed over the angle by a script (2300, 2302).
- **The recolour rule leaves rainbow patches on polished metal** (2506 from 2505). There the light and shade came from the new picture and the colours, smoothed over about one unit, from the game's own picture.
- **Matt leather**: hairs, pale seams and stitches off, the shine pulled to the original, then fine pores of about half a master pixel. Coarser grain passes the check too, but looks like wool.

Maces, hammers and bows:

- **Requests**: 59 for 55 pictures. **Moderation** refused 14: two of 31 maces and hammers (worn 102, 109), the second request for two more (worn 101, 114, where the first painting was repaired instead), and ten of 24 bows. A bow refused in one view passed in the other for 160, 163, 165 and 166; 161, 164 and 170 were refused in both.
- **A bow seldom has a twin**: the worn 165 and the inventory 163 passed the limits; the inventory 160 (overlap 0.68) and 166 (0.83) did not.
- **The worn 102 is the model of the worn 101** in the original, rusted and with studs of its own. A script of the task took the studs off the new 101, turned it, laid the rust of the new inventory 102 along the rod and set the studs again. The owner refused its first handle, which was not the rusted iron of the inventory view.
- **Studs are raised half-balls, not pits** (101, 102): dark and light dots of the original read both ways. Look at the side of the light before writing the words, and say "raised round studs, lit at the upper left".
- **A handle goes into the head**: the first worn 105 looked like two things laid side by side (owner). Name the joint and the shade the head throws on the handle.
- **Handles come out too thick.** Trim them to the original's width along their whole length and fade the trim out at both ends; a trim between two fixed rows leaves a step, and one of them cut a ring.
- **Turns of cord and wire have a slope**: say which side is higher, count the turns and look at both views side by side.
- **The string of a bow** comes thick, wavy or coloured by the rim repair. A script draws it anew as one thin straight cord between the original's two end points; the rim repair then works on the body alone.
- **Wood is not fur**: the painter's short strokes on limbs were calmed to the broad light, and a few long uneven grain lines were laid along the curve of the limb.

Machine and gun parts, gems and ores:

- **Requests**: 45, one of them cut off by the limit; four parts and ten stones were asked for more than once.
- **Moderation** refused two gun parts, 9045 and 9117, though nothing in them can be fired; the magazine, barrels and springs passed. Both were drawn later, in the last try of [#6367](https://github.com/Simarglok/arcanum-steamwoven/issues/6367).
- **Count the parts in the words**: teeth, pipes, turns, studs and spokes with their number. The words of the engine 9007 said eight pipes where the original has six, and the painter followed the words.
- **A cut gem is a body, not a painted surface.** Flat facets, each with an even tone, came out as cloudy glass, then as coloured planes, and the owner refused both. The words that passed (surface `cut-gem`): one looks into the stone, the facets of the far side show through the front ones as sharp splinters, nearly black beside nearly white, deepest in the depth, and no brush stroke is visible.
- **Raw gems** (surface `rough-gem`) have big break faces with hard edges, a matt crust beside clear glass and cracks inside. The arrow of light on the originals is named as a lit facet and the ridge that leaves it; "a gleam" gave a drawn arrow. Without "no hatching, not brushed metal" the diamond came as brushed steel.
- **The geode** is named layer by layer from outside to inside: rock, bands of agate, pointed quartz, a deep hollow with big crystals. "A ring of milky quartz" gave a soft white border.
- **Do not smooth facets by script**: medians and tone pulls made for hair strokes also blurred the edges. A script of the task reduces the painter's result once (Lanczos, a light sharpening) and moves the tone only in fields of more than a unit; an edge is then one or two master pixels wide.
- **Show a small picture as it is**: a master stretched four or five times on the sheet looks soft though it is not. The sheet shows the original, the master at a whole 3x without smoothing and the painter's result at full size.
- **Steps of the original on top of a stone** (9149, 9178, 9180) are pixels: the painter makes a small slab of them; cut it to an even curve.

Chemicals, materials and traps:

- **Requests**: 46 for 41 pictures, five of them for two or four pictures on one sheet; moderation refused none, the acids, the nitroglycerin and the traps included. Every prompt began by saying that it is one prop of a fantasy game, painted as a still life. Eleven pictures were asked for more than once.
- **Learn the thing before the words**: the texts of the game (dialogues, `schematic_text.mes`, the drawing of the schematic) named the copper coil of the acid 4020, the museum's fake pelt 9072 and the mithril 9058, which the pixels alone do not tell.
- **Ribs on a brown cylinder are pressed tin, not hoops**: the stearic acid 9115 was drawn as a wooden keg and the owner sent it back as a tin can. Where the pixels leave the material open, a chemical of this age comes in a tin; an accepted can (4043) as a reference showed the painter the metal.
- **One view for the whole vessel**: rim, surface of the liquid, its foot, label and writing are seen from the same height. The owner sent back an electrolyte 4025 whose rim was seen from the side, and words that ran straight across a round tin. A blank label bends too (9185). The sheet shows the arc of the rim beside the arc of the words.
- **The sentence of a surface is copied into the picture**: "coarse uneven stitches" in the sentence for leather gave stitches to straps that have none (9053). An item that differs gets a surface sentence of its own.
- **Marks of a worn pattern need the pattern**: the gold dashes of the jar 9101, painted one by one, gave a fish and a plus sign. The words that passed name one worn vine, of which only pieces still shine, at the places of the marks.
- **A white patch in ore is a crystal face**: say that light runs over it from white to grey, with fine growth lines and a dark side face; "white faces" gave scraps of paper (9061).
- **Two states of one thing share their pixels**: the full trap 9070 is the empty 9069 outside the rabbit and its shadow, taken over by a script of the task.
- **The black edge pixels are left out, not painted as metal**: look at every master on a light ground as well. On the trap springer 9019 the painter kept the edge as a dark band. Recolouring it made the parts fat and cut its rings at the frame; making it transparent was right.
- **Lines finer than two master pixels turn into a chequer** on a slanting edge: the five plates of 9028 became two. Windings and layers set by a script are drawn several times finer and averaged.

Pistols:

- **The first way was refused**: all of the first five requests (reason `illicit`, one each), with the wording that passed for the blades. The owner then allowed three trial requests of another way and, after they passed, the rest of the group and one second request each for the four refused drawings.
- **The way that passed is [the sheet of two items](#firearms-beside-an-accepted-item)**.
- **Requests**: 20 on this way, 19 passed; only the inventory picture of 132 was refused (`illicit`) and was not asked for again. Five more ended on the limit of the subscription (error 429) without an answer: they are no refusals and were sent again.
- **One model, several items** in the originals: 121 and 131 (gilt and blued, or plain dark iron; 131 has no wide bell), 128, 129 and 132 (polished, rusted, dark with an engine muffler). The first good picture of a model is the reference for the others, and a recolour (129) is made from it by a script: shape of the new picture, colours of its own original.
- **Look for a turned twin first**: the inventory pictures of 134 and 135 are the worn ones turned. Measured on the originals; 121, 128, 131 and 133 are no twins of their worn pictures.
- **The painter invents small hardware**: rivets, a spiral, a knob, a cap and maker's marks that the original has not. Compare part by part with the original at full size and take them out by a local repair.
- **A repair is looked at in the whole picture too**: the script that darkened a part of 131 left a spot in its surface, which only the owner's sheet showed.
- **Below 1 % outside the outline the import still cuts in square steps**: nothing was above 0.42 %, yet seven pictures showed a notch or a tip cut flat (hammers of 128, 129 and 132, grip of 135, guard of the worn 129). Build the staging pack before the sheet and compare every picture with its master at the edge. A smooth local shift of the surface by 1 to 6 master pixels brings the edge inside, and nothing visible is cut then.
- **The worn 129 has a lone black dot** on the empty ground: a slip of the original, not a part.

Devices, keys and staffs:

- **Requests**: 34 for 33 pictures; only the music box 9022 was asked for twice. **Moderation** refused none; the lockpicks were named "thin steel hand tools of a locksmith".
- **Price**: the last 17 requests (16 staffs and the second music box) took the five-hour limit from 0 to 26 % at the last reading, before the final four, and the weekly one from 15 to 19 %.
- **A speckled surface needs a named ornament**: "chased silver and brass" gave the lid of the music box black and white swirls. "Rows of little overlapping pointed leaves like scales in low relief" gave metal. Only the lid was taken from the second drawing, the box stayed.
- **A light growing out of wood is not a set stone**: the growths of the mystic staff 270 came as glass eyes with a rim. A script of the task laid the light of the game there and let it fade into the bark. The words now say "no rim, no ring, not a glass eye".
- **White dots can be holes**: on the stones of the arcane staff 271 the white pixels of the original are transparent. Look at the original on a dark and on a light ground before a dot is called a glint.
- **Thin things broken by the pixels** came as thick beads or rings: the rings and rods of the skeleton key 9192, the spark of the shocking staff 263, the thread in the ball of the tesla rod 264. Scripts of the task drew them along the lit points of the original, uneven in width and light: an even white line looked pasted in.
- **A shaft made straight leaves the outline**: the pixel steps of a leaning shaft are wide, and the pack import refuses a picture with more than 1 % of its ink farther than one original pixel from the outline. The straightened 261 had 1.1 %; its faint edge was trimmed. Measure this before the sheet.
- **Look what is installed first**: a pilot picture stays in the group's list as `draw`. Compare the list with `interface/items/pictures/` of the pack before the first request; the dry run of the install found the key 6000 too late.
- **Both views together**: the worn staff was asked for with the accepted inventory picture beside it, and wood, metal and number of rings matched in all eight.

Axes:

- **Requests**: 31, one a picture. **Moderation** refused three, all in the inventory view: 80, 84 and 85. The worn 80 and 85 passed; 84 has no other view.
- **The refused 85 is the drawing of 81** in the original, a little smaller and with rust. It was made by a script of the task: the new 81 moved onto the outline of 85, rust, grey wood and light from the original. A picture made this way is resampled and comes out softer than its neighbours; sharpen it before the sheet. For 80 the outlines of the two views are 1.68 units apart (limit 1.25), so it was not made.
- **A schematic can name another axe as the base**: 88 and 89 are built from the axe 84, but the originals of 88, 89 and 90 show other axes. The original is the measure. The workshop picture of 86 shows the axe 91.
- **The painter adds age that is not there**: small pits, chips along the edge and torn bites in dark plates. Take them out by script where the original is plain; keep the nicks it has (three on 86) and cut a nick that came out as a smudge as a small sharp notch.
- **Liquid behind glass** (88) came as glowing embers. It is one clear dark body with a level, a calm lighter place and a dark edge, the same in both views.
- **A pull to the original's colour drags its black rim along** as dark beads on a pale edge (94), and a wide soft light washes the grain of leather away (91): repair the edge and the grain after the pull, not before it.
- **Look at the outline on a light ground too**: pinholes and thin green loops at the grip of the worn 95 could not be seen on the dark sheet.
- **One material in both views**: the cord of the inventory 93 came plaited, that of the worn one twisted; its nine turns were shaded again by script.

Rings and amulets:

- **Requests**: 43 in three rounds. **Moderation** refused none.
- **A stone keeps the original's colour.** The owner first asked for real gem colours, but in the end chose the original's colour for almost every stone (2705, 2707, 2714, 2824). A script of the task takes the colour as a function of the light from the original's own stone and pulls the mean light to it; the difference of a facet to its neighbours is put back, so the cut stays sharp. Compare the mean and the brightest colour of each stone with the original before the sheet.
- **Fields and letters on a bent band lie on its surface.** Letters set by a flat quad look printed towards the viewer (2702, refused twice). A script of the task lays a grid on the band (its upper and lower edge, the angle round it), puts equal shields at equal angles and draws rims and letters as a relief on that grid, with the walls and shadows the turn shows. The painter then paints the empty shields after this layout, and the letters are set last on the same grid.
- **A single pixel at the edge is not a part**: the painter made small blocks of them (2703, 2710, 2714); they are taken off at the full size.
- **Say which part stays when a frame goes**: the plates of 2703 stand on the band as a raised block with its own thickness, bright upper left edge and shadow.
- **The sixteen medallions 2805 to 2820 are one setting**: one painted frame, one painted enamel, and the accepted signs of the college tabs, laid over the original's dark pixels by a script of the task. Their chains are whole links where the original has loose pixels, so 3.9 % of the shape misses the outline check on purpose; the owner accepted it with the number on the sheet. The upright of the fire sign 2808 is one pixel thin in the original and stays so.
- **Chains are built from whole links** along the line of the original; a painted chain comes back in fragments (2821, 2822). Check that a loop is closed at the frame.
- **The glow of 2825** is light whose opacity is the brightness of the original's patch, as with the charged swords, so it misses the outline check on purpose.

Quest items and curios:

- **Requests**: 35 for 36 pictures, four of them for two or three small pictures on one sheet; four were repeats: the statuette 9002 came with the pixel grid of the original on it, the vine rope 9091 and the boot 9068 (twice) were sent back by the owner. **Moderation** refused one, the idol 9095 (reason `sexual`).
- **Say what a worn material is and what it is not.** The boot 9068 came first as textured rubber (long soft lights), then as denim (an even rusty speckle, which the words had asked for with "mottled and speckled as the dots of the ORIGINAL"). What gave leather: "a firm closed skin with fine irregular cracks that run across every bend, a low dull sheen interrupted by cracks and scuffs", dirt only in folds, seams and along the sole, "no denim, no suede, no even speckle".
- **The dots of the original are pixels, not spots.** Never ask for them as a surface.
- **A grain laid over by script turns leather into cloth**, and cracks drawn by script come out as dots at four pixels a unit. A wrong material is drawn again, not repaired.
- **Name the plant, not the rope**: the vine rope 9091 was laid like a ship's rope until the words said two or three dry woody stems with knots, twig stubs and split bark.
- **A redrawn picture is checked for its construction again**: the third boot had the right leather but a shallower opening and a strip of lining the original does not have.
- **Look at heaps for faces**: a gold lump in the strongbox 9081 was painted as an animal skull. A script of the task made it a plain block again.
- **Two items with one chest** (9004 and 9081) were asked for one after the other, the second with the accepted picture of the first as a reference that shows the chest only.

Grenades, heavy guns and rifles:

- **Grenades**: 20 requests with the context sheet, two of them with an ore in the second cell; 19 passed. The refused one (reason `violence`) was the second request for the detonator 9144, whose handle a script of the task then drew. Second requests were for invented things: a lid (9139), blobs among the cords (9118), porcelain shells (9121), brackets (9138).
- **The workshop drawing explains, the original decides**: the owner asked for the handle of 9138 as in the drawing, saw it with collars and wires read from grey pixels, and chose the plain first version.
- **Black pixels between thin parts are open ground** (9118, 9141), so these two miss the outline check on purpose; the number stood on the sheet.
- **Invented small things are the usual fault of a drawn gun**: eight screws on 214, a ring on the wood of 221, a white dot on 216. Count screws and rings against the original; a script lays the neighbouring surface over them.
- **The importer's limit is stricter than the outline check**: it refuses a picture with more than 1 % of its drawn pixels over one original pixel outside the outline. 9138 (1.27 %) and the inventory 215 (1.25 %) had passed the owner and were refused at `stage`; its screen output names only the first one, the run's log lists all. Test this share before the picture is shown. An edge cut to the limit looks cut; a smooth local warp of the surface with its edge (at most one original pixel) does not. The lower right rod of 9138 was made two original pixels shorter.
- **Two views may differ when the game's do**: the cup of the grenade launcher 215 is a cylinder with a neck in the inventory and a cone when worn, by the owner's choice.
- **What the drawing invents on wood**: short pale or dark dashes across the stock (214, 216). The task's script laid the wood's own broad tone with long quiet grain instead.
- **What the twin copies wrongly**: a part that stands elsewhere in the other original (the pins of 221), patches on a plate that is plain there (207), a pale line that is dark there (211). Compare part by part with the other original.

The last try for refused bows, axes and gun parts ([#6367](https://github.com/Simarglok/arcanum-steamwoven/issues/6367)):

- **Requests**: 12 for 12 pictures on 2026-12-29, one each, the owner's decision. Ten passed; the worn bows 161 and 164 were refused again (reason `violence`). The worn 164 was then made by script.
- **Another composition**: for the last three pictures, the worn bow 161 and both views of the rifle 210, the owner allowed up to two more requests each, every one with another second item and another context sheet. The bow beside the helmet 2400 and the inventory rifle beside the book 8002, both with a sheet of clothes and armour (robe, plate, helmet, gauntlets, dress, leather, boots, shield) in place of staffs, machines and a bow, passed at the first request with the same words, the same true names and the same way of two cells as before. Two requests do not show whether the sheet, the second item or chance did it. The worn 210 is a twin (overlap 0.90) and took no request.
- **The way**: two cells, the refused item and one accepted item of the game (watch 9050, amulet 2801, necklace 2821, staff 269 or 271), the first paragraph of [the wording that passed](#the-wording-that-passed) in the plural, a context sheet of accepted pictures, and no workshop drawing. Each item keeps its name in the game and is called a fantasy game prop. The workshop drawing is read by the author and told in words, only as far as the original shows it; the pulleys of the bow 161 are called boat rigging because the game's schematic makes it of that. Softer words than in the refused prompts: "tube" beside "barrel" (9045), "broad side" and "crescent" beside "blade" (80, 84); the details still say barrel and blade. Told from the drawings: the rods of the axe 84 end in ball pivots, the ends of the short bow 164 are bound with wire.
- **An upright canvas for long items**: with 1086 x 1448 a bow of 188 units gets 6 source px a unit in half of the picture, with 1448 x 1086 only 4.
- **A string is drawn by script** (166 and both views of 170): the painter's one was broken, doubled or beside the original's line. One straight twisted cord on the line of the original, thinner and darker at both ends; what is left of the old string beside the limb goes first.
- **A thin twin** (an exception the owner accepted): the worn 164 is the inventory picture turned, but it fails the limits of the twin tool. The two originals overlap by 0.767 (limit 0.85), without the string by 0.777 with the outlines 1.25 units apart, the limit itself: a limb five pixels wide loses that much by a shift of half a pixel. A script of the task moved the limb after the turn onto the middle line of the worn original (0.24 units on average, 0.72 at most) and drew the string on its own line. The result passes the checks of a master (outline 0.79), but its overlap is 0.79, still under the limit of the tool, and 8 units the original lights are dark (limit 2). The limits stay as they are. The worn 161 is seen from another side (far side 0.587, outline 1.52) and was not made this way.
- **Stage the pictures before the sheet**: the pack import cuts what lies more than one original pixel outside the outline, and below its limit of 1 % it only prints the number of cleared pixels. The bow 161 passed with 0.70 % and still got steps along both limbs; a smooth shift of its edge by at most 1.4 original pixels, accepted by the owner, brought it inside. Run `hd_pack.py stage` into a `pack-out/` folder of the task ([order](../workflow/hd-pack.md#item-pictures-arc-ui-6180)) and look at the edges. The importer and five installed pictures with such steps are [#6635](https://github.com/Simarglok/arcanum-steamwoven/issues/6635).
- **Both views of one item are laid side by side before the sheet**: the plain ring under the grip of the bow 170 came as a knot in the worn view. It was taken from the inventory view, turned, in one resampling.
- **A pull to the original's colour makes pale clouds on thin dark metal** (170), because the light pixels spread to the edge. Leave it out there.
- **What the painter left out**: two of the four tape bands of the bow 161, set by script. Both bands of the worn 161 were missing too, and the owner asked for them: the original shows each only as a few grey-blue points on the wood. What it added: a screw on 9045, rust specks on 80, navy blue in the shade of 84.
- **Small rings came square and flat** (210): the round ring under the thin rod as a square frame, the arc over it as a loose bar. Both were redrawn by script on the original's line. The other view of the original shows the shape better when one is only grey points.
- **A twin with another light** (the worn 210, whose case is nearly white): the twin tool's fine relight left soft clouds on case, cylinder and barrel. A script of the task gave each part only the broad light of the original on the painting's own wear, and set the long lights of barrel, bar and cylinder on the original's lines.
