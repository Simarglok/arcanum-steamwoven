# Game data fixes (ARC-DATA-022)

Scope: how Steamwoven fixes defects in the installed game data that make the
retail 1.0.7.4 game lose content, without editing the player's files and without
storing game text in this repository. Status: mechanism for DLG files and the
three fixes found by ARC-SCRIPT-012, DF6 (ARC-SCRIPT-5426), DF7 (ARC-SCRIPT-5437), DF11 (ARC-SCRIPT-6935), DF12 (ARC-SCRIPT-6942), DF13 (ARC-SCRIPT-6961) and DF14 (ARC-SCRIPT-7001), for products of `rules/schematic.mes` (DF8, ARC-TECHNOLOGY-6774; DF9, ARC-TECHNOLOGY-6636) and for stock lists of `rules/InvenSource.mes` (DF10, ARC-TECHNOLOGY-6636). Godot-independent (`Arcanum.Data.Fixes`).

Owner decision (2026-10-17, option B of the
[analysis of the 38 strict DLG refusals](dlg-reader.md#the-38-strict-refusals-arc-script-012)):
the Steamwoven [rule mode](../world/rule-modes.md) fixes these data defects (D2),
the Original mode keeps them, and the fix mechanism serves later data fixes too.
`DataFixProfile` also holds MP7 (a `map.patch` line `script N 0`, ARC-DATA-037), which the
map patch applies when a map opens ([map patch](../world/map-patch.md#script-0-arc-data-037))
rather than a catalogue entry, and DF4 (a spell component line that repeats `Dmg_Flags:`,
ARC-MAGIC-012), which the spell record reader applies when the spell data is loaded
([spell damage and heal](../world/spell-damage-heal.md#data-fix-df4)), and DF5 (item 6050's wield-off slot, ARC-SCRIPT-3787), which the item script host and
the item script runs apply (`ItemWieldOffFix` names the installed numbers; the row is in the [rule modes](../world/rule-modes.md) registry).

## Mechanism

- **A fix names an exact copy.** `DlgDataFix` holds its ledger row
  (whose switch, if it has one, enables it), the content-stack key of the file, the SHA-256 of the copy it was
  written for, an operation and, for operations on one record, the record id.
  A fix applies only when the path and the digest of the file as read both
  match, so a changed file, a patch or a mod that replaces the file is never
  edited. `DlgDataFixCatalogue` validates its entries (normalized key, lower-case
  digest, record exactly when the operation edits one, a ledger row
  of a dialog fix, no repeats);
  `DlgDataFixCatalogue.Installed` is the catalogue for the installed game.
- **Operations name fields, never carry text.** `CompleteLastRecord` appends an
  empty field to a file whose only record lacks its effects field.
  `MoveResponseToActions` moves a record's response field, when it starts (after
  white space) with a letter, so that the game's `atoi` reads 0, to the end of its
  effects field; a response with leading digits is a real jump and is never moved (other
  characters that `atoi` also reads as 0, such as `$`, are refused too until an entry needs them). The moved text is copied
  verbatim (a line break inside it would stay, which the conversation grammar
  refuses; no installed case has one). It goes after `, ` when
  the effects field is not empty, and the response is left empty. `LowerResponseToNpcRecord` lowers by
  one the response of a player reply that names a Player record, when the number before it names an NPC record. `NameJoinNode` turns a player reply's
  whole action `jo n`, n an NPC record, into `jo 1 n`. `SetAskedFlag` turns the `lf1 1,` or `lf 1,` a player reply's action begins with into `lf30 1,`.
  `AskNoPendingTest` adds `gf2411 0` to the condition of each player reply that leads to the NPC record named and lacks it.
  `GiveMedallionAgain` writes `in-N`, N the medallion of the college, into the blank effects field of the NPC record named. Each operation
  first checks that the file has the defect it expects and that the edit keeps
  every record; otherwise the attempt is `Refused` and the bytes stay as they
  were. The fixes of one file are matched against its unedited digest and
  applied in catalogue order.
- **Rule modes.** `DataFixProfile` (Arcanum.Data) is the data domain's profile in
  `GameRules.Data`: one boolean per ledger row, named after the original's
  behaviour, `true` in Original. `Applies(ledgerId)` says whether a row's fixes
  apply. A row in `BothModesRows` has no switch and is fixed in both modes: DF6 is a technical bug
  ([owner rule](../world/rule-modes.md#what-is-a-mode-difference)), DF7 to DF10 and DF12 are owner decisions for one reply, two schematics, one paper and the offers of the sixteen masters in Tulla.
- **Where it applies.** `ScriptContent.Dialog(number, rules)` applies the fixes
  of the given profile after reading the winning copy; without a profile it reads
  the file as the retail game does, with no fix at all (a tool's view), so a caller in a game session
  must pass the session's rules; `AreaScriptHost.LoadDialog` takes them as a
  required argument. Change detection (`Changed`, `VerifySeen`)
  stays on the stored bytes. `DialogRead.Fixes` lists every attempt. The AREA
  conversation passes the session's current `Rules.Data` at each dialog read
  (rule 1 of the rule modes: read at the decision).

## Fixes

| Ledger | Switch (Original `true`) | Files | Original behaviour | Steamwoven |
| --- | --- | --- | --- | --- |
| DF1 | `StoneExamineTextLost` | `dlg/03042blue_stone_exa.dlg`, `dlg/03043red_stone_exa.dlg`, `dlg/03044green_stone_exa.dlg`, `dlg/03045yellow_stone_exa.dlg` (`CompleteLastRecord`) | The only record lacks its effects field, the dialog load (0x412E10) opens nothing, and examining the stone (print line) shows nothing. | The record is read with an empty effects field and the print line shows its text. |
| DF2 | `NpcLineEffectsInResponseLost` | `dlg/01306benjamin_gershwin.dlg` record 315 (`MoveResponseToActions`) | The NPC line's effects (give item 5629, quest experience of level 2, local flag 6) are written in its response field, which is never read for an NPC line, so nothing happens. | The effects apply when the line is shown. |
| DF3 | `ReplyFinalLineInResponseLost` | `dlg/01009mayor_blackroot.dlg` record 361 (`MoveResponseToActions`) | A low-intelligence reply holds its final-line action (`fl 370`) in the response field; `atoi` reads 0 and the reply ends the talk after its reaction change. | The final-line action follows the reaction change, as in the 1,197 installed player replies whose response is empty and whose effects end with an `fl N` operation that starts the field or follows a comma. |
| DF6 | none (both modes) | `dlg/01718theo_brightstart.dlg` reply 66 (`LowerResponseToNpcRecord`) | The reply asks for an expert teacher and its response is 73, a Player record; its twin 65 and the copies 75 and 76 have 72, the NPC line before it. After the teacher's refusal the talk follows 73: a male hero gets the raw marker as the NPC's line, for a female hero the game very likely crashes (inferred, [FLM3](../research/ledger/scripts.md#final-line-to-a-node-the-dlg-lacks-arc-script-2790)). | The response is 72 (ARC-SCRIPT-5426). |
| DF7 | none (both modes) | `dlg/01605gar.dlg` reply 294 (`NameJoinNode`) | The reply asks the NPC to join again with `jo 300`, one operand short (the file's other joins are `jo 0 330`): 300 is read as the first operand, which forces the join, and the node is missing. The NPC joins and the window goes blank ([DFJ4, DFJ5](../research/ledger/scripts.md#forced-join-and-unwait-of-a-dialog-arc-script-5410)). | The action is `jo 1 300`: the join stays the forced one, and the NPC says record 300, the acceptance, with that record's replies. A departure from the original in both modes by the owner's decision of 2026-12-23 (ARC-SCRIPT-5437): "Да, показывай реплику согласия Гара в обоих режимах". A refused join is unchanged: the refusal line, then 610. |
| DF11 | `RaisedCompanionRefusalForgotten` | `dlg/01869magnus_ressurect.dlg` and `dlg/01874raven _resurrect.dlg`, replies 2, 3, 8, 9 (`SetAskedFlag`) | The replies that ask the raised companion back write local flag 1, one of them 0 into it; the scripts ask for flag 30, so each talk after a refusal begins with the first thanks ([R6935-1](../research/ledger/ARC-SCRIPT-6935.md)). | The replies set flag 30, as those of the other companions do, and the next talk begins at node 7 (ARC-SCRIPT-6935). |
| DF12 | none (both modes) | The dialogs 1970 to 1985 of the masters in Tulla, each named with the record of its offer (`AskFiveSpells`; 1975 has two) | The replies to the offer of the mastery test do not ask for the five spells the mastery needs; the water master asks for those of Divination ([R6942-1, R6942-2](../research/ledger/ARC-SCRIPT-6942.md)). | Every reply that leads to the named record asks for the five spells of the master's college: `scC 5` is added to its condition, or takes the place of another college's. A departure from the original in both modes by the owner's decision of 2027-01-01 (ARC-SCRIPT-6942): "По этой школе фикс в оба режима". |
| DF13 | `SecondMasteryTestWhilePending` | The same dialogs but 1975, each named with the line of the unanswered offer: 95, in 1979 101, in 1984 94 (`AskNoPendingTest`) | While a test is pending, a master whose offer was left unanswered offers his own again and gives a second medallion; the end of the test counts both, and the mastery goes to the lower college ([R6942-4](../research/ledger/ARC-SCRIPT-6942.md)). | The replies that lead to that line ask that no test is pending (`gf2411 0` is added), as their twins do; the other replies of the talk stay (ARC-SCRIPT-6961). |
| DF14 | `LostTestMedallionStaysLost` | The dialogs 1970 to 1985, each named with the answer to the hero who has not yet done the test: 115, in 1975 410, in 1979 121, in 1984 114 (`GiveMedallionAgain`) | A master gives the medallion once. Who lost it while the test is pending gets no other, and the portal stays closed ([R6942-7](../research/ledger/ARC-SCRIPT-6942.md)). | The answer, which speaks of the medallion already, hands it over. Where it is handed over (`SessionDialogInventoryPort`, `AreaMasteryMedallion`) a party that holds one gets none, and a master who has none left gives [one of ours](own-prototypes.md#rows) (ARC-SCRIPT-7001). |

The digests are in the catalogue; every file has one copy in the installed game, except DF6's: the fix names the winning copy
(`arcanum4.dat`), and the one it replaces (`arcanum3.dat`) holds the same slip.
`01957game_of_witt` (IQ fields `N, -N`) is not a fix: the game reads the first
number and the second one's meaning is unknown.

## Schematic products (DF8)

`SchematicProductFix.Table` holds one row for each schematic whose product line names the wrong item: the ledger row, the schematic, the installed base
number and the corrected one (a base number is the prototype file's number less 20). `SchematicCatalog` applies it when it reads a record of
`rules/schematic.mes`, so the crafting window, the gamepad's page, the assembly and a schematic's discipline all see the corrected product. A row
applies only while every alternative of the line is the installed number; a table of a patch or a mod that names another item is read as it stands. The
player's files are not changed. Every row is one of `DataFixProfile.BothModesRows`, so the reader asks for no rule mode.

| Ledger | Switch | Schematic | Original behaviour | Both modes |
| --- | --- | --- | --- | --- |
| DF8 | none (both modes) | 5040, Medical Arachnid | The product is 15176, a twin without a script or a spell: thrown, it lies on the ground ([R6636-6, R6636-8](../research/ledger/ARC-TECHNOLOGY-6636.md)). | The product is 15212, the one Hieronymous Maxim gives: thrown, it follows the party and heals. It is also 100 stone lighter, worth 4000 instead of 4200, and named by the game's own text for it, "Medical Arachinid". By the owner's decision of 2026-12-30 in Original too: "для Original тоже исправить" (ARC-TECHNOLOGY-6774). |
| DF9 | none (both modes) | 5050, Illuminated Decoy | The product is the same 15176, another item than the schematic names; its own item, 15170, is made by nothing ([R6636-9](../research/ledger/ARC-TECHNOLOGY-6636.md)). | The product is 15170, the Illuminated Decoy, which works by [our own prototypes](own-prototypes.md). By the same decision of 2026-12-30, "для Original тоже исправить" (ARC-TECHNOLOGY-6636). |

A twin made before the correction stays what it is: the save names its prototype, and no loaded item is turned into another one.

## Stock lists (DF10)

`InventoryStockFix.Table` holds one row for each line a stock list lacks: the ledger row, the list, the paper that stands beside it and the paper that is added. `InventorySourceRules` applies it when it reads a list, so
the restock and everything else that reads the list see it. The line is the last one and has the rate of the paper beside. A list without the paper beside, or one that has the added one already (a patch, a mod), is read as it
stands. The player's files are not changed.

| Ledger | Switch | Lists | Original behaviour | Both modes |
| --- | --- | --- | --- | --- |
| DF10 | none (both modes) | 7 (Inventor), 115 (Multi-Inventor) | The paper of schematic 5050, 14114, is in no list and lies nowhere ([R6636-9](../research/ledger/ARC-TECHNOLOGY-6636.md)). | Rate 10, as the paper of schematic 5040, 14113. By the owner's decision of 2026-12-30 (ARC-TECHNOLOGY-6636). |

A merchant whose stock is made keeps it: only the next [restock](../world/barter-runtime.md) rolls the new line. `rules/InvenSourceBuy.mes` is read as it stands, so these merchants sell the paper and do not buy it back.

## Scripts

`ScrRepairs.Installed` (`Arcanum.Scripting`) holds one row for each installed script that runs with corrected lines: its number, its count of lines, the switch of `ScrRuleProfile` that keeps it as installed, and for each corrected line the
action the installed script runs there, its condition when it has one with the action it runs when that fails, and the whole line that runs in its place. The interpreter asks the table when a run begins, so an event, a call, a call-ex and the run after a reply all see the corrected script, and the
switch is read at each run. A row applies only while the script has that many lines and every named condition and action; the copy of a patch or a mod runs as it stands. Neither the player's files nor `ScriptContent` change, and a save holds script
numbers only. A row can also name dialog scripts that this script's change script leaves in the dialog slot (`KeptDialogs`), and
lines that follow the installed ones (`Added`), which a corrected line jumps to.

A new case is a row, and a switch of its own name with its line in the [rule modes](../world/rule-modes.md); a repair the owner wants in both modes has none. Two older repairs, of a jump and of a call whose line is computed or passed on (`CreatureRunTileNeverRuns`,
`HelmetUnwieldKeepsEffect`), are in `ScrInterpreter` itself.

| Ledger | Switch (Original `true`) | Scripts | Original behaviour | Steamwoven |
| --- | --- | --- | --- | --- |
| [R6934](../research/ledger/ARC-SCRIPT-6934.md) | `RaisedVirgilLosesHisWords` | 1801 line 2, 1849 lines 9 and 10, 1997 (kept dialogs 1841, 1847, 1849) | Virgil's thanks after a raise are a missing line, his later self loses its dialog, a fight takes the talk away. | The thanks are said, the later self has its own words and dialog, the talk outlasts a fight (ARC-SCRIPT-6934). |
| [R6935](../research/ledger/ARC-SCRIPT-6935.md) | `RaisedCompanionOfferSlips` | 2461 lines 4 to 8, 2277 line 1, 1844 line 3 | Dante's offer opens again after he took it and its flag leaves him one line for good; Waromon, left behind, makes no offer; Torian Kel's thanks float over everybody near. | Dante's talk ends and the flag goes off, Waromon makes his offer, the thanks float over Torian Kel alone (ARC-SCRIPT-6935). |
| [R6942-3](../research/ledger/ARC-SCRIPT-6942.md) | none (both modes) | 2698 line 0, and 49 added lines | The end of the mastery test in Tulla asks for the medallion only: without the five spells the one test is used up and gives no mastery. | A college counts only with its medallion and its fifth spell; when none counts, the hero is back in Tulla with nothing marked (ARC-SCRIPT-6942, owner decision 2027-01-01). |
| [R6933](../research/ledger/ARC-SCRIPT-6933.md) | `RaisedLoghaireCountsAsDead` | 3054 line 0 | Loghaire's raise sets the flag of his death (2690) again, so the ending shows the Wheel Clan slide of a dead king (32). | The raise takes the flag off, and slide 31 is shown (ARC-SCRIPT-6933). |
| [R6955](../research/ledger/ARC-SCRIPT-6955.md) | `SpiritWordsUnheard` | 1863 line 38; the scripts of `ScrSpirits`, below | Elder Joachim's spirit would answer with a reply of the hero's (dialog line 65); it is never heard there. | He says his own last line, 69 (ARC-SCRIPT-6955). |
| [R6956](../research/ledger/ARC-SCRIPT-6956.md) | `RaiseScriptsMisplaced` | 2007 (kept dialog 2273), 2271 lines 1, 9, 10 and 2 added, 2717 line 2 and 2 added, 2715 lines 0, 9, 10 and 2 added, 1051 line 2; the points of `ScrPlacements`, below | A fight takes Vollinger's talk after a raise away; Sogg's gives him another man's dialog and asks one who follows to join; Jyheirad's thanks are asked for while he is dead; Bates's raise would reset the count of the Pit fights. | The talk outlasts a fight; Sogg thanks and keeps 1644; the thanks come a second later, once; the flag of Bates's death goes off (ARC-SCRIPT-6956). The lines of 2271 and 2715 hold in both modes: an Original game does not reach them unless it began under Steamwoven. |
| [R6924-2](../research/ledger/ARC-SCRIPT-6924.md) | `SpokenOutJoachimGreetsAsAlive` | 1912 line 21 and 2 added | Elder Joachim's spirit says its last line (59), and the run goes on into the talk of the living: node 1, or his last line as a living man (44). | The run ends after line 59 (ARC-SCRIPT-6928). |

`ScrSpirits.Installed` names the 15 installed dialog scripts that count as having the death speech flag 0x8 while `SpiritWordsUnheard` is off, so a called spirit says the words they hold for it: 1839, 1855, 1858, 1874, 1886, 2265, 2275, 2277, 2835, 2871, 2872,
2887 and 3095 (companions), 1072 (Dr. Fenwick) and 1863 (Elder Joachim). A row applies only while the script has its count of lines and the lines that lead to those words. The flag counts in a talk with the spirit only; a script that calls a line of such a
script on the dead one is refused as before. Two more, 2273 (Vollinger) and 2271 (Sogg Mead Mug), count so while `RaiseScriptsMisplaced` is off.

`ScrPlacements.Installed` names three attachment points that run another script than the one that stands there while `RaiseScriptsMisplaced` is off: Vollinger's raise point (2273, beside dying script 2274) runs nothing, Sogg Mead Mug's
empty dying point (beside dialog 1644) runs 2272, Gilbert Bates's empty raise point (beside dying script 1037) runs 1051. The dispatcher asks the table at the dying and raise points only. Nothing is written into the slot, so a save holds
what is installed and an older one has the correction too. A row applies only while the script it runs, or leaves out, has its count of lines and the named line.

## Coverage

- [`DataFixTests`](../../tests/Arcanum.Data.Tests/Fixes/DataFixTests.cs)
  (synthetic): profiles, exact-copy matching (other copy, other path, Original),
  every operation (empty and non-empty effects field, refusal on a plain number
  and a missing record), catalogue validation, `ScriptContent` with and without
  rules and change detection on the stored file.
- [`DataFixRealDataTests`](../../tests/Arcanum.Data.Tests/Fixes/DataFixRealDataTests.cs)
  (`RealData`, `DAT_ROOT`): every installed fix matches its file and applies in
  Steamwoven only, DF6, DF7 and DF12 in both modes with no other field changed (DF12: no way through any of the sixteen talks to the medallion without the five spells), DF13 in Steamwoven only (while a test is pending no way to a second medallion, and each changed line keeps a reply for everybody), DF14 in Steamwoven only (one line of each talk changed, reached by the reply of a hero with a pending test only); DF1 turns an empty file into one record, DF2 and DF3 keep
  every record and move exactly the response bytes. Structure only.
- [`SchematicProductFixTests`](../../tests/Arcanum.Data.Tests/Fixes/SchematicProductFixTests.cs) (synthetic) and `SchematicRealDataTests` (installed table: only 5040 and 5050 change): DF8 and DF9;
  `QuestScenarioCraftedArachnidRealDataTests` (`RealData`): made in the bag, thrown, it follows and heals the hero in both modes.
- [`InventoryStockFixTests`](../../tests/Arcanum.Data.Tests/Fixes/InventoryStockFixTests.cs) (synthetic) and `IlluminatedDecoyPaperRealDataTests` (`RealData`): DF10.
- [`ScrRepairsTests`](../../tests/Arcanum.Scripting.Tests/Scr/ScrRepairsTests.cs) (synthetic, and `RealData`: every row fits its installed script); `QuestScenarioCompanionsAfterDeathRealDataTests` plays the rows of both tables' companions (Virgil, Dante, Waromon, Torian Kel, Loghaire, Vollinger, Sogg; DF11: Magnus, Raven) in both modes, `QuestScenarioTullaMasteryRealDataTests` the row of 2698, DF12, DF13 and DF14.
- [`ScrPlacementsTests`](../../tests/Arcanum.Scripting.Tests/Scr/ScrPlacementsTests.cs) (synthetic, and `RealData`: every row fits its installed script); `QuestScenarioNeverHeardRealDataTests` raises Jyheirad and Bates in both modes, and Vollinger and Sogg as installed.
- `LostItemGivenAgainTests` (synthetic): the port that gives a lost item again.
- [`ScrSpiritsTests`](../../tests/Arcanum.Scripting.Tests/Scr/ScrSpiritsTests.cs) (synthetic, and `RealData`: every row fits its installed script, which lacks the flag); `QuestScenarioNeverHeardRealDataTests` calls the 15 spirits in both modes.

## Limits and NOT READY

- Only DLG files, scripts, schematic products and stock lists; other formats get operations when a defect needs one.
- The viewer runs neither print line nor float line (dispatcher set S3), so DF1
  has no visible effect there yet. Its dialog grammar does not admit `xp` in NPC
  effects, so under Steamwoven a conversation that reaches Gershwin's line 315
  would stop at an `UnsupportedOperation` frontier until experience lands (under
  Original the line has no effects). Neither NPC is on the Crash Site.
- A fix keyed to a digest does nothing on another release or a modified file;
  such a copy needs its own entry.
