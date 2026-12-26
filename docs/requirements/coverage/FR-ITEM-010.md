# [FR-ITEM-010](../items-economy.md#fr-item-010) — Books, notes and other written objects

Status: Partial — in the viewer

## Implemented

The texts of the five `game*.mes` files and a document of each kind (book, note, newspaper with header and fill, telegram, picture, sign; font and centering markup, background art, the alternative of prototype 14092) in `Arcanum.Data.Written` (ARC-UI-049); the hero's use of an item in the session (`UseWrittenItem`: a schematic is registered, anything else yields a document, the state does not change) and a document request for scripts;

SCR actions 64/65/114 (set S10); in the viewer, the "Read" button in the inventory and a modal reading window (turning the book two pages at a time, sounds 3008/3010/3009, Escape) drawn with the original's art, fonts and pixel layout (ARC-UI-1877, WR17–WR23), a diagnostic panel only when that art or a font does not read;

the right button on a note in the inventory window reads it through item use (0x462CC0 → 0x4606F0), including a note taken on another map: the item's facts are read from the row of the map of origin through the resolver (ARC-DEV-306, B32; ARC-DEV-316: the use script of an item from another map runs by the row of its home map; ARC-DEV-336, B51: and after the main map window changes, where the row is taken from the rows passed from the former window, before the resolver; ARC-DEV-354: and after a fresh load of a save with a note taken in another window, where the row is read by identifier from the window around the object's cell in the mobile aggregate of the map);

checked against the exe (WR1–WR16), out-of-bounds errors fixed in both modes (WRA1–WRA4); checked on the 68 notes of the installed game.

A note's use script runs before the reading (ARC-SCRIPT-020, -2789, -2806), and a note too long for its page is drawn whole at a smaller size (ARC-UI-3494).

Evidence: `AreaReadingTests`, `AreaReadingArtTests`, `WrittenUseStateTests`.

## Left

The "Read" button of the inventory window charges no action points in a round (no issue).

The data oddities WRD1 and WRD2 (four templates with an empty text, an unread last line) stay as in the original.

## Documents

[Reading window](../../world/reading-window-runtime.md), [WR ledger](../../research/ledger/ui-audio.md#reading-window-arc-ui-049), [schematic knowledge](../../world/schematic-knowledge-runtime.md#written-items)
