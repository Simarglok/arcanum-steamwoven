# Three concepts of the gamepad interface, as grey layouts

Part of the [gamepad interface concept](README.md), [#6419](https://github.com/Simarglok/arcanum-steamwoven/issues/6419), 2026-12-27. **Concept: nothing here is implemented.** The layouts are grey boxes and text, not a proposal
for the look. People, places, items and spells have invented names; attributes, skills and ranks carry the plain words of the rules. There is no art of the original.

| Concept | In one sentence | File |
| --- | --- | --- |
| 1. Wheels | A button opens a wheel of at most eight entries in the middle of the screen; everything larger is a full page | [concept-1-wheels.html](concepts/concept-1-wheels.html) |
| 2. Bar | All slots lie in one bar at the bottom that the D-pad walks; screens are panels at the side of the world | [concept-2-bar.html](concepts/concept-2-bar.html) |
| 3. Buttons and layers | Four slots lie straight on buttons, LT brings the other six; almost nothing is drawn over the world; everything larger is a full page | [concept-3-buttons.html](concepts/concept-3-buttons.html) |

**Chosen: concept 3, buttons and layers**, with six changes ([decision](#decision)). Concepts 1 and 2 stay here, since the owner may still choose otherwise.

## How to look at them

Each file is complete in itself: no network, no library, no font to install. The three files belong in one folder, since they lead to each other.

- **On the computer:** open a file in a browser. On GitHub a file is shown as text; download the folder first.
- **On the handheld:** copy the folder `concepts` to it, open a file in Edge or Chrome and press F11. The pad has to act as a gamepad, not as a mouse, for the browser to see it.

| Input | Does |
| --- | --- |
| Left, right (arrow keys, D-pad, left stick, LB and RB, a tap on that half) | Previous, next screen |
| Up, down (arrow keys, D-pad, left stick, a swipe) | The same screen in the next concept |
| C, or Y on the pad | The caption stays or goes. It hides by itself when the window has no room for it, so that the layout keeps its true size |
| M | The measured numbers of the screen |

Every file holds the same 13 screens: a target in focus, the objects nearby, a spell, the ten slots, a turn in three steps (walk, attack, end), companions, inventory, dialogue, character sheet, the way between the screens,
the button map.

## The same in all three

- The left stick walks, the right stick moves the camera. The object in front gets its name and A; the choice stays when the stick is let go.
- The frame is the one of [rules](rules.md) and [screens](screens.md): LB and RB change the screen, B goes one step back, the prompts stand in one place in the order A, X, Y, B.
- **A turn has a step before the deed.** The stick moves a marker, not the hero. Path, steps and points are shown, then A walks. An attack shows its chance and its points at the foe before the press. The lamps show what stays and what goes.
- **The turn does not end by accident.** While points are left, the first step only asks and says what the points are still good for; a second one ends the turn. Where both are the same button (concepts 1 and 3) the question takes no press for a
  quarter of a second, as the answers of a dialogue do, so that a double tap cannot end the turn. The game has a hold of one second instead of the question (the owner, 2026-12-30, [#6785](https://github.com/Simarglok/arcanum-steamwoven/issues/6785)).
- All ten slots and the two last actions stay. The bag keeps its 10 × 12 cells and its shapes; focus goes from item to item, details and comparison stand in a fixed panel, sorting is an entry on request.
- Dialogue is a list of at most five answers, never a wheel.
- No action needs two buttons at once or a long hold. Everything can be done without touch.
- The windows the owner chose to [keep](screens.md) stay as they are in all three: menus, options, save and load, yes/no box, sleep, fate, reading, death screen, movies.
- Whether time stops under a wheel, a page or a panel is the pause setting of [#1375](https://github.com/Simarglok/arcanum-steamwoven/issues/1375), not a part of the concept. A round of turn-based combat stops the game's time by itself. Turning
  the rounds on and off is a line of the game menu; concept 2 also has it on the bar.

## Concept 1: wheels

RB opens the abilities, LB the companions, View the screens, X the chosen target.

- **Good at:** the eye stays in the middle; names are written out, so nothing has to be learned by heart; one kind of control for four tasks; eight orders and eight pages fit exactly.
- **Costs to build:** the wheel as one part with four contents, its setting mode, and full pages for everything larger.
- **Keeps of the original:** the eight entries of the follower menu, the body with its nine places, the four tabs of the sheet.
- **Weak:** the ability wheel covers about half of the picture and often the target. Ten slots do not fit eight entries, so there is a second wheel beside the first; the [rules](rules.md#wheels) prefer a page to a second ring, and
  the two last actions on it change what they hold. Every ability but the last one again takes at least three presses, which is slow in real time and dull in the tenth round of a fight.

## Concept 2: one bar

The D-pad walks sixteen places: hand, ten slots, two last actions, spells, skills, turns. X uses the chosen place, A acts in the world.

- **Good at:** everything is in sight, with its points; it is the closest to the original's bottom strip and to what a mouse player knows; the world stays in view beside bag, spells and sheet; ending the turn is a place one has to walk to.
- **Costs to build:** the most of the three. Every screen is laid out for a panel; the view moves aside for it; focus has three homes (world, bar, panel) that must never lose each other. The patch lists of Rogue Trader are full of such faults ([references](references.md)).
- **Keeps of the original:** the strip as an idea, the follower frames as a column at the left.
- **Weak:** about a quarter of the picture is always covered. Two things are chosen at once, one in the world and one on the bar, and A and X must not be mixed up. The D-pad belongs to the bar, so the thumb leaves the stick for each
  change; a far slot is up to eight steps away, which a review of Divinity: Original Sin 2 calls extra clunkiness [R, [references](references.md)]. A slot has room for a picture only, not for a name. Long answers take three lines in the narrow column. Trade with two bags does not fit a panel.

## Concept 3: buttons and layers

X, Y, RB and RT are slots 1 to 4. LT brings slots 5 to 10 to X, Y, RB, RT, A and B, in this order, the two last actions to D-pad left and right, and keeps the nearby names and the companions on D-pad up and down, which in a turn aim. LT can be held, or tapped: then it stays for one press.

- **Good at:** the shortest way to every ability, one or two presses; the eyes stay on the fight; the world is nearly free of boxes. The pages are tables without levels: all 80 spells on one page, stats, skills and crafts on another.
  The bag is shown twice, as a list that is walked and as the grid that shows where the item lies, so no small item is lost between two large ones.
  Since [#6576](https://github.com/Simarglok/arcanum-steamwoven/issues/6576) the prototype walks the grid as well.
- **Costs to build:** the display of the buttons with its layer, names written at the objects without covering each other, the table pages. No wheel and no panel; fewer parts than the other two.
- **Keeps of the original:** dialogue as it is, the line over the speaker and the answers in a band; the text under the mouse, which comes by itself for the target in focus; the weapon made ready first and then used.
- **Weak:** it has to be learned. In calm play nothing shows which slot lies where until LT is touched, and under LT even A and B mean slots. The menu of the target takes two presses (D-pad up, X), and in a turn LT before them. The companions' health is not always in
  view. In a crowd the names at the objects can cover each other, so the list on LB and RB is needed as well.

## Compared

Counted on the button maps, from the world with a target in focus and wheels and bar in their first position; a push of the stick and a step of the D-pad count as one press.

| Task | 1. Wheels | 2. Bar | 3. Buttons |
| --- | --- | --- | --- |
| Slot 1 | 3 | 2 | **1** |
| Slot 10 | 4 | 7 | **2** |
| The last action again | **1** | **1** | 2 |
| Open the spells or the bag | 3 | 1 to 5 | 1 to 5 |
| Plain attack in a turn | 1 | 1 | 1 |
| Called shot at the head | 3 | 3 | 3 |
| End the turn with points left | 2 | 2 | 2 |
| All companions: stay close | 3 | **2** | **2** |
| Talk to the third thing nearby | 3 | 3 | 3 |

| | 1. Wheels | 2. Bar | 3. Buttons |
| --- | --- | --- | --- |
| World covered while exploring | 9 % | 23 % | **5 %** |
| World covered while choosing a slot | 47 % | 23 % | **14 %** |
| World covered in a turn, attack | 23 % | 29 % | **17 %** |
| World covered in dialogue | 31 % | 49 % | **24 %** |
| World beside bag, sheet, spells | none | **a third to a half** | none |
| What has to be learned by heart | **little** | **little** | ten places |
| Things chosen at the same time | 1 | 2 | 1 |
| Parts to build beyond the common ones | a wheel, pages | bar, panels, moving view | button display, names, pages |
| Suits real time as well | poorly | poorly | **best of the three** |
| Nearest relatives | Baldur's Gate 3, Pillars | Divinity: Original Sin 2, Rogue Trader | Diablo II: Resurrected |

"The last action again" on the bar counts one press because the bar stays on the slot used last.

## Recommendation

Concept 3. The reasons are our conclusions:

1. **It fits what Arcanum is.** The player leads one hero, companions act by themselves, and there are exactly ten slots: four buttons and six behind LT hold them all. Wheels and bars serve games with a party of four and dozens of abilities each.
2. **The nearest case went this way.** Diablo II: Resurrected is also an old mouse game with a shaped bag; it puts six abilities on buttons and six more behind a trigger ([references](references.md)).
3. **The world stays in sight** on seven inches, in calm play and in a fight.
4. **It has the fewest new parts**, and tables that only the D-pad crosses are the simplest focus to test.

Its price is learning. The [decision](#decision) answers it with the near slots always in view; the prototype should test first whether that is enough in the first hour.

## Decision

Concept 3, 2026-12-27: the coordinator's own decision, under the owner's word of the same day that leaves the choice for the gamepad to the coordinator. **The owner looks at the pictures on 2026-12-28 and may change it.** The reasons: one hero with exactly
ten slots, the shortest way to each of them, the least of the world covered, one focus at a time.

Six changes mend its weak sides. They are part of the decision, but **the layouts do not show them**; the prototype carries them.

1. The four near slots stand in view with their names all the time. A setting hides them outside a fight, as they are drawn now.
2. The companions' portraits with their health stand small at the left edge above the hero's bars, as in concept 1, whenever somebody is hurt or a fight goes on.
3. The menu of the target opens in two ways, neither of them the only one: D-pad up and X (in a turn with LT, since D-pad up aims there), or A held on the target (within the [0.5 s of the rules](rules.md#holds-chords-and-sticks)).
4. The tab "Worn" of the inventory shows the body with its nine places, as in concept 1, in place of the list.
5. A second tap on LT closes the layer that a tap has opened. B is a slot while the layer is open, so the display says how to close it.
6. The list of nearby things of concept 1 stands beside the names when more than six are in reach or their names would cover each other.

After the owner had played the prototype (2026-12-28) a seventh came: the focus walks the things in the bag's grid too, not the list alone ([how](prototype.md#the-bag-list-and-grid)). The layouts do not show it either.

The world covered by concept 3 grows with the first two changes; the numbers above are those of the layouts as drawn.

## Measured

Counted by the script inside each file (key M) on 2026-12-27, all 39 screens at 1920 × 1080. The size of a text is the height from a tall letter to a hanging one, as [rules](rules.md#text) count it.

| | 1. Wheels | 2. Bar | 3. Buttons | Rule |
| --- | --- | --- | --- | --- |
| Smallest text (only the letters in the signs of the sticks) | 18.3 px | 18.3 px | 18.3 px | 18 |
| Labels, numbers, prompts | 22.1 px | 22.1 px | 22.1 px | 22 |
| Descriptions | 24.1 to 27.4 px | 24.1 to 27.4 px | 24.1 to 27.4 px | 24 at least, 26 wanted |
| Lines and answers in dialogue | 27.4 and 26.1 px | 27.4 and 26.1 px | 27.4 and 26.1 px | 26 |
| Titles | 34.7 px | 34.7 px | 34.7 px | 34 |
| Smallest touch target | 48 px, 3.9 mm | 48 px, 3.9 mm | 48 px, 3.9 mm | 48 |
| Touch targets measured | 247 | 374 | 285 | |
| Lowest contrast (names of what is not learned yet) | 5.2 : 1 | 5.2 : 1 | 5.2 : 1 | 4.5 : 1 |
| Text outside 96 px at the sides and 54 px above and below, cut, or on the bare world; targets over each other | 0 | 0 | 0 | 0 |

Not met or not shown:

- The [88 px wanted](rules.md#touch) for answers, tabs and the buttons of a box are not reached: most answers are 56 to 60 px high, tabs 50 to 56, the buttons of a box 60. The 48 px that hold for everything are.
- Lines stand 1.1 to 1.4 of the letter size apart, not 1.5. Text at 125 and 150 % was not drawn.
- A real pad and the handheld itself were not tried with these layouts, only keys, touch and a simulated pad in Chrome. The [prototype](prototype.md) was played on the handheld.

## What the prototype has to settle

The [prototype](prototype.md) of [#6431](https://github.com/Simarglok/arcanum-steamwoven/issues/6431) answers these on paper and asks the owner about them in its game menu.

- **Path and points before a move.** One source describes them on a pad, the console help of Divinity: Original Sin 2 ([references](references.md)); we read its text and saw no picture. Our game draws no path today, so this is new work in every concept.
- **Trade.** No source shows it on a pad, and it is not drawn here. Its two bags are the hardest screen of all three concepts.
- The list of messages is not drawn: concept 2 has it on View, in concepts 1 and 3 it is a part of the logbook page.
- The world map, the logbook, schematics, the quantity box and the menu of the target follow the frame and are not drawn here.
- Walking or running by the tilt of the stick is drawn; Diablo II gave that up for a switch.
- The numbers in the layouts (chances, damage, costs of spells) are examples. Steps of 2 points, 4 for a spell, skill or item, and the points of an attack follow the [rules of the round](../../world/turn-based-round-runtime.md).
