# HD interface fonts: ready free fonts for the eight Codex fonts, pilot (ARC-UI-6519)

Issue [#6519](https://github.com/Simarglok/arcanum-steamwoven/issues/6519), part of the Steamwoven interface epic
[#2446](https://github.com/Simarglok/arcanum-steamwoven/issues/2446). It follows the path of the [text font pilot](hd-text-fonts-pilot.md)
(ART 229) for the eight fonts that still use the Codex redraw. **The game is not changed**; the viewer still draws the fonts of the
[font note](steamwoven-interface-fonts.md).

**Owner's request (2026-12-28):** find similar ready fonts for the Codex ones, take the nearest, and compare original, Codex and found fonts.
The measure is the original: the owner wants strokes thinner than the older HD fonts (2026-11-19), but not paler than the original.

## Result

| ART | Role | Recommendation | Owner's choice |
| ---: | --- | --- | --- |
| 27 `morph15font` | titles, labels, names | keep Codex | open |
| 28 `pork12font` | "Minimum Level: n" on the spells page | EB Garamond (Linden Hill is as near) | open |
| 171 `cloister18font` | numbers of the bottom strip and the sheet | keep Codex, drawn stronger | open |
| 230 `flare14font` | hit chance of the combat panel | keep Codex, drawn stronger; ready font: Cantora One | open |
| 301 `nick16font` | technology page | keep Codex, drawn stronger | open |
| 327 `morph30font` | main menu | keep Codex, drawn stronger | open |
| 371 `casablancaantique30font` | name of the shown schematic | keep Codex, drawn stronger; ready font: IM Fell Double Pica | open |
| 483 `garmond9font` | newspaper articles | EB Garamond | open |

*Drawn stronger* is not a new font: the viewer draws ART 27 and 327 as an area-averaged copy with the cover multiplied by 1.5 and capped
([font note](steamwoven-interface-fonts.md#rules-for-drawing-the-fonts-at-the-four-steps)); the sheets show the same for the other Codex fonts,
whose ink is 69 to 86 % of the original's, and a higher factor for 327 (82 % today).

## The typefaces behind the original's bitmaps

Judgements from the shapes; the file name is only a lead. Compared by eye with the original's alphabet at 3 to 5 times its size.

| ART | Most likely typeface | Why |
| ---: | --- | --- |
| 27, 327 | Morpheus (Eric Oehler, Kiwi Media, 1996) | small capitals with uncial forms: a dot in O, Q and D, a cross for t, a round d, N and M with a hanging leg, S like an 8 |
| 28 | not identified | old-style roman with a dot in O, no bar in A, a cross-like t and a low leg in i, n and m; the name `pork` led to no typeface |
| 171 | Cloister Black | English blackletter capitals; its digits are pen-drawn with pointed bowls |
| 230 | Albertus as Flareserif 821 (Bitstream) | flared strokes without serifs, the J below the line; 229 is the smaller size |
| 301 | Nicolas Cochin | very small x-height, long ascenders, slanted S and Z |
| 371 | Caslon Antique, in Corel's collection Casablanca Antique | rough old-style outlines, narrow digits, J below the line; the pair of names is in the comp.fonts FAQ |
| 483 | a Garamond | old-style roman; at 9 pixels nothing more can be told |

## Search

- **Google Fonts:** 2326 upright Latin files of the repository (without Noto, Playwrite, Plex, barcode and similar families) at the commit of `candidates.json` were compared with each original font by a shape correlation
  (every letter of the role at the original's resolution, best sub-pixel shift). The measure rewards overlap and is blind to style, so it only helped
  to fill long lists of 30 to 50 faces per font, which were then judged by eye. Barry Schwartz's League of Moveable Type revivals and the IM Fell types are in that repository.
- **Outside it:** web and GitHub searches for the named typefaces, whose results led to CTAN, URW, Font Squirrel and itch.io pages. These catalogues were not read
  through, and Velvetyne's site showed no catalogue on the day, so a nearer font may exist. No nearer font with an accepted licence was found;
  Coelacanth (CTAN, OFL 1.1, after Centaur) was tried for 301 and is no nearer than Fanwood Text: larger x-height, and it is wider at the same letter height (108 % of the original's text width against 105 %).
- Accepted licences: SIL OFL 1.1, Apache 2.0, CC0 and public domain, read in the licence file of the source.

### Candidates

All from the [Google Fonts repository](https://github.com/google/fonts) under the **SIL Open Font License 1.1** (use, change, bundling and redistribution
allowed; not sold alone; a changed version may not use a Reserved Font Name). Paths, SHA-256 and copyright lines: `interface_candidates` in
[`candidates.json`](../../tools/font_pilot/candidates.json). Every one has all characters the game's texts of its role need. No font file is in git until the owner has chosen.

| Font, version | For ART | Source folder | Reserved Font Name |
| --- | --- | --- | --- |
| Almendra SC 1.002 | 27, 327 | [`ofl/almendrasc`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/almendrasc) | Almendra |
| Metamorphous 1.001 | 27, 327 | [`ofl/metamorphous`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/metamorphous) | Metamorphous |
| Macondo Swash Caps 2.001 | 27 | [`ofl/macondoswashcaps`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/macondoswashcaps) | Macondo |
| Modern Antiqua 1.0 | 27, 327 | [`ofl/modernantiqua`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/modernantiqua) | Modern Antiqua, ModernAntiqua |
| Milonga 1.000 | 28 | [`ofl/milonga`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/milonga) | Milonga |
| Linden Hill 1.202 | 28 | [`ofl/lindenhill`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/lindenhill) | none |
| EB Garamond 1.003 | 28, 483 | [`ofl/ebgaramond`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/ebgaramond) | none |
| IM Fell Double Pica 3.00 | 301, 371 | [`ofl/imfelldoublepica`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/imfelldoublepica) | none |
| Libre Caslon Condensed 2.000 | 371 | [`ofl/librecasloncondensed`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/librecasloncondensed) | none |
| Goudy Bookletter 1911 2010.07.03 | 371 | [`ofl/goudybookletter1911`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/goudybookletter1911) | none |
| Fanwood Text 1.1001 | 301 | [`ofl/fanwoodtext`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/fanwoodtext) | none |
| Bellefair 1.003 | 301 | [`ofl/bellefair`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/bellefair) | none |
| MedievalSharp 1.0 | 171 | [`ofl/medievalsharp`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/medievalsharp) | MedievalSharp |
| UnifrakturCook Bold 2011 | 171 | [`ofl/unifrakturcook`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/unifrakturcook) | UnifrakturCook |
| Halant SemiBold 1.101 | 171 | [`ofl/halant`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/halant) | none |
| Halant Bold 1.101 | 230 | [`ofl/halant`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/halant) | none |
| Cantora One 1.002 | 230 | [`ofl/cantoraone`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/cantoraone) | Cantora |
| Farro Bold 1.101 | 230 | [`ofl/farro`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/farro) | none |
| Crimson Text SemiBold 1.100 | 483 | [`ofl/crimsontext`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/crimsontext) | none |
| Libertinus Serif SemiBold 7.051 | 483 | [`ofl/libertinusserif`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/libertinusserif) | none |

### Rejected

| Font | For ART | Why |
| --- | --- | --- |
| Morpheus (Kiwi Media) | 27, 327 | the original typeface itself; listed as shareware ([FontSpace](https://www.fontspace.com/morpheus-font-f6984)), commercial use only by agreement with its author |
| Cloister Black (Dieter Steffmann) | 171 | nearest digits; free for non-commercial use only and of doubtful origin ([Fedora's note](https://fedoraproject.org/wiki/Dieter_Steffmann_fonts)) |
| Caslon Antique (Dieter Steffmann) and copies on GitHub | 371 | the same origin; one copy carries a [licence that forbids changes](https://github.com/mreutman/CaslonAntique2/blob/HEAD/LICENSE.txt), another an MIT label its uploader cannot give |
| Algiers (URW, in GhostPDL) | 230 | URW's Albertus look-alike; under the [AGPL](https://github.com/ArtifexSoftware/ghostpdl/blob/master/LICENSE), not an accepted licence |
| Albertus, Flareserif 821, Nicolas Cochin, Cloister Black (Bitstream) | 230, 301, 171 | commercial |
| Standard Blackletter (CC0), Chomsky (OFL) | 171 | accepted licences; the first has no slash and spidery digits, the second heavy Roman digits 27 % too wide |

## Measures

`font_pilot.py interface-measure`, in original pixels (x 2.4 = screen pixels at 2560 x 1440) or as a share of the original. *Stroke*: ink across the straight stems on the
screen, paleness included (only the digit 1 for 171 and 230). *Ink*: ink of the role's texts. *Small letters, capitals*: height from the first to the last row with a quarter of cover; for the number fonts one height, of the digits.
*Spacing error*: RMS difference of the letter gaps from the original's. *Feet, tops*: largest minus smallest; the hanging letters of 27, 28 and 327 make them large in the original too.
Candidates are sized to the original's text width; those of 483 to 92 % of it, because at the full width the lines stand too close.

| ART | Face | Stroke | Ink | Small letters / digits | Capitals | Width | Spacing error | Feet | Tops |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 27 | ORIGINAL | 1.53 | 100% | 100% | 100% | 100% | 0.00 | 3.00 | 0.00 |
| 27 | CODEX (now) | 1.44 | 96% | 98% | 97% | 100% | 1.01 | 2.84 | 0.16 |
| 27 | A. Almendra SC | 1.28 | 83% | 88% | 95% | 100% | 1.47 | 1.75 | 0.22 |
| 27 | B. Metamorphous | 1.29 | 80% | 78% | 85% | 100% | 1.37 | 2.19 | 0.59 |
| 27 | C. Modern Antiqua | 1.35 | 79% | 76% | 89% | 100% | 1.65 | 0.88 | 0.25 |
| 27 | D. Macondo Swash Caps | 1.23 | 89% | 80% | 101% | 100% | 1.84 | 4.88 | 0.00 |
| 28 | ORIGINAL | 0.90 | 100% | 100% | 100% | 100% | 0.00 | 1.00 | 1.00 |
| 28 | CODEX (now) | 0.76 | 83% | 100% | 100% | 100% | 0.79 | 2.12 | 1.19 |
| 28 | S. CODEX, stronger | 0.95 | 102% | 100% | 100% | 100% | 0.79 | 2.12 | 1.19 |
| 28 | A. EB Garamond | 1.10 | 94% | 88% | 84% | 100% | 1.74 | 0.25 | 0.31 |
| 28 | B. Linden Hill | 1.02 | 93% | 88% | 89% | 100% | 1.69 | 0.22 | 0.19 |
| 28 | C. Milonga | 1.01 | 102% | 92% | 115% | 100% | 1.11 | 2.19 | 0.12 |
| 171 | ORIGINAL | 1.85 | 100% | 100% |  | 100% | 0.00 | 0.00 | 0.00 |
| 171 | CODEX (now) | 1.30 | 73% | 100% |  | 100% | 0.32 | 0.22 | 0.12 |
| 171 | S. CODEX, stronger | 1.49 | 90% | 101% |  | 100% | 0.32 | 0.22 | 0.12 |
| 171 | A. Halant SemiBold | 1.83 | 92% | 90% |  | 100% | 0.67 | 0.25 | 0.62 |
| 171 | B. UnifrakturCook Bold | 2.22 | 117% | 98% |  | 100% | 0.66 | 0.50 | 0.78 |
| 171 | C. MedievalSharp | 1.02 | 62% | 84% |  | 100% | 0.74 | 0.03 | 0.03 |
| 230 | ORIGINAL | 2.08 | 100% | 100% |  | 100% | 0.00 | 0.00 | 1.00 |
| 230 | CODEX (now) | 1.75 | 86% | 100% |  | 100% | 0.25 | 0.12 | 0.16 |
| 230 | S. CODEX, stronger | 1.89 | 101% | 100% |  | 100% | 0.25 | 0.12 | 0.16 |
| 230 | A. Cantora One | 1.78 | 87% | 99% |  | 100% | 0.97 | 0.19 | 0.16 |
| 230 | B. Farro Bold | 1.98 | 108% | 101% |  | 100% | 0.85 | 0.22 | 0.25 |
| 230 | C. Halant Bold | 2.31 | 85% | 92% |  | 100% | 0.90 | 0.31 | 0.75 |
| 301 | ORIGINAL | 1.65 | 100% | 100% | 100% | 100% | 0.00 | 0.00 | 0.00 |
| 301 | CODEX (now) | 1.18 | 74% | 102% | 96% | 100% | 1.05 | 0.47 | 0.19 |
| 301 | S. CODEX, stronger | 1.43 | 94% | 108% | 96% | 100% | 1.05 | 0.47 | 0.19 |
| 301 | A. Fanwood Text | 1.27 | 92% | 120% | 89% | 100% | 0.77 | 0.28 | 0.22 |
| 301 | B. IM Fell Double Pica | 1.42 | 100% | 130% | 91% | 100% | 1.43 | 0.25 | 1.16 |
| 301 | C. Bellefair | 1.04 | 81% | 112% | 90% | 100% | 1.11 | 0.41 | 0.12 |
| 327 | ORIGINAL | 2.34 | 100% | 100% | 100% | 100% | 0.00 | 5.00 | 0.00 |
| 327 | CODEX (now) | 2.09 | 82% | 102% | 100% | 100% | 2.28 | 5.00 | 0.12 |
| 327 | S. CODEX, stronger | 2.29 | 90% | 103% | 101% | 100% | 2.28 | 5.00 | 0.12 |
| 327 | A. Almendra SC | 2.37 | 101% | 93% | 94% | 100% | 2.35 | 3.38 | 0.50 |
| 327 | B. Metamorphous | 2.34 | 88% | 78% | 80% | 100% | 3.80 | 3.94 | 1.09 |
| 327 | C. Modern Antiqua | 2.60 | 90% | 78% | 86% | 100% | 3.99 | 1.59 | 0.50 |
| 371 | ORIGINAL | 2.81 | 100% | 100% | 100% | 100% | 0.00 | 0.00 | 0.00 |
| 371 | CODEX (now) | 1.99 | 69% | 97% | 102% | 100% | 0.94 | 0.66 | 1.00 |
| 371 | S. CODEX, stronger | 2.47 | 89% | 99% | 103% | 100% | 0.94 | 0.66 | 1.00 |
| 371 | A. IM Fell Double Pica | 2.52 | 75% | 96% | 92% | 100% | 1.47 | 0.44 | 2.03 |
| 371 | B. Goudy Bookletter 1911 | 2.12 | 76% | 93% | 89% | 100% | 1.67 | 2.53 | 1.03 |
| 371 | C. Libre Caslon Condensed | 2.62 | 101% | 115% | 95% | 100% | 1.50 | 0.41 | 0.25 |
| 483 | ORIGINAL | 0.93 | 100% | 100% | 100% | 100% | 0.00 | 0.00 | 1.00 |
| 483 | CODEX (now) | 0.80 | 86% | 85% | 93% | 100% | 0.77 | 0.53 | 0.25 |
| 483 | S. CODEX, stronger | 0.97 | 105% | 90% | 96% | 100% | 0.77 | 0.53 | 0.25 |
| 483 | A. EB Garamond | 0.98 | 97% | 85% | 93% | 92% | 0.81 | 0.19 | 0.22 |
| 483 | B. Crimson Text SemiBold | 1.00 | 99% | 82% | 89% | 92% | 0.81 | 0.06 | 0.09 |
| 483 | C. Libertinus Serif SemiBold | 1.05 | 99% | 82% | 88% | 92% | 0.85 | 0.12 | 0.09 |

## What the comparison says

- **27, 327.** No free font found has this alphabet. Almendra SC keeps the rhythm of small capitals, but its swash capitals close the word gaps; Metamorphous, drawn after
  Morpheus, has the round d and diamond dots over ordinary small letters. Codex is far nearer than either.
- **28.** In the original i, n and m also reach lower than their neighbours, as faint grey feet; Codex made hard strokes of them and left the letters pale, which is the unevenness on
  "Minimum". EB Garamond and Linden Hill are even and lose that feature. If Codex stays: redraw i, n and m with their feet on the line and the stroke of u, and draw the font 1.3 times stronger.
- **171, 230.** The Codex digits have the original's shapes, height and spacing and are only pale. MedievalSharp has the nearest free shapes for 171, but 62 % of the ink and 84 % of the height.
- **301.** The tiny small letters under large capitals are the character of this font; the found faces have small letters 12 to 30 % larger.
- **371.** IM Fell Double Pica has the rough outline and the stroke, with lower capitals; Libre Caslon Condensed the weight, but it looks like a modern bold.
- **483.** Codex spaces the letters unevenly ("Parlia ment"), stronger or not. EB Garamond is a true Garamond and even; Crimson Text is as good in the numbers.

## Sheets

Local only (they hold game art and texts): `local/steamwoven-ui/archive/ARC-UI-6519/composite/ARC-UI-6519-font-<ART>-v2.png` of the main checkout, one per font: ORIGINAL, CODEX (now), CODEX
stronger and the candidates with the role's own texts, places and colours on its real window, at 2560 x 1440 and 1920 x 1080 in real size and one word enlarged 4x. They are an offline model, not a game capture.
Where the neighbouring texts are drawn in another font they are today's HD ones in every panel.

```sh
local/font-pilot/venv/bin/python -B tools/font_pilot/font_pilot.py fetch
local/font-pilot/venv/bin/python -B tools/font_pilot/font_pilot.py interface-measure --art 28
local/font-pilot/venv/bin/python -B tools/font_pilot/font_pilot.py interface-compose --art 28 --kit <main checkout>/local/steamwoven-ui/baked --out <a folder under local/>
```

Limits: the original's rasters are soft and small, so heights and strokes of 28 and 483 are uncertain by about half a pixel; Godot's own drawing of the fonts is seen only when a font is wired.
