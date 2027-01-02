# The prototype of the gamepad interface

Part of the [gamepad interface concept](README.md), [#6431](https://github.com/Simarglok/arcanum-steamwoven/issues/6431), 2026-12-28. **Concept: nothing here is implemented in the game.** The prototype shows
[concept 3](concepts.md#concept-3-buttons-and-layers) with the [six changes](concepts.md#decision) as something to play: a town square, a talk, a trade, a fight and all pages.

- **File:** [prototype.html](../../../tools/pad_prototype/grey/prototype.html). Complete in itself: no network, no library, no font to install. Open it in Edge or Chrome, press F11.
- **For the owner:** how to copy it to the handheld, what to do in ten minutes and what to say: [owner check](../../project/owner-rechecks/ARC-GPAD-6431.md).
- **What to look for** is a line of the game menu: sixteen open questions, and A leads to the place where each can be tried. "Start again" is there too.
- **Tried by the owner** on the ROG Ally X with its own pad on 2026-12-28 and accepted; only the walk in the bag's grid was missed. It was added by [#6576](https://github.com/Simarglok/arcanum-steamwoven/issues/6576) and has not been
  tried in the hands yet. The tests drive Chrome with a simulated pad, keys and touch.

All boxes are grey; the names, all numbers, the prices and the money are invented. Only the points of a turn follow the [rules of the round](../../world/turn-based-round-runtime.md): 2 for a step, 4 for a spell, skill or item, an attack by the speed of the weapon,
and who has too few overreaches for 2 fatigue. A throw takes 2, as in Steamwoven. Running for 1 point a step is not in the prototype.

## Where each page goes

The owner accepted this page for its handling. Its look was never one: the [prototype for look and handling](pad-prototype.md) takes its place scene by scene. Until a scene stands there, this file is the one to try; it is not changed any more.

| Here | Scene in `tools/pad_prototype/scenes` | Issue |
| --- | --- | --- |
| The fight: reach, way, target, area, order, points | `fight`, done | [#7081](https://github.com/Simarglok/arcanum-steamwoven/issues/7081) |
| Menu of the target | `menu`, the example of the library; the whole of it in `nearby` | #7081, #7086 |
| World, HUD and slots; bag; trade; loot and stealing | `play`, `bag`, `trade`, `search`, [done](pad-prototype.md#what-can-be-compared) | [#7085](https://github.com/Simarglok/arcanum-steamwoven/issues/7085) |
| Character, spells, schematics, logbook and reading, rest, fate | `character` (with the spells and the schematics as its tabs), `logbook`, `reading`, `rest`, `fate`, [done](pad-prototype.md#what-can-be-compared) | [#7087](https://github.com/Simarglok/arcanum-steamwoven/issues/7087) |
| Maps; talk; game menu, options, saves, questions; names and list of what is near | `map`, `talk`, `system`, `nearby`, [done](pad-prototype.md#what-can-be-compared) | [#7086](https://github.com/Simarglok/arcanum-steamwoven/issues/7086) |

## Input

| Pad | Keys | Does |
| --- | --- | --- |
| Left stick | W A S D, with Shift slowly | Walks, moves the marker, the focus |
| Right stick, pressed | I J K L, B | Camera, zoom; pressed in the bag: takes the thing up |
| D-pad | Arrows | See the table in the prototype, "What every button does" |
| A, B, X, Y | Enter, Esc, F, R | |
| LB, RB, LT, RT | Q, E, Z, C | |
| View, Menu, left stick pressed | Tab, M, V | |

Touch: an element is chosen and used at once, a sign at the bottom is its button, the ground is a place to walk to. The signs are those of the pad, or keys when a key was pressed last.

## The map of transitions

"There" is the button that leads to a screen, "back" the one that leaves it. View closes all pages at once.

| Screen of [screens.md](screens.md) | There | Back | In the prototype |
| --- | --- | --- | --- |
| World and HUD | | | yes |
| Slots 1 to 4; 5 to 10, two last actions | X, Y, RB, RT; LT and X, Y, RB, RT, A, B, D-pad left and right | use closes the layer, or LT again | yes |
| Names or list of what is near | D-pad up (in a turn LT first) | B | yes |
| Menu of the target, what can be done with it | A held, or D-pad up and X | B | yes; attack on a thing only named |
| Skill pane: sneaking, pick pocket, disarm traps, repair | a slot; the menu of a person or a chest; X on the page Character puts one on a button | as a slot | yes, three of four: Repair has nothing to repair here and stands on the page Character only |
| Choice of a target: one, a place on the ground | a slot, Cast on the spell page, Throw in the bag, the order Walk there | A does it, B back | yes |
| Companions and orders | D-pad down (in a turn LT first) | B | yes |
| Sheet and belongings of a companion | D-pad down, the companion, the entry | B | yes |
| Turn: marker, foe, part of the body | a fight begins; left stick, D-pad | ends with the fight | yes |
| End of the turn | LB, then LB again; the game has a hold of LB for a second instead ([#6785](https://github.com/Simarglok/arcanum-steamwoven/issues/6785)) | A or B goes on: the question opens on "Go on" | yes |
| Dialogue | A on a person | only by an answer: B goes to the last one, A gives it | yes |
| Trade | the answer that asks for goods | B, back into the talk | yes |
| Quantity box | A on a pile in trade; Split, Drop, several | B | yes |
| Gamble | trade, X, Stake coins for it | B | yes, as a question |
| Loot: body, chest, crate | A on it | B | yes, Y takes all |
| Stealing | menu of a person, or the slot | B | yes, one attempt for each thing |
| Inventory | View, LB and RB | B or View | yes, [list and grid](#the-bag-list-and-grid) |
| Moving a thing by hand | the right stick pressed; X, Move in the bag | A puts it down, B lays it back | yes |
| Character sheet, schemes | the same; Y | B; B asks first when points were spent | yes |
| Spells, kept-up spells | the same | B | yes |
| Put on a button | Y on a spell or a thing | A or the button itself; B | yes |
| Schematics, logbook with the messages, map, rest, fate | the same | B | yes; the way over the land ends in the same town |
| Reading: letter, notice, desk | A on it, or Read in the bag | A or B | yes, as plain large text |
| Game menu, options, save, load | Menu, from every screen but the first page, a question and the death screen | B or Menu | yes; saves live as long as the page; none in a talk or a fight |
| Yes/no box | where a step cannot be taken back | B gives the last answer | yes |
| Death screen | the hero falls | A or B: the fight again | yes |
| Launcher, main menu | before the game | | no: [kept](screens.md) as they are, with focus |
| New character: heroes, name, editor | main menu | | no: the first two are kept, the editor is the sheet |
| Opening shop | new character | | no: it is the trade screen |
| Spell on an item in the bag | the spell page, then the bag with only the fitting items lit | | no: the bag with a filter |
| See Contents, identify and repair by a townsperson | spell, dialogue | | no: the exchange screen without actions, or with the price of the service |
| Books, newspaper, telegram, plaque | the bag, the world | | no: kept pictures; the letter shows the second view with large text |
| Spells of the held item | the spell page | | no: a row below the kept-up spells |
| Slides, movies | the game | | no: kept, A and B skip |
| Texts over heads, damage numbers | | | yes, on plates |
| Bug report, check list, palette | Ctrl keys | | no: tools of the project |

Not in it besides: typing a name, text at 125 and 150 %, the margin for a television, real time fights, attacks on townspeople, rounds switched off, other builds of pads (the signs are those of an Xbox pad).

## Trade: two ways on paper

No source shows trade on a pad ([references](references.md#not-found)), so two ways were drawn at full size.

| | 1. Two lists, your bag between them | 2. Two shaped bags side by side |
| --- | --- | --- |
| Things with their name in view | all in the rows | 6 of 15 of his, 10 of 20 of yours; a thing one cell wide has room for a count only |
| Prices in view | one in each row | only that of the thing in focus |
| What he refuses | the word "no" in the row, the reason in the middle | seen when the focus is on it |
| Where it will lie | the free place is outlined in the small bag | the same, larger |
| Way to a thing | up and down one column | in four directions between things of different size |
| Smallest target | 54 px | 50 px |

**Chosen: the first.** Trade is about names and prices, and a list shows both without asking. The shape matters once, for the question whether there is room, and the bag in the middle answers it. The same screen serves search, belongings and pockets; only the
words and the question before each theft differ. LT and RT, or left and right, go to a side and to the row where the focus was; LB and RB choose who of the party deals. A buys one thing at once, a pile asks how many. The
game's rules know no taking back of a sale, so a thing bought by mistake costs the difference.

## The bag: list and grid

The focus has two places on the page Inventory: the list (or the body, in the part Worn) at the left and the grid beside it. The chosen thing is one and the same: in focus here, framed there, described at the right.

- **Between them.** Right leads into the grid, onto the thing chosen in the list; left, where nothing lies further left, leads back to its row or to the last place on the body. From the body, right goes into the grid from its right edge. The page remembers which place was used last, also when it was closed.
- **From thing to thing.** A step goes to the nearest thing that lies wholly on the pressed side, never cell by cell; empty cells are passed over. What lies straight ahead comes before what lies aside, unless that is much nearer (a cell aside counts as three ahead). When nothing lies on that side the focus stays. The same press on the same thing
  always leads to the same place, whatever way one came.
- **Nothing is left out.** By that rule alone about one bag in 200 has a thing that is the nearest of none. Then the one step that has to change least is turned to it. Some 53,000 bags made by chance, full and thinly lit, had no thing out of reach.
- **Held.** The stick and the D-pad repeat as in the lists; a held direction stops at the border of the two places, a new press crosses it.
- **Buttons.** A, X and Y do in the grid what they do in the list. The right stick pressed takes the thing up at once, in either place (in the game only in the bag); then the D-pad or the left stick moves it by cells, A puts it down, B lays it back. Afterwards filter and focus are as before.
- **With a filter** the things that do not fit are dim and passed over. LT and RT leave the focus in the grid, on the same thing or the nearest one that fits. A finger on a dim thing shows all again.
- **A thing that goes** (worn, dropped) hands the focus to the one nearest to where it lay.

Trade, loot and stealing keep their two lists; the grid between them is a picture. In the game the right list is the bag itself, in the cells of the page Inventory, and the thing in focus stands between the two sides (the owner, 2026-12-29, [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606)).

## Decided while building

Small choices of ours [O]; each is easy to change.

1. A acts when it is let go, since A held for 0.45 s opens the menu of the target. The option "A held" makes it act on the press.
2. Names that would cover each other move up first; only when that does not help, or with more than six, the list comes. A thing counts as near within 5 steps.
3. The list has filters on LB and RB (all, people, things, doors); the names use LB and RB for the next in order.
4. A target dropped with B stays dropped until the hero moves.
5. In a turn a foe is chosen with the D-pad or by moving the marker onto him; way and blow are counted together, and A does both.
6. A slot that needs a target asks for it, with the foe in focus chosen; A or the slot's own button confirms.
7. The hound and the fire ring use one mark for places on the ground: it starts at the nearest foe.
8. Points spent are kept only after a question when the page is left. B takes them back, so B never spends anything.
9. B never ends a talk, as in the game: there neither Escape nor the cancel of the pad leaves one ([dialogue runtime](../../scripting/dialog-conversation-runtime.md)), and a quest can hang on the answer. B goes to the answer that ends the talk,
   A gives it; a line without such an answer says that it cannot be left. Escape opens the [locked game menu](../../architecture/interface-modes.md) there, so Menu opens the game menu in a talk, without saving.
10. A new spell on a button changes places with what was there, when it already had a button.
11. An empty list keeps a row with the focus, "Nothing of this kind".
12. In a round nobody is talked to, searched or robbed: the menu of a target keeps only the look, the attack and the orders, since the way there would cost points.
13. After a fight the camera, the weapon and the target start afresh; the party does not heal by itself.
14. The button that takes a thing up is the right stick pressed: the other buttons all have a use on this page, and the left stick, which moves the thing, stays free.

## How it is built

The file has 13 parts, each a script element of its own: data, state, builders, input, focus, world, abilities, fight, HUD, screens, exchange, menus, start. A page is one entry with its drawing, its buttons and its prompts; the frame, the focus and the invented
data do not know the pages. Another concept would change the HUD, the abilities and the prompts, and leave the rest.

## Tests

```sh
node tools/pad_prototype/grey/check.mjs                      # everything, about half a minute
node tools/pad_prototype/grey/check.mjs --only measure       # measure, faults, bag, monkey, play or touch
node tools/pad_prototype/grey/check.mjs --pictures FOLDER    # a picture of every screen; never into git
```

It needs Node 22 or later and Chrome or Edge, no package. It is run by hand and not on GitHub. The results of 2026-12-29 in Chrome 159:

| Test | Result | Rule |
| --- | --- | --- |
| Screens and states measured | 66 | |
| Smallest text | 22.1 px | [18, 22 for labels](rules.md#text) |
| Lowest contrast | 5.2 : 1 | [4.5 : 1](rules.md#contrast) |
| Smallest touch target | 48 px | [48](rules.md#touch) |
| Text outside 96 px at the sides and 54 px above and below, cut, covered or on the bare world; targets over each other | 0 | 0 |
| Elements reached with the D-pad | all 652 | [focus](rules.md#focus) |
| Screens from which B leads back to the world; in a talk B leads to the last answer and A ends it | all 66 | |
| The grid: own bag, four full ones with a one-cell thing between two large ones, a bag with one thing, each in all seven parts: every lit thing reached from every other, every step to the pressed side; the focus stays when a part is empty or the last thing goes | pass | |
| Planted faults: a dead direction, a dead B, a lost focus; in the grid a dead direction and a wrong one | all 5 found | |
| Presses by chance, three runs of 2,000 | no error, no state without a focus | |
| All tasks of the issue played with a simulated pad; keys and touch at 1280 × 800 | pass | |

World covered, measured as in [concepts](concepts.md#compared): exploring 11 % (7 % with the near slots hidden), choosing a slot 10 %, attack in a turn 20 %, dialogue 31 %. The layouts had 5, 14, 17 and 24 %. The near slots, the companions and the text of the target make
the difference in the world, the taller answers in dialogue.

Not met: the [88 px wanted](rules.md#touch) for answers and tabs. Answers are 72 px high, or 96 with two lines, tabs 56, the buttons of a box 80.
