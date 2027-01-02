# The prototype for look and handling

Part of the [gamepad interface](README.md), [#7081](https://github.com/Simarglok/arcanum-steamwoven/issues/7081). A page in the browser where styles and new elements of the gamepad's interface are tried, compared and
felt with a pad before they are built in the game. Owner, 2027-01-01: it stays, grows with the work and is the working tool for the look and the handling on consoles and handhelds. When a task starts here and who does what:
[workflow](../../workflow/pad-prototype.md). The earlier [grey prototype](prototype.md) of all pages lies beside it until each page has [its scene](prototype.md#where-each-page-goes).

**Bounds.** It is a drawing board, no part of the game: nothing in `src/` reads it and no package holds it. Chances, prices and the ground of the fight are made up. It decides no rule.

## Opening it

```sh
./arcanum pad-prototype            # makes the page ready and prints its path
./arcanum pad-prototype --check    # the same, then the checks
```

Open the printed `tools/pad_prototype/index.html` by a double click, in Safari or Chrome. There is no server and no network. Without the command it opens too.
Every file is asked for with a version in its address (`versioned` in `index.html`), so a plain reload always shows the newest: in the source the moment of opening, in a copy the hash of its files (`window.renewal`). The foot of the page names the state one looks at.

- **The pictures of the game** (frames, figures, portraits) are never in git. The command copies those that `sources.json` names from the image archive of the main checkout into the ignored `local/pad-prototype/art/` of its own
  checkout; `./arcanum tidy` takes them away again. Without them the page draws a simple scene of our own and says so above the list. `index.html?plain` shows that scene on purpose.
- **Plates, frames and signs** are the files of the [kit](look.md) in `assets/pad-kit`, laid as the game lays them; the font is that of `assets/fonts`. Parts that are tried here before the kit has them (the red tubes of the experience, the
  round lamps of the points and their brass rod, the gold and the blue lamp) lie in `library/proposed/`, drawn by `library/lamps.py`; the kit takes them over with [#7084](https://github.com/Simarglok/arcanum-steamwoven/issues/7084).
- **A choice is one line**, for example `#wood.full.21.6c.25.1a.33.35.36.38`: theme, motion, then a style for each element in the order of the list. It stands in the address and at the foot of the list. A line of another scene begins with its name:
  `#menu:glass.calm.2.4`, and may end with the size of the text and the small screen, `/150/800`, and with a situation, `@town`. Lines of the rounds before this page mean the same as then, so a style keeps its number for good (one exception: since round 4 a bare 37 is 37b).

## The files

All in [`tools/pad_prototype`](../../../tools/pad_prototype):

| File | What it holds |
| --- | --- |
| `index.html`, `scenes.js` | The page, and the one list of scenes |
| `library/` | What scenes share, below |
| `scenes/<name>/` | One folder for each scene. It uses the library and no other scene |
| `scenes/fight/` | The marks of a fight: `marks.js` every number, `turn.js` the example turn, `draw.js` the drawing, `plain.js` our own pictures, `scene.js` what joins them to the page |
| `scenes/menu/` | A menu of a target: the small example of a page. It has no button in the row of scenes (`sample: true`), since the real one is in `nearby`; `#menu:` opens it |
| `scenes/play/` | The play screen ([#7085](https://github.com/Simarglok/arcanum-steamwoven/issues/7085)): `world.js` its numbers and who stands where, `hud.js` what stands over the world, `scene.js` the hands. It leads to the three below, and they lead back |
| `scenes/bag/`, `scenes/trade/`, `scenes/search/` | The page Inventory with moving, dividing, sorting and putting on a button; trade; a chest, a body and a pocket (#7085) |
| `scenes/character/`, `scenes/rest/`, `scenes/fate/`, `scenes/logbook/`, `scenes/reading/` | The pages of words and numbers ([#7087](https://github.com/Simarglok/arcanum-steamwoven/issues/7087)): the character with its four tabs ([#7117](https://github.com/Simarglok/arcanum-steamwoven/issues/7117): `rules.js` the points, `spells.js`, `sheets.js`, `attributes.js`, `scene.js` the page with the skills and the hero), rest and waiting, fate, the eight parts of the logbook, and a long text, which Read in the bag opens |
| `scenes/map/` | The page Map ([#7086](https://github.com/Simarglok/arcanum-steamwoven/issues/7086)): `land.js` the land and a town with places, notes and the hours of a way, `scene.js` the hands |
| `scenes/talk/`, `scenes/nearby/`, `scenes/system/` | A talk; the names and the list of what is near with the menu of a target; the menu in play with options, saves, questions and typing a name (#7086) |
| `sources.json`, `prepare.py` | Which pictures of the game a scene needs, and the command |
| `check.mjs`, `browser.mjs` | The checks, and the driver of Chrome |
| `grey/` | The [grey prototype](prototype.md) of all pages, until each has its scene |

| In `library/` | What a scene has from it |
| --- | --- |
| `colours.js`, the roles in `registry.js` | Both themes. A scene names a role, never a colour: `text`, `quiet`, `off`, `title`, `frame`; `accent`, `bright`, `onFocus` only for the focus, the chosen thing, the signs of buttons, the one who acts and the plan on the ground; `health`, `fatigue`, `lamp`, `line`, `left`, `taken`, `missing`, `danger`, `good`, which are the same in both themes |
| `ui.js` | The elements in the measures of the game: `page`, `world`, `panel`, `plate`, `row`, `list`, `tabs`, `parts`, `prompts`, `sign`, `bar`, `lamp`, `bead`, `thing`, `grid`, `scroll`, `divider`, `text`, `lines`, `layer`, `full` (a name in a row, in two lines where the focus is) |
| `pages.js` | The focus and its way from place to place, layers, held buttons, the finger, the sticks, the example, the six pages on LB and RB |
| `things.js` | Some forty things with their cells, prices and numbers (made up), `PP.Bag` (10 x 12 cells), `PP.walk` (the way of the focus from thing to thing, the game's `PadWalk`), and the pictures `things/...` and `world/...` that several scenes show |
| `bag.js` | `cells`, `details` (the panel of a thing with the comparison), `thingRow`, `slot`, `sums` (gold, ammunition, charges and fuel as signs with numbers), `carried` (the sums with the load and the speed), and the boxes over a page: `PP.more`, `PP.ask`, `PP.amount`, drawn by `ui.boxes(s)`, handled by `PP.boxes` |
| `exchange.js` | `PP.exchange`: the screen on which things change hands. Trade and search are it with other words |
| `sheet.js` | For pages of words and numbers: `facts` (a name and its value in a row), `becomes` (now and then), `steps` (a skill, craft or college as bars), `story` (the panel of what is open, with words that fit), `heading`, `image`; the sixteen colleges, the eight crafts and their signs; `PP.put` with `ui.putBox(s)` and `PP.putting` (a spell or a skill on one of the ten buttons, as the bag has it for things); the pictures `signs/...`, `drawings/...`, `faces/...` |
| `paper.js` | Paper of the kit: `ui.paper` (a loose sheet), `ui.journal` (one page of a journal, gives back where its words may stand), `ui.turned` (an open book or a pile of sheets whose pages turn over), `PP.turn` (a press turns one), and the numbers of all of it in `PP.book`. Words on it have the role `ink` |
| `world.js` | The world behind a page (`ui.ground`, the picture alone; the play screen's piece of it with its people is `PP.ground`), the people and things that stand in it (`figure`, drawn by us) and words with an edge, for a map (`inked`) on a soft shade of its ground (`shade`) |
| `typing.js` | The keyboard of the pad: `PP.type` opens it, `ui.typing(s)` draws it, `PP.typed` and `PP.typedHeld` are its hands |
| `ground.js` | `PP.ground`: the piece of the world with the hero, the chest, the trader, the body and papers, drawn for the play screen and behind the window of search |
| `active.js` | `PP.spell` (what each spell is), its sign, and the active spells over the world: `ui.actives`, `ui.activeLayer` and the hands `PP.active`. The fight shows the same small page over its own picture with `PP.active.over` |
| `page.js` | The list at the left, the line of choice, the time line, keys and pad |
| `kit.data.js` | How the parts of the kit stretch and which a kind has: made from `assets/pad-kit` by the command, never by hand. When the kit changes, run the command and commit it |

**Numbers.** `marks.js` with `library/colours.js` is the one table of the marks of a fight, with no logic in it; the game takes its names and values over. That both stay equal is held by a test once the game has its table ([#7083](https://github.com/Simarglok/arcanum-steamwoven/issues/7083)).

## What can be compared

Every scene opens with what the owner chose on 2027-01-02 ([#7071](https://github.com/Simarglok/arcanum-steamwoven/issues/7071)), the set **Chosen**, in both themes alike; the other variants stay to be picked and mixed, and the line names them. `menu` has no such choice yet and keeps its two sets, the fight its four. Chosen are `character` 4.5.8 with 9 and 12 at first for a spell and the edge of a picture, `play` 2.3, `bag` 1.4.6, `trade` 1.3.6, `search` 2.4.6, `logbook` 1.4, `reading` 2.4, `rest` 2.4, `fate` 1.4, `map` 1.4, `talk` 1, `system` 2.4.5.8, `nearby` 1.4.6.

| Scene | Choice | As in the game | The other way |
| --- | --- | --- | --- |
| `play` | Slots | 1: names beside the pictures | 2: pictures alone with their counts, the six under LT and the two last ones too |
| | The target | 3: the plate over him | 4: one plate that stays below |
| `bag` | The page | 1: body and cells | 2: a list of names beside the cells, the body as its last part |
| | A thing in hand | 3: framed in its cells | 4: lifted, with the cells lit |
| | Comparison | 5: two columns | 6: one column with what changes |
| `trade` | The two sides | 1: his list, your cells | 2: two lists, prices on both |
| | Price | 3: in words | 4: both purses before and after |
| | Comparison | 5, 6 as in the bag | |
| `search` | Where it stands | 1: a page of its own | 2: a window over the world, one side at a time; the camera makes room for the two beside it |
| | The chance | 3: in words | 4: two scales |
| | Comparison | 5, 6 as in the bag | |
| `character` | A point | 3: its cost in words | 4: before and after, and what follows |
| | A skill | 6: five bars | 5: a glass tube filled with red, as in the original's window |
| | A schematic | 7: in words | 8: the drawing, and two parts that become one thing |
| | A spell | 9: the game's square picture, its strokes tell the rank | 10: the round sign of its college with the rank drawn beside it |
| `rest` | The choice | 1: eight lines | 2: a clock of the day and eight plates with their hour |
| | While it passes | 3: in the dark | 4: the clock runs, health and fatigue are seen |
| `fate` | The kinds | 1: twelve lines | 2: twelve plates with a round lamp, green when it waits |
| | The points | 3: a number | 4: a lamp for each, dark when it is given to what waits |
| `logbook` | The rows | 1: one line | 2: two lines with the day; here A reads the entries of every part large |
| | The open entry | 3: on the plate | 4: on a page of a journal |
| `reading` | The sheet | 1: one that scrolls | 2: two pages that turn |
| | The ground | 3: the plate | 4: paper, each kind of writing in its own build |
| `map` | The page | 1: the list beside the map | 2: the map over the whole page, the cross goes from mark to mark, LS shows all of it |
| | Names | 3: on plates | 4: written on the map |
| `talk` | The line | 1: over the head of who speaks | 2: on one band with the answers |
| `nearby` | What is near | 1: names at the things, the list when there are many | 2: always the list, with marks in the world; it opens at the side where it hides nobody |
| | The list | 3: filters on LB and RB | 4: groups, LB and RB go from one to the next |
| | The menu of a target | 5: all lines, with the reason where one cannot be chosen | 6: only what can be done, the rest in few words |
| `system` | The menu | 1: its lines | 2: with what a line leads to |
| | Options | 3: one value with arrows | 4: all values, and what the option does |
| | Saves | 5: a list and the open one | 6: pictures, three in a row, the whole name of the chosen one above them |
| | Typing a name | 7: letters | 8: with names that are ready |

**A situation** is no look and nobody chooses it: it is what the game brings about. It has a row of its own on the page and stands at the end of the line, `#rest:wood.full.2.4@bed`; the first one is the usual one and is not written. Old lines, where it was a last number, are still read.

| Scene | Situations |
| --- | --- |
| `character` | `few` three points, `none`, `one`, `hero` five, `full` ten, `many` forty |
| `rest` | `ground` on the ground, `bed` in a bed, `town` in a town, where one only waits |
| `map` | `road` on the road, `town` in a town, where no journey starts |
| `talk` | `day`, `snow`: the ground under the words |
| `play`, `fight` | `two` two spells active, `full` five places and all used, `low` the fatigue nearly gone, `none` no spell active, `plain` a hero without magick |

On the pages of words the original's rules hold for what can be bought (attribute and level a step asks for, what holds a step back, one point each), for what follows from an attribute, and for the lengths of a rest and its healing; names, texts, damage and prices are made up. X in `reading` shows where the original's picture would stand, with a sheet of our own.

Not in the game today and only tried here: dividing a pile inside the bag, and everything under "the other way"; each scene says so above its list. Each scene begins anew, so what was bought is not in the bag of the next one; the fight has its own scene, and a throw or a spell from a slot only says that it would ask for a target.

### Round 8: a paper, what is used up, the body ([#7114](https://github.com/Simarglok/arcanum-steamwoven/issues/7114))

The owner's remarks of 2027-01-02. In every variant of the scenes. In the game: on the play screen and in the turn the paper on the ground, View held, the paper just received and [the active spells](../../input/controller-schemes.md#the-active-spells-arc-gpad-7119) ([#7119](https://github.com/Simarglok/arcanum-steamwoven/issues/7119)), and the bag, trade and searching ([#7033](https://github.com/Simarglok/arcanum-steamwoven/issues/7033)); the rest not yet.

- **A held on a paper reads it**, wherever it lies: on the ground (`play`), among the names (`nearby`), in a chest, on a body or in a pocket (`search`). A let go takes it. It is taken by the rules of the game first; when that is refused nothing opens and the reason is told. B closes the sheet and leads back to where the paper was, with the state and the focus of that page (`run.read(thing, say)` and `run.resume`). In the bag A reads at the press, as today. In trade nothing is read.
- **More is on View held**, on everything in the focus and in all these scenes. On the play screen X, Y, RB and RT are slots, LT, LB and both pressed sticks have their work, and a held B would drop the target first; View held is the only hold that is free in all of them. So View opens the bag, or closes it, when it is let go, as long as something is in the focus. X stays More in the lists, and A held stays More on the play screen for what is no paper.
- **A paper just received** has a plate for 9 s that names it; Menu held reads it, and Menu let go opens the menu. The plate looks for the free place nearest to the middle at the top, clear of the hero, of everybody who can be chosen, of the target's plate and of the HUD. Mr. Pettibone's menu hands one over.
- **What is used up is used by A held** in the bag (potion, food, salve, bandages, scroll, grenade): `PP.spent`. Pressed short it uses nothing, and the prompt lights up once. In More the line acts at once, and the slots of the play screen stay on the press. In the game the option Pad Holds (Toggle) holds for all of these, as for every held row.
- **The body** has the places of the original's window in cells as large as those of the bag. What is worn stands at its own size; arms and armour have the original's worn picture (the set `paper` of [item-pictures.tsv](../item-pictures.tsv)), the rest has none of its own. Where nothing is worn lies a dim shape, and the panel tells the name of the place. Those shapes are of the HD interface and come from the archive only: the kit gets its own, as the parts `place.head`, `place.neck`, `place.hands`, `place.ring`, `place.ring2`, `place.weapon`, `place.armour`, `place.shield` and `place.feet`.
- **The sums** are the original's signs with their number, in its order; a kind of which there is none is dim. Gold has room for seven digits. They are the same in the bag, in trade and in searching. In the bag they stand in one line of fields 44 units high, the load and the speed in a second one, with equal spaces under the feet; the second ends with the cells and the panel. At 125 and 150 % their words keep the size the width allows.
- **The quests** stand in four groups by their state, which is all the game knows of a quest's kind: Active (the achieved ones first), Heard of, Completed, Failed. A on a heading folds the group; at first the last two are folded, and an empty group is not shown. Y goes round the orders inside the groups (newest, oldest, by name), also for the rumours and the messages. X opens the filter: a mark at each group, and whether there are groups at all. A on a quest reads it large. The text of a quest that is over is struck through in the list only.
  Order, filter and folds are kept while one plays. In the game they belong to the player's own settings, beside the other lines of `PadPreferences`, and to no save.

The looks of the same day, after the owner had chosen ([words](https://github.com/Simarglok/arcanum-steamwoven/issues/7071)):

- **What an answer leads to** is no variant any more but an option of the game: the line **Answers** on the page Gamepad of the options (`system`), "The words alone" at first. It works: `talk` follows it while the page is open (`PP.options`). An old address with its number (`#talk:wood.full.1.3.5`) still opens: a scene names the numbers its addresses once had in `former`.
- **The ground of cells** is the original's, `#080808`, measured in its window of the bag (29996 of 40000 pixels of the empty cells; the body there is `#000000`), one value in both themes for the bag, the body, trade, searching, pockets and the picture of a thing in its panel (the role `well`, `Ui.well`). The lines between the cells stay those of the kit. In the kit it goes into the parts `cell` and `thing`.
- **Put in order** is the first prompt of the row, LS held. The body has the room: one more row of cells above the feet. Whether a thing in hand fits stands at the foot of its panel.

- **No frame is dashed any more.** What cannot be used now has its frame at half the strength; in focus the plate inside is dull; what is empty is a hollow. These are the kit's own parts (`grey`, `hollow`, `focus.off`, `focus.taken`, the two of an answer), told in [look.md](look.md#parts-for-every-element), so the game takes them over. Here alone: pictures with little colour (`PP.pale`), the lock (`Ui.lock`), the reason of a row in the ink `quiet`.

- **The menu in play** has the order Quick Save, Save Game, Load Game, Options, Quit, Continue, in both variants, and opens on the first line: Menu, then A saves. In "With what a line leads to" only the first three have the panel at the right; it comes and goes as the parts of a page do, and the menu does not move. Quit still asks and says that what was not saved is lost.
- **The hero's health and fatigue** are the same in every scene: `PadPrototype.hero` in `library/colours.js`, those the character reckons by the game's rules.

#### The active spells

Owner, 2027-01-02: the places for spells that are kept up have to be seen in play, at least those that are open and those in use, for they cost fatigue all the time; one must reach them fast, to read and to end them. In `play` and in the fight, from the same code; in the game since [#7119](https://github.com/Simarglok/arcanum-steamwoven/issues/7119).

- **The row** stands right above Health and Fatigue and is as wide as they are. It has as many places as the hero's intelligence opens, one for each 4 and five at most; closed ones stand only on the tab Spells. A used one shows the picture of its spell with its rank, an open one is a hollow. What all cost in a minute stands beside the number of the fatigue, in the fight inside its plate, as the points stand beside it there. Gold and the companions stand higher by the row.
- **No noise.** Open places follow the option Empty Slots: Briefly (3 s and half a second of fading, as the game's slots: after the play screen comes back and after a spell ended), Always, Never. A used place is always seen, and the open ones come back with the layer. Who knows no spell that can be kept up has no row. The ten slots of the prototype do not follow the option.
- **The warning.** When the fatigue left lasts less than 30 s, the frames and the cost turn orange and the frames pulse slowly; the words stay bright, at least 4.5:1 at every moment. With Calm and Off the frames are still, and "fatigue for 20 s" stands beside the row.
- **The cross down** pressed is Companions, now when it is let go; held for 0.45 s it leads to the active spells, and the world waits as Pad Pause says. A scene names in `cross` the directions that have a hold. In the world nothing else lies on that hold. On the hero's turn the game has Aim lower on the press; it gets the same release, so the hold is free there too (`PadTurnPage.PartDown`, `PadWorldPage.Companions`: `HeldId` with `AtRelease`). On the turn of another one it leads nowhere.
- **In the layer** left and right go from spell to spell. The plate beside the row says what the spell does, what it costs, what all cost together and how long the fatigue lasts; it stands at the right, so that gold and the companions stay in sight. A held for a second ends the spell, X held for a second ends all, B leads back; after the last one the layer closes. Ending costs no points of a turn. The prompt "Hold: active spells" stands beside the row, not among the prompts, where the fight has no room; it is there while a spell is active.
- **The mouse**: a click on a place opens the layer with that spell in the focus; a click on a prompt there does what its hold does.
- **The picture** of a spell may be round or square, as `PP.spellPicture` says for all scenes: the place has the same size, and and its thin frame, used or empty alike, the focus and the hold take the form.
- **The example** in `play` lets the time run: every spell takes its cost at the end of its period and ends when the fatigue does not reach. In the fight of the prototype no time passes, so nothing is paid there.

What the game has for it: `MaintainBarRules` (the five places of the original's bar, `OpenSlots`, a full bar refuses the spell) with `AreaMaintainBar` and `ViewerMaintainBar`; `StopMaintainedSpell` for ending one, as a click on the original's bar does; `SpellCostRules.MaintainCost` for cost and period, twice the cost for a dwarf and twice the period in the mastered college. New there would be the sum of a minute, the time the fatigue lasts, ending all at once, the layer and the hold of the cross.

### Round 9: the character ([#7117](https://github.com/Simarglok/arcanum-steamwoven/issues/7117))

The owner's remarks of 2027-01-02: the sheet lacked the portrait and the original's pictures, and Crafts and Colleges told the same as Spells and Schematics. Not in the game yet.

- **Pages** (LB, RB): Inventory, Character, Logbook, Map, Rest, Fate. **Tabs of Character** (LT, RT): Attributes, Skills, Spells, Schematics. Character opens on the tab it was left on; another scene opens a tab with `run.go('character', { tab: 'Spells' })`, or one college with `{ college: 4 }`.
- **Attributes** has the order of the original's window: the eight attributes in two columns, each with its two letters, its name and its value; a line, and health and fatigue under it; what follows from them in small lines; the five resistances. The letters are silver as there, in Metamorphous (OFL, already in `assets/fonts`): of fourteen free fonts beside the original's it has the same round W, width and weight and reads at 1280 x 800; MedievalSharp is too sharp and narrow, Uncial Antiqua too heavy. The original's N with the long leg is its letter Ŋ.
- **Health and fatigue** stand once, under the attributes, where points are spent on them: heart or cross, name, numbers and the bar. Strength and Willpower light up health, Constitution and Willpower fatigue, with now and then; the numbers follow the original (`LifeRules.MaxHitPoints`, `MaxFatigue`): 4 for a point spent on them, 2 for one of Strength or Constitution, 1 for one of Willpower. The hero's panel, on Attributes and on Skills, tells who he is: portrait, name, level, race, age, experience, alignment, aptitude.
- **They work together.** While the focus is on an attribute, the lines that follow from it light up and tell now and then, in the orange of a plan, when a point is free. The panel does not repeat them: it tells which skills lean on the attribute, to what level, degree or number of spells it lets them go, and what the next step of it opens. The small lines, the resistances and the hero's experience, alignment and aptitude can be reached too; the panel tells where each comes from, and no button claims anything there. All of it fits at 1280 x 800 with the text at 150 %, so nothing scrolls, and the columns begin and end level with the panels beside them; the check `sheets` measures it, on Skills and Spells too.
- **Spells.** At the left all known spells, the thing in hand, the sixteen colleges; the focus there chooses. In the middle the spells of the chosen row, those not learned too. A casts a known one and learns the next one of a college; what cannot be learned says why in its row. X takes the point back.
- **The picture or sign at the head of a row** stands evenly inside of the focus (`ui.seat`): the same gap above, below and at its left, in whole pixels, at least 10 units from the edge of the row, which is 4 from the inner line of the focus in wood. It does not move when the focus comes and goes, and the name begins 12 units behind it. This holds for spells, colleges, crafts, schematics, skills, the heart and the cross, and things in trade, in searching and in the bag, whose box is wider than high. The sign at the head of the panel is as far from its upper edge as from its left one. For this the rows of colleges and crafts are 3 units higher and the tiles of the active spells lower.
- **The picture of a spell** is the game's own square one in the list, the panel, the active spells and on a button; the colleges stay round, so a square is always a spell; colleges, crafts and skills are round. It stands without a frame of ours and without its own bevelled edge (7 of 128 pixels at each side, `PP.spellEdge`; the skills have round signs of their own). The row "Edge of a picture" gives the square pictures on Spells a very soft edge: 11 None, 12 Shade (at first: the outer 3.5 units go darker), 13 Own colour (a hairline of the picture's ground, lighter, at 35 %), 14 Brass, faint (the theme's line at 25 %), 15 Lifted (a soft shadow on the row). It goes pale with its picture, is half as dark on the focus, where the shade goes on as a soft shadow into the metal, and falls away on a round sign, which has a rim already (`ui.edged`). A quick slot and a place of the active spells over the world keep their own thin frame around it, so that Earth is not lost on brown ground. The other variant is the round sign. They are read from the archive (`spells` in `sources.json`) and never in git. One function gives it to every scene: `ui.spell(n, x, y, side, { off })`, or `PP.spellPicture(n)` for a scene that draws by itself; `n` is five for each college in the order of `PP.colleges`. Both follow `PP.options.spell`, which this page sets. In the game it is `HotkeyBar.SpellIcon`.
- **Schematics.** At the left what can be built now, the eight crafts and the found sheets. In the middle what each of the seven degrees teaches; the panel shows the next one with its parts before it is bought. A builds, or learns the next degree.
- **The drawing of a sheet** is the game's own, as ink on the paper: the HD drawing where the pack has one, else the original's, cut to what is drawn, with an even margin and never larger than it is. Each of the 62 made up sheets has the one that fits it best, in the order of `PP.shared.drawings`; the thing itself stands only in the row of the parts. They are read from the archive (`drawings` in `sources.json`) and never in git. The game need not choose: each schematic names its picture (`SchematicRecord.Art`), `SteamwovenKitTable.SchematicRecords` gives its HD part, and without one `SchematicRecordInk` takes the ink out of the original's picture, as the window of today does.
- **The grid of a sheet** is ours, drawn by `ui.ruling` as a layer of its own between the paper and the drawing. Measured in the original's bare sheet (`blank_scheme`, 295 x 225): a line of 1 pixel every 32 pixels; where it is strong its ink leaves .93, .70 and .05 of the red, green and blue of the paper (`#edb20d`, multiplied), in the middle about half of that, and here and there nearly nothing. The squares keep that measure to the drawing, so a drawing shown larger has larger squares; what is left over is the same at both sides; the lines lie on whole pixels, and their strength is a fixed pattern (`RULING`).
- **Points.** Their lamps stand in the same place on every tab. One that is not kept yet is orange everywhere, from the right. There are as many seats as fit in one row, never more, and the words above tell the true number. When more points are free than there are seats, the last green lamp blinks slowly; with the motion Calm or Off it carries a small plus instead. While a point is free, at least one seat stays green. Going from tab to tab asks nothing, leaving the page asks once about all. Casting, building and putting on a button ask first when the spell or the degree itself is not kept; the focus stands on Back.
- **Active spells** have their five places under the lists, with what each costs to go on and the sum of a minute. A held for a second ends one, there and in its row of the list; pressed short it casts the one in the list once more, and in its place it only says what the hold does.
- **What lies on a button** shows the sign of that button in its row, in a cell of the bag small in its corner, with LT before it for the six more. Y opens the plates as before, now when it is let go; Y held for a second frees the button. For a skill it is X, as Y opens the schemes there. While a point of that skill is not kept yet, X is Take back, and the prompt says so; a second X at once does nothing, and X is the button again when the focus has moved. One code for all: `PP.grip` with `PP.grips`, `PP.held` and `PP.left`, and `ui.keys`. In the bag the sign stands at a thing of whose kind some lie on a button, and freeing brings those back.
- **Instruments**, drawn by us for both themes: a dial for the alignment, a ruler from technology to magick for the aptitude, a heart and a cross, the glass tube of a skill, a sign for each skill and each group of skills. [Round 11](#round-11-the-signs-of-the-skills-the-dial-and-the-ruler-7116) has the signs, the dial and the ruler.
- **Gone:** the variants "All in columns" (four columns leave no place for the portrait), "College by college", "All known spells", "In a list" and "Each with its state". Old lines of these scenes are not read any more.

What Crafts and Colleges told, and where it stands now:

| It told | Now |
| --- | --- |
| A craft or a college with its sign, "3 of 7", "2 of 5" | The row at the left |
| What the craft or the college is | The panel, when the focus is on that row |
| Its steps as bars, those not kept in orange | The same panel, under the name |
| The names of its seven degrees or five spells | The list in the middle and the same panel |
| Known, bought now | The same panel; in the middle a known one tells its cost or its state, a bought one is orange or says so |
| The Intelligence a degree asks for; the level and Willpower of a spell | At the end of each row not learned, and in the panel |
| Why the next step cannot be bought | The next row, in red, and the panel |
| What one point more brings | The panel: now and then, and the name of what can be learned |
| What holds a step that was bought | The panel, "Held:", and the word beside the prompts |

What the tab Numbers told, and where it stands now:

| It told | Now |
| --- | --- |
| Experience, to the next level | The hero's panel: "8 420/10 000" with its bar; the rest to the next level in the panel at the right |
| Alignment, aptitude | The hero's panel, with the dial and the scale; each explained in the panel at the right |
| Carry weight, Damage bonus, Armour bonus, Speed, Healing, Against poison, Reaction, Companions | The small lines under the attributes |
| What each of them is | The panel, with the attribute it comes from, its value without things and spells, and what these add |
| Damage, Magick, Fire, Poison, Electricity | The five fields at the foot of the tab; the panel tells what wear and what spells add |

**What the game must do for a companion and a new character.** The same tabs. Of a companion they are to look at: no lamps, no A to learn, no X; A builds nothing and casts nothing, his own spells and sheets are only told, and the head shows his name. For a new character they are to learn only: the lamps, A to learn and X to take back; nothing is cast, built or put on a button, the active spells and the found sheets are left out, and what is not kept is asked about when the editor is left. Neither has LB and RB, as today.

### Round 10: paper and a page that turns over ([#7118](https://github.com/Simarglok/arcanum-steamwoven/issues/7118))

The owner's remarks of 2027-01-02: the paper was too weak, its edges should be those of a journal, and a page should turn over and not slide. Not in the game yet.

- **Paper.** One rough rag paper with a matte grain and fibres and no lines of its own, warm for brass and wood, cooler and darker for dark glass. The entry of the logbook (4) is the right page of a journal, with the spine at its left, the stack of page edges at its right and a narrow rim of the cloth cover. The drawing of a schematic and an entry that is read large lie on a loose sheet with cut edges.
- **Every kind of writing keeps the build it has in the original** (the owner, 2027-01-02: notes and newspapers are no books). The row Situation of `reading` shows them; each thing that is read from elsewhere opens as what it is. The kinds are those of `WrittenSubtype`, a schematic goes to the schematics. Only the book has the two ways of the sheet, one page that scrolls (1) and two that turn (2).

| Kind | Art | Its build here |
| --- | --- | --- |
| Book | 477 | Open, two pages, spine, stacks of page edges, cloth cover |
| Note | 489 | One narrow upright sheet with uneven edges |
| Newspaper | 487 | One wide sheet with the fold at its foot and three sheets inside; double rules, two boxes, the name, the line with the price; the headline over the first two columns, the news one under the other down four. Larger letters make three or two columns |
| Old newspaper | 817 | The same, older: the upper edge torn, brown clouds and a tide line, light enough for the ink |
| Telegram | 491 | A narrow sheet with two folds; its head with two frames, a round mark of our own, the office and a rule. In the original the name lies over the mark; here it stands under it, or the ink would not reach 7 to 1 |
| Picture | its own | The picture as large as it goes, on nothing of ours |
| Plaque | 633 | Dark stone in both themes, a carved border at both sides, light letters, no paper |

- **Every kind has the letters it has in the original**, in free fonts ([which and why](writing-fonts.md); the owner, 2027-01-02, who accepted the paper, the kinds and the turning page at the same time).
- **Loose sheets with more than one page** lie on each other. The upper one is taken at its lower right corner, which bends, drawn off to the right and put under the others, in 600 ms; back the same way. A plaque has nothing under it, so its words fade over in 120 ms.
- **The ink** keeps at least 7 to 1 to the paper wherever words stand; `leaves` measures it in both themes, on both screens and at 100 and 150 %.
- **The stacks** at both sides of the book grow and shrink with the place in it; what they leave free shows the cover. In the logbook the place is that of the part.
- **The turning page** (`reading` 2.4). It lifts at its outer edge, bends, goes over the spine and comes down in 600 ms. Its back shows the next text, and its shade runs over the page below. The state of the page changes at the press. A second press lets the page in the air fall in at most 170 ms and turns the next one at once; the other direction brings the same page back from where it is. Calm: the new pages fade in over 120 ms, nothing bends. Off: at once. Two pages on the plate (2.3) slide as before.
- **Close** stands under the paper, not on it.

**How it goes into the game.** The places inside each kind are in `scenes/reading/kinds.js`, the outlines and the movement in `library/paper.js`.

| Piece | In Godot |
| --- | --- |
| `paper`, `book.cloth` | Tiles, laid like bricks as `page` and `ground` are (`PadPartPieces`) |
| `book.stack.left`, `book.stack.right` | Tiles of 46 x 900 units in a box as wide as the stack is thick and never higher than 900, so only one row of them is laid |
| `book.light.left`, `book.light.right` | Light and shade of a page that lies open, stretched to the page (`fit`), over the paper and under the words |
| `book.rim`, `paper.cut`, `book.band` | The round edge of the cover and its shadow, the cut edges of a loose sheet and its shadow (both `nine`), the head band of the spine (`fixed`) |
| `paper.old` | The marks of the years, stretched over the old newspaper under its words |
| `stone`, `stone.rim`, `stone.band` | The plaque: a tile, its edge with a groove (`nine`), the carved border (`fit`, 64 units wide) |

- A page with its words is drawn once into a `SubViewport` of its own size (the prototype: `ui.pictured`). Six are kept ready: the open pair and its two neighbours. Each is drawn anew only when the text, its size, the theme or the screen changes.
- The turning page is a `Polygon2D` or an `ArrayMesh` of about a hundred upright strips, 8 units each, over the two textures front and back. `PP.bent` gives x and height of each edge from one number, how far the page is over; the height makes a strip larger by `away / (away - z)` round the middle of the page. The slope of the strip chooses front or back and its light, as a vertex colour. No 3D scene and no physics are needed.
- The strips are drawn from the spine outwards. With two pages in the air the first one lies above at the right of the spine, the second one at the left, so both halves are clipped and drawn in opposite order.
- A loose sheet is a `Polygon2D` whose outline is made from numbers (`outline`: the same seed gives the same edge), textured with the tile `paper`; folds and the round foot are gradients over it, rules, frames and columns are lines. Its bent corner is a cut of two corners and a triangle over them.
- The model of the page owns the turns (`PP.turn`: page, start, duration, from, to), the screen only draws them. Buttons never wait for one.
- Needed beside the kit: the role `ink` as an ink of both themes (`themes/<theme>/theme.json`); the kit has none yet.

### Round 11: the signs of the skills, the dial and the ruler ([#7116](https://github.com/Simarglok/arcanum-steamwoven/issues/7116))

These parts lie in the kit already (`assets/pad-kit`, drawn by [`tools/pad_kit/instruments.py`](../../../tools/pad_kit/instruments.py)); the game shows them on the page Character since [#7034](https://github.com/Simarglok/arcanum-steamwoven/issues/7034), with the heart, the cross and the glass tube of `tools/pad_kit/jewels.py`.

- **Sixteen signs in one hand**, `skill.<name>`: a thing of metal, wood or cloth on a dark ground in a thin ring of brass, as round as the signs of crafts and colleges. What the game has a picture for shows the same thing: cross, padlock, hand with a coin, hammer and spanner, mask, jaws of a trap. Spot Trap has a magnifying glass, so it is not taken for Disarm Traps. One list, `HeroSheet.skillSigns`, serves the rows, the panel, the plates of the buttons and the slots on them; a name `kit/<part>` in `ui.image` is a part of the theme. The signs need no soft edge.
- **The four groups**, `group.<name>`: raised brass of one weight and one size. The gear has nine teeth, one of them upright, and a round hole, as the gear of the aptitude.
- **The dial**, `dial` and `dial.needle`: after the original's. Ring, strokes, hub and needle have one middle, 150 of 300; the needle leans 90 degrees at 100, so -100 lies level at the left and +100 level at the right. The hub with its screw is a part of the dial and does not turn, so the light on it stays; the needle begins at its edge. The check `dial` measures the three middles on the page in both themes and fails at more than half a pixel.
- **Letters and signs of the dial** ([#7151](https://github.com/Simarglok/arcanum-steamwoven/issues/7151)): E for evil left of the upright needle, G for good right of it, the & behind it, as on the original's; Libertinus Serif, half a unit heavier, because the thin arms of the E were lost at 1280 x 800. The sign of good follows the outline of the original's, 16 dots high: an upright cross with flared ends, a long stem, a hook open to the left; the sign of evil is the same one turned by half a turn. Both stand higher than there, above the needle that lies level at -100 and 100. The original's two small scrolls beside the letters are left out: our strokes of 50 reach to where they would stand, and at the real size they are specks. The check `dial` holds 4.5 to 1 for each letter and sign at both sizes of the screen and the three of the text, and that the needle at -100, 0 and 100 covers none of them.
- **The ruler**, `scale` and `scale.pointer`: a strip of pale card in both themes, colder in glass, with a stroke for each 10 and the numbers 50, 0, 50. The pointer has a red tip, as there. The card goes to both ends, and the two signs lie on it. They are the figures of the game's own two buttons without their dark ground (`aptitude` in `sources.json`, the colours 1.35 times as light), as the original prints them on its ruler. For the game they are cut out of the player's own pictures the same way.
- Where the pieces stand is in the tables `DIAL` and `SCALE` of `library/sheet.js`, in the units of the parts. In the hero's panel the dial is 190 units wide and the ruler 324, as wide as the text over it.

### Where the game has each number

The values in the scenes are made up; each is of a kind that the game has already. G, W, S, M, P: `src/Arcanum.Godot`, `World`, `Session`, `Simulation`, `Presentation`.

| Shown | The game's own |
| --- | --- |
| Chance to take or plant, chance to be noticed, each for the thing in focus, also a worn one | `ActionChances.PickPocket` (S `Skills/ActionChances.cs`) over `ActionChanceRules.OfPocket`. Nothing is told before the hero sees into the pocket, so the menu on the play screen has no chance, and never under the Original rules |
| How much one attempt moves: 100 coins, 20 of ammunition | `PickPocketRules.Amount` |
| Price, also of a worn thing; "not for sale" | The quote in `AreaBarterView` (W `Items/AreaBarter.cs`), by `TradeRules.Price` |
| Both purses | `AreaBarterView.HeroGold` and `MerchantGold`. **After** the trade is **new**: a difference with the price, or with `TradeRules.SalePayment` where the purse is too small; the session moves the same sums |
| Chance to win a stake | `StakeChance`, asked by G `Pad/ViewerPadTrade.cs`; hidden under the Original rules |
| "He", "his" | The sex of the person (stat 26, as `AreaNpcSheet` reads it). Without one the name stands there: "Purse of NAME" |
| Room, "it joins", too heavy | `AreaExchangeForecast` |
| Lines of a thing and of the worn one | `AreaItemWindowLines.Build`. The **change** (style 6) is **new**: the game has the numbers in `AreaItemWindowInput`, the difference is in `AreaItemFigures` and `PadThingPanel`. For damage the scene takes the middle of the range |
| Gold, ammunition, weight, load, speed, damage and armour | `PadSums`: `QueryHeroCarry`, `SessionDollRatings` |
| Level, reaction, "Dead", "Unlocked" at a target | `AreaHoverWindow` |
| Health, fatigue, companions, fate, time, the way to the next level, count and cost at a slot | `PadHudFacts`, `PadSlots.Of` |
| Alignment and aptitude of the dial and the scale | The sheet's own values, `PadCharacterSheet` (P `Pad/PadCharacterSheet.cs`); their pictures are **new** there |
| What follows from an attribute, without things and spells and with them | `CharacterStatRules.DerivedBase` of the value with and without its effects; the split is **new** as words |
| Every value, cost and refusal on the page Character, "bought now", "can be taken back" | P `Pad/PadCharacterSheet.cs` over `GameSessionOwner.QueryHeroPoint`; the questions are those of `PadCharacterPage` |
| What one more point gives | The value after the step is in `PointChange` (M `Character/CharacterPointRules.cs`). What follows is **new** as a table, its numbers are not: `CharacterStatRules.DerivedBase`, the level an attribute allows a skill (`SkillRules`), a craft and a college (`AutoLevelRules`), places for kept-up spells (`MaintainBarRules`) |
| Cost, effect and upkeep of a spell; "active", "not learned", "acts by itself" | P `Magic/SpellAmountText.cs`, `Pad/PadSpellsPage.cs` |
| Places for active spells, free and closed | M `Magic/MaintainBarRules.cs`: five, as many open as a quarter of the intelligence |
| The fatigue of a minute | **New**: the sum of the upkeeps, each with its period (`SpellAmountForecast`) |
| Parts, skill and state of a schematic | `AreaSchematicsBook`, `AssemblyButton`; "ready", "gives 2" and the missing part by its name in the list are **new** words for them (the panel of today names the part too) |
| The drawing of a schematic | The record's own picture, `SchematicRecord.Art`, as the ink of `AreaSchematicWindowView` (`AreaKitFixtures.Record`, else `SchematicRecordInk`); **new** on the pad's page |
| The hours of a rest and the hour at its end | `AreaRestRules.HoursOf` (W `Clock/AreaRest.cs`); the clock is **new**, its hand is the time of the game and its arc these hours |
| "Until healed", "when your wounds are healed" | The same rules know no hour for it, so the clock has no arc then and the page foretells none |
| Hours that have passed, "Stop" | `AreaRestRun` (W `Clock/AreaRest.cs`) |
| Health and fatigue while the rest passes | `PadHudFacts`; **new** on this page. They heal by `LifeRules.RestHeal`, twice in a bed |
| Fate points, "waits", "at once", "needs a fate point" | `FateState`, `FateRules` (M `Character/FateRules.cs`), `PadFatePage`. Points given to what waits are **new**: the number of the armed kinds |
| Date, state, colour and line of an entry | `AreaLogbookEntry`, `AreaLogbook`, `PadLogbookPage`. Hiding and reading large are **new** |
| Pages of a text | P `Pad/PadReadingPage.cs`; two pages at once and turning them over are **new** |
| Places, notes, points and the hours of a way | P `Pad/PadLandMapPage.cs`, `Pad/PadTownMapPage.cs`, `Pad/PadMapNotes.cs`: 30 points on the land, 6 in a town, 49 letters in a note. The hours **to a place before it is chosen**, the whole map at once and the cross from mark to mark are **new** |
| The speaker's line and the answers | P `Pad/PadTalkPage.cs`. The speaker's name, what an answer leads to and which was asked already are there since ARC-GPAD-7032, the last two with the option Answers |
| Names, steps, filters | P `Pad/PadNamesPage.cs`; the groups are **new** |
| Lines of the menu of a target, chances, reasons | P `Pad/PadTargetMenu.cs`, `Pad/PadTargetWords.cs`. Leaving out what cannot be done is **new** |
| The lines of the menu, the options and their values | `AreaMainMenu`, `AreaGameOptions`. The line Module, which the game shows without a choice, is left out. On the pad their own pages are **new**: the game shows the original's windows there. So is what an option does, in words |
| Hero, level, place, both times and picture of a save | `AreaSaveList`; 80 letters in a name. Names that are ready are **new** |
| Questions | P `Pad/PadQuestionPage.cs`: the focus stands on the harmless answer |
| Letters of the keyboard | P `Pad/PadTypingPage.cs` |

## Adding a page of the interface

1. A folder `scenes/<name>/` with `scene.js`. 2. Its line in `scenes.js`; the planned scenes have an empty one waiting. Nothing else is touched. `scenes/menu/scene.js` is the example to copy, without its `sample: true`; its skeleton:

```js
PadPrototype.page({
  id: 'menu', title: 'Menu of a target', tab: false,      // tab: true for one of the six pages: LB, RB and View then work by themselves
  numbers: T,                                             // sets, a table for each element, loop: { length, parts, focus }
  elements: [['focus', 'Focus'], ['rows', 'Rows']],       // what has styles to compare, in the order of the line
  steps: [[1000, 'down'], [3000, 'A'], [4200, 'X', 600]], // the example: a button at a millisecond, the last one held for 600 ms; [5000, { right: [.5, 0] }, 400] leans a stick
  begin: () => ({ sorted: false }),                       // the state at the beginning
  draw(ui, s) {                                           // the whole picture, from the state alone
    ui.page(); ui.layer('page', () => { ui.tabs('menu'); ui.list('things', 96, 208, 800, 700, rows); ui.prompts([['A', 'Use'], ['X', 'Sort', { held: ui.held('X') }]]); });
    ui.layer('sure', p => { });                           // drawn only while it is open
  },
  press(run, button, s) { },                              // true when it was done here
  hold(run, button, s) { }, release(run, button, s, { held, was }) { }, sticks(run, { left, right }, ms, s) { }, touch(run, x, y, s) { }    // only where needed
});
```

- **Units** are those of 1920 x 1080, as in the game. At 1280 x 800 the same picture has 60 units more above and below.
- **The focus.** Every element with a name (`row`, `list`, `thing`, or `ui.place` for one of your own) is a place. A direction goes to the place the game would choose (`PadFocus`): the nearest one ahead, a step aside counts more; a list in one line goes round at its end unless the direction is held, and a row that is scrolled away is reached only from its own list. A calls the place's `press`, B closes the layer. `press` comes first and may do it otherwise. A place that goes hands the focus to the nearest one.
- **Held buttons.** `hold` comes only in the layer in which the button was pressed, `release` only after a `press`. When the page loses the hand (another window, the example, a pad that goes, another scene) what is held is forgotten without either; only LT, which shifts the buttons while it is held, is let go as after a hold.
- **A hold has an aim.** A, X, Y and View act on what had the focus when they were pressed. When the focus goes elsewhere before the time is over, the hold is off: no `hold` comes, `release` hears `here: false` and does nothing, not even when the focus is back.
- **Layers.** `run.open('sure', 'no')` opens a layer with the focus on `no`, `run.close()` leaves it; each keeps its focus. Opening and leaving move by themselves; no button waits for it.
- **Words.** Give `text`, `row` and `lines` the width they have. `ui.size` is the chosen size of the text and `ui.line()` the height of a line: what stands under several lines asks `lines` where they end.
- **Drawing over the neighbours.** The frame of the focus reaches 9 units beyond its element. `ui.focusAt` and `ui.framed` draw that part when the rest of the layer is done; what has to lie over it as well (the sign on a slot) goes through `ui.over(rank, draw)`. Pictures of the kit are laid by `PP.lay` on whole pixels of the canvas, as the game does it; Safari shows a seam otherwise.
- **Thin lines.** The picture has the pixels of the screen one for one (`fit` in `page.js`; above 3840 wide a whole part of them) and begins on a whole pixel, so the browser draws nothing larger or smaller. The frames of rows, hollow places, cells and things and the line between two tabs are laid by geometry in the part's own colours (`HAIR` and `Ui.hair` in `ui.js`): a whole number of pixels wide, and as strong above as below. The kit's pictures have the upper line weaker than the lower one. A row in glass keeps its one line below. A frame of your own is `ui.outline`.
- **One lower edge.** What reaches the foot of a page ends level with its neighbours: a list in trade and in searching has eleven rows (`pitch`), and the panel of a thing is as high as the window beside it.
- `run.tell('...')` says something beside the prompts, `run.changed('name')` with `ui.since('name')` starts a short movement of the scene's own, `PadPrototype.visit('bag')` goes to another scene and is false when there is none yet.
- **Another way of the focus** is `next(places, from, dir, again, run)` of the scene: it gives back a place or null. `press` hears as its last word whether a direction is held.
- **From scene to scene.** `run.go('search', { kind: 'body' })` opens one with a word for its `enter(run, word, state)`; `run.leave({ say })` goes back to the play screen and tells it something. The page that was left fades over the new one, which has the hand at once. `tells: true`: the scene shows `run.said` itself. Who comes back to a scene finds its situation as it was left.
- **Two rows of tabs.** When the names of a row are too long for it, they get smaller, down to three quarters of the chosen size; then only those around the chosen one are shown, with dots where more follow.
- **Long names.** `ui.whole` makes one line smaller before it is cut, `ui.fitted` a block of lines before it runs out of its box; neither goes under the size at 100 %, a panel of a thing not under 90 %.
- **Situations.** `situations: { road: 'On the road', town: 'In a town' }` gives the scene its row, and `ui.style.situation` tells the chosen one (in `begin(run)` it is `run.choice.situation`). `formerly: { 5: 'road' }` reads old lines where it was a style.
- **Elsewhere alike.** A new element that a second scene needs goes into `ui.js`, in a small PR of its own.

A scene that is no page, as the fight, calls `PadPrototype.add` with a drawing and hands of its own: see `scenes/fight/scene.js`. Pictures of the game are named in `pictures.game` (those of one scene) or come by `pictures.shared` (`things`, `world`), all in `sources.json`, and `plain()` gives a canvas of the same size for each, drawn by code. Our own lie in the scene's folder (`pictures.own`).
No `import` and no `fetch`: a page opened as a file may do neither.

## Adding a style

Give it the next free number of the scene in the table of its element, with a `name` and, if it moves, `motion: { accent }` in words (the tip on the button). Draw it where the scene draws that element. The button, the line of choice and the checks follow by themselves. In `scenes/menu/scene.js` a third focus would be:

```js
focus: {
  1: { name: 'Frame alone' }, 2: { name: 'With a lamp', lamp: [15, 22], at: 470 },
  5: { name: 'Underlined', width: 3 }            // 3 and 4 are styles of the rows
}
```

and in `draw`: `if (ui.style.focus === '5' && here) ui.rule(...)`. `finishes: true` gives a style the finishes a, b and c of the scene's table `finishes`; `variants: { a, b }` with `usual: 'a'` gives it two forms; the line names only the one that is not usual.

## Adding an element

Four places of the same scene: a table with its styles in `numbers`; its name in `elements`, **at the end**; a style in every set; its span in `loop.focus`, where the example shows it. Then draw it.
When the line of a scene gets longer or shorter, the scene names the elements it had before in `former`, and old lines are still read: what they do not name is as in the first set. Name the line of the owner's choice anew in the sets, in the checks and in the issue.

## Checks

```sh
node tools/pad_prototype/check.mjs                                                   # all, about ten seconds
node tools/pad_prototype/check.mjs --only styles                                     # kit, library, styles, first, plates, pages, things, sheets, ways, choice, hands, frames, papers, chosen, active, lines, level, seats or leaves
node tools/pad_prototype/check.mjs --only styles,pages --scene rest,fate            # the same of some scenes alone
node tools/pad_prototype/check.mjs --art --pictures FOLDER --at 7400 '#menu:wood.full.1.3'    # pictures of choices at moments; never into git
node tools/pad_prototype/check.mjs --pace                                            # frames a second, by hand on a quiet machine
```

They need Node 22 or later and Chrome or Edge, no package, and draw with the simple scene unless `--art` is given. They run with the tooling tests, on GitHub too.

| Check | Holds |
| --- | --- |
| `kit` | Every role has its colour; `sources.json` names the pictures the scenes ask for. The Python test holds `kit.data.js` equal to the kit |
| `library` | The elements and the machine of the library, on a page made for the check |
| `styles` | Every style with its finishes, in both themes and the three motions, over the example of every scene: no error, and no two styles of an element look the same |
| `first` | The fight: on the first frame after a move at least 70 % of a mark's pixels are there, nearly nothing of the old place is left, and price, chance and rest are right in 600 moves |
| `plates` | The fight: the plates of a way keep apart, and stand the same whether the example ran to a moment or was set there; the lamps of the points are right in number and state; in the three sizes of the text the points stand beside health and fatigue, clear of the prompts, the near slots and the cell that is pointed at |
| `pages` | Every page, at 100, 125 and 150 % and on both screens, over its example and after presses by chance: the focus is never lost (a layer over the page with nothing to choose, as the hours that pass, has none), every place can be reached and is large enough for a finger, none lies over another or beyond the screen, no word runs into a place or out of the screen or is under 18 units, B leads out |
| `things` | 250 bags by chance: nothing over another, nothing lost by sorting or dividing, every thing in reach. In the four scenes of things: moving, dividing, wearing, buying, selling for less, taking all, one attempt at a pocket, and the way from scene to scene |
| `ways` | The map, a talk, what is near and the menu in play: points, notes, a journey, answers, the menu of a target, an option changed, a save named and saved, and the way between these scenes; the band of every answer lies round its words, and a long name is whole in focus, a name on the map stands nearest to its own mark, and nobody stands under the words of a talk |
| `choice` | Every scene opens with the owner's choice, the same in both themes; every set and lines of older rounds come back the same from the address; a wrong line is refused; a line of another scene opens it |
| `hands` | Keys, a simulated pad, the mouse, 3,000 frames by chance |
| all | No error in the console and no call to the network |
| `frames` | The frames of what is off, empty or taken have no gap. A part of one even colour at broken sizes shows no other colour where its pieces meet, and every piece lies on whole pixels; the frame of the focus lies whole over its neighbours; a count stays inside the frame of its cell at every size of the text; words on the light ground of the focus are dark |
| `chosen` | Every free cell of the bag, the body, trade and searching has the one ground in both themes, with lines between; LT shows eight pictures with counts and no name; Put in order is the first prompt and a finger on it works; the option Answers changes the talk |
| `lines` | At five sizes of the window (1280, 1733, 1920, 1987 and 2560 wide), density 1 and 2, a pixel of the picture is a whole number of the screen's. At six widths of the picture every frame of a kind in the character, the bag, trade and resting has lines of one thickness, and of one strength within 5 %, on all its sides; sides that another frame covers or nearly touches are left out |
| `level` | The bag, trade, searching and a pocket at 100, 125 and 150 % and on both screens: panels, lists, cells and the fields under the feet have one lower edge, and the spaces under the feet are equal |
| `papers` | A held takes and reads in `play`, `nearby` and `search`, B leads back with the focus and the choice kept, a refusal opens nothing, View held is More in all of them; A or View held does nothing when the focus moves meanwhile; the sheet has the name of the thing; the situation in play is the same after reading and after the bag; the plate of a paper just received covers nothing in 800 pictures and goes by itself; what is used up wants A held; every place of the page is reached from every other |
| `leaves` | Ink on paper has 7 to 1 wherever words stand; each of the seven kinds has its own build and its own letters in both themes, on both screens and in three sizes, only the book has a spine, and no word leaves its sheet; the turns of a book and of loose sheets: on, back, a second press and a change of the direction in the air, no flat flap and no page through the book, 600 ms in Full, 120 in Calm, none in Off; on a Mac a picture of the turn takes at most 4 ms |

Not held by them: how the motion feels, and a real pad. That is what the page is for.
