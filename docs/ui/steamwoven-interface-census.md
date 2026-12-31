# Census of the Steamwoven interface: windows, art, kit kinds, reuse and backdrop families (ARC-RES-2451)

Status: **census, 2026-11-16; production batches reissued 2026-11-19** for the 4:3 composition ([#2893](https://github.com/Simarglok/arcanum-steamwoven/issues/2893): the full-width batches #2472 to #2480 were closed, their replacements are #2927 to #2935; the facts below stand, the backdrop masters are now window backgrounds and plates) (work item ARC-RES-2451, [#2451](https://github.com/Simarglok/arcanum-steamwoven/issues/2451),
epic [#2446](https://github.com/Simarglok/arcanum-steamwoven/issues/2446)). It supplies the facts that the
[TRD](steamwoven-interface-trd.md) leaves to the census: the families of [SWI-BDR-4](steamwoven-interface-trd.md#window-backgrounds-and-plates), the
parts for the kit manifest (SWI-KIT-1), the text that fonts must draw (SWI-LAY-15) and the production batches. Requirements touched
(status unchanged): [FR-UI-002](../requirements/ui-media-lifecycle.md#fr-ui-002), [FR-UI-004](../requirements/ui-media-lifecycle.md#fr-ui-004),
[FR-UI-007](../requirements/ui-media-lifecycle.md#fr-ui-007).

The machine-readable table of every interface art, with its kit kind, batch, windows, reuse count and baked-text finding, is
[`steamwoven-interface-census-arts.tsv`](steamwoven-interface-census-arts.tsv) (identifiers, sizes and verdicts only: no pixels,
no frames). Screenshots stayed local ([below](#screenshots)).
The arts with several frames or states, their triggers and timing and the kit proposal for them are in [the states and animations note](steamwoven-interface-states.md) (ARC-UI-2971).

## Method and sources

- **Windows**: the window table A of [ARC-RES-093](../research/screen-size-and-ui-layout.md#a-window-layout-census) and
  [original windows](original-windows.md) (the retail 1.0.7.4 `Arcanum.exe`, read by earlier tasks), 53 rows in three groups: `H` the
  play screen and its overlays, `G` the game windows, `M` the menus.
- **Art**: the player's installed `art\interface` (815 ART files, 824 rows: 799 numbered messages of `interface.mes` that have a file, and 25 files with no message; frame counts and sizes read
  with the project's ART reader, metadata only; 25 files have no message and are named by file). Which window draws which art comes from the ledger
  rows and the viewer's layout classes that already draw the Original look (cited per row in the local working files, not repeated here).
- **Baked text**: every non-font art was looked at on contact sheets (decoded locally with the project's ART decoder, 2026-11-16).
- **Kit kind**: one of the [asset kit](steamwoven-interface-trd.md#asset-kit) kinds, assigned by role, name and size; judgement, to be
  confirmed when the manifest is built.
- Nothing here changes behaviour (the census itself; the Original look's layout is changed by the 2026-11-19 decision, not by this note).

## Summary

| Measure | Count |
| --- | ---: |
| Windows and HUD states (rows below) | 53 |
| Interface arts (files) | 815 |
| Rows of the TSV (799 numbered messages with a file, some of them naming one file twice, plus 25 files with no message) | 824 |
| Numbered arts in `interface.mes` without a file under `art\interface` (portraits, world map tiles, masks; all dead rows, [below](#findings-and-open-points)) | 47 |
| Bitmap font arts (not kit parts, drawn text: [#2462](https://github.com/Simarglok/arcanum-steamwoven/issues/2462)) | 33 |
| Arts with a window row (drawn by a window; 330, 751 and 752 by the network play windows M14, not built) | 499 |
| Arts drawn as members of a family (schematic record pictures, written-object pictures, hotkey slots) | 152 |
| Arts with no window row, kind proposed by name and size | 81 |
| Network play arts (out of scope) | 24 |
| Unused arts (status `unused`: the 8 extra tab arts and 34 more) | 42 |
| Arts assigned a kit kind (the rows above except fonts and network play) | 767 |


## Windows

Anchor and family follow [ARC-RES-093 table A](../research/screen-size-and-ui-layout.md#a-window-layout-census); `arts` counts the distinct non-font arts the window draws (shared arts count in each window); `shots` is the number of local Original-look screenshots. `BOARD` is the shared panel board; `-` means the window has no backdrop of its own (it sits on the world, on the board or on its parent).

| Id | Window | Anchor | Family | Backdrop or board art | Arts | Shots |
| --- | --- | --- | --- | --- | ---: | ---: |
| H01 | Top strip (185 IntTop) and its buttons | top strip 800x41 | board | 185 IntTop | 32 | 6 |
| H02 | Bottom strip (184 IntBotom), its buttons and panel frames | bottom strip 800x159 | board | 184 IntBotom | 39 | 5 |
| H03 | Vials, fatigue and health gauges (17-20) | bottom strip | board | - | 4 | 6 |
| H04 | Message window and hovered-object panel | bottom strip | board | - | 26 | 2 |
| H05 | Quantity window (bar mode) | bottom strip (replaces message window) | board | - | 6 | 3 |
| H06 | Combat lamp panel and combat UI (end turn, bars) | bottom strip / over the view | board | - | 5 | 5 |
| H07 | Follower portraits and frames (503-505) | play view, left edge | - | - | 10 | 6 |
| H08 | Follower command window | play view, left edge (runtime table) | - | - | 1 | 5 |
| H09 | Skills, spells and weapon panes in the bottom strip | bottom strip (replaces message window) | board | - | 117 | 13 |
| H10 | Load indicator and other play-view overlays (601) | play view, top right | - | - | 1 | 1 |
| H11 | Floaters | follows the object (text only) | - | - | 0 | 6 |
| H12 | Text bubbles | follows the object (text only) | - | - | 0 | 5 |
| H13 | Cursors and hovered-object highlight (467, 468) | follows the cursor / object | - | - | 12 | 3 |
| H14 | Hidden-interface compact UI (-fullscreen) | hidden-interface mode (-fullscreen only) | - | - | 0 | 1 |
| H15 | Fate window (292) | pop-up, top left of the play view | - | - | 2 | 3 |
| H16 | Sleep window (565) | pop-up, top right of the play view | - | - | 2 | 4 |
| H17 | Dialog (talk) window and option area | play view (darkened view, text only) | - | - | 0 | 3 |
| H18 | Dialog box yes/no (822-824) | centred pop-up | - | - | 3 | 1 |
| H19 | Message log | bottom strip (message window) | board | - | 8 | 5 |
| H20 | Death window / death cover | full screen bitmap | - | - | 3 | 1 |
| H21 | Hover (object) window | follows the object | - | - | 95 | 7 |
| H22 | Round view / lens (231-233, 198) | lens inside a window | - | - | 4 | 1 |
| G01 | Inventory (own, mode 0) | play-view panel 800x400, two parts | BD-A | 221 Inventor, 223 PDoll | 19 | 9 |
| G02 | Loot window and body's doll (mode 2) | play-view panel 800x400, two parts | BD-A | 221 Inventor, 234 Loot, 341 PD_Cover4Inven, 349 Loot_PD | 52 | 4 |
| G03 | Barter window and merchant's doll (mode 1) | play-view panel 800x400, two parts | BD-A | 221 Inventor, 235 Barter, 337 Barter_PD, 341 PD_Cover4Inven, 825 Barter_Follower | 31 | 6 |
| G04 | Steal window (mode 3) and See Contents (mode 4) | play-view panel 800x400, two parts | BD-A | 221 Inventor, 234 Loot, 341 PD_Cover4Inven, 349 Loot_PD | 25 | 2 |
| G05 | Character sheet, main page (22) | play-view panel 800x400 | BD-B | 22 char_maint | 24 | 2 |
| G06 | Character sheet: skills page (29) | panel 235x325 over G05 | BD-B | - | 8 | 1 |
| G07 | Character sheet: tech page (30) | panel 235x325 over G05 | BD-B | - | 19 | 1 |
| G08 | Character sheet: spells page (31) | panel 235x325 over G05 | BD-B | - | 19 | 1 |
| G09 | Character sheet: auto-level schemes page | panel 235x325 over G05 | BD-B | - | 7 | 1 |
| G10 | NPC character sheet of the dialog (ce) | play-view panel 800x400 | BD-B | 22 char_maint | 10 | 3 |
| G11 | Logbook (seven tabs) | play-view panel 800x400, two parts | BD-C | 260 Book_Main, 264 LogBooks_Side | 13 | 9 |
| G12 | World map (map view) | play-view panel 800x400 with a hole | BD-E | 138 mapmain | 16 | 5 |
| G13 | World map continent view | play-view panel 800x400 with a hole | BD-E | 138 mapmain | 6 | 1 |
| G14 | Town map | play-view panel 800x400 with a hole | BD-E | 138 mapmain | 11 | 2 |
| G15 | Schematic window | play-view panel 800x400 | BD-F | 365 Schematic_Base | 153 | 3 |
| G16 | Reading window (book, note, newspaper, telegram, plaque, picture) | play-view panel 800x399, two parts | BD-D | 494 WritenSideBar | 22 | 10 |
| G17 | Identify and repair windows (modes 5, 6) and stat hot spots | play-view panel 800x400, two parts | BD-A | 221 Inventor, 223 PDoll | 15 | 8 |
| M01 | Main menu (329 MainMenuBack) | full screen 800x600 | BD-H | 329 MainMenuBack | 1 | 2 |
| M02 | Single-player menu (331) | full screen 800x600 | BD-H | 331 SinglePlayerBack | 1 | 1 |
| M03 | New game menu | full screen 800x600 | BD-H | 329 MainMenuBack | 1 | 1 |
| M04 | Options (556), game / video / sound pages | full screen 800x600 | BD-H | 556 OptionsMenuBack, 669 OptionsBase | 8 | 4 |
| M05 | Save window (745) | two strips + 800x400 | BD-G | 335 CharCreateBottomBar, 336 CharCreateTopBar, 745 SaveLoadBackground | 9 | 7 |
| M06 | Load window (745) | two strips + 800x400 | BD-G | 335 CharCreateBottomBar, 336 CharCreateTopBar, 745 SaveLoadBackground | 9 | 8 |
| M07 | Pre-made character browser (766) | two strips + 800x400 | BD-G | 335 CharCreateBottomBar, 336 CharCreateTopBar, 766 PreGenCharacterBase | 7 | 1 |
| M08 | New character (765) | two strips + 800x400 | BD-G | 335 CharCreateBottomBar, 336 CharCreateTopBar, 765 CreateCharacterBase | 9 | 1 |
| M09 | Character editor (creation mode sheet) | two strips + character sheet | BD-B | 22 char_maint, 335 CharCreateBottomBar, 336 CharCreateTopBar | 36 | 3 |
| M10 | Opening shop | two strips + barter window | BD-A | 221 Inventor, 235 Barter, 335 CharCreateBottomBar, 336 CharCreateTopBar, 337 Barter_PD, 341 PD_Cover4Inven, 825 Barter_Follower | 18 | 1 |
| M11 | Quit box and other yes/no boxes | centred pop-up over the window | - | 329 MainMenuBack | 4 | 1 |
| M12 | Slide show, ending and movie screens | full screen bitmaps | - | - | 0 | 8 |
| M13 | Credits and View Intro (not built) | full screen (not built) | - | 2 Black | 1 | 0 |
| M14 | Network lobby windows (out of scope) | full screen (out of scope) | - | 330 MultiPlayerBack; the server list window (its backdrop 750 is a network play art) has the buttons 751 and 752, out of work until multiplayer ([#3868](https://github.com/Simarglok/arcanum-steamwoven/issues/3868)) | 3 | 0 |

## Kit kinds

Every art that a window draws, or that the family rows below name, is assigned one kind of the TRD asset kit. Counts (all assigned arts, including those without a window row):

| Kind | Arts | What the original arts of this kind are |
| --- | ---: | --- |
| board | 4 | the four strips (top and bottom of the HUD, top and bottom of the two-strip menus); the id names the strip art of the 4:3 composition (TRD asset kit) |
| backdrop | 28 | window backgrounds (2880 x 1440) and full-screen plates (2880 x 2160), doll and cover layers of the inventory family, pop-up bases that are full panels |
| sheet | 29 | reading-window papers, book pages, the iron right panels of the character sheet, script-given pictures (maps, murals) |
| hardware | 63 | slot and socket housings, lens rings, pop-up and pane frames, option control plates, covers |
| plate | 157 | button bodies with their frames (the original's idle, pressed and hover frames; no disabled frame): the kit splits each into plate, ring, glyph and states (SWI-KIT-5) |
| glyph | 17 | map markers and the silhouettes that cover empty worn slots |
| state | 12 | lit, on and refused overlays of buttons and boxes |
| gauge | 56 | vials, bars, the clock, pips, scroll thumbs, counters |
| picture | 389 | icons and pictures on transparent backgrounds: items, spells, skills, critters, status, schematic records, hover rings |
| cursor | 12 | the cursor set |

No original art is assigned the kinds `material`, `grid`, `decor` or `cap` (the strips' end caps, of which only the soft shadow is drawn since the owner's decision of 2026-12-22, [#5347](https://github.com/Simarglok/arcanum-steamwoven/issues/5347)): those are new parts the kit makes (the material sheet of [#2456](https://github.com/Simarglok/arcanum-steamwoven/issues/2456); the schematic grid is painted into art 365 today and the inventory grids into the pack arts, so each becomes its own `grid` layer when the backdrop is redrawn; the corner and rivet decor has no original art).
Fonts are listed with kind `font` and belong to [#2462](https://github.com/Simarglok/arcanum-steamwoven/issues/2462), not to the kit.


## Reuse groups

One art drawn in two or more windows is one kit part at one master size ([SWI-KIT-3](steamwoven-interface-trd.md#asset-kit)).
Groups below are arts with the same set of windows; 146 arts are shared, in 43 groups, largest first. Single art families that a
window row cannot list (item inventory art, portraits) are one family per window and are not shared in this sense.

| Windows | Arts | Examples |
| --- | ---: | --- |
| G08, H09 | 15 | 38 s_air, 44 s_divination, 50 s_fire, 56 s_forc … |
| G02, G05, H21 | 13 | 375 RaceHumanIcon, 376 RaceElfIcon, 377 RaceHElfIcon, 378 RaceDwarfIcon … |
| G02, H21 | 12 | 435 ContainerIcon, 436 Door_Icon, 437 LevelUpIcon, 786 IconWindow … |
| G01, G02, G03, G04, G17 | 11 | 242 CVR_Boot, 243 CVR_Gauntlet, 244 CVR_Armor, 245 CVR_Medalion … |
| G06, M09 | 7 | 29 Skills_Window, 302 Combat_But, 303 Thieving_But, 304 Social_But … |
| H04, H19 | 7 | 354 DialogueWindow, 438 LevelUpIcon, 439 Poisoned_Icon, 441 BlessIcon … |
| G09, M09 | 6 | 238 ScrllSlideT, 240 ScrllSlideB, 317 ScrllUP, 318 ScrllDWN … |
| G12, G13, G14 | 5 | 138 mapmain, 143 mm_ques, 217 Nav_Cvr, 811 MapZoomBut … |
| H02, H09 | 5 | 278 SKL_Repair, 279 SKL_Conceal, 280 SKL_PickPocket, 282 SKL_Traps … |
| G03, M10 | 4 | 235 Barter, 337 Barter_PD, 345 Gamble_Box_OFF, 825 Barter_Follower |
| G05, G10, M09 | 4 | 22 char_maint, 34 char_Common_Skills, 254 align, 255 MT_Apt |
| G12, G14 | 4 | 139 navbutton, 204 MM_Cross, 206 MM_WayP, 813 MapTravelBut |
| M05, M06 | 4 | 745 SaveLoadBackground, 746 SaveLoadPCLens, 747 TextToggle, 748 SaveShotCover |
| M05, M06, M07, M08, M09, M10 | 4 | 321 NextBut, 323 BackBut, 335 CharCreateBottomBar, 336 CharCreateTopBar |
| G02, G03, G04, M10 | 3 | 338 PD_lil_butt, 339 Inven_lil_butt, 341 PD_Cover4Inven |
| G07, M09 | 3 | 30 Disciplines_Window, 306 Anatomical_But, 649 TTI_Chem |
| H18, H20, M11 | 3 | 822 DialogueBox, 823 Lil_Accept, 824 Lil_Cancel |
| G01, G02, G03, G04 | 2 | 225 Drop_ON, 343 Use_Box_ON |
| G01, G02, G03, G04, G17, M10 | 2 | 221 Inventor, 241 CVR_Helmet |
| G01, G02, G03, G04, M10 | 2 | 224 Drop_OFF, 342 Use_Box_OFF |
| G02, G03, G04 | 2 | 347 Use_Box_ILL, 348 Drop_ILL |
| G02, G04 | 2 | 234 Loot, 349 Loot_PD |
| G03, M08, M10 | 2 | 757 MPCycleLeftButton, 758 MPCycleRightButton |
| G05, G10, H09, M09 | 2 | 35 char_Tech_Skills, 36 char_Spells_Skills |
| G05, M09 | 2 | 23 char_minus, 24 char_plus |
| G07, G08, M09 | 2 | 647 SpellTech_Add, 648 SpellTech_Minus |
| M07, M08 | 2 | 283 Big_Grn_L, 284 Big_Grn_R |
| G01, G17 | 1 | 223 PDoll |
| G01, G17, H22 | 1 | 233 Lns_Papr |
| G02, G04, H22 | 1 | 232 Lns_Loot |
| G02, G05, H21, M09 | 1 | 383 MonsterIcon |
| G03, G15, G16, H22, M10 | 1 | 231 Lns_Bart |
| G05, G09, G10, M09 | 1 | 568 char_Schem_Skills |
| G05, G10, G11, G12, G13, G14, H22 | 1 | 198 PCWinCvr |
| G06, M04, M09 | 1 | 623 SkilGauge |
| G08, H09, M09 | 1 | 11 s_conveyance |
| G08, M09 | 1 | 31 char_spells |
| G12, G14, H13 | 1 | 21 spellcur |
| H04, H19, H21 | 1 | 440 HexedIcon |
| H05, M05, M06 | 1 | 32 cncl_big |
| H09, M09 | 1 | 12 s_conveyance1 |
| H15, H16 | 1 | 293 FateBut |
| M01, M03, M11 | 1 | 329 MainMenuBack |

Notes: several original numbers are one file (432, 437, 438, 444 and 445 are all `LevelUpIcon`; `done_big` is 33 and 203, `cncl_big` is 32 and 202; nine rows in all repeat a file): the manifest keys parts by file, with the numbers as aliases. The shared lens covers (198, 231, 232, 233) and the slot covers (241 to 249) are drawn over the game view or over the doll, so they stay separate layers (SWI-LAY-12).


## Backdrop families

A family is a group of windows whose backgrounds share one material and so one window-background set ([SWI-BDR-4](steamwoven-interface-trd.md#window-backgrounds-and-plates)).
Materials are read from the decoded arts (judgement, 2026-11-16); the material sheet ([#2455](https://github.com/Simarglok/arcanum-steamwoven/issues/2455),
[#2456](https://github.com/Simarglok/arcanum-steamwoven/issues/2456)) fixes the tones. The strips are the same dark wood as the window backgrounds, so one wood family underlies A, B (main page), C, D (side), E, G and the strips; the families differ in what is laid on the wood.

| Family | Name | Windows | Material | Structure | Arts |
| --- | --- | --- | --- | --- | ---: |
| BD-A | Inventory family | G01, G02, G03, G04, G17, M10 (the opening shop shows the barter window) | dark streaked wood with gold trim and black grid wells; the left and right halves are different backgrounds (the right half is the same for every mode) | two-part: left 358 units (paper doll, loot, barter), right 442 units (pack); the doll and cover layers 337, 341, 349 lie over the grid areas | 8 |
| BD-B | Character sheet | G05, G06, G07, G08, G09, G10, M09 | main page 22: dark wood with brass; right panels 29, 30, 31, 567: pitted iron plate with brass rows | the main page is the backdrop; the 235 x 325 panels are sheets laid over it at (503, 63) | 5 |
| BD-C | Logbook | G11 | dark streaked wood side (264) beside an open book on a desk (260); page art 261 over the book | two-part: side 165 units, book 635 units | 3 |
| BD-D | Reading desk and written-object pictures | G16 | desk wood (finer grain, lighter than BD-A) under book, newspaper, note, telegram and plaque sheets; side bar 494 is the BD-A wood | two-part: side bar 132 units + a 668 x 400 desk-and-sheet background; the maps and murals are script-given pictures of the same size | 16 |
| BD-E | World map frame | G12, G13, G14 | wood and brass frame with a transparent hole for the map picture | one background; the map picture is a bitmap, not an art | 1 |
| BD-F | Schematic parchment | G15 | aged parchment with a printed grid, brass buttons at the left | one 800 x 400 background; the grid is painted in | 1 |
| BD-G | Two-strip menus | M05, M06 (745), M07 (766), M08 (765) | wood with brass trim, black fields | one 800 x 400 background between strips 336 and 335 (the board) | 5 |
| BD-H | Full-screen menus | M01, M02, M03 (329, 331 painted scene), M04 (556 options wood), M13, M14 (not built) | a painted still life (lamp, skull, pocket watch) and an options plate of wood | full-screen 800 x 600; no strips | 8 |
| BOARD | Strips (the former panel board) | H01, H02, H03, H04, H05, H06, H09, H19, M05-M10 | dark wood with brass | the four strips 184, 185, 335, 336; hardware over them is [B-HARDWARE](#production-batches) | 4 |

### Two-part windows and full-screen menus

- **Two-part** (a left and a right master inside the 2880 x 1440 window zone, each with its own material and none continued outwards; the split of [SWI-BDR-5](steamwoven-interface-trd.md#window-backgrounds-and-plates)): the inventory family (left 358, right 442 units), the logbook (165 + 635), the reading window (132 + 668). The character sheet is one backdrop with a panel laid over it.
- **Full-screen menus** (800 x 600 original, a 2880 x 2160 plate, the composition with the strips hidden, [SWI-BDR-6](steamwoven-interface-trd.md#window-backgrounds-and-plates)): the main menu and new game menu (329), the single-player menu (331), options (556); credits and View Intro have only the black fill (art 2) and the movie screen is bitmaps (M12, no interface art).
- **Two-strip menus** (an 800 x 400 backdrop between the strips 336 and 335): save and load (745), the pre-made browser (766), new character (765); the character editor and opening shop reuse the strips and the character sheet or barter backdrop.
- **Windows without a backdrop of their own**: the pop-ups (fate 292, sleep 565, dialog box 822), the bottom-strip panes (frames 354, 274, 564, 291, 200, 298) and the lens rings. They sit on the world or the board; the kit draws them as hardware.


## Text baked into art

All non-font arts that a window draws (and the extra arts without a window row) were looked at in the decoded frames (2026-11-16); the first four frames of long animations only. Text that the executable draws over an art is not baked (titles, stat numbers, labels from `.mes` files, the main menu labels in `Morph30Font`, the newspaper masthead): fonts draw it ([#2462](https://github.com/Simarglok/arcanum-steamwoven/issues/2462)). The finding is `baked_text` in the TSV.

**Drawn by a window, text in the picture:**

| Art | Windows | Text in the picture | Consequence |
| --- | --- | --- | --- |
| 22 `char_maint` | G05, G10, M09 | the eight stat abbreviations (ST CN DX BE IN WP PE CH), the gauge caption `E&G`, the alignment scale digits (75 50 25 0 25 50 75) | redrawn without letters and digits; fonts draw them (SWI-LAY-15) from `stat.mes`, with the scale numbers as text; the earlier ledger row CHW1 also lists Health and Fatigue as baked: the art has heart and cross symbols there, no words |
| 138 `mapmain` | G12, G13, G14 | the compass letters N E S W | part of the redrawn frame, sunk into its badges as in the art (ARC-UI-2932; no language changes them) |
| 566, 626, 763, 764, 806 (written-object map pictures; 627, 687 and 749 are `unused`) | G16 | place names (regions, islands and towns of the world), numerals on 764 | these are the player's maps: kept as pictures with the original's names (decided 2026-12-25 in batch [BD-D](#production-batches), #5793) |
| 816 `BloodStone`, 788 `TullaMural` | G16 | in-world script, unreadable (816); rune-like decoration (788, unclear) | picture only |
| 429 `Note_Icon`, 430 `Telegram_Icon`, 462 `Schematic_Icon`, 586 `Pen_MSR` | H21 | unclear: line pattern or a tiny label at icon size | redrawn as pictures; no text to move |

**Not drawn by any window** (no kit part needed unless a window row is found): 132 `empty` ("Empty"), 133 to 136 `intcedit`, `intinven`, `intlog`, `intmap` (old interface button labels CeD, Inven, Log, Map, red text baked into the frame; with 236, 237 `Scrll_UP`, `Scrll_DWN` they are census status `unused`, out of B-BUTTONS, no plate rows: [#3307](https://github.com/Simarglok/arcanum-steamwoven/issues/3307)), 129 `tech_sk_small` and 130 `comm_sk_small` (16 x 16 emblems on a stone tile) and the skill icons 275 `SKL_PickLock`, 276 `SKL_Heal`, 277 `SKL_Combine`, 281 `SKL_SilentMove` (no window row and no reader in the export, F0, CHW27; the bottom bar draws only the skill arts 278, 279, 280, 282): census status `unused`, out of B-BUTTONS and B-ICONS-SPELL, no kit rows (owner decision 2026-12-21, [#3286](https://github.com/Simarglok/arcanum-steamwoven/issues/3286)); if a reader is ever found, the art has no kit part and takes the fallback of [SWI-RUN-3](steamwoven-interface-trd.md), and it gets a row and a kit part then; compared frame by frame with the original, both frames each ([#5252](https://github.com/Simarglok/arcanum-steamwoven/issues/5252), 2026-12-24): the HD pack's 275 (padlock), 276 (red cross), 277 (bolt with nuts) and 281 (arrow and feather) show the original's symbol, so they fall back to the pack's frame; its 129 (a toothed gear with a wrench, rivets on the tile) and 130 (a detailed key over the shield, rivets) add shapes the 16 x 16 original does not show, so they skip the pack and draw the original frame), the hardware arts 128 `skill_ro`, 131 `hotkeybk` (olive noise; the hot key slots draw art 173), 140 `wp_main`, 199 `WP_Cover`, 285 `Comb_I1_cov`, 286 `Comb_I2_cov` and 287 `Comb_Result_cov` (no call and no art table of the exe holds them, ledger [UA5](../research/ledger/ui-audio.md#unused-interface-arts-140-199-219-220-arc-ui-1811) and [R5678-1](../research/ledger/ARC-UI-5678.md)): census status `unused`, out of B-HARDWARE, no kit rows ([#5678](https://github.com/Simarglok/arcanum-steamwoven/issues/5678)), 196 `Cmps_Bse` and 197 `CompassN` (N E S W), 672 `wp_iso` (digits), `tempicon` ("TEMP"), `splash2` (the ARCANUM logo).

All other arts (the strips, the inventory family, buttons, tabs, icons, the schematic records and their title arts, every sheet except the map pictures) hold no letters or digits. Art 365 (schematic) paints pictures on its list buttons and printed lines to the component boxes, not words. The reading newspaper (487, 817) and telegram (491) arts hold rules and ornaments, not words.

## Screenshots

198 Original-look screenshots of 51 windows are in `local/steamwoven-ui/census/shots/` with the index `shots/index.tsv` (window, file, size, how captured, notes); nothing is committed. They were taken with the existing smoke captures (`./arcanum smoke pr --stages ... --env ARC_AREA_*_CAPTURE=...`, HD option off, `ARC_AREA_WINDOW_ART=legacy`), mostly 1280 x 800, bars and strips as crops (800 x 41, 800 x 159). The smoke's diagnostic text overlay and, in the stages that run without bars, a "Diagnostic view" strip are visible in some frames; the index notes it per row. Windows with no screenshot and why:

| Window | Why |
| --- | --- |
| M13 credits and View Intro | not built; credits need the slide table, View Intro plays only in the game build |
| M14 network lobby | out of scope |

[#2489](https://github.com/Simarglok/arcanum-steamwoven/issues/2489) added the capture switches for the other gaps (H10 load indicator, H13 cursor art sheet, H14 compact UI, G04 See Contents, G10 NPC sheet, M02 and M03 menus, M11 quit box) and their 10 screenshots; the switches, stages and file names are listed under *Census captures* in the [toolchain](../workflow/toolchain.md#smoke-runner-arc-dev-061). H13 is a sheet composed from the cursor art, not a framebuffer readback; H14 shows the compact life panel only (the 385 x 84 container and the message line are not built).


## Production batches

One issue per batch, created by this census ([FR-UI-007](../requirements/ui-media-lifecycle.md#fr-ui-007)); every issue is blocked by the fit tool [#2459](https://github.com/Simarglok/arcanum-steamwoven/issues/2459), the bake tool [#2460](https://github.com/Simarglok/arcanum-steamwoven/issues/2460) and the approval of the material sheet [#2456](https://github.com/Simarglok/arcanum-steamwoven/issues/2456); the strip and background batches also by the surface method [#2458](https://github.com/Simarglok/arcanum-steamwoven/issues/2458). **Reissued 2026-11-19:** the full-width issues #2472 to #2480 (closed, not planned) are replaced by #2927 to #2935 for the 4:3 composition; the batch codes and the TSV column `batch` stay, B-BOARD now means the strips (and their end caps, whose brass is retired 2026-12-22, [#5347](https://github.com/Simarglok/arcanum-steamwoven/issues/5347)), and no batch makes gap wood (TRD SWI-BDR-8). The order follows SWI-KIT-7: strips and window backgrounds first, then hardware, buttons and glyphs, sheets, the schematic and gauges, then icons, pictures and cursors. Each batch ends with the owner's look check in its thread. Arts per batch (kit kinds assigned in the TSV column `batch`):

| Batch | Issue | Covers | Arts |
| --- | --- | --- | ---: |
| B-BOARD | [#2927](https://github.com/Simarglok/arcanum-steamwoven/issues/2927) | strips (and the end caps, only their shadow drawn since 2026-12-22) | 4 |
| BD-A | [#2928](https://github.com/Simarglok/arcanum-steamwoven/issues/2928) | inventory family window background | 8 |
| BD-B | [#2929](https://github.com/Simarglok/arcanum-steamwoven/issues/2929) | character sheet window background and right panels | 5 |
| BD-C | [#2930](https://github.com/Simarglok/arcanum-steamwoven/issues/2930) | logbook window background and page frame (arts 259, 262 and 263, which nothing draws, are census status `unused`) | 3 |
| BD-D | [#2931](https://github.com/Simarglok/arcanum-steamwoven/issues/2931), [#5793](https://github.com/Simarglok/arcanum-steamwoven/issues/5793) | reading desk and written-object pictures (census status `unused`: art 500, a second number of 477, and the pictures 627, 687 and 749, which nothing opens) | 16 |
| BD-E | [#2932](https://github.com/Simarglok/arcanum-steamwoven/issues/2932) | world map frame | 1 |
| BD-F | [#2933](https://github.com/Simarglok/arcanum-steamwoven/issues/2933) | schematic parchment window background | 1 |
| BD-G | [#2934](https://github.com/Simarglok/arcanum-steamwoven/issues/2934) | two-strip menu backgrounds | 5 |
| BD-H | [#2935](https://github.com/Simarglok/arcanum-steamwoven/issues/2935) | full-screen menu plates | 8 |
| B-HARDWARE | [#2481](https://github.com/Simarglok/arcanum-steamwoven/issues/2481) | hardware: frames, slots, lens rings, pop-up panels | 56 |
| B-BUTTONS | [#2482](https://github.com/Simarglok/arcanum-steamwoven/issues/2482) | button plates, glyphs, state overlays | 170 |
| B-GAUGES | [#2483](https://github.com/Simarglok/arcanum-steamwoven/issues/2483) | gauges and readouts | 56 |
| B-ICONS-SPELL | [#2484](https://github.com/Simarglok/arcanum-steamwoven/issues/2484) | spell and skill icons | 84 |
| B-ICONS | [#2485](https://github.com/Simarglok/arcanum-steamwoven/issues/2485) | item, critter, status and other icons | 162 |
| B-SCHEMATIC | [#2486](https://github.com/Simarglok/arcanum-steamwoven/issues/2486) | schematic record pictures | 134 |
| B-CURSORS | [#2487](https://github.com/Simarglok/arcanum-steamwoven/issues/2487) | cursors | 12 |

Picture sources decided on 2026-11-24 ([#3144](https://github.com/Simarglok/arcanum-steamwoven/issues/3144), [audit](../rendering/hd-pack-picture-quality-audit.md), [TRD](steamwoven-interface-trd.md)): B-ICONS-SPELL pack as it is (#2484 closed); B-ICONS pack with fixes plus kit by rule for the indicators and the 11 frameless arts (#2485 rewritten); B-SCHEMATIC remade as a constructor ([#3152](https://github.com/Simarglok/arcanum-steamwoven/issues/3152), object style C decided on 2026-12-08, [constructor](steamwoven-interface-trd.md#schematic-record-constructor-arc-ui-3152); #2486 rewritten for it, blocked by #4229 and #4223); B-CURSORS Legacy (#2487 closed).

**Is the production finished? (ARC-UI-6869, 2026-12-31)** Two tables answer it art by art, and `python3 -B tools/steamwoven_ui/kit/production_check.py` holds them against this census and `kit.json`: [accepted](steamwoven-kit-accepted.tsv) (every art of B-HARDWARE, B-BUTTONS and B-SCHEMATIC with its part, the issues and PRs of the owner's acceptance and its place under `local/steamwoven-ui/archive/`; a folder where the accepted picture is a sheet, a file where the archive holds the master itself) and [not made](steamwoven-kit-not-made.tsv) (every part no kit picture is made for: `elsewhere`, drawn by another accepted way; `not needed`; or `gap`, with its issue). In `kit.json` such a part is `not-made`; `planned` is only a gap or a new part.

Counted on 2026-12-31: 359 of the 360 arts have an accepted part, the last one (562, the bare schematic sheet) is drawn as the kit's own parchment; of the 244 parts without a kit picture 212 are drawn elsewhere, 29 are not needed and 3 are a gap: the rings under a hovered creature (arts 467, 468, 555) stay the original's with HD on, although the pack the owner chose for their batch has them ([#6872](https://github.com/Simarglok/arcanum-steamwoven/issues/6872)). The walk over 69 windows, pages and panes with HD on (`ARC_STEAMWOVEN_VARIANTS=sources`, 2560 x 1440) passes. Once a window stands, it reads from the HD pack only arts of the second table and these, each an owner's decision: the item pictures ([#6219](https://github.com/Simarglok/arcanum-steamwoven/issues/6219)), the portraits ([#3144](https://github.com/Simarglok/arcanum-steamwoven/issues/3144)), the pictures of the land and town maps ([#2952](https://github.com/Simarglok/arcanum-steamwoven/issues/2952)), the 16:9 menu picture ([#3483](https://github.com/Simarglok/arcanum-steamwoven/issues/3483)) and the eight plain domes of the read-only skills page, cut out of art 29 ([#5500](https://github.com/Simarglok/arcanum-steamwoven/issues/5500)). NOT READ by the walk: the hover window, the load indicator, the death cover, the slides, the follower order menu, and the states that need a click or another item (their parts are wired by name in the code). Parts with no place in the game today: arts 642, 751, 752 and 842 (network play, [#3868](https://github.com/Simarglok/arcanum-steamwoven/issues/3868)), 290 (a bar mode the original never opens) and the arts without a window row.

The game window itself (the world, 800 x 400 at (0, 41)) is not a window of the kit, and the hidden-interface message line and combat bar of ARC-RES-093 table A exist only under `-fullscreen` (H14, text only). Fonts (33 bitmap font arts) are the scope of [#2462](https://github.com/Simarglok/arcanum-steamwoven/issues/2462); arts of network play (24), eight unused tab arts, the other unused arts (128 to 131, 133 to 136, 140, 199, 236, 237, 259, 262, 263, 275 to 277, 281, 285 to 287, 500, `char_skill_comm`, `char_skill_tech`) and the six arts that no window draws (218 `Slp_Main`, 219 `Tmp_Day`, 220 `Tmp_Nght`, 334 `CharGears`, 557 `CreateYourOwn`, `mineentrancepiece`; kind kept for the day one is drawn: a backdrop for 218, pictures for the rest; #3280) have no batch.

## Findings and open points

- The strips and every wood backdrop show one material, a dark streaked wood; the families differ in what is laid on it (grids, doll wells, brass, iron panels, paper). That favours one material sheet for the wood, brass, iron, paper and parchment, and one wood backdrop method for A, B, C, D, E and G ([#2457](https://github.com/Simarglok/arcanum-steamwoven/issues/2457)).
- The TRD names two-part windows of the inventory family only; the census finds two more (logbook 165 + 635 units, reading window 132 + 668 units) and the two-strip menus (save, load, pre-made, new character) whose strips 335 and 336 are not the HUD strips. TRD SWI-BDR-5 and SWI-BDR-4 point here for the list.
- The schematic window carries 134 record pictures of 295 x 225 (the largest batch by count) and the written-object pictures 9 of 668 x 400; both are script- or record-given pictures, not chrome.
- **The 47 numbered messages of `interface.mes` without a file are dead rows** (read in [ARC-RES-2490](https://github.com/Simarglok/arcanum-steamwoven/issues/2490), ledger [OF1 to OF4](../research/ledger/ui-audio.md#open-facts-of-the-steamwoven-interface-census-arc-res-2490)): no code builds any of the numbers, so they need no kit part and no row. The world map tiles and masks 149 to 164 are dead (the map draws the module's `worldmap` bitmaps and shows no interface art behind it besides frame 138); the race body set 570 to 581, the pre-made hero set 602 to 613, `PGC_DonnT` 326 and `hover-pc` 374 are dead (portraits are `portrait\` and `Players\` bitmaps, which are not interface arts); 617 is an item art, 783 to 785 dead skill category icons, 493 a source control file.
- **Scroll bars** (ledger [OF5 to OF7](../research/ledger/ui-audio.md#open-facts-of-the-steamwoven-interface-census-arc-res-2490)): one widget draws every scroll bar (inventory family, save and load, sheet auto-level schemes, multiplayer). Its chain is the arrows 317 and 318 (three frames) and the thumb 238, 787 (stretched to the bar width) and 240; **there is no track art, the window background is the track**. Loot, steal and barter use it (17 x 256 at (330, 136); barter 17 x 224 at (330, 168)). The census candidates 236, 237 and 319 are unused arts; 316 is drawn only by the main menu list thumb. The kit therefore needs the chain of five arts and no track; 236, 237 and 319 can leave the B-BUTTONS and B-GAUGES batches (left to the plan of [#2893](https://github.com/Simarglok/arcanum-steamwoven/issues/2893)).
- **Button frames** (ledger [OF9, OF10](../research/ledger/ui-audio.md#open-facts-of-the-steamwoven-interface-census-arc-res-2490)): one rule for every button: idle frame 0, **pressed frame 1, hover frame 2**, a frame past the art's count wraps to 0; **there is no disabled frame** (a window hides a button instead). Two-frame arts (137, 139, 747, the lit arts) have no hover look, 561 is always frame 0, the fourth frame of 23 and 24 is never drawn. The lit arts 558 to 561 and 195 are the Character, Logbook, Map and Inventory faces of the top strip: a lit art replaces the button's idle art, with no blink.
- **Schematic slot overlays 830 and 831** (ledger [OF8](../research/ledger/ui-audio.md#open-facts-of-the-steamwoven-interface-census-arc-res-2490)): 99 x 67 window pixels, drawn 1:1 over the two component slots at (579, 181) and (579, 277) of the schematic window, 831 when the hero carries an acceptable component and 830 when not.
- **Load indicator 601** (ledger [OF11](../research/ledger/ui-audio.md#open-facts-of-the-steamwoven-interface-census-arc-res-2490)): the combat UI computes its place (x = window x + width - 42, y = window y + 54 for the combat interface window, so (758, 95) when that window is the usual game window (0, 41, 800 x 400)) but never draws it (nothing in the combat UI presents it, CH6); the module that draws it is the load indicator module, not the combat UI: [OF15](../research/ledger/ui-audio.md#open-facts-of-the-steamwoven-interface-census-arc-res-2490) (#2977) reads that it is drawn at the window top right while a sector loads, so census row H10 is a real play-view overlay, not only the capture of #2489.
- Still open, none changes a family or a kind: the follower portrait is a `portrait\` bitmap, not an interface art (ledger CH9, OF3); the weapon-pane slot icons by spell are read ([#2941](https://github.com/Simarglok/arcanum-steamwoven/issues/2941), ledger [BM6](../research/ledger/ui-audio.md#bottom-strip-bar-modes-3-to-10-arc-ui-2303)): the icon rule 0x4B1570 takes the spell table's art for spells 0..79 (picture family, the same arts as the spell pane) and art 35 or 36 (row of arts 35, 36 above, H09) for any other spell by its record's technological flag; no new art and no row changes; which main menu windows draw the thumb strip 316; the constants of the scroll thumb length.
- Source conflicts to correct when touched: art 293 has 2 frames in the file, the ledger says 3; the to-hit icon widths of ledger row OH19 do not match the file order; CHW1 lists Health and Fatigue as baked into art 22 (see above).

