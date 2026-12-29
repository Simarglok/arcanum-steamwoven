# HD text fonts: free-licensed replacements, pilot (ARC-UI-4246)

Issue [#4246](https://github.com/Simarglok/arcanum-steamwoven/issues/4246), part of the Steamwoven interface epic
[#2446](https://github.com/Simarglok/arcanum-steamwoven/issues/2446). The owner found the redrawn HD font of the dialog text, and of the
same text in the schematic descriptions, the logbook and elsewhere, uneven: letters jump in height and the spacing varies (2026-12-08).
This is the design and pilot slice. **The game is not changed**; the viewer still draws the fonts of the
[font note](steamwoven-interface-fonts.md).

**Owner decision (2026-12-08):** for these text roles a free-licensed font close to the original's style may replace the redrawn HD bitmap
font ([decisions](../architecture/decisions.md)).

## Roles and fonts

| Role | Body font (ART) | Other text of the window | HD frames of the body font |
| --- | --- | --- | --- |
| Dialog lines and replies | 229 `Flare12` | | Codex redraw (ARC-UI-1202) |
| Logbook entries | 229 | title 27 `Morph15` | same |
| Schematic description | 229 | name 371 `CasablancaAntique30`, glyphs 370/300, headers 301 `Nick16` | same |
| Other places: messages, tooltips, floaters, bubbles, list rows, option values | 229 ([full list](steamwoven-interface-fonts.md#text-roles-fonts-and-sizes)) | | same |
| Hit chance of the combat panel | 230 `Flare14` (same family) | | Codex redraw |

The nine fonts redrawn by Codex are 27, 229, 171, 327, 28, 230, 301, 371 and 483 ([pack workflow](../workflow/hd-pack.md#traced-fonts-in-the-pack-arc-dev-361)).
The pilot replaces nothing but the 229 body text; titles and names keep their fonts. The other eight have their own pilot: [ARC-UI-6519](hd-interface-fonts-pilot.md).

## Characters needed

The player's installation is English: all 947 `.mes` and `.dlg` files were scanned (2026-12-08, local). Above ASCII they hold only the cp1252
bytes 0x92 (right quote), 0x85 (ellipsis), 0x97 (dash), `§`, `é` and `ï`; there is no Cyrillic. **Cyrillic is not required**; a face with it
would only matter for translated game data, which the original's Latin-1 fonts cannot draw either.

The viewer decodes these texts byte for byte (Latin-1), so a vector font needs the bytes 0x80..0x9F mapped to their cp1252 characters
before shaping, or the quote and ellipsis are lost.

## The defect in numbers

Measured by `tools/font_pilot` on glyph shapes, in original pixels (multiply by 2.4 for screen pixels at 2560 × 1440, by 1.8 at 1920 × 1080).
*Feet* and *x tops*: largest minus smallest bottom of the flat-footed letters and top of the small letters. *Gap sd*: spread of the white space
between the straight-sided letters `h i l m n u`. *Gap error*: root mean square difference of the letter spacing from the original's.

| ART | Feet, original → HD | x tops | Gap sd | HD gap error |
| ---: | --- | --- | --- | ---: |
| 229 | 0.00 → 0.16 | 0.00 → **0.53** | 0.00 → **0.21** | 0.67 |
| 230 | 0.00 → 0.16 | 0.00 → 0.47 | 0.00 → 0.06 | 0.54 |
| 27 | 3.00 → 2.84 | 0.00 → 0.16 | 0.85 → 0.77 | 0.96 |
| 171 | 2.00 → 3.50 | 2.00 → 2.22 | 0.47 → 0.79 | 0.63 |
| 327 | 5.00 → 5.00 | 0.00 → 0.12 | 1.77 → 2.07 | 0.59 |
| 28 | 1.00 → 2.12 | 1.00 → 1.19 | 0.69 → 0.58 | 0.78 |
| 301 | 0.00 → 0.47 | 0.00 → 0.19 | 0.47 → 0.40 | 0.75 |
| 371 | 0.00 → 0.66 | 0.00 → 1.00 | 0.53 → 0.43 | 0.85 |
| 483 | 0.00 → 0.53 | 1.00 → 0.25 | 0.37 → 0.32 | 0.61 |

Fonts 27, 171, 327 and 28 have ornamental shapes, so their original numbers are not zero and the measure says little about them.

## Candidates

All are from the [Google Fonts repository](https://github.com/google/fonts) at commit `1179807583d55291a13604e30b6affd988d08bb4`; file paths and
SHA-256 are in [`candidates.json`](../../tools/font_pilot/candidates.json). All are under the **SIL Open Font License 1.1**
([text](https://openfontlicense.org/open-font-license-official-text/)): they may be used, studied, modified, bundled with software (also a
packaged game next to an MIT project) and redistributed; the font may not be sold by itself; every copy carries the copyright notice and the
licence; a modified version stays under the OFL and may not use a Reserved Font Name; the authors' names may not endorse it. No font file is in
git until the owner has chosen, and then only with its `OFL.txt`.

| | Font, version | Source folder | Reserved Font Name | cp1252 | Russian Cyrillic |
| --- | --- | --- | --- | --- | :-: |
| A | Cantora One 1.002 | [`ofl/cantoraone`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/cantoraone) | Cantora | all | no |
| B | Alegreya SemiBold 2.009 | [`ofl/alegreya`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/alegreya) | none | all | yes |
| C | Yrsa SemiBold 2.004 | [`ofl/yrsa`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/yrsa) | none | all | no |
| D | Gentium Book Plus Bold 6.101 | [`ofl/gentiumbookplus`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/gentiumbookplus) | Gentium, SIL | all | yes |
| E | Grenze SemiBold 1.003 | [`ofl/grenze`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/grenze) | none | all but the soft hyphen | no |

About thirty other OFL faces were drawn beside the original first. Asul was dropped because it has no ellipsis; Marcellus, the usual
free stand-in for Albertus (which the original's `Flare` faces resemble, a judgement), is far lighter than the original.

| | Feet | x tops | Gap sd | Gap error | x-height | Size (original px per em) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| current HD | 0.16 | 0.53 | 0.21 | 0.67 | 107 % | |
| A | 0.16 | 0.19 | 0.08 | 0.74 | 105 % | 12.3 |
| B | 0.38 | 0.12 | 0.16 | 1.04 | 97 % | 12.4 |
| C | 0.06 | 0.12 | 0.07 | 1.02 | 91 % | 12.8 |
| D | 0.16 | 0.19 | 0.09 | 0.95 | 89 % | 11.4 |
| E | 0.16 | 0.19 | 0.03 | 0.75 | 105 % | 13.6 |

Each size makes the sample texts exactly as wide as the original sets them. B, C and E have old-style or alternative default digits; the pilot
switches their lining figures (`lnum`) on.

**Recommendation: A, Cantora One** — by eye the closest style (a flared near-sans, like the original), with cap height and weight close to it.
It does not win every number: its feet vary as much as the current HD font's, E is steadier in spacing and closer in weight, the current HD
font is closer to the original's letter spacing than any candidate, and A has no Cyrillic and only one weight.

## Pilot composites

Local only (they hold game art and texts): `local/steamwoven-ui/archive/ARC-UI-4246/composite/` of the main checkout, one per role (dialog,
logbook, schematic) and a specimen, each at 2560 × 1440 and 1920 × 1080 scale. They are an offline model, not a game capture: the original
frames sampled nearest and the HD frames bilinear as the viewer does, the candidates anti-aliased without hinting. The game's own text
engine may differ.

```sh
python3 -m venv local/font-pilot/venv
local/font-pilot/venv/bin/python -m pip install --require-hashes --only-binary=:all: --no-deps -r tools/font_pilot/requirements.lock
local/font-pilot/venv/bin/python -B tools/font_pilot/font_pilot.py fetch      # candidates into local/font-pilot/fonts
local/font-pilot/venv/bin/python -B tools/font_pilot/font_pilot.py measure
local/font-pilot/venv/bin/python -B tools/font_pilot/font_pilot.py compose --out <main checkout>/local/steamwoven-ui/archive/ARC-UI-4246/composite --map-capture <viewer screenshot>
local/font-pilot/venv/bin/python -B -m unittest tools.font_pilot.test_font_pilot
```

## Owner's choice

**B, Alegreya SemiBold** (version 2.009, weight axis 600, lining figures; SIL OFL 1.1, no Reserved Font Name, complete cp1252 and Russian
Cyrillic). The owner chose it over the recommendation (2026-12-08 through the Orca coordinator; confirmed by the owner in the task chat on 2026-12-09).
What the pilot's numbers say about it, for the wiring: its flat feet vary more than the current HD font's (0.38 against 0.16 original px,
mostly the dropped foot of `N`), its x tops and gap spread are steadier (0.12 and 0.16 against 0.53 and 0.21).

**Scope: every text drawn with ART 229** — dialog, logbook, schematic descriptions, messages, tooltips, floating lines and the rest (owner,
2026-12-09, in the task chat: "B: Alegreya SemiBold, everywhere it is used"). ART 230 (the combat hit chance) and the other fonts are not part of it.
Wiring: [#4283](https://github.com/Simarglok/arcanum-steamwoven/issues/4283).

**Wired (ARC-UI-4283).** With HD on, `AreaArtFont` frames of ART 229 (marked in `AreaInterfaceArt.ReadFile`) are drawn from
the font through Godot's TextServer: weight 600, `lnum` on, `liga`/`clig`/`kern` off, one character at a time, so the
original's wrap and kerning-free layout stay: every wrap decision (premade/reading `Break`, bubbles) uses the original glyph metrics (`AreaArtFont.Glyph(c, original: true)`), so a text breaks where it does with HD off, and an HD line wider than its box is fitted by scaling its pen positions (`AreaArtGlyphs.Squeeze`, 2 original pixels of slack, a word space never narrower than the original's). Layout is in original pixels with advances in 1/16 px (`AreaArtGlyph.Fine`),
because rounding to whole pixels gave about 0.29 px rms spacing error; the raster is 10x unhinted, area-averaged to the device
size. The em is 12.4 original pixels on a 15-row cell with the original's baseline (row 12). HD off keeps the bitmap path
bit-identical (original glyphs are exactly pixels x 16). A missing font file falls back to the bitmap font; bytes 0x80..0x9F
map to cp1252 (`AreaHdText.Cp1252`). Layout check (AC4): `AreaHdTextCheck` and the smoke stage `hd-text` lay out the installed
dialog, logbook, schematic and message texts with the old and new advances and report lines that newly leave their rectangle, the lines squeezed and the smallest scale. The bubble role runs through `TextBubbleRules.Layout` and the message roles through `AreaTextFontLayout.Place`, the windows' own code (ARC-UI-4340); a centred reading line is centred by its drawn HD width.

Alegreya's file is committed with its `OFL.txt` under `assets/fonts/alegreya/`.

**Launcher choice (ARC-UI-4332, owner 2026-12-09).** The owner is not sure Alegreya fits best, so the launcher's "HD text font" line (HD pack line, HD on) offers the whole pilot set: Alegreya SemiBold (default), Cantora One, Yrsa SemiBold, Gentium Book Plus Bold, Grenze SemiBold, each drawn by the same path at its own em from the table above (12.4, 12.3, 12.8, 11.4, 13.6 original pixels), and "Old HD font" (the pack's redrawn Flare12, as before). The four other files and their licences are committed beside Alegreya's (`assets/fonts/<id>/`, SHA-256 as in `candidates.json`) and every package carries them. Wrap, squeeze and the cp1252 map are unchanged; the stage `hd-text` runs the layout check per face. A later owner decision may change the default.

## Letters past the original's font (ARC-UI-6678)

The original's text has one byte a letter, so its fonts end at character 255 (0x535D10, [ledger MW4](../research/ledger/ui-audio.md)) and a Cyrillic letter in the name of a save was left out. One rule
in the text drawing (`AreaArtFont.Glyph`, `AreaArtLetters`) serves every text a player types, in both rule modes and with HD on and off:

1. What the font holds stays its own glyph, also in a mixed name. A character of code page 1252 (a curly quote, a dash) is the glyph of its byte.
2. With the HD text font on, the chosen face draws its own letter (Alegreya SemiBold and Gentium Book Plus have Cyrillic).
3. Every other letter comes from Alegreya SemiBold (`AreaArtLetterFont`), as tall as the font's capitals and on its base line. Beside the original's pixels it is a picture in those pixels on whole-pixel steps,
   beside HD glyphs an HD glyph. A line breaks at the same place in both looks.
4. A letter Alegreya lacks too (Chinese, Arabic, an emoji) is still left out.

The game's own texts are read byte for byte and never reach rules 2 to 4. A quote or a dash in one that is decoded by code page 1252 takes rule 1; before, such a character was left out. **Where it is seen:** the rows of the save and load window, the questions "Overwrite ...?" and "Delete ...?" and, in the
Steamwoven rules, the question of a dead hero that names the last save. The hero's name, the note of a map and an order to companions take one byte a letter in their own fields, so nothing changes there.
**Check:** `AreaArtLettersTests`, `./arcanum smoke pr --stages menu` (with `--env ARC_SAVE_HD_VERIFY=1 --env ARC_HD_PACK=<pack>` for the HD look; `ARC_SAVE_NAMES_CAPTURE=PREFIX` saves the windows).
