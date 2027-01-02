# The kit of parts of the gamepad interface

Every plate, frame, sign and bar of the gamepad interface and of the launcher, in two themes: `wood` (brass and dark wood, the usual one) and `glass` (thin brass on dark glass).
The design, the names and the rules are in [the look of the gamepad interface](../../docs/ui/console-interface/look.md).

| File | What it holds |
| --- | --- |
| `parts.json` | The manifest, for all themes: how each part stretches, its corners, how far it reaches out, its size in units of 1920 × 1080 |
| `style/base.json` | The parts of each kind and state that many screens share |
| `style/<group>.json` | The same for one group of screens (`hud`, `round`, `pages`, `talk`, `things`, `sheets`, `rest`, `hours`, `launcher`), and in `layers` the layers it dresses. A kind stands in one file only; a layer no group names is drawn plainly |
| `themes/<theme>/` | `theme.json` with the inks and colours, and a picture of 2 pixels a unit for each part |

**Source and licence.** Every picture is drawn by the scripts in [`tools/pad_kit`](../../tools/pad_kit) from numbers: seeded noise, shapes and one light. No picture was a source, neither of the original game nor of anybody
else, and no image generator. The signs of the buttons are letters of the interface's own font and plain shapes drawn by code; no maker's logo and no drawing of a maker is among them.
Scripts and pictures are the project's own work under its [MIT licence](../../LICENSE).

`python3 tools/pad_kit/parts.py` (Pillow, NumPy, SciPy) makes `parts.json` and all pictures anew, byte for byte the same; `python3 tools/pad_kit/measure.py` measures the contrast of every text. `PadKitTests` holds that both themes are whole.
Every file here is packed for the player (`tools/local_dev/pad_kit.py`), so nothing else may lie here.
