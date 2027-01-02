# Our screens and actions: keep, adapt, replace

Part of the [gamepad interface concept](README.md), [#6418](https://github.com/Simarglok/arcanum-steamwoven/issues/6418), 2026-12-27, read on `origin/main` at `c96dcfd5d`. **Concept: nothing here is implemented**, except what
[what the pad does today](#what-the-pad-does-today) names.

- **Keep**: the picture and the places stay; focus and prompts are added.
- **Adapt**: the same content and the same rules, laid out anew.
- **Replace**: another way to do the same thing. The rules of the game do not change.

**The split is the owner's decision of 2026-12-27** (accepted as proposed by the coordinator). Rows marked **+** were not named in that table; their proposal is ours [O] and follows the nearest row that was. The reading of the code gave no reason
to move a row. All reasons are our conclusions [O]; where one rests on another game, [references](references.md) and [rules](rules.md) hold the source. The layouts themselves are [#6419](https://github.com/Simarglok/arcanum-steamwoven/issues/6419).

## What holds for every screen

- **One frame.** LB and RB change the screen, B goes one step back, the prompts stand in one place, the focus is remembered.
- **One window at a time** is a rule of the [mode stack](../../architecture/interface-modes.md): only a target choice, the quantity box and an order to a follower lie over another. The frame changes the window; it does not open two.
- **Time.** By the original's rule only the game menu with its save and load lists stops time ([clocks §3.4](../../architecture/clocks-frame.md)); every other window lets the world run. With the pad's interface the option Pad Pause stops it under windows, wheels and target choices, but not under a talk
  ([#1375](https://github.com/Simarglok/arcanum-steamwoven/issues/1375)). A round of turn-based combat stops the game's time by itself.
- **Text.** At 1920 × 1080 the usual font of the kept windows has a nominal 21.6 px; the exceptions are named in the row ([rules](rules.md#text)).
- **Both rule modes, HD on and off.** The pad's screens show the state and send the same commands. Where a rule differs by mode the rule answers, not the screen ([rule modes](../../world/rule-modes.md)).

## Screens

| Screen | Shows, with its limits | Original's rules it depends on | Proposal | Reason |
| --- | --- | --- | --- | --- |
| **+** Launcher | Game folder, Steam copy, HD, monitor, settings; opens before the packaged game when needed or with Shift held | None | **Keep** | Lists and buttons, but it takes no pad input at all today, so a handheld player cannot pass it. The handheld programme wants play with the pad alone [R], and Baldur's Gate 3 is blamed for this fault on the ROG Ally [R] |
| Main menu, game menu | Text buttons | The game menu stops time | **Keep** | A vertical list of large words is already a pad's screen |
| Options | Pages Game (9 lines), Video (6, with Pad Margin), Sound (4, with Evidence Log), Controls (8) and Gamepad (8: Pad Text, Walk and Run, Answers Wait, Answers, Near Slots, Empty Slots, Stick Walks, Theme) | Values are saved with the settings; the rule mode is one line | **Keep** | Lists and sliders. Left and right are missing for the pad today |
| Save and load | 11 rows shown, picture, description, delete | Time stands; the description is typed | **Keep** | A list. Needs an on-screen keyboard, or a name made by the game when nothing is typed |
| Yes/no box; also the quit question and the notice of an unusable HD pack | Text, accept, cancel | Holds all input | **Keep** | Two answers: A and B, focus locked in the box |
| **+** New character: ready heroes, name and portrait, editor | Portrait, arrows, typed name; then the character sheet | Points and backgrounds as the original gives them | **Keep** the first two; the editor goes with the character sheet | Few elements. The name needs an on-screen keyboard |
| **+** Opening shop | The trade window before the game begins, without the round view of the world | The trade rules | **Adapt** with trade | The same window |
| Sleep and wait | 8 lengths: 1, 2, 4, 8, 24 hours, until 07:00, until 20:00, until healed; waiting in a town has the first 7 | The game jumps in steps of an hour; some places refuse | **Keep** | A list of eight lines |
| Fate points | 12 fates; a press arms one for a point, a second press takes it back. The full heal acts at once and cannot be taken back | 0 to 100 points; one armed mark for each of the 11 others | **Keep** | A list of twelve. The full heal needs its own warning, since the second press does not undo it |
| Reading: book, note, newspaper, telegram, plaque, picture | A book shows two pages; the others one sheet | The original's page breaks come from the height of the text in pixels | **Keep** | It is a picture to look at. Open: the text size. The newspaper (16.2 px) misses the 18 px, the small print of the telegram (10.8 px) also the 14; a second view with plain large text settles it and leaves the page breaks alone |
| Death screen, slides, movies | One picture; in Steamwoven the death screen then asks to load the last save | The Original rules go to the main menu | **Keep** | Skip and answer only; both work with A and B today |
| Dialogue | The line of the other over their head; a band with at most **5** answers in rows 16 high (of 600) | Script order; the search stops at the fifth answer whose conditions hold; some answers show a skill or a price | **Adapt** | A vertical list in reading size on a plate. The answers take no press for a moment after a new line: in Pathfinder a tap chose by accident [R]. A wheel does not fit whole sentences |
| Logbook | 7 parts: rumours, quests, reputation, blessings and curses, kills and injuries, background, keys; two pages | Order, colours and struck-out lines are the original's | **Adapt** | Parts on LB and RB; a list beside the open entry instead of turning pages. Large sets need a second way in (XAG 112 [R]) |
| World map | The map in two scales, up to **30** points of the way, known places, notes; travel | Points are joined by straight lines, a blocked line is refused; deleting a middle point has a flaw kept in Original; no zoom under way | **Adapt** | A list of known places beside the picture sets the point; the stick moves a cursor for a free one. A map needs a list too (XAG 112 [R]) |
| Town map | The town, up to **6** points, notes | A path must exist to each point; walked, not travelled | **Adapt** | As above |
| Character sheet | Attributes, derived values, resistances, portrait; 4 tabs: skills (4 groups of 4), technology (8 disciplines of 7 degrees), spells (16 colleges of 5), automatic levelling | Costs, limits and requirements of the original; points are spent with + and − | **Adapt** | The four parts on LB and RB. A fixed panel explains the focused line, which the mouse gets from hovering |
| **+** Sheet of another person or a follower | The same sheet, to look at | No points can be spent by the player | **Adapt** with the sheet | The same screen without + and − |
| Inventory | Grid of **10 × 12** cells with shaped items, 9 places on the body, gold, arrows, bullets, charges, fuel, weight, load, speed; boxes to use and to drop | An item's shape comes from its picture; its place is saved; wear rules; the load slows the hero; a held item can be thrown or put on a shortcut | **Replace** | The mouse carries things; a pad should not have to. The grid and its rules stay. Focus goes from item to item and reaches each; a fixed panel shows and compares; a filtered list is the second view of the same bag, right and left lead from one to the other, a step in the grid goes to the next thing on that side, and one press takes a thing up ([how](prototype.md#the-bag-list-and-grid)); sorting only on request. Diablo II dropped both the pure list and the forced sorting [R] |
| **+** A follower's inventory | The trade window with free exchange (entry "Inventory" of the follower menu) | Refused for summoned, mind-controlled and some others | **Adapt** with trade | Two sides, no price |
| Trade | The merchant's **10 × 7** cells, scrolled, or their body; the hero's grid; line with the price; follower change. The gamble box: a merchant's item laid on it is staked for its price | Price by skill and reaction; what a merchant refuses; a follower's goods; the gamble has its own check, a limit of price, and is won or lost by skill | **Adapt** | One screen with two sides for all exchange: one press moves, the trigger changes the side, the focus stays. The price stands beside the focused item, and the gamble is an entry in its menu with a confirmation. No game's layout for a pad was found, so the prototype decides |
| Loot: body, chest, pile | **10 × 8** cells, scrolled, or the body's nine places; "take all"; the hero's grid | Load can refuse; taking may be theft; what lies in a pile decays | **Adapt** | The same screen; "take all" gets its own button |
| Stealing | The same without "take all" | Each item is **one attempt**, with its own chance and its consequences; planting is the same the other way | **Adapt** | The same screen, but one attempt needs a clear confirmation and never a quick move of several |
| **+** See Contents (spell) | The same, only to look | Nothing can be taken | **Adapt** | The same screen without actions |
| Identify and repair by a townsperson | The hero's bag; the price of the item pointed at | Price rules differ between the modes for one case (`ServiceKeepsStalePrice`) | **Adapt** | The same screen: choose from the list, price beside it |
| Schematics | 8 disciplines, 2 lists (learned, found), one schematic on a page, 2 components | Skill and components decide; a follower may be the builder | **Replace** | Paging through single sheets hides what can be built. A list with its state beside the sheet of the focused one |
| Quantity box | A number typed on the numeric keys, accept, cancel | 1 to the size of the stack | **Replace** | A pad has no digits. A stepper: left and right by one, up and down by ten, one button for all |

## The HUD

| Part | Shows, with its limits | Original's rules it depends on | Proposal | Reason |
| --- | --- | --- | --- | --- |
| Top strip | Buttons of the windows; **5** places of maintained spells; the clock: a strip of sun and moon with a needle, and the pointer entering it writes time and date | A click on a place ends the spell; the place is given in order; the clock shows the game's time | **Replace** | A row of buttons for a pointer. The windows come from the frame; the spells become signs with an entry to end them; the time of day stays in view and the frame shows time and date |
| Bottom strip | Health, fatigue, poison, experience, the counter beside the weapon (ammunition, mana or gold), buttons; the fate points and the lights of four buttons are on the top strip | Values only | **Replace** | It lies in the unsafe edge of a television and takes a quarter of the height. The values stay always in view, small |
| Shortcut slots | **10** saved places, 2 last actions, count of the item, spell cost | Kept in the save, shared with mouse and keyboard | **Replace** | The same ten records, never fewer: Dragon Age cut twelve to six and was blamed for it [R]. Ten do not fit one wheel of 8, so the layouts have to split them |
| Spell pane | **16** colleges of **5** spells; only known ones | The chosen college is saved; cost, maintained or not | **Replace** | A page: colleges as a list, five spells beside it, the explanation in the panel. No wheel holds 16 × 5 |
| Skill pane | **4** skills: prowling, pick pocket, disarm traps, repair | Prowling is a state; two ask for a target; repair opens the bag | **Replace** | Four entries fit a wheel or the menu of the target |
| Spells of the held item | **5** places, charges | Charges or the hero's own fatigue | **Replace** | Goes to the same page as the spells |
| Message window | The last **10** messages of at most 199 letters; explanations while hovering | A repeated message is not stored; the order to a follower is typed here | **Adapt** | A short line in play, the list on a screen of its own. The explanations go into the panels |
| Combat lamps, turn button | **20** lamps: points left, cost, what is missing; more than 20 points are not shown. An approach is counted in a straight line, so its cost is an estimate. In Steamwoven the order of turns, 8 rows and "+N" | Cost of each action; a round's turn; the original shows no order | **Adapt** | They are the heart of combat with a pad and stand beside the target, with the number written out. The turn is not ended by accident |
| Follower frames | **6** shown, arrows from the seventh on (at most 7 by charisma, forced ones besides); health, fatigue | Their order; who can be ordered | **Replace** | Arrows are for a pointer. A row of all, chosen with one button |
| Follower menu | **8** entries: walk, attack, stay close, spread out, back off, wait, inventory, sheet | "Wait" is refused for a mind-controlled one, "inventory" for some; walk and attack ask for a target | **Replace** | Eight entries are one wheel. Whom the order is for, one follower or all, is chosen before the wheel opens |
| Hover window | Name and lines of what is under the pointer | What the original tells about a creature, thing, door | **Replace** | There is no pointer. The label of the chosen target says it |
| **+** Texts over heads, damage numbers, life bars | At most **8** bubbles | Duration and speed are options | **Keep** | They belong to the world and need no input. Text size and plate follow the [rules](rules.md) |
| **+** Bug report, the owner's check list (Ctrl+Q), diagnostic palette, performance figures | Tools of the project | None | **Keep** | Not part of the game. The report needs the on-screen keyboard; today a pad opens the palette with the Menu button, which has to go to the game's menu |

## Actions in the world

| Action | With the mouse or a key | Original's rules it depends on | Proposal | Reason |
| --- | --- | --- | --- | --- |
| Walk | Click on the ground; the hero finds the way | Steps from cell to cell; a step costs points in a round | **Keep** the stick, which walks the hero today | Praised in nearly every port [R]. In a round see "move in a round" |
| Run | Ctrl and click; Num Lock; option Always Run | In combat running costs fatigue; who prowls does not run, except a master of prowling | **Replace** | A switch or the full tilt of the stick. Diablo II found the tilt too inexact and took a switch [R] |
| Talk, take, open, use, search | Click on the thing | The hero walks up by himself; theft and locks have consequences | **Replace** | The nearest thing in front gets a name and A; a list of all around for crowded places. The choice stays when the stick is let go |
| Examine | Hover | What the original tells | **Replace** | The label of the target, more on X |
| **+** Combat mode | R | Changes what a click means | **Replace** | One button; the target's prompt then says "attack" |
| Attack | Combat mode, click on a living one that is no follower | Hit chance, reach, line of fire | **Replace** | Next and previous enemy, chance and cost before A |
| Called shot at head, arms, legs | `,` `.` `/` held while clicking | A penalty for each part | **Replace** | Two inputs at once are against [the rules](rules.md#holds-chords-and-sticks). A choice of the part at the chosen enemy |
| Forced attack on things | Alt and click in combat mode | An attack on one's own follower is refused in our game: not built yet | **Replace** | An entry in the target's menu |
| Act without walking up | Shift and click | Out of reach it refuses; the modes differ on whether the turn is lost (`RefusedApproachEndsTurn`) | **Replace** | An entry in the target's menu; a doubt about reach is shown before the confirmation |
| **+** Draw a thing or a body nearer | Alt and click outside combat | A loose item or a dead body within one cell comes to the hero's cell; no points | **Replace** | An entry in the target's menu |
| Throw | Take the item in the bag, let it go on the round view, click in the world | The thrown range of the item; a stack asks how many; in a round it costs 2 points in Steamwoven, none in Original | **Replace** | "Throw" in the item's menu, then the choice of a target |
| Spell or item on a person or thing | Choose, then click; Shift: on oneself; Alt: also the party | The kinds of target a spell allows; the choice stays open after the cast | **Replace** | The same choice of target as for the attack, "myself" as an entry. The party is protected by the same rule, with a switch to lift it |
| Spell on the ground or an area | Choose, then click | Radius, reach, line of sight | **Replace** | A mark moved by the stick, starting at the nearest target; the area is drawn before A |
| **+** Spell on an item in the bag | Opens the bag with the target cursor | Only items the spell allows | **Replace** | The bag opens with only these items lit |
| Skill on a target | Skill pane or slot, then click; Ctrl: no help of a better follower | Chance and consequences; the best follower may act | **Replace** | An entry in the target's menu, with who acts |
| Prowl | Skill pane | A state that is saved; below expert the hero walks slower, only a master can run | **Replace** | One switch, a clear sign while it lasts |
| Shortcuts, repeat the last action | 1 to 0, A; Ctrl and a digit sets, with Shift clears | The ten saved places | **Replace** | See the slots |
| End a maintained spell | Click on its place | The five places | **Replace** | See the top strip |
| Orders to all followers | F1 to F5, F6 in Steamwoven, or typed | Within 10 tiles; walk and attack need a target | **Replace** | The follower wheel with "all"; typing stays possible with a keyboard |
| Move in a round | Click; the lamps show the cost for what the pointer is on | A walked cell costs 2 points, a run one 1; more than the points left costs fatigue. **The path is not drawn today** | **Replace** | Mark, path, cost, confirm: the way of Divinity 2 [R]. The drawing of the path does not exist for the mouse either, so it is new work |
| End the turn, turn-based on and off | E or the button; Space | A turn cannot be ended while something moves | **Replace** | Two separate inputs, the end of the turn with a short hold or a second press |
| Camera | Arrows or the edge of the screen; Home centres | How far the view may leave the hero | **Keep** the right stick and the triggers, which move and zoom it today | A press of a stick centres it. Whether the triggers stay for the zoom is for the layouts |
| Open a window, quick save and load | Letters; F7, F8 | Some refuse, for example the world map in combat mode | **Replace** | One way into the frame that opens on the last screen; quick save in the game menu |

## What the pad does today

With a pad in hand the game has the [interface built from these pages](../../input/controller-schemes.md#the-gamepad-interface-arc-gpad-6592). What follows holds with Controls: Original Windows, and was the state before it. Read in `src/Arcanum.Input.Godot/GodotInputAdapter.cs`, `src/Arcanum.Godot/TerrainViewerWorld.cs`, `src/Arcanum.Godot/Input/TerrainViewerStickWalk.cs` and the windows' own files:

- The left stick walks the hero through the game's own walk, the right stick moves the view, the triggers zoom. With the pad's own interface the triggers do other things.
- In the windows A accepts and B closes. The D-pad moves the focus up and down in inventory, trade, services, reading, sleep, dialogue, menus and the save list; sheet, schematics and world map have no focus to move. Left and right do nothing. LB and RB turn the logbook's pages.
- In the quit question A answers yes and B no. In the notice of an unusable HD pack A continues with the original graphics and B closes the game. The pad does nothing behind these two boxes ([#6428](https://github.com/Simarglok/arcanum-steamwoven/issues/6428)).
- Menu opens the diagnostic palette when no window is open.
- In the world A does nothing: no target, no talk, no attack, no window can be opened.
- Built beneath it: recognising the device in hand, the signs of five families of pads, a prompt line, the settings and the test log ([controller schemes](../../input/controller-schemes.md)). The schemes A, B and C were never built and are gone. With Original Windows the pad gets no prompts.

## What a new layout must not lose

| State | Where it is described |
| --- | --- |
| The place of each item in the 10 × 12 grid, the 9 places on the body, the load | [inventory](../../world/inventory-runtime.md), [equipment](../../world/equipment-runtime.md) |
| The held item and when it goes back | [mode stack](../../architecture/interface-modes.md) |
| The ten shortcuts, two last actions, the chosen college, the order of maintained spells | [spell casting](../../world/spell-cast-host.md) |
| Order and number of answers | [dialogue](../../scripting/dialog-conversation-runtime.md) |
| Order, colours and page breaks of logbook and books | [windows](../original-windows.md), [reading](../../world/reading-window-runtime.md) |
| Points of the way on both maps | [travel](../../world/world-map-travel-runtime.md) |
| Points of a turn, their preview | [round](../../world/turn-based-round-runtime.md) |
| Followers, their order, the orders | [orders](../../world/companion-orders-runtime.md) |
| Armed fates | [fate points](../../world/fate-points-runtime.md) |

## Open for the layouts

1. How ten shortcuts are reached with at most 8 entries in a wheel and no required chord.
2. Whether the triggers zoom or open the wheels of abilities and followers. In the games read, a trigger mostly opens something.
3. Whether books get the second view with plain large text at once or later.
4. How trade looks with two grids at reading size. No source shows it.
