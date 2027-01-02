# The kit of parts of the gamepad interface

Every plate, frame, sign and bar of the gamepad interface and of the launcher, in two themes: `wood` (brass and dark wood, the usual one) and `glass` (thin brass on dark glass).
The design, the names and the rules are in [the look of the gamepad interface](../../docs/ui/console-interface/look.md).

| File | What it holds |
| --- | --- |
| `parts.json` | The manifest, for all themes: how each part stretches, its corners, how far it reaches out, its size in units of 1920 × 1080 |
| `style/base.json` | The parts of each kind and state that many screens share |
| `style/<group>.json` | The same for one group of screens (`hud`, `round`, `pages`, `talk`, `things`, `sheets`, `rest`, `hours`, `launcher`), and in `layers` the layers it dresses. A kind stands in one file only; a layer no group names is drawn plainly |
| `themes/<theme>/` | `theme.json` with the inks and colours, and a picture of 2 pixels a unit for each part |

**Source and licence.** Every picture is drawn by the scripts in [`tools/pad_kit`](../../tools/pad_kit) from numbers: seeded noise, shapes and one light. No picture of the original game, of the HD pack or of anybody
else was a source. The parts that the tables below name, but for those of `jewels.py`, also take a surface or a shape from pictures made for this kit by an image generator from words alone ([`sources`](../../tools/pad_kit/sources/README.md), [`painted`](../../tools/pad_kit/painted/README.md)); no other part does. The signs of the buttons are letters of the interface's own font and plain shapes drawn by code; no maker's logo and no drawing of a maker is among them.
Scripts and pictures are the project's own work under its [MIT licence](../../LICENSE).

| Part, in both themes | What it is | Where it comes from |
| --- | --- | --- |
| `skill.bow` | Bow: a strung bow with its arrow | `skills.png`, row 1, place 1; the ring and the ground by rule |
| `skill.dodge` | Dodge: a shoe that steps aside | `skills.png`, row 1, place 2; the ring and the ground by rule |
| `skill.melee` | Melee: a sword | `skills.png`, row 1, place 3; the ring and the ground by rule |
| `skill.throwing` | Throwing: a flask in its flight | `skills.png`, row 1, place 4; the ring and the ground by rule |
| `skill.backstab` | Backstab: a dagger before a cloak | `skills.png`, row 2, place 1; the ring and the ground by rule |
| `skill.pickpocket` | Pick Pocket: a hand with a coin | `skills.png`, row 2, place 2; the ring and the ground by rule |
| `skill.prowling` | Prowling: a mask | `skills.png`, row 2, place 3; the ring and the ground by rule |
| `skill.spottraps` | Spot Trap: a magnifying glass over a trap | `skills.png`, row 2, place 4; the ring and the ground by rule |
| `skill.gambling` | Gambling: two dice | `skills.png`, row 3, place 1; the ring and the ground by rule |
| `skill.haggling` | Haggling: a pair of scales with coins | `skills.png`, row 3, place 2; the ring and the ground by rule |
| `skill.persuasion` | Persuasion: two balloons of speech | `skills.png`, row 3, place 3; the ring and the ground by rule |
| `skill.healing` | Heal: a red cross | `skills.png`, row 3, place 4; the ring and the ground by rule |
| `skill.repair` | Repair: hammer and spanner | `skills.png`, row 4, place 1; the ring and the ground by rule |
| `skill.picklocks` | Pick Locks: a padlock | `skills.png`, row 4, place 2; the ring and the ground by rule |
| `skill.disarmtraps` | Disarm Traps: the open jaws of a trap | `skills.png`, row 4, place 3; the ring and the ground by rule |
| `skill.firearms` | Firearms: a revolver | `skills.png`, row 4, place 4; the ring and the ground by rule |
| `group.fight`, `group.thief`, `group.social`, `group.tech` | Crossed swords, a mask, a balloon of speech, a gear of nine teeth with a round hole | By rule; the tarnish of the ring from `brass.png` |
| `dial` | The alignment: ring, strokes, the letters E and G, the signs of evil and good, plate, hub, window | By rule around one middle, the signs after the outline of the original's; the letters in Libertinus Serif; the surface from `brass.png` and `face.png` |
| `dial.needle` | Its needle, which turns around the middle of its lower edge | By rule |
| `scale` | The aptitude: a ruler of card in a frame, with strokes and numbers | By rule, the numbers in Alegreya; the surface from `brass.png` and `face.png` |
| `scale.pointer` | Its pointer | By rule; the tarnish from `brass.png` |
| `mark.heart`, `mark.cross` | Health and fatigue: a heart and a cross of coloured glass in a rim of brass | By rule (`jewels.py`) |
| `glass`, `glass.red`, `glass.plan` | The value of a skill: an empty glass tube, a full one, and one with the points that are not kept | By rule (`jewels.py`) |

The two signs at the ends of the scale are the game's own and are not here.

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
