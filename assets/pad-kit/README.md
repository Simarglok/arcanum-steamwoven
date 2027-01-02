# The kit of parts of the gamepad interface

Every plate, frame, sign and bar of the gamepad interface and of the launcher, in two themes: `wood` (brass and dark wood, the usual one) and `glass` (thin brass on dark glass).
The design, the names and the rules are in [the look of the gamepad interface](../../docs/ui/console-interface/look.md).

| File | What it holds |
| --- | --- |
| `parts.json` | The manifest, for all themes: how each part stretches, its corners, how far it reaches out, its size in units of 1920 × 1080 |
| `style/base.json` | The parts of each kind and state that many screens share |
| `style/<group>.json` | The same for one group of screens (`hud`, `round`, `pages`, `talk`, `things`, `sheets`, `rest`, `launcher`), and in `layers` the layers it dresses. A kind stands in one file only; a layer no group names is drawn plainly |
| `themes/<theme>/` | `theme.json` with the inks and colours, and a picture of 2 pixels a unit for each part |

**Source and licence.** Every picture is drawn by the scripts in [`tools/pad_kit`](../../tools/pad_kit) from numbers: seeded noise, shapes and one light. No picture of the original game, of the HD pack or of anybody
else was a source. Five parts take their grain from a surface made for this project by an image generator; the table below names them. The signs of the buttons are letters of the interface's own font and plain shapes drawn by code; no maker's logo and no drawing of a maker is among them.
Scripts and pictures are the project's own work under its [MIT licence](../../LICENSE).

`python3 tools/pad_kit/parts.py` (Pillow, NumPy, SciPy) makes `parts.json` and all pictures anew, byte for byte the same; `python3 tools/pad_kit/measure.py` measures the contrast of every text. `PadKitTests` holds that both themes are whole.
Every file here is packed for the player (`tools/local_dev/pad_kit.py`), so nothing else may lie here.

| Paper and journal ([#7118](https://github.com/Simarglok/arcanum-steamwoven/issues/7118)) | Where it comes from |
| --- | --- |
| `paper.png` | Own work: the grain of `sheet.png`, made from words alone; tone and strength from numbers |
| `book.stack.left.png`, `book.stack.right.png` | Own work: the lines of `edges.png`, made from words alone; tone and shade from numbers |
| `book.cloth.png` | Own work: the weave of `cloth.png`, made from words alone; tone from numbers |
| `book.light.left.png`, `book.light.right.png` | Own work, from numbers: the light on a page that climbs out of the spine |
| `stone.png` | Own work: the grain of `stone.png` there, made from words alone; tone from numbers |
| `paper.old.png` | Own work, from numbers: seeded noise for clouds and a tide line |
| `stone.rim.png`, `stone.band.png` | Own work, from numbers: a bevel, a groove and two cords that cross, one light |
| `book.rim.png`, `paper.cut.png`, `book.band.png` | Own work, from numbers: shapes, one light, seeded noise |

The four surfaces, their words and the generator are in [`tools/pad_kit/sources`](../../tools/pad_kit/sources/README.md). The owner's HD logbook and HD book were looked at for the kind of look only; neither was given to the generator, measured or copied.
