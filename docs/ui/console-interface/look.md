# The look of the gamepad interface and its kit of parts

ARC-GPAD-6629, [#6629](https://github.com/Simarglok/arcanum-steamwoven/issues/6629), epic [#6417](https://github.com/Simarglok/arcanum-steamwoven/issues/6417).
Today every screen of the gamepad is drawn plainly: light lines and texts on dark plates. This page says which parts give it a look of its own, how those
parts work in the game, and which two themes the owner chose.

**Scope:** the design, and the kit as it is in the game since [#7027](https://github.com/Simarglok/arcanum-steamwoven/issues/7027): the play screen, its values, its slots and the strip of the experience are drawn with it ([#7028](https://github.com/Simarglok/arcanum-steamwoven/issues/7028)), since [#7030](https://github.com/Simarglok/arcanum-steamwoven/issues/7030) the turn of a round and the menu of a target, since [#7031](https://github.com/Simarglok/arcanum-steamwoven/issues/7031) the logbook and the reading of books, and the prompts over the game menu and the options, so that the line Theme shows its effect at once.
**Not ready:** every other layer is drawn plainly until [its issue](#the-issues) names it in the style.
The launcher takes the same themes and the same kit, on [a page of its own](launcher-look.md) (owner, 2027-01-01), and is drawn with them since ARC-UI-6420. The main menu keeps its look.

## The choice

Three looks were shown on the same screens: brass and dark wood, thin brass on dark glass, engraved paper. Owner decision 2027-01-01:

- **Two themes stay, with a switch in the options.** *Brass and dark wood* is the main one, for the day and by default. *Thin brass on dark glass* is the dark one, for play at night.
- **Auto** follows the dark mode of the device.
- Engraved paper is not wanted.
- The experience strip has ten lamps, each lit or dark, and under them a thin line; when it is full the next lamp lights (the second word of the owner that day; before it the next lamp was to fill from the left).
- The lamps of the points of the turn have the colours of the original's in both themes: green is left after the plan, orange is what the plan takes, red is missing for it, a dark one is spent or was never there; nothing strikes one through. They are round glass on a brass rod, twenty in groups of five as in the original, in the panel of the turn to the right of health and fatigue (owner, later on the same day).
- The talk stays near the original: no frames, the speaker's name over the line, the answers on one half-transparent band.
- A thin upright line parts the tabs, in both rows.

## What stays apart

| What | Where it lies | Who changes it |
| --- | --- | --- |
| **Places:** what stands where and how large it is | The pages in `src/Arcanum.Presentation/Pad` (`PadHud`, `PadPageFrame`, `PadBagPage` and the others), in units of 1920 × 1080. They name no picture and no colour of a theme | Whoever moves something |
| **Manifest:** which parts there are, their sizes, how they stretch | `parts.json`, one for all themes | Whoever needs a new kind of part |
| **Style:** which parts each kind, role and state has | `style/`, one for all themes, a file for each group of screens | Whoever changes what a state looks like |
| **Theme:** the pictures of the parts and the colours of texts and values | A folder for each theme | Whoever draws a theme |

So a panel is moved or widened by its numbers alone, in every theme at once ([proof](#proof-of-the-principle)). A third theme, also one of a player's own, needs only its pictures and colours.

## Parts for every element

`PadElementKind` names what a layer can hold, `PadPicture` turns it into marks and `PadCanvas` draws them. Elements that are drawn alike but mean different
things get a **role**, which the layer names and the style knows: `heading`, `speech ground`, `speaker`, `speech`, `band`, `answer`, `strip`, `divider`.

| Element | Where | States | Parts | Usual size in units |
| --- | --- | --- | --- | --- |
| Page (the ground of a whole screen) | every page with `Covers` | one | `page` | 1920 × 1080 and more |
| `Panel` | description, menu of the target, questions | usual | `panel` on `ground` | from 240 each way |
| `Panel`, a side under 240 (`panel_from`) | bars of the HUD, slots, the panel of the turn | usual, off | `plate`; off and empty `hollow` | 276 × 100, 384 × 48 |
| `Label` alone over the world | fate, time, gold | usual, off, marked | `plate`; off `hollow`, marked also `held` | 100 to 420 × 40 to 48 |
| `Label` in a panel or on a page | texts | usual, second, off | none | by the text |
| `Label` with role `heading` | character sheet | usual | none: heavy, accent ink | 36 high |
| `Entry` | lists, menus, tabs | usual, focus, held (focus of a layer below), marked, off, off in focus | `row`, `focus`, `held`, `grey`, `focus.off`; alone over the world `plate` instead of `row` and `hollow` instead of `grey` | 270 to 1400 × 48 to 60 |
| `divider` | between two tabs, in both rows | one | `divider` | 9 × 32, the line about 1 wide |
| `Entry` filling while a button is held | sort, sell | `Part` 0 to 1 | `held` as wide as the part | as the entry |
| `Reading` | books, descriptions | usual | none | by the text |
| `Title` | panels | usual | none: 34 high, heavy, title ink | 44 high |
| `Thing` | bag, body, trade, slots | usual, focus, marked, off, in hand over cells that are taken (off and in focus) | `thing`, `focus.thing`, `held`, `hollow`, `focus.taken`; the count on `thing` | 59 to 536 × 59 to 168 |
| `Grid` | bag, trade | usual | `cell`, around all `edge` | 61 × 61 each |
| `Scroll` | lists, books | one | `scroll`, `thumb` | 8 × 200 to 730 |
| `Gauge`, lying | health, fatigue, companions | `Part` 0 to 1, colour of the value | `trough`, `fill.off` (a dark shade of the colour), `fill` | 360 × 7 |
| `Gauge` with the role `lamp` | points of the turn | left, will be spent, missing, spent | `lamp`, `lamp.cost`, `lamp.short`, `lamp.off`; under all of them the rod `lamp.rod` with the crosses between the groups, and `lamp.light`, `lamp.short.light` | 18 × 18, they touch; 9 more after each five |
| `Gauge` with the role `lamp`, style 38b | as many as the hero has points | as above | the same parts with `lamp.large` in front, a rod of `lamp.large.start`, `.joint`, `.cross`, `.end` and `.rod` | 30 × 30 and less where there are many |
| `Face` | the order of the turns | one | the picture in a thin frame of `brass`; no part | 33 to 69, square |
| `Block` | the order of the turns, points 39 | one | a box in one colour; no part | any |
| `Gauge` of the experience (role `strip.lamp`) | ten that stand by themselves, 33 apart; in the launcher in a holder (role `strip`) | lit, dark | `long`, `long.off`, `holder` | 143 × 12 |
| `Gauge` under the lamps (role `strip.line`) | from the first lamp to the last | `Part` 0 to 1, from the left | `line`, `line.off` | 1728 × 6 |
| Sign of a button | prompts, tabs, slots | usual, off | `sign`, `sign.off`; the D-pad `sign.pad.up`, `.right`, `.down`, `.left` (the arm that is meant is light, the others are dark with a thin edge), `sign.pad` (all arms are light), each with `.off`; View and Menu as drawn lines | 40 to 56 × 40 |
| Prompt | lower edge | usual, its button held (0 to 1, from the left) | `prompt`, `prompt.held`, and a sign | 110 to 340 × 48 |
| Notice | beside the prompts, 1 or 2 lines, with larger text to 4 | one | `plate` | to 800 × 48 to 80; at 125 % to 1000 × 168, at 150 % to 1200 × 192 |
| `speech ground` | talk | usual | `speech` | as wide as the longest row of the line and 120 more, to 920 × 215 for three rows |
| `band`, `answer` | talk | usual, asked already (role `answer.asked`, an ink alone), focus, off, off in focus; a second text of 22 (`PadElement.DetailSize`) has the ink `answer.detail` | `band`, `answer.focus`, `answer.off`, `answer.focus.off` | whole width; 1360 × 52 and higher |
| `Ring`, `Ground`, `Reach`, `Line`, `Spot`, `Cursor` | target, way and reach of a turn, maps | as today | none: drawn by code in the `ground` and `ring` colours of the theme | by the world |
| `Land` | maps | one | none: the game's own map | by the page |

The plate of the talk's line loses its tail, because the line has no plate any more. `PadElement.Tail` stays for the hero's mark on a map, which code draws.

**No state is told by colour alone**, as today:

| State | What tells it beside the colour |
| --- | --- |
| Focus | A frame of its own with a dark gap, heavy text |
| Off | A row: its frame at half the strength, the ground a step darker, the name grey, the reason in words; its picture half as strong and with little colour. A plate, a slot or a thing: a hollow, almost black with a shade at the top and the left; the sign of its button is dull |
| Off and in focus | The same whole frame of the focus; the plate inside is dull and dark (wood: old brass without shine, glass: grey blue), its text light |
| Empty place or slot | A hollow with a whole thin edge |
| Closed place | The same hollow with a small lock |
| A thing in hand that does not fit | The frame is red, the ground dark |
| Chosen tab, marked row | A frame, heavy text |
| Answer in focus | A thin whole mark at the left, heavy text |
| Answer that is off | The mark is dull, the words grey; in focus the mark is lit, the light beside it weak, the words grey |
| Point of the turn | Left: it burns and throws light around it. Will be spent: glass that fills its socket, without light around it. Missing: red, with light around it. Spent or never there: small dark glass in a broad ring of brass |

### How they stretch, and their sizes

| Parts | Stretch | Size in units | 1280 × 800 | 1920 × 1080 | 3840 × 2160 |
| --- | --- | --- | --- | --- | --- |
| `page`, `ground` | tile | 1920 × 675, 960 × 576 | 1280 × 450, 640 × 384 | 1920 × 675, 960 × 576 | 3840 × 1350, 1920 × 1152 |
| `cell` | `fit`: once for each cell | 60 × 60 | 40 × 40 | 60 × 60 | 120 × 120 |
| `fill` | tile | 48 × 6 | 32 × 4 | 48 × 6 | 96 × 12 |
| `panel` | nine pieces, corner 48 | 264 × 264 | corner 32 | corner 48 | corner 96 |
| `focus`, `focus.thing`, `focus.off`, `focus.taken` | nine pieces, corner 18 | 198 × 198 | 12 | 18 | 36 |
| `plate`, `held`, `hollow` | nine pieces, corner 12 | 132 × 132, 174 × 174, 120 × 120 | 8 | 12 | 24 |
| `row`, `grey` | nine pieces, corner 9 | 162 × 162 | 6 | 9 | 18 |
| `thing`, `edge` | nine pieces, corner 6 and 12 | 60 × 60, 72 × 72 | 4, 8 | 6, 12 | 12, 24 |
| `scroll`, `thumb` | nine pieces, corner 3 | 18 × 18 | 2 | 3 | 6 |
| `divider` | three pieces one over the other, ends 9 above and below; its width stays the same to the pixel | 9 × 24 | 6 wide | 9 wide | 18 wide |
| `speech` | nine pieces, corner 48 | 144 × 144 | 32 | 48 | 96 |
| `band` | nine pieces, upper edge 72, lower 36 | 288 × 252 | 48, 24 | 72, 36 | 144, 72 |
| `prompt`, `prompt.held`, `sign`, `sign.off` | three pieces, ends 24 and 21 | 48 and 42 high | 32, 28 | 48, 42 | 96, 84 |
| `holder`, `long`, `long.off`, `line`, `line.off`, `trough` | three pieces, ends 18, 12, 12, 6, 6, 6 | 30, 12, 12, 6, 6, 9 high | 20, 8, 8, 4, 4, 6 | as the units | twice the units |
| `lamp.rod` | three pieces, ends 15, the middle is one group of five lamps with its cross, 99 | 18 high | 12 | 18 | 36 |
| `answer.focus`, `answer.off`, `answer.focus.off` | nine pieces, left 12, right 240, above and below 12 | 300 × 48 | 8, 160 | 12, 240 | 24, 480 |
| `lamp`, `lamp.off`, `lamp.cost`, `lamp.short`, `lamp.light`, `lamp.short.light`, the 10 of `sign.pad` | fixed | 18 × 18, the sign 40 × 40 | 12 × 12, 27 × 27 | as the units | twice the units |

- **Size in units** is that of the whole file, its shadow included; for three-piece and fixed parts that of the part without it. `parts.json` has the exact numbers.
- **A nine-piece part** keeps its corners. Its edges and its middle are repeated a whole number of times and drawn out or in by less than half a piece, so no seam shows
  (`AxisStretch.TileFit` in Godot). Nothing is pulled long. A piece lower than its middle takes only a part of it, so a part that lies in rows has no slow clouds.
- **Tiles** lie like bricks: each row of them is moved along by 3/8 of their width (`PadPartPieces.Shift`, `surface.SHIFT`), so what stands in one does not stand under itself. Boards part at the edge of a tile anyway; the waves of the glass are drawn so that they go on over it.
  A page is as wide as a screen of 16:9, so nothing stands twice side by side there or at 16:10; on a wider one the second tile begins after 1920 units.
- **A cell** of the bag is 61 units and its part 60, so a cell is drawn by itself and brought to the size of its place (at most a unit more). Laid side by side they would leave the things. A grid that is scrolled
  (`WholeGrid`) keeps the places of its cells, and only what lies in the box shows.
- **Masters** have 2 pixels a unit, the size of 3840 × 2160. Lengths are multiples of 3, so they are whole at all three sizes; only the D-pad's sign is not.
- **Shadow and frame** may lie outside the element. `out` in `parts.json` says how far, so the numbers of the layout stay those of the element.

## The kit in the game

### Files

```text
assets/pad-kit/
  README.md            where the pictures come from, licence
  parts.json           part -> stretch, cut, out, size
  style/base.json      kind, role and state -> parts, for what many screens share
  style/hud.json ...   the same for one group of screens, and the layers the group dresses
  themes/wood/         theme.json (inks, colours) and one PNG for each part
  themes/glass/        the same names
```

`parts.json` is the **manifest**: a part that is not in it does not exist. One row:

```json
"panel": { "stretch": "nine", "cut": 48, "out": 12, "size": [264, 264] }
```

The files of `style/` give a kind and state its parts from the lowest to the uppermost. A state without an entry takes the one of its kind.

```json
"row.focus": ["focus"],
"plate.marked": ["plate", { "part": "held" }]
```

Each group of screens has a file of its own, so groups are built beside each other and never in one file: `hud`, `round`, `pages`, `talk`, `things`, `sheets`, `hours` for rest and fate, and `rest` once the last screens come. It names the
**layers** it dresses and the kinds it alone uses; a kind stands in one file only. A layer no group names is drawn plainly, as today. So a screen gets its look whole and at once, by the
line in the style that names it.

All the kinds of the design already stand in the files and `PadPicture` draws every one of them. So a group's issue adds its layers to `layers`, sets the places and roles on its pages, and changes no code of the kit.

The names in the style:

| In the style | Means |
| --- | --- |
| `plate`, `row`, `tab`, `thing`, `panel`, `sign` | The element: alone over the world, `Entry`, `Entry` in a strip of tabs, `Thing`, `Panel`, button sign. A role has its own name; a `Panel` with the role `plate` is a plate at every size, for texts that begin where a panel has its corners |
| `number` | A line with a value, in the ink of the words for both; the theme names no ink of its own for it |
| `value` | The words of health, fatigue and the turn: weight 600, in the ink of the words |
| `.focus`, `.held`, `.marked`, `.grey` | The state. `.focus.grey` is off and in focus |
| `row.free` | An `Entry` that stands over the world without a panel |
| `panel.slot` | A `Panel` with a side under `panel_from`, or a slot |
| `inset` | How far the part is laid inside the element |

`theme.json` names the ink of each kind of text (`ink`) and says what becomes of a colour that a page chose itself, such as the blue of an open quest (`colours`).
`hair` lays the thin line of a part by geometry, in whole pixels (`PadHairlines`), because a picture brought to another size shows its line now over two pixels and now over three: `line` is its width in units, `own` how much of the picture's edge it takes the place of, `colour` with its strength,
`under` what lies below it, `sides` which sides have it, `fade` the length over which an upright line runs out, `beside` the dark line next to it. So a hairline is equally wide on every side at every window size. The launcher draws the parts itself and still takes its lines from the pictures.
`cut` is the light lower edge of letters that are cut into metal; a theme without it has none.

**The rule for themes:** every theme has every part of the manifest at the manifest's size and names every ink. `parts.py` already refuses to write a kit
that breaks it, and `measure.py` refuses a theme with other inks; in the game a test holds it.

**The font** is Alegreya ([`assets/fonts`](../../../assets/fonts)) as today: weight 500, heavy 750, with upright numerals that stand under each other. Sizes belong to the
places, because they decide how much fits ([rules](rules.md)).

### Code

1. **`PadKit`** in `Arcanum.Presentation/Pad`, without Godot, a game or a page: reads the JSON files and answers "parts and ink for this layer, kind, role and state in this theme", or nothing for a layer that no group names.
2. **`PadPicture`** asks it through `PadDress` and gives the mark `Part` (part, box, tint, what of it shows) in place of `Fill` and `Frame`. Texts and signs keep their place. An element says its role in `PadElement.Role`.
3. **`PadCanvas`** draws the mark with `PadKitPictures`, which both canvases share; `PadPartPieces` says which piece goes where. When the window changes its size or the theme changes, the masters are brought to that size once (`PadPartSize`), in linear light and with
   premultiplied transparency, and kept as textures. Then every pixel of a part is a pixel of the screen and its edge is crisp. Only the theme in use is loaded. It happens on a worker: the first parts are waited for, and while those of another size are made the old ones are drawn larger or smaller.
4. **The theme** is chosen in one place, `PadKitFiles.Theme`, for the game and for the launcher; `PadKitFiles.Mode` follows the line Theme once a frame. `ARC_PAD_THEME=glass` shows the other one and `ARC_PAD_KIT=FOLDER` another kit, for pictures and for work on the parts.
5. **A package** carries the kit as `pad-kit/`, every file with `.bin` behind its name so that Godot does not import it (`tools/local_dev/pad_kit.py`).
6. **The dividers** are made by `PadPageFrame.Dividers`, where the tabs get their boxes, and again by `PadGrowth` when larger text shares the width anew: for each pair of neighbours one, in the middle of the gap, 12 shorter above and below than the tab,
   and none where one of the two is chosen. None stands beside LB, RB, LT and RT. So they move with the tabs at every text size and in a row of any length.

- **A part is missing** (no row, no file, a broken file, in the theme in use): `PadPicture` gives the marks it gives today for that element, and the log names the part once. So the game can always be played, and
  the kit can be built group by group: what has no part yet looks plain.
- **Both HD settings, all rule modes:** the kit has no other version for them and asks for neither.
- **Text at 125 and 150 %, television margin:** the places grow, the parts follow. Nothing in the kit knows the setting.
- **Checks:** every part of the style is in the manifest; no kind stands in two files of the style; every theme has every part at its size and every ink; cuts fit the size; every kind and state of `PadElementKind` is answered; the [contrast](#contrast) holds.

### The signs of every pad

The plate of a sign is the same for all makes; what stands on it is a letter of the interface's font or a plain shape drawn by code in the ink `sign`. No maker's logo and no drawing of a maker is used.

| | Face, from below clockwise by place | Shoulders and triggers | Sticks | The two small buttons |
| --- | --- | --- | --- | --- |
| Xbox | A, X, Y, B | LB RB, LT RT | L3 R3 | Two sheets (View), three lines (Menu) |
| PlayStation | Cross, square, triangle, circle, as shapes | L1 R1, L2 R2 | L3 R3 | Three rays over a line (Create), three lines (Options) |
| Steam Deck | A, X, Y, B | L1 R1, L2 R2 | L3 R3 | Two sheets, three lines |
| Nintendo | B, Y, X, A | L R, ZL ZR | L3 R3 | Minus, plus |

The family follows the pad in hand, also when a second one is taken, and the line Prompt style wins over it ([controller schemes](../../input/controller-schemes.md)). A label that `PadSigns` does not know is written as its word.

### The setting and Auto

The page Gamepad of the options has the line **Theme** (`pad theme` in `arcanum.cfg`: `wood`, `glass`, `auto`; [#7029](https://github.com/Simarglok/arcanum-steamwoven/issues/7029)): *Brass and Wood* (the default), *Dark Glass*, *Auto*. It works at once, over any open page.

*Auto* takes the dark theme while the device is in dark mode and the main theme otherwise. What Godot 4.7.2 gives for it, in `DisplayServer`:

| | `is_dark_mode_supported` | `is_dark_mode` | `set_system_theme_change_callback` |
| --- | --- | --- | --- |
| Windows | Yes when four functions of `uxtheme.dll` are found that Microsoft does not document | Asks the system each time | Called for every `WM_SETTINGCHANGE` and `WM_SYSCOLORCHANGE`, so also for changes that have nothing to do with it |
| macOS | Yes from 10.14 | Reads `AppleInterfaceStyle` each time | Called for a change of the appearance and of the accent colours |
| Linux | By the desktop portal | By the desktop portal | By the desktop portal |

- **Verified:** read in the sources of 4.7.2 (`display_server_windows.cpp`, `display_server_macos_base.mm`, `godot_application_delegate.mm`, `freedesktop_portal_desktop.cpp`).
  On the Mac a small project of 4.7.2 was run twice: `supported=true dark=false` as the machine stood, and `dark=true` when it was started with `-AppleInterfaceStyle Dark`.
- **A pitfall found there:** when the game quits while the callback is still set to a script's function, Godot crashes (signal 11, twice of two). With `set_system_theme_change_callback(Callable())` before the quit it ended cleanly (once of one). So the game takes its callback back before it quits.
- **Not verified:** a run on Windows and a change of the mode while the game runs. Both belong to the owner's check on the handheld ([#6628](https://github.com/Simarglok/arcanum-steamwoven/issues/6628)).
- **So Auto is built like this:** the callback only notes that something changed. In the next frame the game asks `is_dark_mode` and changes the theme when the answer differs. It asks again when the window gets the focus,
  so a missed call heals itself. `PadThemeMode` holds this rule without Godot, `SystemTheme` is the system behind it, and `ViewerEngineTeardown` takes the callback back before the quit.
- **A change of the theme** waits for the parts of the other one, so the next frame is whole: parts and inks change together.
- **Where the system tells nothing** (`is_dark_mode_supported` is false), Auto is the main theme, and the notice at the top of the window says so. The line itself names the theme that Auto gives now, on every device: "Auto (Wood)" or "Auto (Glass)".
- Auto follows the device alone, not the hour of the game or of the clock.

### What comes from the mouse kit, and what does not

The mouse kit is `tools/steamwoven_ui` with its [rules](../steamwoven-interface-trd.md).

| Of the mouse kit | Here | Why |
| --- | --- | --- |
| A manifest with a check (SWI-KIT-1, `kit_check.py`) | Taken | A missing or wrong part is found before the game runs |
| One light from the upper left, one brass (SWI-KIT-8, -9) | Taken as rules; the brass is written anew | The owner's rule holds for both. The mouse kit's brass takes its tone from the original's art, which must not lie in the repository |
| Resampling in linear light, premultiplied (SWI-RUN-1) | Taken | No dark seams and no halos |
| Fall back where a part is missing (SWI-RUN-3) | Taken, to our plain drawing | The original has nothing to fall back to here |
| Gauges as housing and light in layers (SWI-KIT-6) | Taken | A value is drawn, not chosen from frames |
| Bake into four step sets, the HD pack, its installer | Not taken | These few parts (3.6 MB for wood, 5.9 MB for glass) are brought to size when the window opens. A pack would make the look depend on HD |
| Masters of 3.6 pixels a unit for 800 × 600 | Not taken | Places here are units of 1920 × 1080; 2 pixels are 4K |
| Parts for one window (backgrounds, strips, plates with a label) | Not taken | They are why a mouse window cannot be rearranged without a new picture |
| Measures and likeness of the original | Not taken | This look is our own |
| Pictures made by Codex | Not needed | Every part is made by code |

## The two themes

Thirty-five parts each, on the same places. All seven screens (calm play, a round with the target's menu, inventory, character sheet, logbook, talk, slots) were put together in both.

| Theme | What it is | How the focus looks |
| --- | --- | --- |
| **Brass and dark wood** | A well-made instrument case: walnut boards, brass mouldings with screwed corners, engraved plates, filament lamps. Nearest to the world of the game and to its mouse interface | A bright brass plate with dark engraved letters, in a frame of its own |
| **Thin brass on dark glass** | Old drawn glass with low waves, thin brass wire, small volutes in the corners. Everything that shines is turned low | Blue glass with a gas light turned low behind it and light letters, in a brighter blue frame. Under a thing the glass stays dark and only its rim glows, so a dark dagger is not lost |

**Gold and blue are accents, not the theme** (owner, 2027-01-01). Wood has gold (`#f2d28a`, bright `#ffe9b3`), dark glass has blue (`#8ecbf0`, bright `#d9eefa`, letters on the buttons `#a9d8f5`), and both only for the focus with its frame, what is chosen,
the signs of the buttons, the one who acts, and the rings and the plan on the ground; the frame round the line in focus in the options and in the window of a new character follows the theme too. In both themes alike words, numbers, names and headings are cream (`#f8ebcf`), second texts grey (`#beb8a7`), frames brass, health red (`#fe1a1a`) and fatigue blue (`#211dfe`).
The lamps have the colours of the game in both themes. The roles come from round 5 of the fight's prototype ([#7030](https://github.com/Simarglok/arcanum-steamwoven/issues/7030)).

**In both:** light from the upper left. The line of a talk lies over the heads on a soft dark ground, with the name of the speaker in the accent colour (#7032); the answers lie on one
half-transparent band, and the chosen one has the accent colour and a thin mark at the left. What is off has dull signs and weak frames.

**Colours with a meaning are the same in both themes** (owner, 2027-01-01): health is red, fatigue blue; the lamps of the experience burn red with a light core and the line under them is orange with a light middle, as in the original's strip (arts 772 to 782).
The lamps and the line move as the strip of the bar does in HD (`PadStripLight`).

### Contrast

Measured by `measure.py` on the finished parts, over a white and over a black world: the value that 99 of 100 pixels of the ground reach in the worse case.
The demands are those of the [rules](rules.md#contrast): 4.5, for talk and books 7, for what is off 3.

| Text | Asked | Wood | Glass |
| --- | ---: | ---: | ---: |
| Text on the page | 4.5 | 10.8 | 15.1 |
| Second text on the page | 4.5 | 6.4 | 9.0 |
| Heading on the page | 4.5 | 10.8 | 15.1 |
| Title in a panel | 4.5 | 13.7 | 14.6 |
| Book text in a panel | 7 | 13.7 | 14.6 |
| Second text in a panel | 4.5 | 8.2 | 8.7 |
| Row | 4.5 | 13.4 | 13.5 |
| Second text in a row | 4.5 | 8.0 | 8.1 |
| Row that is off | 3 | 5.1 | 4.9 |
| Row in focus | 4.5 | 6.8 | 6.9 |
| Off and in focus | 3 | 3.5 | 5.4 |
| Chosen tab | 4.5 | 7.6 | 8.8 |
| Blue quest | 7 | 9.8 | 8.0 |
| Green quest | 4.5 | 9.4 | 7.2 |
| Red quest | 4.5 | 8.4 | 6.1 |
| HUD plate | 4.5 | 13.6 | 10.8 |
| Second text on a plate | 4.5 | 8.1 | 6.5 |
| Plate that is off | 3 | 5.6 | 3.5 |
| Menu over the world | 4.5 | 15.2 | 9.6 |
| Menu row that is off | 3 | 6.0 | 3.5 |
| Prompt | 4.5 | 13.6 | 10.5 |
| Sign of a button | 4.5 | 5.3 | 11.8 |
| Sign that is off | 3 | 5.6 | 6.3 |
| Line of a talk | 7 | 9.6 | 10.9 |
| Name of the speaker | 4.5 | 8.4 | 8.0 |
| Answer | 7 | 10.4 | 12.9 |
| Answer that was asked | 4.5 | 6.2 | 7.7 |
| What an answer leads to | 4.5 | 4.8 | 6.0 |
| Answer that is off | 3 | 4.2 | 4.2 |
| Off and in focus, answer | 3 | 5.3 | 4.9 |
| Count of a thing that does not fit | 3 | 5.0 | 4.1 |
| Name over a thing | 4.5 | 7.5 | 7.6 |
| Count on a thing | 4.5 | 12.4 | 12.6 |
| Chosen answer | 7 | 7.9 | 10.0 |

The smallest text is 22 units high, which is 14.7 pixels at 1280 × 800. Rows have 24, the talk 26, the pages of books 28, titles 34. Texts, signs and prompts stay inside the safe area of a television.
The experience strip holds no text and ends 34 from the lower edge; the television margin of the game is 54 (`PadLook.Edge`), so there it has to move up ([#7018](https://github.com/Simarglok/arcanum-steamwoven/issues/7018)).

### Brightness

What makes the second theme one for a dark room. Relative luminance in hundredths of white, measured by `measure.py` on the parts; the whole screens were read from the composites at 1920 × 1080.

| Part | Wood | Glass |
| --- | ---: | ---: |
| Ground of a page | 1.4 | 0.7 |
| Ground of a panel | 0.7 | 0.9 |
| Plate in focus | 42.3 | 5.9 |
| Frame of the focus | 44.4 | 30.9 |
| Chosen tab | 3.4 | 1.4 |
| Lit lamp of the experience | 22.9 | 26.6 |
| Lit lamp of a point, alike in both by the owner's choice | 45.4 | 46.4 |
| Sign of a button | 35.2 | 2.0 |
| Mark of the chosen answer | 25.9 | 32.9 |
| Text, its ink | 83.9 | 83.9 |
| Title, its ink | 83.9 | 83.9 |
| Heading, its ink | 83.9 | 83.9 |
| Text in focus, its ink | 0.6 | 82.8 |

| Whole screen | Wood, mean | Wood, pixels over 40 | Glass, mean | Glass, pixels over 40 |
| --- | ---: | ---: | ---: | ---: |
| Calm play | 6.0 | 2.6 % | 5.6 | 1.8 % |
| Round with the menu | 3.4 | 1.5 % | 2.4 | 0.3 % |
| Slots | 4.7 | 1.3 % | 4.3 | 0.5 % |
| Talk | 4.0 | 1.9 % | 3.6 | 1.6 % |
| Inventory | 3.1 | 1.9 % | 2.0 | 1.2 % |
| Character sheet | 4.0 | 3.4 % | 2.7 | 2.1 % |
| Logbook | 4.1 | 4.1 % | 2.6 | 2.1 % |

The whole screens were read before the accents changed. Screens with the world behind them change less, because the world is not part of a theme. The largest bright area, the plate in focus, went from 42 to 6.

### Proof of the principle

In the theme of wood the target's menu was moved by 780 units and widened from 594 to 774, the plate "Your turn" was widened from 230 to 420, and the columns of the character sheet were set
20 apart so that the frame of the focus no longer cuts the next heading. Only numbers of the layout changed; the manifest, the style, the theme and the pictures are the same files.
The composite is `ARC-GPAD-6629-proof-places.png` in the image archive.

### Found while laying out

These are places, not pictures, and belong to the issues that build the screens:

- The focus frame reaches 8 units over its row. Columns stand 20 apart, a second heading has 16 of air over it, rows in a panel stand 24 from its edge, the last one 36 because of the corners, and a scroll bar 12 from its rows.
- The plates of health and fatigue are 48 high, so the texts keep at least 3 from the frame and from the bed of the bar, and the bed 3 from the frame below. With 44, as laid out first, the bed ran into the frame at 1280 × 800.
- The strip is 30 high. Over the world the prompts, the values and the slots stand 14 higher than on the pages (`PadLook.Raise`), so that the strip has the same 6 under them that lie between the plates.
- No frame of a line, a place or a slot is dashed (the owner, 2027-01-02): the pieces of a part are drawn out with the plate, so dashes came out of a different length across and down. Only the marks of the fight on the ground have broken lines; code draws those, always of one length, and they mean "too far".
- The words of health, fatigue and the turn have weight 600, as in round 7 of the prototype, between the usual 500 and the heavy 750 (role `value`): they are read at a glance on a small screen.
- The fills of the bars have neither ribs nor a white line: at one pixel a unit the first were a comb, and the second was read before the colour.
- In the inventory the body is drawn together by 8 units, so the lines under it have 18 above and below.
- In the talk the line stands over the higher of the two heads, not over the speaker's alone, or it covers the other one. Built with [#7032](https://github.com/Simarglok/arcanum-steamwoven/issues/7032) ([the talk](../../input/controller-schemes.md#the-talk-arc-gpad-6597)):
  rows of answers are 52 high, 4 apart, so the world is lifted less than before.

## Making the parts

The scripts are in [`tools/pad_kit`](../../../tools/pad_kit), what they make and the style in [`assets/pad-kit`](../../../assets/pad-kit/README.md). They need Python with Pillow, NumPy and SciPy:

| File | What it does |
| --- | --- |
| [`surface.py`](../../../tools/pad_kit/surface.py) | Wood, brass, glass, light and shadow |
| [`parts.py`](../../../tools/pad_kit/parts.py) | `python parts.py` draws the parts of both themes anew; its table `PARTS` is the manifest |
| [`paper.py`](../../../tools/pad_kit/paper.py) | The pieces of paper and of a journal, from four grey surfaces in [`sources/`](../../../tools/pad_kit/sources/README.md) |
| [`style/`](../../../assets/pad-kit/style), [`themes/`](../../../assets/pad-kit/themes) | The style, and the inks and colours of each theme |
| [`compose.py`](../../../tools/pad_kit/compose.py) | `python compose.py LAYOUT.json THEME OUT.png` puts a screen together |
| [`measure.py`](../../../tools/pad_kit/measure.py) | `python measure.py` measures the tables above and fails when a contrast is too low |
| [`example.json`](../../../tools/pad_kit/example.json) | The logbook as a layout, with sample texts |

```sh
cd tools/pad_kit
python parts.py && python compose.py example.json glass /tmp/logbook.png
```

**Source and licence of the art.** Every part but those named here is drawn by these scripts from numbers: seeded noise, distance shapes and one light. No picture of the original game or of
anybody else was a source. The grain of the paper, of the page edges, of the book cloth and of the stone (`paper`, `book.stack.*`, `book.cloth`, `stone`) comes from four surfaces that an image generator made for this project
from words alone; the words stand in [`sources/`](../../../tools/pad_kit/sources/README.md). The signs of the skills, the dial and the ruler of [#7116](https://github.com/Simarglok/arcanum-steamwoven/issues/7116) also take a surface or a shape from three pictures made in the same way ([their words](../../../tools/pad_kit/painted/README.md)). The scripts and what they draw are the project's own work under its MIT licence
and may lie in the repository. The composites show the game's world and item pictures and therefore stay in the local image archive; the few in [`assets/readme/`](../../../assets/readme/README.md) fall under the exception of 2027-01-01 (#7056).

## The issues

One PR each, all under [#6417](https://github.com/Simarglok/arcanum-steamwoven/issues/6417), in this order. Issues on one level can be built side by side: each has its own file in `style/` and its own pages.

| Issue | What it builds | Waits for | Its file of the style |
| --- | --- | --- | --- |
| [#7027](https://github.com/Simarglok/arcanum-steamwoven/issues/7027) | The kit in the game: manifest, style, both themes, plates, signs and prompts of the play screen; plain drawing where a part is missing | nothing | `base`, `PadKit`, `PadPicture`, `PadCanvas` |
| [#7028](https://github.com/Simarglok/arcanum-steamwoven/issues/7028) | HUD and slots | [#7027](https://github.com/Simarglok/arcanum-steamwoven/issues/7027), [#7018](https://github.com/Simarglok/arcanum-steamwoven/issues/7018), [#7021](https://github.com/Simarglok/arcanum-steamwoven/issues/7021) | `hud` |
| [#7029](https://github.com/Simarglok/arcanum-steamwoven/issues/7029) | The line Theme with Auto | [#7027](https://github.com/Simarglok/arcanum-steamwoven/issues/7027) | none |
| [#7030](https://github.com/Simarglok/arcanum-steamwoven/issues/7030) | The round and the menu of the target | [#7027](https://github.com/Simarglok/arcanum-steamwoven/issues/7027) | `round` |
| [#7031](https://github.com/Simarglok/arcanum-steamwoven/issues/7031) | The frame of the pages, tabs with dividers, lists, logbook, reading | [#7027](https://github.com/Simarglok/arcanum-steamwoven/issues/7027) | `pages` |
| [#7032](https://github.com/Simarglok/arcanum-steamwoven/issues/7032) | The talk | [#7027](https://github.com/Simarglok/arcanum-steamwoven/issues/7027) | `talk` |
| [#7033](https://github.com/Simarglok/arcanum-steamwoven/issues/7033) | Inventory, trade, searching | [#7031](https://github.com/Simarglok/arcanum-steamwoven/issues/7031) | `things` |
| [#7034](https://github.com/Simarglok/arcanum-steamwoven/issues/7034) | Character sheet, spells, schematics | [#7031](https://github.com/Simarglok/arcanum-steamwoven/issues/7031) | `sheets` |
| [#7123](https://github.com/Simarglok/arcanum-steamwoven/issues/7123) | Rest and fate, with the question before the healing. The clock of the day is drawn from arcs and lines (`PadRestClock`), with the colours `dial.line` and `dial.ground` of the theme | [#7031](https://github.com/Simarglok/arcanum-steamwoven/issues/7031) | `hours` |
| [#7035](https://github.com/Simarglok/arcanum-steamwoven/issues/7035) | Maps, questions, short menus, typing; nothing plain any more | [#7028](https://github.com/Simarglok/arcanum-steamwoven/issues/7028), [#7030](https://github.com/Simarglok/arcanum-steamwoven/issues/7030), [#7032](https://github.com/Simarglok/arcanum-steamwoven/issues/7032), [#7033](https://github.com/Simarglok/arcanum-steamwoven/issues/7033), [#7034](https://github.com/Simarglok/arcanum-steamwoven/issues/7034) | `rest` |

The owner's check of both themes and of Auto, on the handheld and a television, is [#6628](https://github.com/Simarglok/arcanum-steamwoven/issues/6628).
