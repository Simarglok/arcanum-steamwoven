# The gamepad interface in the game: what is there, what is missing, what is built

Part of the [gamepad interface concept](README.md), [#6577](https://github.com/Simarglok/arcanum-steamwoven/issues/6577), 2026-12-29, read in the code of `origin/main` at `607e21b56`. **Built so far: the frame of [#6592](https://github.com/Simarglok/arcanum-steamwoven/issues/6592) ([how](../../input/controller-schemes.md#the-gamepad-interface-arc-gpad-6592)), its canvas, [#6639](https://github.com/Simarglok/arcanum-steamwoven/issues/6639) ([how](../../input/controller-schemes.md#the-canvas-arc-gpad-6639)), the talk, [#6597](https://github.com/Simarglok/arcanum-steamwoven/issues/6597) ([how](../../input/controller-schemes.md#the-talk-arc-gpad-6597)), the choice of a target, [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) ([how](../../input/controller-schemes.md#the-choice-of-a-target-arc-gpad-6610)), the map of the land, [#6620](https://github.com/Simarglok/arcanum-steamwoven/issues/6620) ([how](../../input/controller-schemes.md#the-map-of-the-land-arc-gpad-6620)), the frame of the pages with the list, the quantity box and the logbook, [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) ([how](../../input/controller-schemes.md#the-pages-the-list-the-quantity-box-the-logbook-arc-gpad-6603)), and the menus and questions of [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) ([how](../../input/controller-schemes.md#menus-saves-and-questions-arc-gpad-6598)), reading, [#6607](https://github.com/Simarglok/arcanum-steamwoven/issues/6607) ([how](../../input/controller-schemes.md#reading-arc-gpad-6607)), the HUD, [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599) ([how](../../input/controller-schemes.md#the-hud-arc-gpad-6599)), and the target in the world, [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595) ([how](../../input/controller-schemes.md#the-target-in-the-world-arc-gpad-6595)).** The owner on 2026-12-28, after playing the
[prototype](prototype.md): «Давай делать в игре по этому прототипу, только не забывай перепроверять что реально есть в игре».

How to read it: every row names the function that does the thing **today**, read in the code. The prototype gives the look and the way of the hand; **where it says something else than the game, the game's rule wins**, and the row says so.

| Word | Meaning |
| --- | --- |
| **there** | The game does it; the pad calls the same function |
| **bound to the pointer or a key** | The game does it, but the function reads the mouse or the keyboard. It gets a parameter; mouse and keyboard keep their behaviour |
| **differs** | The prototype shows another rule or number. The game's stands |
| **missing** | Searched for in `src/` and not found. New work of the interface, or left out |

Folders: G is `src/Arcanum.Godot`, W `src/Arcanum.World`, P `src/Arcanum.Presentation`, S `src/Arcanum.Session`, R `src/Arcanum.Simulation`, I `src/Arcanum.Input`.

## The world and its targets

| Part of the prototype | In the game today | What is built | Issue |
| --- | --- | --- | --- |
| Walk with the stick | **There.** `ApplyStickWalk` (G `Input/TerrainViewerStickWalk.cs`) sends `WalkRequest` with `Held`, eight directions, again every 250 ms; `ReleaseWalkRequest` at the end | Nothing new | [#6596](https://github.com/Simarglok/arcanum-steamwoven/issues/6596) |
| Walk or run by the tilt; or a switch on the left stick | **Built with #6596** ([how](../../input/controller-schemes.md#the-sticks-in-the-world-arc-gpad-6596)). Before it the stick always sent `Ctrl: false`, so `HeroInputRules.AlwaysRun` (R `Goals/HeroInputRules.cs`) decided by the option Always Run and Num Lock alone | The tilt chooses the gait through the same request. Load, prowling and the fatigue of a run in a fight stay the game's | [#6596](https://github.com/Simarglok/arcanum-steamwoven/issues/6596) |
| Camera and zoom | **There.** Right stick `CameraPan`, triggers `ZoomDrive` (I `InputState.cs`), carried out in `ApplyWorldObservedFrame` (G `TerrainViewerWorld.cs`); centre on the hero: `CentreGameViewOnHolder`, key Home | **Differs:** the triggers become slots. The right stick pans; pressed it goes to the next step of the zoom, held it centres | [#6596](https://github.com/Simarglok/arcanum-steamwoven/issues/6596) |
| The thing in front gets the focus | **Missing.** The game knows only what lies under the pointer: `AreaObjectAtScreen` (G `Interface/TerrainViewerAreaHover.cs`) over `AreaHoverIndex.Pick` | A chooser without Godot by distance and facing, sticky as in the prototype. Its candidates are only what a pointer could name now: `AreaHoverIndex.Bodies` through `AreaPointerPick.Accepts` and `AreaPickSparing.Spared` (W `Interface/`), on the screen, within 5 steps. **So a hidden creature or a trap that nobody has seen never gets a name** | [#6594](https://github.com/Simarglok/arcanum-steamwoven/issues/6594) |
| Name at the target, text of the label | **There.** `AreaHoverIndex.Name` (an NPC the hero has not met has its other name), the lines from `DescribeObject` (G `Interface/TerrainViewerAreaHoverWindow.cs`) and `AreaHoverWindow` (P); the examine script may keep it silent | Taken as it is. **Differs:** the prototype writes health as a number and small stories; the game shows what its hover window shows | [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595) |
| Mark on the ground, sign on the thing | **Built with #6777.** `SyncHoverRing` (G `Interface/ViewerHoverRing.cs`) takes the key of the pointer or, with the pad, of its target; things without a ring are drawn brighter. From #6595 to #6777 the pad drew a plain ring of its own | The original's ring at the pad's target; at a thing its lower ring in white | [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595) |
| A does the usual thing: talk, open, take, search, use, attack | **There since #6593.** `AreaObjectPress` (W `Interface/`) acts on a key: `PressByKey`, and `WouldDo` says beforehand what the press would do; the mouse finds the key and calls the same `Press`. Behind it stands one request without a point: `ObjectClickRequest(target, Alt, Shift)` to `HeroRequestHost.Apply` (W `Goals/HeroRequests.cs`), and `HeroClickRules.Decide` (R `Goals/HeroClickRules.cs`) decides | One press on an object by its key, for mouse and pad alike; the mouse finds the key by its point and goes on as before. The word of the prompt comes from `HeroClickRules.Decide` with the facts of the press, so it never promises another thing than A does. **Not from the hover:** `AreaHoverDecision.Decide` (W) says "walk" at a plain door and "talk" at a person who already attacks the hero. The refusal to attack a companion without the left Alt lies in `AttackCritterClick`, and `WouldDo` asks it beside the rules | [#6593](https://github.com/Simarglok/arcanum-steamwoven/issues/6593), [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595) |
| The hero walks up by himself | **There.** The goal table: `AreaHeroRunsHost` (W `Goals/`); talk from less than 5 cells, a chest or a body from the next cell, a thing on the ground from its own cell | Nothing new | [#6593](https://github.com/Simarglok/arcanum-steamwoven/issues/6593) |
| Next and previous target | **There since #6595.** `PadTarget.Step` | Over the same list | [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595) |
| B drops the target; it stays dropped until the hero moves | **There since #6595** (`PadWorldPage.GoBack`), a matter of the interface alone. The game's right button stops the hero and turns him: `StopRequest` | B drops the target; while the hero walks by himself it stops him first | [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595) |
| Names or list of what is near, filters | **There for the pad since #6600** (`PadNamesPage`). No key of the original shows names (searched for reveal, highlight all, nearby) | The list of the chooser. The filters go by the kind of object: people, things, doors and chests | [#6600](https://github.com/Simarglok/arcanum-steamwoven/issues/6600) |
| Prowl, on the left stick | **There.** `ToggleHeroConcealment` (S `Skills/GameSessionStealth.cs`), saved | Called as the skill bar calls it | [#6596](https://github.com/Simarglok/arcanum-steamwoven/issues/6596) |

### The menu of a target

| Entry | In the game today | What is built |
| --- | --- | --- |
| What A does | As above | The same call |
| Look closely | **Built (#6602).** The game has no action "look"; its text is the hover window | The entry shows that window's text and nothing more |
| Pick the pocket | **Built (#6602)** on `PickPocketOn(key)` (G `Skills/TerrainViewerAreaPickPocket.cs`), the function behind the armed press. Always the hero | **Differs:** no companion does it. The chance differs with each thing, so it stands on the [next screen](#talk-trade-search), not here. In a round as in the game, for 4 points |
| Pick the lock | **Built (#6602)** on `PickLockOn` (G `Locks/TerrainViewerAreaPortals.cs`), the function behind the armed press, down to `LockpickRequest`. With the option Follower Skills the best of the party does it: `HandOverLockpick` (G `Skills/ViewerFollowerSkills.cs`) | The entry stands only while the hero holds lockpicks (`AreaInventoryHost.FirstLockpicks`). The [chance](#chances) is that of whoever will act. Who acted is said by the follower afterwards, as now; "I do it" (left Ctrl) is a second entry |
| Disarm the trap | **Built (#6602)** on `DisarmOn` (G `Traps/TerrainViewerAreaDisarm.cs`), the function behind the armed press, only on a trap the party knows | **Differs:** in the prototype it needs no target. The entry stands at a thing with a known trap, with its [chance](#chances) |
| Break it open, attack it | **There.** `AreaObjectAttackClick(key, shift)` (G `Combat/TerrainViewerAttack.cs`), in combat mode with Alt | The entry readies the weapon first, as the player would. One action; "loud" is not a rule of the game and goes |
| Attack a person | **There.** `AttackCritterClick(target, keys)` | Anybody can be attacked, not foes alone. A person who is no foe and a companion (the game asks for the left Alt) come with a question: a question of the pad, no rule |
| Draw it nearer | **There.** Alt and click: `ImmediateAction` and `AreaHeroPull` (W `Combat/`), one cell, out of combat, a loose thing or a body | The same |
| Without walking up | **There.** `Shift` of the request. Out of reach in a round the turn may be lost: `RefusedApproachEndsTurn`, by rule mode | The entry is grey out of reach, so the pad never loses a turn by it |
| Orders | See [companions](#companions) | **Built:** "Give an order" at a companion leads there with this one chosen |

Issue [#6602](https://github.com/Simarglok/arcanum-steamwoven/issues/6602). A held opens the menu, X only at the [names](#the-world-and-its-targets), because in the world X is the first of the slots ([prototype](prototype.md)). In a round the prototype shuts nearly everything. **The game wins:** a thing is picked up for 1 point, a chest, body or door used for 2 (`ActOnInventoryTarget`, `UseObjectCost`), so these entries stay and show their points. In combat mode the pointer sees through the dead and the companions unless Alt is held (`AreaHover.PickSeesThrough`), so the list of the pad is asked as with Alt, and only the press on the dead goes with Alt: at a chest or a door Alt means attack.

## Chances

Owner decision 2026-12-29: «Если проценты есть в коде игры то добавляем их, это полезное оказуаливание». What the rules work out as a number before the roll is shown, from the same function that then rolls. **Steamwoven shows all of the table; Original only what the original shows, the chance of a
blow on its combat panel**, by a named switch of its own in [rule modes](../../world/rule-modes.md) (the split is the coordinator's decision). [#6601](https://github.com/Simarglok/arcanum-steamwoven/issues/6601) is the one place that answers; the screens only ask it.

The common check is `SkillCheckRules.Run` (R `Skills/SkillCheckRules.cs`): a roll of 1 to 100 plus the difficulty must not go over the effectiveness, so the chance is the effectiveness less the difficulty, from 0 to 100. A fate point armed for the skill makes it sure. The place to ask is `GameSessionOwner.Chances` (S `Skills/ActionChances.cs`), for a spell
`SessionSpellCaster.ResistChance` (S `Magic/SessionSpellCasterChances.cs`); both answer nothing under the Original rules but the panel's number for a blow. The fate point "spell at maximum" makes no spell sure: the target can still
resist, so the answer stays a percentage that counts what the point changes.

| Action | Is there a number before the roll | What the pad shows |
| --- | --- | --- |
| Pick a lock | **Yes, and it can be asked:** `QueryPickLockScore` (S `Skills/GameSessionFollowerSkills.cs`), hero and companion. A companion picks with his own lockpicks, so he is asked with them and not with the hero's, as the choice of the best does | The percentage |
| Disarm a known trap | **Yes, and it can be asked:** `QueryDisarmScore` (same file). A master who fails without a critical failure rolls once more (`TrapRules.DisarmCase`), which the score leaves out | The percentage with the second roll |
| Pick a pocket, plant | **Yes, asked by `Chances.PickPocket`:** the request is `PocketRequest` (S `Skills/GameSessionPickPocket.cs`) against the victim's perception, with the size of the thing | The percentage for each thing |
| To be noticed at it | **Yes:** `PickPocketRules.Detection`: a critical failure always, any other only for the untrained, against the victim's perception out of 20; a master who plants never | A second percentage |
| Stake coins | **Yes, asked by `Chances.Stake`:** `GambleDomain.StakeRequest` (S `Skills/GambleDomain.cs`) against the merchant's level. The roll itself is **saved**, so the pad shows the chance and never whether this stake would win | The percentage |
| Heal with a healing thing | **Yes, asked by `Chances.Heal`:** `HealStep` (S `Skills/GameSessionHeal.cs`) | The percentage |
| Throw | **Yes, asked by `Chances.Throw`:** the check of the throwing skill in `ThrowHeroItem` (S `Combat/GameSessionHeroThrow.cs`) | The percentage; none for a throw at a thing, which always hits |
| Blow or shot at a creature | **Yes, shown today:** `QueryHeroAttackChance`. It counts neither an aimed part nor the foe's dodge nor a machine that fails | The panel's number; in Steamwoven with the aimed part |
| Blow or shot at a door, a chest, a thing | **No chance:** it always hits (`AttackResolver.Resolve`, R `Combat/`); only a machine that fails can spoil it | Nothing |
| Spell on somebody who can resist | **Yes, in two rolls:** `SpellResistanceRules.Resist` (R `Magic/`), 100 against the resistance, then 20 against a save. The forecast of the AI, `FailChance`, rolls itself and cannot be asked | The percentage that it is resisted, counted over both rolls; for a spell that then still works, because it does damage or is kept up, the word is "resisted in part" (less damage, or a dearer upkeep). Like the chance of a blow it lets the player guess at the foe's defence, no more |
| How much a spell harms or heals | **Yes, and without a roll for most:** `SessionSpellCaster.ForecastAmounts` asks the scale the cast uses, by the aptitude of this moment (ARC-GPAD-6920) | On the page of spells the amount now and the most, for example "Damage 21 (max 40)"; a kill in words. Its effects, creature, cost and upkeep too ([what a spell tells](../../world/spell-amounts.md), ARC-GPAD-6922). What the target takes off is not told |
| Repair with the skill | **No chance:** it always succeeds. How much it mends and what the thing loses for good are worked out by `ItemDurabilityRules` | Both amounts |
| Repair or identify by a townsperson, identify by a spell | **No chance:** it is done when paid or cast | The price |
| Build from a schematic, wear a thing, learn a spell or a degree | **A comparison without a roll** | Words: can, or what is missing |
| An answer in a talk | **A comparison:** the answer is offered or not | Nothing; that an answer was held back is not told |
| Prowl | **No chance:** `HeroProwlingMargin` lowers the perception of each who might see or hear | Nothing |
| Spot a trap | A roll, but to show it would tell that a trap is there | Nothing |
| Haggle | **No roll**, a price | The price |

For a chance of success the word is "sure" at 100 and "too hard" at 0; for being noticed or resisted it is "always" and "never". The strips and windows of mouse and keyboard stay as they are in both rule modes.

## Talk, trade, search

| Part of the prototype | In the game today | What is built | Issue |
| --- | --- | --- | --- |
| The line over the speaker, at most five answers | **There.** `DialogConversation.NpcLine` and `Options` (`src/Arcanum.Scripting/Dialog/DialogConversation.cs`), `Choose` in G `Dialog/AreaConversationPanel.cs` | The same conversation in our layout | [#6597](https://github.com/Simarglok/arcanum-steamwoven/issues/6597) |
| A tag at an answer: skill, price | **Missing.** `DialogOption` carries number, text and where it leads; what an answer needs decides only whether it is offered | **The game wins: no tags.** Nothing may be told that the original keeps silent about | [#6597](https://github.com/Simarglok/arcanum-steamwoven/issues/6597) |
| B goes to the answer that ends the talk | **Differs.** The end is not marked for sure: `DialogOption.Transition` tells `Exit`, `ScriptLine`, `FinalLine` and the windows, but a `Direct` answer may lead to a line that ends too | B goes to the last answer with `Exit`, `ScriptLine` or `FinalLine`; without one to the last answer. B gives none | [#6597](https://github.com/Simarglok/arcanum-steamwoven/issues/6597) |
| Answers take no press for a quarter of a second | **Missing** | An own rule of the pad with its own option; mouse and digits stay | [#6597](https://github.com/Simarglok/arcanum-steamwoven/issues/6597) |
| Menu in a talk, without saving | **There.** `OpenInPlayMenuOverWindows` (G `Menus/`) opens `InPlayLimited`: options, quit, continue | The same. **Differs:** loading is not offered there either | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) |
| Trade begins with an answer | **There.** Transition `Barter`, then `OpenBarter` (G `Items/TerrainViewerAreaBarter.cs`). **Differs:** the talk is over; when the trade closes the hero stands in the world, not in the talk | B leaves into the world | [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608) |
| Prices ahead, in every row | **There.** `AreaBarter.View()` (W `Items/AreaBarter.cs`) has a quote for each thing by `TradeRules.Price`. The original says it only at the pointer, in the merchant's words | The row shows the quote; the merchant's words (`Hover`) stand in the middle. **Differs:** "worth" and the rank of haggling go. The surcharge in per cent stands only with haggling trained, as `TradeLineRules.Markup` rules | [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608) |
| Why he refuses | **There.** `TradeRefusal` and the lines of `TradeLineRules` | His own words | [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608) |
| He has too little money | **Differs.** The prototype refuses; in the game the sale goes through for what he has: `TradeRules.SalePayment` | The game wins; the row shows what he will pay, and a question comes when that is less than the price | [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608) |
| A buys one thing at once | **There.** `Buy(entity)` and `Sell(entity)`; the free place is found by itself | The same | [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608) |
| A pile asks how many | **There**, for ammunition and gold only: `Ask` in P `Hud/QuantityBar.cs`. **Differs:** other things do not lie in piles | A stepper over the same question | [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603), [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608) |
| A sale taken back | **Missing** in both | Nothing | |
| LB and RB choose who of the party deals | **Differs.** Only the hero buys and sells; there is no other buyer | Goes. LB and RB change the follower in the window of a follower's belongings, where `BarterCycle` does it today | [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606) |
| Stake coins | **There.** `CheckGamble` and `Gamble` (W `AreaBarter.cs`), `GamblingRules` | An entry with a question. The question is the merchant's own line with the price and the [chance](#chances) | [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608) |
| Search a body, chest, crate; Y takes all | **There.** `OpenContainer`, `OpenBody`, `AreaLootMoves.Take`, `Give`, `TakeOfAll` (W `Items/AreaLootMoves.cs`); what does not fit stays | The same | [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606) |
| Pockets: one attempt for each thing, a question before each | **Differs.** `PickPocketAttempt` is one attempt and closes the window when it starts (ARC-UI-6645), but the pocket can be opened again and the same thing tried again | The game wins. The question stays, with the [chance](#chances) for this thing and the one to be noticed. Planting is the other side of the screen | [#6609](https://github.com/Simarglok/arcanum-steamwoven/issues/6609) |
| Belongings of a companion | **There.** `OpenFollowerInventory`, the trade window without prices; some refuse (`AreaFollowerOpening`) | The refusal greys the entry | [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606) |
| Reading as plain large text | **There.** `AreaReading.View` (W `Story/AreaReading.cs`) gives the document's messages; its own pages are for the diagnostic panel and cut a newspaper's fillers. **Differs:** a script's reading ends the talk it comes over, so it leads back to the world | Text in reading size; the original's picture is one button away. A picture without text stays a picture | [#6607](https://github.com/Simarglok/arcanum-steamwoven/issues/6607) |

## The pages

| Part of the prototype | In the game today | What is built | Issue |
| --- | --- | --- | --- |
| Eight pages on LB and RB, View opens the last | **Differs.** One window at a time, each with an opener that may refuse: `WindowCanOpen`, `OpenWindowMode` (G `Interface/TerrainViewerInterfaceModes.cs`) over `InterfaceModeStack` (W) | LB and RB close one window and open the next through the same openers. A page that refuses says why and the frame goes past it | [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) |
| The world stands still under a page | **There.** `PadPauseRules` (I), option Pad Pause; a talk alone holds no time | The same | [#6592](https://github.com/Simarglok/arcanum-steamwoven/issues/6592) |
| Bag as a list | **Missing** for the player | **Goes** (the owner, 2026-12-29): the body, the bag as the game keeps it and the details; a filter by the type of the item dims what does not fit | [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604) |
| Bag as a grid, walked from thing to thing | **Bound to the pointer.** State and places: `QueryHeroGrid` (S `Items/GameSessionHeroGrid.cs`) | As [#6576](https://github.com/Simarglok/arcanum-steamwoven/issues/6576) draws it | [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604) |
| Panel of a thing, compared with what is worn | Lines **there**: `AreaItemWindowLines.Build` (P). Comparing is **missing** | Both things' own lines side by side. No difference is worked out, and an unidentified thing stays unidentified | [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604) |
| Wear, take off, nine places | **There.** `WearItem`, `TakeOffItem`, `Equip`; the place from `EquipmentRules.WearSlot` | A wears at the natural place; a ring asks which hand | [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604) |
| Use, read | **There.** `UseHeroItem` (G `Items/TerrainViewerAreaItemUse.cs`) with its gate | The same. What needs a target closes the bag and asks | [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604), [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) |
| Move in the bag, cell by cell | **There.** `MoveHeroItem` | The same | [#6605](https://github.com/Simarglok/arcanum-steamwoven/issues/6605) |
| Sort the bag | **There.** `ArrangeHeroGrid`, two layouts in turn | The same button of the game | [#6605](https://github.com/Simarglok/arcanum-steamwoven/issues/6605) |
| Back as it was before the sorting | **Missing** | **Goes:** the game does not remember the old order | |
| Split a pile | **Missing.** Only gold and ammunition are counted, and only when they leave the bag | **Goes** | |
| Drop, asks how many | **There.** `DropToGround`, the question for gold and ammunition | The same | [#6605](https://github.com/Simarglok/arcanum-steamwoven/issues/6605) |
| Throw | **There.** `LiftToGameCursor`, `ThrowRequest`, range `QueryHeroThrowRange`; 2 points in Steamwoven, none in Original | "Throw" in the bag for what is thrown by its use, then the choice of a place | [#6684](https://github.com/Simarglok/arcanum-steamwoven/issues/6684) |
| Put on a button | **Built** ([how](../../input/controller-schemes.md#a-spell-a-thing-or-a-skill-on-a-button-arc-gpad-6613)). `AssignHotkey`, `MoveHotkey`, `ClearHotkey` (S `Hotkeys/GameSessionHotkeys.cs`) | **Differs:** a worn thing, gold and ammunition cannot lie on a slot, and one kind of thing lies on one slot only (a refusal). A thing on a slot leaves the grid. A spell may lie on several, and the prototype's exchange is `MoveHotkey` | [#6613](https://github.com/Simarglok/arcanum-steamwoven/issues/6613) |
| Points: spend and take back until the page is left | **There.** `SpendHeroPoint`, `RefundHeroPoint` down to the floor of `OpenHeroEditor` (S `Character/GameSessionPoints.cs`); closing the sheet ends it | The same. **Differs:** one step back at a skill can return several points; costs and limits come from `CharacterPointRules` | [#6618](https://github.com/Simarglok/arcanum-steamwoven/issues/6618) |
| A question before spent points are kept | **Missing**; the game keeps them silently | Stays as a question of the pad, no rule. "Take back" calls `RefundHeroPoint` until the floor. A round, a load or a teleport closes the sheet without it | [#6618](https://github.com/Simarglok/arcanum-steamwoven/issues/6618) |
| Levelling schemes | **There.** `AreaSchemesPage.Choose` (W `Character/`) | The same | [#6618](https://github.com/Simarglok/arcanum-steamwoven/issues/6618) |
| Skills with a button: X puts them on one | **There**, four: prowling, pick pocket, disarm traps, repair (`ActivateSkillButton`) | The same. Repair opens the bag | [#6618](https://github.com/Simarglok/arcanum-steamwoven/issues/6618), [#6613](https://github.com/Simarglok/arcanum-steamwoven/issues/6613) |
| Sheet of a companion | **There**, to look at: `OpenFollowerSheet` | The same | [#6618](https://github.com/Simarglok/arcanum-steamwoven/issues/6618) |
| Spells: 16 colleges, five each | **Built** over `AreaSpellCasting.Known`, `ActivateSpell` (G `Magic/TerrainViewerSpellCast.cs`) | A page over the spell pane. Learning stays on the sheet | [#6612](https://github.com/Simarglok/arcanum-steamwoven/issues/6612) |
| Kept-up spells | **Built.** Five places, `StopMaintainedSpell` | A list; ending one asks nothing, as now | [#6612](https://github.com/Simarglok/arcanum-steamwoven/issues/6612) |
| Schematics: what can be built, one list | **Differs.** Learned and found, eight crafts, one sheet at a time: `AreaSchematics.Build` (P), `AssembleSchematic` (G `Technology/`) | **Built with #6619** ([how](../../input/controller-schemes.md#the-pages-the-list-the-quantity-box-the-logbook-arc-gpad-6603)): the same sheets as a list with the state of each (`AssemblyButton`: can, a part missing, skill too low) | [#6619](https://github.com/Simarglok/arcanum-steamwoven/issues/6619) |
| Who builds: the best of the party | **Differs.** The hero; an NPC only when a talk or a script opens the window for them | The game wins, the choice goes | [#6619](https://github.com/Simarglok/arcanum-steamwoven/issues/6619) |
| Building takes ten minutes | **Differs.** It takes no time | The game wins | [#6619](https://github.com/Simarglok/arcanum-steamwoven/issues/6619) |
| Logbook in seven parts, messages | **There.** `AreaLogbook.Build` (P) gives entries without a picture; the last ten messages in `AreaMessageLog.History`. **Missing:** the lines of a talk that were said before; the game keeps only the present one | The same as lists; no lines of a talk | [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) |
| Map of the land: list of places, points, travel | **Built with #6620** ([how](../../input/controller-schemes.md#the-map-of-the-land-arc-gpad-6620)). `QueryKnownAreas` (S `Travel/`), `AddArea`, `AddWaypoint`, `RemoveWaypoint`, `Start`, `Cancel` (W `Travel/AreaWorldMap.cs`), 30 points; the time ahead from `Estimate()` | The same. **Differs:** a list of places stands today only in the debug panel; it names known places alone. The hours are of the way planned, so they stand beside the way, not beside each place. A journey can meet an encounter | [#6620](https://github.com/Simarglok/arcanum-steamwoven/issues/6620) |
| Map of the town: list of places | **Built with #6621** ([how](../../input/controller-schemes.md#the-map-of-the-town-and-the-notes-arc-gpad-6621)). A town map has no names, only the player's and the scenery's notes (`AreaTownNote`) | The list holds the hero's place and the notes. Points: `AreaTownWaypoints`, six at most, `StartTownTravel` | [#6621](https://github.com/Simarglok/arcanum-steamwoven/issues/6621) |
| Rest: eight lengths | **There.** `AreaRestRules.Decide`, `AreaRestFlow.Press` (W `Clock/`). **Differs:** where the hero can only wait there are seven, without "until healed", and nothing heals; many towns refuse without a bed | The game's list and its refusals | [#6622](https://github.com/Simarglok/arcanum-steamwoven/issues/6622) |
| Health and fatigue after the rest | **Missing** | **Goes:** the game does not foretell it, and events happen in a rest. Clock now and at the end stay | [#6622](https://github.com/Simarglok/arcanum-steamwoven/issues/6622) |
| Fate: call, take back, heal at once | **There.** `ArmHeroFate`, `UndoHeroFate` (S `Character/GameSessionFate.cs`) | The same. The question before the healing stays, of the pad, no rule | [#6622](https://github.com/Simarglok/arcanum-steamwoven/issues/6622) |

## Slots and choosing a target

| Part of the prototype | In the game today | What is built | Issue |
| --- | --- | --- | --- |
| Ten slots, two last actions | **Built.** `QueryHotkeys` (ten entries, two recent), `ActivateHotkey` (G `Hotkeys/TerrainViewerHotkeys.cs`), kept in the save | The same ten records, shared with the keys | [#6611](https://github.com/Simarglok/arcanum-steamwoven/issues/6611) |
| A tonic on a slot | **Built.** Was a gap for the mouse too: the use of an item from a slot answered "not ready", [#6588](https://github.com/Simarglok/arcanum-steamwoven/issues/6588) | Built there first | [#6611](https://github.com/Simarglok/arcanum-steamwoven/issues/6611) |
| Choice of one: next and previous, A, B | **Built.** Was bound to the pointer. Spells: `SpellTargetAt(screen)`, but `SpellTargetApply` and `CastSpell` behind it take an identity or a tile. Skills, items and orders have their own presses | One layer for all. What may be chosen is asked of the game: `PickTarget` with the mask of the spell | [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) |
| Myself, and the party spared | **Built.** Shift and Alt were read inside `ActivateSpell` | They become parameters; "myself" is an entry, sparing the party a switch in the choice | [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) |
| A place on the ground; the area is drawn | **Built** (`SpellTargetRules.Form`) | A mark in steps of cells. The area is drawn from the spell's own record; a spell without a radius draws one cell | [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) |
| "Too far", "behind a wall" before A | **Built** (`ForecastCast`). **Differs.** The game tests reach and sight when it casts | The pad shows them ahead only by the same functions the cast asks; it never blocks A by an own rule. Beside them stands the [chance](#chances) | [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) |
| The choice closes after the act | **Built. Differs.** In the game the cursor of a spell stays open after a cast | The game wins: it stays, and B closes it. An item, a skill and an order close as they do today | [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) |
| Spell on a thing in the bag | **There.** `OpenInventoryForSpell`, `InventoryItemPicked` | The bag page with only the fitting things lit | [#6612](https://github.com/Simarglok/arcanum-steamwoven/issues/6612) |

## The fight

| Part of the prototype | In the game today | What is built | Issue |
| --- | --- | --- | --- |
| LB: weapon ready or away | **There.** `ToggleCombatMode` (G `Combat/TerrainViewerCombatMode.cs`); leaving it can be refused under attack | **Built**, the same, outside a round. **Differs:** in the game no round ends by itself, so in the hero's turn, with nothing meant and nobody fighting him, B puts the weapon away | [#6616](https://github.com/Simarglok/arcanum-steamwoven/issues/6616) |
| Rounds begin with the fight; fast rounds | **There.** `ToggleTurnBased`, option Default Combat Mode with three values (P `AreaGameOptions.cs`) | The same. **Built:** a new game with the pad starts with Turn Based while the player never chose ([below](#owner-decisions)) | [#6626](https://github.com/Simarglok/arcanum-steamwoven/issues/6626) |
| Marker moves by cells; what a way costs | **There** without a picture: `AreaActionPointPreview.Cost` and `PathSteps` (W `Combat/`), way and blow together. **Differs:** counted for at most 8 steps, as the original does for its lamps | **Built:** `PadTurn` (W `Pad/`) plans the whole way as the hero walks it and prices it with `TurnBasedRules`: 2 a step, 1 for a run. The lamps keep the original's number, the pad shows its own | [#6614](https://github.com/Simarglok/arcanum-steamwoven/issues/6614) |
| The way is drawn, the reach is shaded | **Missing**, for the mouse too. The cells within reach are told by `PadTurn.Reach`; all of them at once took up to 185 ms in a debug build | **Built** for the pad alone ([how](../../input/controller-schemes.md#the-turn-arc-gpad-6615)). The cells are asked in parts, 3 ms a frame (`PadTurn.BeginReach`), once for a place and its points | [#6614](https://github.com/Simarglok/arcanum-steamwoven/issues/6614), [#6615](https://github.com/Simarglok/arcanum-steamwoven/issues/6615) |
| A way too long: he goes as far as the points last | **Differs.** In the game each step is paid; with one point left the last step still goes and costs fatigue, and the refused one ends the turn | **Built.** The pad sends the hero only to the last cell he can pay for, so no point and no fatigue is lost by a wide aim. It is an ordinary walk to a nearer cell | [#6615](https://github.com/Simarglok/arcanum-steamwoven/issues/6615) |
| Foe with the D-pad, A walks up and strikes | **There.** `AttackCritterClick`; the goal walks and strikes | **Built**, the same | [#6615](https://github.com/Simarglok/arcanum-steamwoven/issues/6615) |
| Part of the body: head, arms, legs | **Bound to a key.** `HeldAim` reads `,` `.` `/`; penalties in `AttackRules` (R `Combat/`) | **Built:** the part is a parameter of the press | [#6614](https://github.com/Simarglok/arcanum-steamwoven/issues/6614), [#6615](https://github.com/Simarglok/arcanum-steamwoven/issues/6615) |
| Chance of the blow | **There**, in combat mode for the living, in both rule modes: `QueryHeroAttackChance` (S `Combat/GameSessionAttack.cs`), as the original's panel shows it. For a part of the body: `PadTurn.Strike`, which asks `ActionChances.Blow` from the cell the blow is struck on | In Steamwoven the function gets the aimed part: the same rule that rolls the blow; Original keeps the number of the panel. **Damage ahead goes:** the game does not tell it | [#6614](https://github.com/Simarglok/arcanum-steamwoven/issues/6614) |
| Too few points: 2 fatigue | **There.** `TurnBasedRules.Charge`; **differs:** only with a point and more than 1 fatigue left, and resistance lowers the 2 | The words come from the rule: `PadTurnPlan.Payment`, `ExertsAt`, `RefusedAt` | [#6614](https://github.com/Simarglok/arcanum-steamwoven/issues/6614) |
| End of the turn asks while points are left | The end is **there**: `EndSubturn` (W `Combat/AreaHeroCombatHost.cs`), refused while the hero acts. The question was **missing** | **Built:** first a question of the pad; now LB is held for a second instead, no rule | [#6615](https://github.com/Simarglok/arcanum-steamwoven/issues/6615), [#6785](https://github.com/Simarglok/arcanum-steamwoven/issues/6785) |
| Order of turns | **There.** `TurnOrderRules.Window` (P `Hud/CombatHud.cs`); **by rule mode:** Original shows none (`TurnOrderListHidden`) | **Built**, the same answer for the pad | [#6615](https://github.com/Simarglok/arcanum-steamwoven/issues/6615) |
| No talk, trade, rest in a round | **There** in its own way: a press on a living one is an attack; rest and the map of the land refuse under attack | The refusals of the game, not a list of ours | [#6615](https://github.com/Simarglok/arcanum-steamwoven/issues/6615) |
| After the fight nobody heals by himself | **There** | Nothing | |
| Fight without rounds | **There**, not in the prototype | **Built:** target and A as in calm play, the D-pad goes over the living, slots as ever; the world stands while the six other slots or a choice are open, as Pad Pause has it. Rounds are switched by Default Combat Mode in the options. Not recommended for the pad, not hidden | [#6616](https://github.com/Simarglok/arcanum-steamwoven/issues/6616) |

## Companions

| Part of the prototype | In the game today | What is built | Issue |
| --- | --- | --- | --- |
| Row of all with health | **There.** `QueryParty().Followers`, frames in G `Party/TerrainViewerCompanionOrders.cs` | **Built:** the same order, without arrows; more than six are scrolled | [#6617](https://github.com/Simarglok/arcanum-steamwoven/issues/6617), [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599) |
| An order to everyone | **There** for five: walk, attack, stay close, spread out, back off (`CompanionOrderRules.Preset`, F1 to F5). F6, follow, in Steamwoven only | **Built**, the same. **Differs: "wait" for everyone does not exist** and is grey, as the belongings and the sheet are. In Steamwoven "follow" calls those too who wait nearby, so the page opens while only they are there | [#6617](https://github.com/Simarglok/arcanum-steamwoven/issues/6617) |
| An order to one | **There**, all eight entries: `FollowerMenuChosen` | **Built.** Wait refuses for one whose mind is held, as now | [#6617](https://github.com/Simarglok/arcanum-steamwoven/issues/6617) |
| Out of earshot | Followers farther than 10 cells hear nothing (`Reach`) | **Built:** the row says so, and the orders to one who hears nothing are grey | [#6617](https://github.com/Simarglok/arcanum-steamwoven/issues/6617) |
| Order with a target or a place | **Built.** Was bound to the pointer. `TryPendingOrder(screen)`; `IssueAreaOrder` behind it takes a tile or a target. The waiting order was for one follower alone; now it can be for everyone | **Built** through the choice of a target | [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610), [#6617](https://github.com/Simarglok/arcanum-steamwoven/issues/6617) |
| Orders in a round | **There** on the hero's own turn. **Differs:** walking is not refused | The game wins. **Built** on LT and D-pad down, because down alone aims there, and in the menu of a companion; the hero keeps his points and his turn | [#6617](https://github.com/Simarglok/arcanum-steamwoven/issues/6617) |

## HUD and menus

| Part of the prototype | In the game today | What is built | Issue |
| --- | --- | --- | --- |
| Values of the hero, clock, companions | **There.** Counters in G `Hud/`, clock `AreaGameClock` (P) | Our own small layout over the same values. The original's strips are drawn only for mouse and keyboard | [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599) |
| Texts over heads, numbers of damage, life bars | **There.** `TextBubbleRules`, `FloaterRules` (P `Hud/`), drawn by `AreaFloaterLayer` (G `Hud/`); length and speed are options | The same, drawn by the same code; the pad's plates do not cover them | [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599) |
| Yes/no box | **There** as the game's own questions, one window for each | One layer of the frame: A chooses, B gives the second answer, the focus stays inside. The second answer is the harmless one, but for the box of an unusable HD pack, whose B closes the game as [before](screens.md) | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) |
| Messages for some seconds | **There.** `AreaMessageLog.Post` | A line, then the logbook | [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599) |
| Menu opens the game menu | **Differs.** Today the pad's Menu button opens the project's palette (`HandleWorldPulse`, G `TerrainViewerWorld.cs`); Escape opens the menu | Menu opens what Escape opens; the palette leaves the pad. Under it the bag and the trade close, as with Escape | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) |
| Quick save in the menu | **There** on F7: `QuickSave` (G `Saves/`) | A line in the menu for the pad | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) |
| No saving in a fight | **Differs.** The game allows it on the hero's own turn | The game wins | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) |
| Saving with a name | **There**, typed; empty is allowed (`TypedDescription`) | Empty, or typed with the pad on Y ([typing](../../input/controller-schemes.md#typing-arc-gpad-6623)) | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598), [#6623](https://github.com/Simarglok/arcanum-steamwoven/issues/6623) |
| Options: left and right change a value | **Missing.** The pad moves up and down only | Left and right for sliders and choices | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) |
| Death: the fight again | **Differs.** `HandleHeroDeathPulse` (G `Combat/TerrainViewerHeroDeath.cs`): Steamwoven asks whether to load the newest save, Original goes to the main menu; it answers to the pad already | Only prompts are new | [#6624](https://github.com/Simarglok/arcanum-steamwoven/issues/6624) |
| "What to look for", "start again" | Of the prototype | Goes | |

## What the game has and the prototype leaves out

| In the game | Its place with a pad | Issue |
| --- | --- | --- |
| A thing worn straight from a body or a merchant, what a merchant wears | Entry in the menu of the thing on the exchange screen | [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606), [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608) |
| Repair with the skill, and by a townsperson; identify | Entry in the bag; the exchange screen with the price of the service (`OpenItemService`) | [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604), [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608) |
| See Contents | The exchange screen without actions (`OpenContainerContents`) | [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606) |
| Spells of the held item, charges | Rows below the kept-up spells (`ActivateItemSlot`) | [#6612](https://github.com/Simarglok/arcanum-steamwoven/issues/6612) |
| Notes on both maps, the map of a teleport spell | R3 on the map page, with a menu at a note; the list of places with the spell's own choice | [#6620](https://github.com/Simarglok/arcanum-steamwoven/issues/6620), [#6621](https://github.com/Simarglok/arcanum-steamwoven/issues/6621) |
| A bed, a map's edge, a ladder, a body that can be spoken with | Targets as all others: the click rules decide | [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595) |
| Gold, arrows, bullets, charges, fuel, load, speed | A line under the bag | [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604) |
| Lights of the four buttons (level up, logbook, bag, map), combat mode, armed fates, poison, experience | HUD ([what stands where](../../input/controller-schemes.md#the-hud-arc-gpad-6599)); experience [along the lower edge](../../input/controller-schemes.md#the-way-to-the-next-level-arc-gpad-7018) (owner, 2027-01-01) and with its numbers on the sheet. The game has no lamps of danger and light, and how dark it is it does not tell | [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599), [#7018](https://github.com/Simarglok/arcanum-steamwoven/issues/7018) |
| Typed orders to companions | Keyboard only; every order of the menu is there without it | |
| Resistances and derived values, reputation, keys | Parts of the pages Character and Logbook | [#6618](https://github.com/Simarglok/arcanum-steamwoven/issues/6618), [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) |
| Launcher, main menu, ready heroes, new character, opening shop, slides, movies | Kept as they are with focus and prompts; the editor is the page Character, the shop the trade screen | [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608), [#6624](https://github.com/Simarglok/arcanum-steamwoven/issues/6624) |
| Quick load | Load in the menu, on the newest save | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) |
| Bug report, owner's check list, palette | Keyboard only | |

## The shape of the code

**Two rules above all.** The pad calls the functions of the tables, never a rule of its own; and mouse and keyboard keep the original interface, pixel for pixel, in both rule modes and with HD on and off.

| Where | What lies there |
| --- | --- |
| `src/Arcanum.Input` | As today: device in hand, signs of the pad, `PadActions` with its rows, sticks, holds. New: a row that acts when it is let go unless it was held |
| `src/Arcanum.World/Pad` | What needs the running map: what is near, the target faced, the plan of a turn. No picture, no text of the interface |
| `src/Arcanum.Presentation/Pad` | `PadLayer` and the stack of layers, the focus and its neighbours, prompts, lists, the page frame, and one small model for each page: what it shows, what each button does. No Godot, all tested |
| `src/Arcanum.Godot/Pad` | `ViewerPad`, a class cut out of the client in the [usual shape](../../architecture/code-structure.md#a-class-cut-out-of-the-client): it reads the frame of the pad and asks the top layer. `PadCanvas` draws the marks of `PadPicture` (P): one canvas for all pages |

`Pad` is a new [topic folder](../../architecture/source-folders.md); [#6592](https://github.com/Simarglok/arcanum-steamwoven/issues/6592) writes it into the list.

- **Layers are data.** A layer is an entry with its rows (button, word, action), its first focus, whether it covers the world and whether the world stands still. Only the top one gets presses. Prompts are written from the same rows, so none names a button that does nothing. A modder
  changes or adds an entry and touches no code of the frame. This follows the [model](../../architecture/steamwoven-model.md): state in the session, hosts in the world, windows that only show.
- **No second truth.** Which window is open is known to `InterfaceModeStack` alone. A page opens its mode through the opener the key uses and closes with it, so refusals, sounds, the held item and a script that opens a window stay as they are. The layer of the pad is the picture of the mode on top.
- **Actions through ports.** A page model gets one port with what it asks and orders (at most 40 members, most below 10). Session methods with a version (`SpendHeroPoint(session.Version, ...)`) are called by the hosts that call them today.
- **From the pointer to identity.** The functions marked "bound" are split in two: finding what is meant, which stays with the mouse, and doing it, which both call. Alt, Shift, Ctrl and the held part of the body become parameters. This is the only change to the way of the mouse, and the smoke stages
  `map` and `self-test` guard it.
- **The device in hand decides the picture.** `ActiveDeviceTracker` knows it. A pad: original strips and windows are hidden and the layer is drawn. Mouse or key: the layer goes and the original's window of the same mode stands there. Nothing closes, nothing is lost: the focus stays with the layer.
  Until a page is built its mode shows the original window with today's focus.
- **No setting is needed** (built with [#6626](https://github.com/Simarglok/arcanum-steamwoven/issues/6626)): the interface is there while a pad is in hand. The line Controls has two values, "Pad Interface" and "Original Windows"; the schemes A, B and C are gone ([how](../../input/controller-schemes.md#the-gamepad-interface-arc-gpad-6592)).
- **The two large classes.** `GameSessionOwner` has no line left and `TerrainViewerApp` 46, and neither may get another file. So [#6592](https://github.com/Simarglok/arcanum-steamwoven/issues/6592) first moves `TerrainViewerControllers.cs` into `ViewerPad` and puts the pad's port in its place. Each page takes the old pulse of its window
  (`HandleInventoryPulse` and fourteen others) with it when the last user is gone. A task whose port needs more moves more out; it never raises the number.
- **Text and art.** Words come from the game's own files where it has them, otherwise from one table. Plain elements first: fills, frames, letters in circles, all drawn in code. Pictures are [#6629](https://github.com/Simarglok/arcanum-steamwoven/issues/6629).
- **Sizes** are those of the [rules](rules.md), measured by a headless check over all layers: text size, touch size, every element reached, B leads back.

**Checks with a simulated pad.** [#6592](https://github.com/Simarglok/arcanum-steamwoven/issues/6592) brings a driver that presses buttons and sticks on the layer models without Godot, [#6639](https://github.com/Simarglok/arcanum-steamwoven/issues/6639) a smoke stage `pad` that sends `InputEventJoypadButton` and `InputEventJoypadMotion` of a simulated device (`TerrainViewerPadSmoke.cs`). Every issue adds its way to both.
Every issue also shows that mouse and keyboard give the same picture and the same requests as before.

## The order of the work

One issue, one PR. "Alone" merges alone, because it touches the hero's walk or the click: a mouse click and the walk with the mouse stay exactly as they are. No issue changes the save. Each group ends with something to play: its last issue writes the steps for the owner into `docs/project/owner-rechecks`, and [#6628](https://github.com/Simarglok/arcanum-steamwoven/issues/6628) is the look over the whole.
S, M and L are rough sizes; [#6592](https://github.com/Simarglok/arcanum-steamwoven/issues/6592) is cut in two if it goes over about 1,200 changed lines.

**Group 1: walk, target, talk**

| Issue | What | Size | After | |
| --- | --- | --- | --- | --- |
| [#6592](https://github.com/Simarglok/arcanum-steamwoven/issues/6592) | Gamepad interface: the frame in code (layers, focus, prompts, simulated pad) | L | nothing |  |
| [#6639](https://github.com/Simarglok/arcanum-steamwoven/issues/6639) | Gamepad interface: the canvas of the frame, the change by the device in hand, the smoke stage `pad`; cut off #6592 for its size | M | [#6592](https://github.com/Simarglok/arcanum-steamwoven/issues/6592) |  |
| [#6593](https://github.com/Simarglok/arcanum-steamwoven/issues/6593) | One press on a target by its identity, the same for mouse and gamepad | M | nothing | **alone** |
| [#6594](https://github.com/Simarglok/arcanum-steamwoven/issues/6594) | What is near the hero: the list, its names and order, and the target he faces | M | nothing |  |
| [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595) | Gamepad: the target in the world, with its name, mark and A | M | [#6639](https://github.com/Simarglok/arcanum-steamwoven/issues/6639), [#6593](https://github.com/Simarglok/arcanum-steamwoven/issues/6593), [#6594](https://github.com/Simarglok/arcanum-steamwoven/issues/6594) |  |
| [#6596](https://github.com/Simarglok/arcanum-steamwoven/issues/6596) | Gamepad: walk and run by the stick, prowl, camera steps | S | [#6592](https://github.com/Simarglok/arcanum-steamwoven/issues/6592) | **alone** |
| [#6597](https://github.com/Simarglok/arcanum-steamwoven/issues/6597) | Gamepad: the talk | M | [#6639](https://github.com/Simarglok/arcanum-steamwoven/issues/6639) |  |
| [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) | Gamepad: the Menu button, game menu, options, saves and questions | M | [#6639](https://github.com/Simarglok/arcanum-steamwoven/issues/6639) | last in the group |

**Group 2: things and their menu**

| Issue | What | Size | After | |
| --- | --- | --- | --- | --- |
| [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599) | Gamepad: the HUD | M | [#6639](https://github.com/Simarglok/arcanum-steamwoven/issues/6639) |  |
| [#6600](https://github.com/Simarglok/arcanum-steamwoven/issues/6600) | Gamepad: names or a list of everything near | S | [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595) |  |
| [#6601](https://github.com/Simarglok/arcanum-steamwoven/issues/6601) | The chance of an action, asked without a roll | M | nothing |  |
| [#6602](https://github.com/Simarglok/arcanum-steamwoven/issues/6602) | Gamepad: the menu of a target | M | [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595), [#6601](https://github.com/Simarglok/arcanum-steamwoven/issues/6601) |  |
| [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) | Gamepad: the frame of the pages, the common list, the quantity box, the logbook | M | [#6639](https://github.com/Simarglok/arcanum-steamwoven/issues/6639) |  |
| [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604) | Gamepad: the bag with the body, the details, wearing and using | L | [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603), [#6601](https://github.com/Simarglok/arcanum-steamwoven/issues/6601), [#6576](https://github.com/Simarglok/arcanum-steamwoven/issues/6576) |  |
| [#6605](https://github.com/Simarglok/arcanum-steamwoven/issues/6605) | Gamepad: move in the bag, drop and sort | M | [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604) |  |
| [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606) | Gamepad: the exchange screen for searching and a companion's belongings | M | [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604) |  |
| [#6607](https://github.com/Simarglok/arcanum-steamwoven/issues/6607) | Gamepad: reading | S | [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) | last in the group |

**Group 3: trade, spells, slots**

| Issue | What | Size | After | |
| --- | --- | --- | --- | --- |
| [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608) | Gamepad: trade, stakes, services and the opening shop | L | [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606), [#6601](https://github.com/Simarglok/arcanum-steamwoven/issues/6601) |  |
| [#6609](https://github.com/Simarglok/arcanum-steamwoven/issues/6609) | Gamepad: picking pockets and planting | S | [#6602](https://github.com/Simarglok/arcanum-steamwoven/issues/6602), [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606), [#6601](https://github.com/Simarglok/arcanum-steamwoven/issues/6601) |  |
| [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) | Gamepad: the choice of a target for spells, items, skills, throws and orders | L | [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595), [#6601](https://github.com/Simarglok/arcanum-steamwoven/issues/6601) |  |
| [#6611](https://github.com/Simarglok/arcanum-steamwoven/issues/6611) | Gamepad: the ten slots and the two last actions | M | [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599), [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610), [#6588](https://github.com/Simarglok/arcanum-steamwoven/issues/6588) |  |
| [#6612](https://github.com/Simarglok/arcanum-steamwoven/issues/6612) | Gamepad: the page of spells, kept-up spells and those of the held item | M | [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603), [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) |  |
| [#6613](https://github.com/Simarglok/arcanum-steamwoven/issues/6613) | Gamepad: put a spell, a thing or a skill on a button | S | [#6604](https://github.com/Simarglok/arcanum-steamwoven/issues/6604), [#6611](https://github.com/Simarglok/arcanum-steamwoven/issues/6611), [#6612](https://github.com/Simarglok/arcanum-steamwoven/issues/6612) | last in the group |

**Group 4: the fight, companions, the hero**

| Issue | What | Size | After | |
| --- | --- | --- | --- | --- |
| [#6614](https://github.com/Simarglok/arcanum-steamwoven/issues/6614) | The plan of a turn: way, reach, cost and chance, without a picture | M | [#6601](https://github.com/Simarglok/arcanum-steamwoven/issues/6601) |  |
| [#6615](https://github.com/Simarglok/arcanum-steamwoven/issues/6615) | Gamepad: the turn | L | [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595), [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599), [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610), [#6611](https://github.com/Simarglok/arcanum-steamwoven/issues/6611), [#6614](https://github.com/Simarglok/arcanum-steamwoven/issues/6614) |  |
| [#6616](https://github.com/Simarglok/arcanum-steamwoven/issues/6616) | Gamepad: weapon ready, and the fight without rounds | S | [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595), [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599), [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610), [#6611](https://github.com/Simarglok/arcanum-steamwoven/issues/6611) |  |
| [#6617](https://github.com/Simarglok/arcanum-steamwoven/issues/6617) | Gamepad: companions and their orders | M | [#6599](https://github.com/Simarglok/arcanum-steamwoven/issues/6599), [#6606](https://github.com/Simarglok/arcanum-steamwoven/issues/6606), [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) |  |
| [#6618](https://github.com/Simarglok/arcanum-steamwoven/issues/6618) | Gamepad: the page Character, levelling, the sheets of others | L | [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603), [#6613](https://github.com/Simarglok/arcanum-steamwoven/issues/6613) |  |
| [#6619](https://github.com/Simarglok/arcanum-steamwoven/issues/6619) | Gamepad: schematics | M | [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) | last in the group |

**Group 5: the maps, rest, typing, start, touch**

| Issue | What | Size | After | |
| --- | --- | --- | --- | --- |
| [#6620](https://github.com/Simarglok/arcanum-steamwoven/issues/6620) | Gamepad: the map of the land | L | [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) |  |
| [#6621](https://github.com/Simarglok/arcanum-steamwoven/issues/6621) | Gamepad: the map of a town, and notes | M | [#6620](https://github.com/Simarglok/arcanum-steamwoven/issues/6620) |  |
| [#6622](https://github.com/Simarglok/arcanum-steamwoven/issues/6622) | Gamepad: rest and fate | S | [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) |  |
| [#6623](https://github.com/Simarglok/arcanum-steamwoven/issues/6623) | Gamepad: typing with the pad for saves, names and map notes | M | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) |  |
| [#6624](https://github.com/Simarglok/arcanum-steamwoven/issues/6624) | Gamepad: from the start to the end: launcher, main menu, new character, death, movies | M | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598), [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608), [#6618](https://github.com/Simarglok/arcanum-steamwoven/issues/6618), [#6623](https://github.com/Simarglok/arcanum-steamwoven/issues/6623) |  |
| [#6625](https://github.com/Simarglok/arcanum-steamwoven/issues/6625) | Gamepad interface: touch | S | [#6608](https://github.com/Simarglok/arcanum-steamwoven/issues/6608), [#6615](https://github.com/Simarglok/arcanum-steamwoven/issues/6615) | last in the group |

**Group 6: finish**

| Issue | What | Size | After | |
| --- | --- | --- | --- | --- |
| [#6626](https://github.com/Simarglok/arcanum-steamwoven/issues/6626) | The gamepad interface works without a setting; schemes B and C leave the options | S | all of groups 1 to 5 |  |
| [#6627](https://github.com/Simarglok/arcanum-steamwoven/issues/6627) | Gamepad interface: size of the text and the margin for a television | S | [#6626](https://github.com/Simarglok/arcanum-steamwoven/issues/6626) |  |
| [#6628](https://github.com/Simarglok/arcanum-steamwoven/issues/6628) | The owner plays the whole gamepad interface on the Ally X | S | [#6627](https://github.com/Simarglok/arcanum-steamwoven/issues/6627) |  |
| [#6629](https://github.com/Simarglok/arcanum-steamwoven/issues/6629) | Gamepad interface: the finished pictures | L | [#6628](https://github.com/Simarglok/arcanum-steamwoven/issues/6628) |  |

## The old issues of the three schemes

[#1371](https://github.com/Simarglok/arcanum-steamwoven/issues/1371) wanted three schemes to compare. One concept is chosen, so the comparison falls away; its foundation (#1373 to #1377) is built and used as it is.

| Old issue | Verdict | Reason and what replaces it |
| --- | --- | --- |
| [#1371](https://github.com/Simarglok/arcanum-steamwoven/issues/1371) epic of three schemes | No longer needed | One concept is chosen; its place is taken by [#6417](https://github.com/Simarglok/arcanum-steamwoven/issues/6417) and this plan |
| [#1378](https://github.com/Simarglok/arcanum-steamwoven/issues/1378) focus layer over the original windows | Reused, rewritten | The frame has own layers and no longer lies over the original's windows: [#6592](https://github.com/Simarglok/arcanum-steamwoven/issues/6592) |
| [#1379](https://github.com/Simarglok/arcanum-steamwoven/issues/1379) radials | No longer needed | The concept has buttons and no wheel: the slots are [#6611](https://github.com/Simarglok/arcanum-steamwoven/issues/6611), the hub is the pages, [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) |
| [#1380](https://github.com/Simarglok/arcanum-steamwoven/issues/1380), [#1381](https://github.com/Simarglok/arcanum-steamwoven/issues/1381) scheme B, a pointer | No longer needed | The concept has no pointer; a free point is the mark on the ground, [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610) |
| [#1382](https://github.com/Simarglok/arcanum-steamwoven/issues/1382) the target near the hero | Reused, rewritten | [#6594](https://github.com/Simarglok/arcanum-steamwoven/issues/6594), [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595), [#6600](https://github.com/Simarglok/arcanum-steamwoven/issues/6600) |
| [#1383](https://github.com/Simarglok/arcanum-steamwoven/issues/1383) walking with the stick | Reused, rewritten | [#6596](https://github.com/Simarglok/arcanum-steamwoven/issues/6596) |
| [#1384](https://github.com/Simarglok/arcanum-steamwoven/issues/1384) aiming at places and foes | Reused, rewritten | [#6610](https://github.com/Simarglok/arcanum-steamwoven/issues/6610), [#6614](https://github.com/Simarglok/arcanum-steamwoven/issues/6614), [#6615](https://github.com/Simarglok/arcanum-steamwoven/issues/6615) |
| [#1385](https://github.com/Simarglok/arcanum-steamwoven/issues/1385) the windows | Reused, cut into pages | [#6598](https://github.com/Simarglok/arcanum-steamwoven/issues/6598) and [#6603](https://github.com/Simarglok/arcanum-steamwoven/issues/6603) to [#6624](https://github.com/Simarglok/arcanum-steamwoven/issues/6624) |
| [#1389](https://github.com/Simarglok/arcanum-steamwoven/issues/1389), [#1390](https://github.com/Simarglok/arcanum-steamwoven/issues/1390) scheme C, touch | No longer needed as a scheme | Touch is an addition to the one interface: [#6625](https://github.com/Simarglok/arcanum-steamwoven/issues/6625), [built](../../input/controller-schemes.md#touch-arc-gpad-6625). A magnifier is not needed with targets of 48 px |
| [#1391](https://github.com/Simarglok/arcanum-steamwoven/issues/1391) comparison by the owner | No longer needed | Nothing is left to compare; the owner's look over the whole is [#6628](https://github.com/Simarglok/arcanum-steamwoven/issues/6628) |

## Owner decisions

They hold for every issue: the pad is whole in every rule mode, with HD on and off; its elements are our own new art in the repository, and the finished pictures come last; turn-based or fast turn-based is the default with a pad, real time is not forbidden.

Decided by the coordinator on 2026-12-29 and to be told to the owner:

- **Which fight a pad starts with.** A **new** game starts turn-based when the player has never set Default Combat Mode and a pad is in hand. The settings file cannot tell this today, since every save of a setting writes the value, so it gets a mark; a file from before the mark counts as set. A value the player set is never changed, and a running game is never switched when a pad is picked up (built, [how](../../input/controller-schemes.md#which-fight-a-new-game-starts-with-arc-gpad-6626), [#6626](https://github.com/Simarglok/arcanum-steamwoven/issues/6626)).
- **The twelve old issues** are closed as not planned, each with a pointer to what replaces it. [#4868](https://github.com/Simarglok/arcanum-steamwoven/issues/4868) (should the view follow the hero) stays open under #6417.
- **Chances** are shown in Steamwoven, and in Original only the one of the combat panel ([above](#chances)).

Where the prototype invented something, the game wins. Decided by this page, agreed by the coordinator; the owner may turn each back:

| Point | Decision |
| --- | --- |
| Pockets | Only the hero picks them |
| Bag | No way back to the order before sorting; no splitting of a pile |
| Schematics | Building takes no time, and the builder is not chosen |
| Rest | No forecast of health; no "until healed" where the hero can only wait |
| Map of a town | The list holds only the notes, since places have no names |
| Companions | "Wait", belongings and the sheet are for one, not for all |
| A round | Things can be picked up and doors used for their points; saving is allowed on the hero's own turn; a walk is ordered only to the last cell the points pay for |
| Talk | No tags at the answers |
| Trade | A sale goes through for the gold the merchant has left, after a question |
| Spells | The choice of a target stays open after a cast |
| Questions of the pad, no rules | Before healing by fate, keeping spent points, attacking somebody who is no foe, each attempt at a pocket |

## Not checked

- Nothing was run: this is a reading of the code. The numbers of lines are of 2026-12-29 and move.
- What the original's executable does was not read again; the rows trust the addresses and the ledger the functions name.
- Whether a tilt of the stick is an easy border between walk and run on the Ally X, and whether 5 steps is the right reach, only playing shows ([#6628](https://github.com/Simarglok/arcanum-steamwoven/issues/6628)).
