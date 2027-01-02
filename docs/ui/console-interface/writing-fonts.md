# The letters of the writings (ARC-GPAD-7118)

On the gamepad's page for reading each kind of writing has the letters it has in the original (the owner, 2027-01-02). The original's are bitmaps, several of typefaces that may not be passed on,
so these are free fonts, unchanged files under the SIL Open Font License 1.1 in `assets/fonts`. First those worked out for the HD look ([text](../hd-text-fonts-pilot.md),
[interface](../hd-interface-fonts-pilot.md)) were taken; a font was added only where none of them fits. Nothing here comes from the original's art or from the HD pack's traces.

## Which letters stand where

What the original draws is read from the reading window (`AreaReadingArtLayout`) and from the markup of the installed texts, counted on 2027-01-02.

| Writing | Original | Ours | Likeness | New |
| --- | --- | --- | ---: | --- |
| Book, the text | 37 Casablanca (229 stands in no installed writing) | IM Fell Double Pica | 0.77 | |
| Book, a title in it | 171 Cloister | Manufacturing Consent | 0.81 | yes |
| Note | 497 Pepper; some books too | Marck Script | 0.63 | yes |
| Newspaper, the news and the small lines of its head | 483, 482 Garmond | EB Garamond 540 | 0.75 | |
| Newspaper, the headline | 490 Swiss 921 | Anton | 0.90 | yes |
| Newspaper, smaller titles and the boxes | 492, 485 Zurich | League Gothic | 0.89, 0.90 | yes |
| Newspaper, its name | 484 Georgia | Gelasio 400 | 0.93 | yes |
| Old newspaper, its name | 815 Euph | Smythe | 0.72 | yes |
| Telegram, the words | 480 Courier | Courier Prime | 0.68 | yes |
| Telegram, the office | 479 Clarendon | Besley 900 | 0.94 | yes |
| Telegram, the form | 481 Garmond | EB Garamond 540 | | |
| Plaque | 28 Pork | EB Garamond 540, the owner's choice for 28 | 0.79 | |

No installed writing names 478 Bookman, so it has no font here. The name of the page, its page numbers, the buttons and the prompts are the interface and stay Alegreya, and so does a schematic that is read: the original never shows one in this window.

## How they were chosen

- **Likeness** is the mean correlation of each letter of a line of its kind with the original's frame, at the size at which both lines are equally wide, at the best shift of up to 1.5 pixels. It is high for bold letters
  and blind to style, as the [earlier search](../hd-interface-fonts-pilot.md#search) found, so it made the short lists and the eye chose.
- **Searched:** the 23 families of `assets/fonts` and one to three files of each of 1355 Latin families of Google Fonts at the commit `1179807583d55291a13604e30b6affd988d08bb4` (without Noto, Playwrite, Plex and barcodes); for the note the 245 families
  it calls handwriting were compared once more by the run of the pen alone (Marck Script 0.79, the best 0.82 is upright and even).
- **Why not the nearest number:** UnifrakturCook is as near to 171 (0.81), but its k reads as an f and its A as an U ("Boof"). Oswald and Sofia Sans at their heaviest pass Anton by 0.01 to 0.03 and have rounder, looser letters.
  Special Elite (0.74) is a worn machine with spots; 480 is clean. IM Fell DW Pica (0.80) is a sister of the one we have. Milonga (0.74) has more of 28's hooks, but the owner chose EB Garamond for that font.

## How they are set

- `PP.faces` in `tools/pad_prototype/library/paper.js` holds for each its file, weight and `grow`, which makes its small letters about as high as those of Alegreya at the same size. So the sizes of [the rules](rules.md) hold for the handwriting and the typewriter too, at least 24 units from the top of a d to the foot of a p; where a hand is thin it grows, it is not changed for another.
- At 125 and 150 % they grow as the text of the interface does; a newspaper then has fewer columns and all have more pages. What is printed on the sheet (the head of the newspaper, the form of the telegram) keeps its size.
- The hand is set without kerning: its own puts a full stop under the letter before it.
- Titles in black letter are set in small letters with capitals at the beginning of each word, as the original's, also where the text has capitals alone.
- **A letter that a font lacks** comes from Alegreya, letter by letter. Cyrillic have EB Garamond and Marck Script; in the others a Russian text is set in Alegreya. Of the Windows-1252 letters Manufacturing Consent lacks dashes, bullets and low quotes,
  Marck Script, League Gothic and Besley a few signs; compared with every installed writing on 2027-01-02, no letter of it is missing in its font.
- The check `leaves` holds that each kind is set in its letters, text and titles each in their own and high enough, that every font is loaded and that the ink reaches 7 to 1.

In the game ([#7122](https://github.com/Simarglok/arcanum-steamwoven/issues/7122)) `PadLetters` names the file, weight and growth of each, and `PadLetterFonts` reads one when it is first drawn; the eight new files have their rows in `TEXT_FONTS` (`tools/local_dev/text_fonts.py`), together about 0.8 MB.
A browser draws the strokes of a letter thicker than Godot, so the news (590) and the plaque (620) are set heavier there than the 540 above, and look the same.
