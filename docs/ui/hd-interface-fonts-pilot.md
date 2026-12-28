# HD interface fonts: ready free fonts for the eight Codex fonts, pilot (ARC-UI-6519)

Issue [#6519](https://github.com/Simarglok/arcanum-steamwoven/issues/6519), part of the Steamwoven interface epic
[#2446](https://github.com/Simarglok/arcanum-steamwoven/issues/2446). It follows the path of the [text font pilot](hd-text-fonts-pilot.md)
(ART 229) for the eight fonts that still use the Codex redraw. The game draws the choice since ARC-UI-6533
([font note](steamwoven-interface-fonts.md#the-fonts-of-the-places-arc-ui-6533)); this page keeps the comparison.

**Owner's request (2026-12-28):** find similar ready fonts for the Codex ones, take the nearest, and compare original, Codex and found fonts.
The measure is the original: the owner wants strokes thinner than the older HD fonts (2026-11-19), but not paler than the original.

## Result

| ART | Role | Recommendation | Owner's choice |
| ---: | --- | --- | --- |
| 27 `morph15font` | titles, labels, names | CODEX as today, or Morpheus with CODEX as its fallback | **Morpheus, stronger** (gain 1.5) in every window, fallback **CODEX with repaired characters** (2026-12-28) |
| 28 `pork12font` | "Minimum Level: n" on the spells page | EB Garamond (Linden Hill is as near) | **EB Garamond** (2026-12-28) |
| 171 `cloister18font` | numbers of the bottom strip and the sheet | Cloister Black with S as its fallback, or S | **Cloister Black** with `+` and `/` from S, fallback **S** (2026-12-28) |
| 230 `flare14font` | hit chance of the combat panel | S | **S** (2026-12-28) |
| 301 `nick16font` | technology page | S | **S** (2026-12-28) |
| 327 `morph30font` | main menu | Morpheus with S as its fallback, or S | **Morpheus**, fallback **S with repaired letters** (2026-12-28) |
| 371 `casablancaantique30font` | name of the shown schematic | S, or Caslon Antique with S as its fallback | **Caslon Antique**, fallback **S** (2026-12-28) |
| 483 `garmond9font` | newspaper articles | EB Garamond | **EB Garamond** (2026-12-28) |

**S** is the Codex drawing without the faint haze around its letters and with the rest of its cover multiplied. Morpheus, Cloister Black and Caslon Antique
[may not be passed on](#typefaces-with-restricted-terms). Owner's decisions of 2026-12-28 for such fonts: the chosen ones are part of the player's local HD pack and are not added to the repository;
a fully free font or the Codex drawing stays as the fallback; without HD the original's fonts are drawn. So the order in the game is:

| HD | Drawn |
| --- | --- |
| on | the font in the HD pack; without its file the fallback; without that the original's font |
| off | always the original's font, pixel for pixel as today |

Follow-ups: [#6531](https://github.com/Simarglok/arcanum-steamwoven/issues/6531) (font files in the pack), [#6533](https://github.com/Simarglok/arcanum-steamwoven/issues/6533) (drawing), [#6527](https://github.com/Simarglok/arcanum-steamwoven/issues/6527)
(repair of the fallbacks, [done](#the-repaired-fallback-drawings)), [#6532](https://github.com/Simarglok/arcanum-steamwoven/issues/6532) (launcher choice). The files enter the pack only through [`hd_pack.py fonts-install`](../workflow/hd-pack.md#font-files-in-the-pack-arc-ui-6531) (ARC-UI-6531). The repairs of the fallbacks are local corrections after the original's frames, never by copying outlines from the Morpheus file: for 327 the double bar of `A a H h`, the shape of `@` and the
diamond dots of ``i j ! ? . , : ; ' "``; for 27 the colon, the diamond dots and `X x`.
For 171 the wiring task should also take from S what Cloister Black lacks or has as another character (`<`, `>`, `\`, µ, the soft hyphen); this is the pilot's proposal, not part of the owner's choice.
For 371 the names of the game's schematics have only two signs, `'` and `-`. Caslon Antique's `'` has another shape and comes from S (coordinator's decision); its `-` has the same shape but sits lower, so the wiring task shows both on its sheet.

*Drawn stronger* is not a new font: the viewer draws ART 27 and 327 as an area-averaged copy with the cover multiplied by 1.5 and capped
([font note](steamwoven-interface-fonts.md#rules-for-drawing-the-fonts-at-the-four-steps)); the sheets show the same for the other Codex fonts,
whose ink is 69 to 86 % of the original's, and a higher factor for 327 (82 % today). S first drops the haze: cover up to 16 of 255 goes, from 48 on it is unchanged. More than two
of its pixels away from a letter the haze is nearly all below 16; without the cut the gain showed it as a pale rim.

## The typefaces behind the original's bitmaps

Judgements from the shapes; the file name is only a lead. For 27, 327 and 171 the font itself was compared afterwards and [confirmed](#each-character-against-the-original). Compared by eye with the original's alphabet at 3 to 5 times its size.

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
[`candidates.json`](../../tools/font_pilot/candidates.json). Every one has all characters the game's texts of its role need. The files are in git since ARC-UI-6554.

| Font, version | For ART | Source folder | Copyright notice of the licence file, without addresses | Reserved Font Name |
| --- | --- | --- | --- | --- |
| Almendra SC 1.002 | 27, 327 | [`ofl/almendrasc`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/almendrasc) | Copyright (c) 2011-2012, Ana Sanfelippo with Reserved Font Name 'Almendra' | Almendra |
| Metamorphous 1.001 | 27, 327 | [`ofl/metamorphous`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/metamorphous) | Copyright (c) 2011-2012 by Sorkin Type Co | Metamorphous |
| Macondo Swash Caps 2.001 | 27 | [`ofl/macondoswashcaps`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/macondoswashcaps) | Copyright (c) 1997-2011, John Vargas Beltran | Macondo |
| Modern Antiqua 1.0 | 27, 327 | [`ofl/modernantiqua`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/modernantiqua) | Copyright (c) 2011, wmk69 | Modern Antiqua, ModernAntiqua |
| Milonga 1.000 | 28 | [`ofl/milonga`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/milonga) | Copyright (c) 2011, Pablo Impallari, Brenda Gallo, Rodrigo Fuenzalida, with Reserved Font Name Milonga | Milonga |
| Linden Hill 1.202 | 28 | [`ofl/lindenhill`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/lindenhill) | Copyright (c) 2011, Barry Schwartz | none |
| EB Garamond 1.003 | 28, 483 | [`ofl/ebgaramond`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/ebgaramond) | Copyright 2017 The EB Garamond Project Authors | none |
| IM Fell Double Pica 3.00 | 301, 371 | [`ofl/imfelldoublepica`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/imfelldoublepica) | Copyright (c) 2010, Igino Marini | none |
| Libre Caslon Condensed 2.000 | 371 | [`ofl/librecasloncondensed`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/librecasloncondensed) | Copyright 2023 The Libre Caslon Condensed Project Authors | none |
| Goudy Bookletter 1911 2010.07.03 | 371 | [`ofl/goudybookletter1911`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/goudybookletter1911) | Copyright (c) 2010, Barry Schwartz (crudfactory.com) | none |
| Fanwood Text 1.1001 | 301 | [`ofl/fanwoodtext`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/fanwoodtext) | Copyright (c) 2011, Barry Schwartz | none |
| Bellefair 1.003 | 301 | [`ofl/bellefair`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/bellefair) | Copyright 2015 The Bellefair Project Authors | none |
| MedievalSharp 1.0 | 171 | [`ofl/medievalsharp`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/medievalsharp) | Copyright (c) 2011, wmk69 | MedievalSharp |
| UnifrakturCook Bold 2011 | 171 | [`ofl/unifrakturcook`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/unifrakturcook) | Copyright (c) 2010, j. 'mach' wust, with Reserved Font Name UnifrakturCook. Copyright (c) 2009, Peter Wiegel | UnifrakturCook |
| Halant SemiBold 1.101 | 171 | [`ofl/halant`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/halant) | Copyright (c) 2014, Indian Type Foundry | none |
| Halant Bold 1.101 | 230 | [`ofl/halant`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/halant) | Copyright (c) 2014, Indian Type Foundry | none |
| Cantora One 1.002 | 230 | [`ofl/cantoraone`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/cantoraone) | Copyright (c) 2011, Pablo Impallari, Rodrigo Fuenzalida, with Reserved Font Name Cantora | Cantora |
| Farro Bold 1.101 | 230 | [`ofl/farro`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/farro) | Copyright 2018 The Farro Project Authors | none |
| Crimson Text SemiBold 1.100 | 483 | [`ofl/crimsontext`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/crimsontext) | Copyright 2010 The Crimson Text Project Authors | none |
| Libertinus Serif SemiBold 7.051 | 483 | [`ofl/libertinusserif`](https://github.com/google/fonts/tree/1179807583d55291a13604e30b6affd988d08bb4/ofl/libertinusserif) | Copyright 2025 The Libertinus Keyboard Project Authors | none |

Taken on 2026-12-28 from the pinned commit into the ignored `local/font-pilot/fonts/`, for comparison only. **The project's MIT licence does not cover any of these fonts**: each stays under
its own SIL Open Font License 1.1, which allows non-commercial and commercial use, passing on with a program and changes (a changed version stays under the OFL and drops a Reserved Font Name).
The chosen one, EB Garamond (ART 28 and 483), is in git with its `OFL.txt` ([`assets/fonts/ebgaramond/`](../../assets/fonts/ebgaramond/README.md), ARC-UI-6533); the others are too, as the player's choice
([`assets/fonts/`](../../assets/fonts/), ARC-UI-6554).

### Rejected

| Font | For ART | Why |
| --- | --- | --- |
| Copies of Caslon Antique on GitHub | 371 | one carries a [licence that forbids changes](https://github.com/mreutman/CaslonAntique2/blob/HEAD/LICENSE.txt), another an MIT label its uploader cannot give |
| Algiers (URW, in GhostPDL) | 230 | URW's Albertus look-alike; under the [AGPL](https://github.com/ArtifexSoftware/ghostpdl/blob/master/LICENSE), not an accepted licence |
| Albertus, Flareserif 821, Nicolas Cochin, Cloister Black (Bitstream) | 230, 301, 171 | commercial |
| Standard Blackletter (CC0), Chomsky (OFL) | 171 | accepted licences; the first has no slash and spidery digits, the second heavy Roman digits 27 % too wide |

## Typefaces with restricted terms

The owner asked on 2026-12-28 to compare the original's own typefaces too, on the owner's Mac only. All three were downloaded that day; the files lie only in ignored folders of that machine.
**The project's MIT licence does not cover them**, and none may go into git, a pull request or a build: the terms found give no right to publish them. A chosen one is installed only into the player's
local HD pack, which is never distributed.

| | Morpheus | Cloister Black | Caslon Antique |
| --- | --- | --- | --- |
| For ART | 27, 327 | 171 | 371 |
| Version | "Altsys Fontographer 4.1 5/21/96" | 2.50, 2001 | 002.023, 2000 |
| Author | Eric Oehler, © 1996 Kiwi Media Inc. | Dieter Steffmann, © Typographer Mediengestaltung | Dieter Steffmann, © Typographer Mediengestaltung |
| Taken from | [dafont](https://www.dafont.com/morpheus.font); the author's [own page](https://www.kiwi-media.com/fonts.html) offers it too | [dafont](https://www.dafont.com/cloister-black.font) | [1001 Fonts](https://www.1001fonts.com/caslon-antique-font.html) |
| Font file SHA-256 | `0081bb4271b791ae923afe397427742d85d502edea3636bafb5476511b9fd4f9` | `c9e71c7ceee1a96c9b983b5f7442199ec261dfc4201415123afc1a65617dbccd` | `392bfffbe85297b27b5aa6394bcc76cea5a4402e1f176121b10d3d6b6dbe2338` |
| Terms in its own words | `README.TXT`: "If you like this font, send me money. I ask $5 for this one." and "Enjoy." | none in the archive; the font says "All rights reserved" and has the embedding flag 2 (restricted). See the author's site below | the archive's text, see below; the font says "All rights reserved" too, with the embedding flag 0 (no limit) |
| Non-commercial use | not forbidden; shareware, 5 dollars asked from who likes it | allowed | allowed |
| Passing the file on | not mentioned, so not allowed | not allowed in writing | only to other people for private use, as the unchanged archive; publishing needs the author's written permission |
| Changes | not mentioned, so not allowed | the 1001 Fonts copy: only with written permission | only with written permission |

- **Steffmann's own words** ([his site, copy of January 2013](https://web.archive.org/web/20130106194228/http://www.steffmann.de/wordpress/)): he gives his fonts to everyone "für nichtprofessionelle Zwecke kostenlos ohne
  irgendwelche Einschränkungen" (free for non-professional purposes, without any restrictions). An [English version](https://luc.devroye.org/fonts-93335.html) says "for commercial purposes" in the same sentence, which contradicts the German.
  1001 Fonts puts its own "Free For Commercial Use" text into the archives of both fonts; it forbids changes and publishing. Fedora [rejected his fonts](https://fedoraproject.org/wiki/Dieter_Steffmann_fonts): non-commercial only, and
  what he digitised was not always in the public domain. "Without any restrictions" may be read as a right to pass the files on; the project does not rely on that.
- **Morpheus and Mason.** Fonts In Use calls Morpheus "[a follower of Mason Serif](https://fontsinuse.com/typefaces/242899/morpheus)", and a 2006 [Typophile thread](https://github.com/signalwerk/archive.typophile.com/blob/HEAD/data/parsed/nodes/18985.yaml)
  calls it derivative of Emigre's Mason (Jonathan Barnbrook), a commercial font. No claim by Emigre was found.

### How others use Morpheus

Found on 2026-12-28 with web and GitHub code searches; the author was not written to.

- **World of Warcraft** has the font in its client as `Fonts/MORPHEUS.TTF`; the file still names Kiwi Media, Eric Oehler, 1996 ([notices of an add-on site](https://github.com/SturmFernmelder/olympus-verify/blob/HEAD/THIRD_PARTY_NOTICES.md)).
  It is used for mail and quest log titles ([forum](https://wowinterface.com/forums/showthread.php?p=269195)). Under what agreement Blizzard uses it was not found.
- **Projects that carry the file.** [SurvivorsForge](https://github.com/Rezondes/SurvivorsForge) (AGPL-3.0) builds it into its program with the author's readme and calls it shareware. olympus-verify serves a converted copy and says its own licence does not cover it.
  [Loctar-Risen](https://github.com/MichaelKraemer-byte/Loctar-Risen/tree/HEAD/fonts) keeps it with the readme. [LCDLLN](https://github.com/tips-of-mine/LCDLLN-test/blob/HEAD/game/data/fonts/CREDITS.md) lists its licence as "to be clarified".
  None of them names a permission from the author.
- **A rebuilt engine that does what we would do.** [redace_re](https://github.com/manuvarkey/redace_re), a Godot version of an old game, takes `morpheus.ttf` from the game's own data.
- **Replaced.** [Kodo Times](https://github.com/zolesz05/PalsAddon/issues/29) dropped it because it has no Hungarian Ő. Font packs for World of Warcraft put other faces under its file name: [Nowar Serif](https://github.com/nowar-fonts/Nowar-Serif),
  [WoW Font Replacer](https://github.com/Zendevve/WoW-Font-Replacer).
- **Permission.** The Typophile thread is by someone who drew a Greek version "with the agreement of the original creator": the author answered such a request about 2006.
- **Claims** against a project for using it: none found; the search saw only what is public on the web and in GitHub issues.
- **Cyrillic.** The author's file has none. World of Warcraft has a separate `MORPHEUS_CYR.TTF` ([forum](https://wowinterface.com/forums/showpost.php?p=261693&postcount=9)); its author was not found.
  [MorpheusAlt1Cyr](https://online-fonts.com/fonts/morpheusalt1cyr) is marked "Gophmann A.L., 2006"; a permission from Oehler was not found.

### Each character against the original

Every character of the original font beside the same character of S (for 27: CODEX) and of the typeface, on one base line. The typeface's size is the one whose letters are nearest to the original's, each character stands on the
original's step and at the place of its ink. *Likeness* is the correlation with the original's frame at its resolution (100 = equal); it is blind to small details, so the shapes were also judged by eye.

| ART | Typeface, em | Letters: S or CODEX | Letters: typeface | Digits: S or CODEX | Digits: typeface | Ink of the texts: S or CODEX | Ink: typeface |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 27 | Morpheus, 15 | 97 | 97 | 97 | 96 | 96 % | 76 %, with the gain 1.5 86 % |
| 327 | Morpheus, 30 | 93 | 99 | 95 | 99 | 87 % | 102 % |
| 171 | Cloister Black, 17 | 96 | 98 | 97 | 98 | 88 % | 95 % |
| 371 | Caslon Antique, 32.5 | 95 | 93 | 96 | 90 | 86 % | 92 % |

- **27, 327: Morpheus is the original's typeface.** Before the [repair](#the-repaired-fallback-drawings) Codex differed from it in the double bar of A and H (one bar), in the diamond dots of `. , : ; ! ? i j` (round), in `@`, and in 27 in x and `$`. At the 15 pixels of 27 the original was fitted to the pixel
  grid, so its small letters are 9 % taller and its strokes stronger than Morpheus drawn plainly: there CODEX is nearer in weight and height.
- **171: Cloister Black is the original's typeface;** all ten digits agree. `/` and `+` differ, and `<`, `>` and `\` are other characters in this copy. It lacks the soft hyphen and µ.
- **371: Caslon Antique is the same design in another drawing.** Its g hangs lower, the dot of i is lower, capitals are 5 % taller, and brackets, quotes and most signs differ. It lacks € and µ.
- Morpheus lacks €. The broken Codex drawings (`À Á Â` in 27, 171 and 327 and a few signs) are [repaired](#the-repaired-fallback-drawings).

### The repaired fallback drawings

ARC-UI-6527, accepted by the owner and installed on 2026-12-28: 43 frames of the Codex drawings of 327 (18), 27 (17) and 171 (8). Each was corrected after the original's own frame, never from an outline of the Morpheus file.

- **327:** two thin lines instead of one bar in `A a H h` and in `À Á Â`, the stems of `H` and `h` moved to the original's places, the open `@`, diamonds in ``i j ! ? . , : ; ' "``, whole accents on `À Á Â`.
- **27:** diamonds in the same signs (the colon was a faint point), `X x` with the open diamond in the middle, whole `À Á Â Ô` and the box of byte 0x7F.
- **171:** whole `À Á Â ® ± µ ¢ ¾`.

Likeness to the original is at least 95 for all of them but `A` 93, `a` 95 (94.8), `H` 94 of 327 and `?` 93 of 27: the strokes of the Codex drawings are thinner than the original's, and heavier ones would stand out among their neighbours.
The dots are sized so that their ink with the gain of the drawing (1.5 for 27, 2.2 for 327) is about that of the original (up to 12 % more in the comma, semicolon and quotes of 327).
`frame_edges.py` ([how](../workflow/hd-font.md)) reported two accents of 327 as lost before the install and nothing after it. The frames, the scripts that drew them and the plan are local: `local/hd-font/repairs-ARC-UI-6527/` of the main checkout.

ARC-UI-6544, accepted by the owner and installed on 2026-12-28 in the same way: 36 more frames, 22 of 327 and 14 of 27.

- **327:** two thin lines in `Ä Ã Å Æ à á â ã ä å æ`; diamonds on `Ä Ë Ï Ö Ü ä ë ï ö ü ÿ` and in `¡ ¿`.
- **27:** diamonds on the same letters and in `¡ ¿`; `$` is an S with one straight line.

The dots of all capitals of a font stand at one height, those of all small letters at another. Likeness is at least 95 but for the letters built on A of 327: `Å` 89, `Ä Ã á â` 92, `ä` 94, `à å` 95 (94.9); each is nearer than its Codex drawing was.
The common height of the dots costs `Ë ï ü ÿ` of 327 and `Ï` of 27 up to one point. Local files: `local/hd-font/repairs-ARC-UI-6544/`.

## Measures

`font_pilot.py interface-measure`, in original pixels (x 2.4 = screen pixels at 2560 x 1440) or as a share of the original. *Stroke*: ink across the straight stems on the
screen, paleness included (only the digit 1 for 171 and 230). *Ink*: ink of the role's texts. *Small letters, capitals*: height from the first to the last row with a quarter of cover; for the number fonts one height, of the digits.
*Spacing error*: RMS difference of the letter gaps from the original's. *Feet, tops*: largest minus smallest; the hanging letters of 27, 28 and 327 make them large in the original too.
The rows of Morpheus, Cloister Black and Caslon Antique are not from the tool: a script outside the repository made them and the *likeness* numbers above, with the same measures, at the size and on the steps named there, because the
tool only takes fonts with an accepted licence; the script is kept beside the fonts (`local/font-pilot/restricted/scripts/` of the main checkout, [workflow](../workflow/hd-pack.md#font-files-in-the-pack-arc-ui-6531)).
Candidates are sized to the original's text width; those of 483 to 92 % of it, because at the full width the lines stand too close.

| ART | Face | Stroke | Ink | Small letters / digits | Capitals | Width | Spacing error | Feet | Tops |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 27 | ORIGINAL | 1.53 | 100% | 100% | 100% | 100% | 0.00 | 3.00 | 0.00 |
| 27 | CODEX (now) | 1.44 | 96% | 98% | 97% | 100% | 0.98 | 2.97 | 0.16 |
| 27 | A. Almendra SC | 1.28 | 83% | 88% | 95% | 100% | 1.47 | 1.75 | 0.22 |
| 27 | B. Metamorphous | 1.29 | 80% | 78% | 85% | 100% | 1.37 | 2.19 | 0.59 |
| 27 | C. Modern Antiqua | 1.35 | 79% | 76% | 89% | 100% | 1.65 | 0.88 | 0.25 |
| 27 | D. Macondo Swash Caps | 1.23 | 89% | 80% | 101% | 100% | 1.84 | 4.88 | 0.00 |
| 27 | Morpheus | 1.28 | 76% | 91% | 95% | 100% | 0.87 | 3.47 | 0.16 |
| 27 | Morpheus, gain 1.5 | 1.46 | 86% | 91% | 95% | 100% | 0.87 | 3.50 | 0.16 |
| 28 | ORIGINAL | 0.90 | 100% | 100% | 100% | 100% | 0.00 | 1.00 | 1.00 |
| 28 | CODEX (now) | 0.76 | 83% | 100% | 100% | 100% | 0.79 | 2.12 | 1.19 |
| 28 | S. CODEX, stronger | 0.94 | 100% | 100% | 100% | 100% | 0.74 | 2.09 | 1.19 |
| 28 | A. EB Garamond | 1.10 | 94% | 88% | 84% | 100% | 1.74 | 0.25 | 0.31 |
| 28 | B. Linden Hill | 1.02 | 93% | 88% | 89% | 100% | 1.69 | 0.22 | 0.19 |
| 28 | C. Milonga | 1.01 | 102% | 92% | 115% | 100% | 1.11 | 2.19 | 0.12 |
| 171 | ORIGINAL | 1.85 | 100% | 100% |  | 100% | 0.00 | 0.00 | 0.00 |
| 171 | CODEX (now) | 1.30 | 73% | 100% |  | 100% | 0.32 | 0.22 | 0.12 |
| 171 | S. CODEX, stronger | 1.46 | 88% | 101% |  | 100% | 0.37 | 0.22 | 0.09 |
| 171 | A. Halant SemiBold | 1.83 | 92% | 90% |  | 100% | 0.67 | 0.25 | 0.62 |
| 171 | B. UnifrakturCook Bold | 2.22 | 117% | 98% |  | 100% | 0.66 | 0.50 | 0.78 |
| 171 | C. MedievalSharp | 1.02 | 62% | 84% |  | 100% | 0.74 | 0.03 | 0.03 |
| 171 | Cloister Black | 1.65 | 95% | 100% |  | 100% | 0.55 | 0.09 | 0.25 |
| 230 | ORIGINAL | 2.08 | 100% | 100% |  | 100% | 0.00 | 0.00 | 1.00 |
| 230 | CODEX (now) | 1.75 | 86% | 100% |  | 100% | 0.25 | 0.12 | 0.16 |
| 230 | S. CODEX, stronger | 1.88 | 99% | 100% |  | 100% | 0.27 | 0.09 | 0.12 |
| 230 | A. Cantora One | 1.78 | 87% | 99% |  | 100% | 0.97 | 0.19 | 0.16 |
| 230 | B. Farro Bold | 1.98 | 108% | 101% |  | 100% | 0.85 | 0.22 | 0.25 |
| 230 | C. Halant Bold | 2.31 | 85% | 92% |  | 100% | 0.90 | 0.31 | 0.75 |
| 301 | ORIGINAL | 1.65 | 100% | 100% | 100% | 100% | 0.00 | 0.00 | 0.00 |
| 301 | CODEX (now) | 1.18 | 74% | 102% | 96% | 100% | 1.05 | 0.47 | 0.19 |
| 301 | S. CODEX, stronger | 1.41 | 92% | 108% | 96% | 100% | 0.80 | 0.44 | 0.19 |
| 301 | A. Fanwood Text | 1.27 | 92% | 120% | 89% | 100% | 0.77 | 0.28 | 0.22 |
| 301 | B. IM Fell Double Pica | 1.42 | 100% | 130% | 91% | 100% | 1.43 | 0.25 | 1.16 |
| 301 | C. Bellefair | 1.04 | 81% | 112% | 90% | 100% | 1.11 | 0.41 | 0.12 |
| 327 | ORIGINAL | 2.34 | 100% | 100% | 100% | 100% | 0.00 | 5.00 | 0.00 |
| 327 | CODEX (now) | 2.09 | 82% | 102% | 100% | 100% | 0.49 | 5.03 | 0.19 |
| 327 | S. CODEX, stronger | 2.21 | 87% | 103% | 101% | 100% | 0.49 | 4.97 | 0.22 |
| 327 | A. Almendra SC | 2.37 | 101% | 93% | 94% | 100% | 2.35 | 3.38 | 0.50 |
| 327 | B. Metamorphous | 2.34 | 88% | 78% | 80% | 100% | 3.80 | 3.94 | 1.09 |
| 327 | C. Modern Antiqua | 2.60 | 90% | 78% | 86% | 100% | 3.99 | 1.59 | 0.50 |
| 327 | Morpheus | 2.55 | 102% | 101% | 98% | 100% | 1.38 | 7.03 | 0.34 |
| 371 | ORIGINAL | 2.81 | 100% | 100% | 100% | 100% | 0.00 | 0.00 | 0.00 |
| 371 | CODEX (now) | 1.99 | 69% | 97% | 102% | 100% | 0.94 | 0.66 | 1.00 |
| 371 | S. CODEX, stronger | 2.37 | 86% | 98% | 103% | 100% | 1.24 | 0.56 | 1.03 |
| 371 | A. IM Fell Double Pica | 2.52 | 75% | 96% | 92% | 100% | 1.47 | 0.44 | 2.03 |
| 371 | B. Goudy Bookletter 1911 | 2.12 | 76% | 93% | 89% | 100% | 1.67 | 2.53 | 1.03 |
| 371 | C. Libre Caslon Condensed | 2.62 | 101% | 115% | 95% | 100% | 1.50 | 0.41 | 0.25 |
| 371 | Caslon Antique | 2.52 | 92% | 98% | 105% | 100% | 1.21 | 0.25 | 0.66 |
| 483 | ORIGINAL | 0.93 | 100% | 100% | 100% | 100% | 0.00 | 0.00 | 1.00 |
| 483 | CODEX (now) | 0.80 | 86% | 85% | 93% | 100% | 0.77 | 0.53 | 0.25 |
| 483 | S. CODEX, stronger | 0.95 | 104% | 90% | 96% | 100% | 0.86 | 0.53 | 0.25 |
| 483 | A. EB Garamond | 0.98 | 97% | 85% | 93% | 92% | 0.81 | 0.19 | 0.22 |
| 483 | B. Crimson Text SemiBold | 1.00 | 99% | 82% | 89% | 92% | 0.81 | 0.06 | 0.09 |
| 483 | C. Libertinus Serif SemiBold | 1.05 | 99% | 82% | 88% | 92% | 0.85 | 0.12 | 0.09 |

## What the comparison says

- **27, 327.** No font with an accepted licence has this alphabet. Almendra SC keeps the rhythm of small capitals, but its swash capitals close the word gaps; Metamorphous, drawn after
  Morpheus, has the round d and diamond dots over ordinary small letters. Codex is far nearer than either.
- **28.** In the original i, n and m also reach lower than their neighbours, as faint grey feet; Codex made hard strokes of them and left the letters pale, which is the unevenness on
  "Minimum". EB Garamond and Linden Hill are even and lose that feature. If Codex stays: redraw i, n and m with their feet on the line and the stroke of u, and draw the font 1.3 times stronger.
- **171, 230.** The Codex digits have the original's shapes, height and spacing and are only pale. MedievalSharp has the nearest free shapes for 171, but 62 % of the ink and 84 % of the height.
- **301.** The tiny small letters under large capitals are the character of this font; the found faces have small letters 12 to 30 % larger.
- **371.** IM Fell Double Pica has the rough outline and the stroke, with lower capitals; Libre Caslon Condensed the weight, but it looks like a modern bold.
- **483.** Codex spaces the letters unevenly ("Parlia ment"), stronger or not. EB Garamond is a true Garamond and even; Crimson Text is as good in the numbers.

## Sheets

Local only (they hold game art and texts): `local/steamwoven-ui/archive/ARC-UI-6519/composite/` of the main checkout. The chosen looks are in `final/`: `ARC-UI-6519-font-<28, 230, 301, 483>-v4.png`, `-morpheus-<27, 327>-v4.png`, `-cloister-171-v4.png` and
`-caslon-371-v4.png`; the last four show the restricted typefaces, `-glyphs-<ART>-basic-v2.png` and `-other-v2.png` every character. `ARC-UI-6519-font-<ART>-v2.png` has, one per font, ORIGINAL, CODEX (now), CODEX
stronger and the candidates with the role's own texts, places and colours on its real window, at 2560 x 1440 and 1920 x 1080 in real size and one word enlarged 4x. They are an offline model, not a game capture.
Where the neighbouring texts are drawn in another font they are today's HD ones in every panel.

```sh
local/font-pilot/venv/bin/python -B tools/font_pilot/font_pilot.py fetch
local/font-pilot/venv/bin/python -B tools/font_pilot/font_pilot.py interface-measure --art 28
local/font-pilot/venv/bin/python -B tools/font_pilot/font_pilot.py interface-compose --art 28 --kit <main checkout>/local/steamwoven-ui/baked --out <a folder under local/>
```

Limits: the original's rasters are soft and small, so heights and strokes of 28 and 483 are uncertain by about half a pixel; Godot's own drawing of the fonts is seen only when a font is wired.
