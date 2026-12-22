# Generated completability checks (epic #4341, layer 2)

Checks whose list is generated from the player's installed data, so no expectation is written by hand. They are opt-in like the other real-data checks: `DAT_ROOT` = the installed game folder;
without it the test is inconclusive, which is not a pass. Reports hold identifiers and counts only, never game text. The scenarios that play a chain are [quest scenarios](quest-scenarios.md); the
numbers the checks start from are the [quest, dialog and scene inventory](../research/quest-dialog-scene-inventory.md).

## Common form (`src/Arcanum.Presentation/Scenario/`)

- `ModuleScripts.Read(stack)`: every script and dialog file of the module and the scripts it attaches (prototypes, placed objects, tiles, sectors, terrain templates), with
  the module's `rules/map.patch` applied to the maps' objects as the original applies it. Nothing is run.
- `ScriptReach.From(scripts, roots, dialogs)`: the lines a run can reach from the roots. It evaluates no condition, so both arms count: the set is an upper bound ("could be reached"), not a proof that
  a player gets there.
- `CompletabilityReport`: `Counts` (what was covered), `Rows` (the full list, printed by the test) and `Findings` (kind, subject, detail). `PinLines()` is what a test pins with `RealDataPins`: a new
  finding, a lost finding and a changed count all fail.
- A finding is checked against the original data first. A fact of the data is pinned and explained here; a defect of Steamwoven gets an issue. To rewrite a pins file after that check, run the test once with
  `ARC_PINS_WRITE=1` (it ends inconclusive) and review the diff.

## Quest states (ARC-SCRIPT-5362)

`QuestStateReachRealDataTests`, about 4 s plus the build; the synthetic tests are `QuestStateReachTests`.

```sh
DAT_ROOT=/Applications/Arcanum ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.Presentation.Tests \
  --filter "FullyQualifiedName~QuestStateReachRealDataTests" -v q --nologo --logger "console;verbosity=detailed"
```

For each quest a script or dialog file names, the check lists every state the data writes and the setters (`scr N`, `dlg N`) a root can reach. A script setter counts when its line is reached; a dialog
setter counts when its file has an entry (a root some map holds reaches the script of its number, or a placed object's dialog-override point names it). A state with no such setter is the finding
`quest-state-unreachable QUEST:STATE`, with its unreached setters.

Not covered: which record of a dialog file a talk reaches (#5363), whether the conditions on the way can hold, and trap scripts as roots (left out as in the
inventory).

Result: 156 quests, 567 written states, 556 with a reachable setter, 11 findings.

### Known data facts

Each setter below exists in the installed data, but no prototype, placed object, tile or sector carries it, no dialog-override point names it, `rules/map.patch` attaches it to nothing, and no script calls it or attaches it (every literal operand of
every script was searched). The scripts are among the 29 the inventory lists as reached by no root. So the data gives neither the original nor Steamwoven a way to run them, and none is a defect of Steamwoven.

| Finding | Unreached setter | The quest's other states |
| --- | --- | --- |
| 1006:3, 1007:3 | scr 1024, scr 1025 | 1, 2, 4 and 6 are reachable |
| 1043:6 | scr 2185 | 2 and 4 are reachable |
| 1052:6 | scr 2153 | 1, 2 and 4 are reachable |
| 1097:6 | scr 1501 | 1, 2, 4 and 5 are reachable |
| 1121:1, 1121:2, 1121:6 | dlg 1737, scr 2246 | only 3 and 4 are reachable (dlg 1665): no file with an entry offers or accepts the quest |
| 1124:1, 1124:2 | dlg 1735 | only 4 is reachable (dlg 1739): no file with an entry offers or accepts the quest |
| 1131:6 | scr 2133 | 1, 2 and 4 are reachable |

Quest 1066 is only read; the dead-end report (#5364) judges it.

### Differences from the inventory

The test repeats the inventory's reading (no map patch, no dialog resumes) and asserts its numbers: 2399 scripts, 1809 roots, 156 quests, 117 quests set by a script in 161 writes, 150 and 457 (quest, state) pairs named by scripts and by
dialog files, 1 quest only read, 2 numbers written without a state. The pinned numbers then differ for these reasons:

| Number | Inventory | Check | Why |
| --- | --- | --- | --- |
| Dialog files | 709 | 697 | 8 files bear a name no script's name leads to, so the game cannot open them (numbers 1016, 1017, 1150, 1523, 1800, 1853, 2899, 2990), and 4 hold no record (3042-3045, the `unread` count). They add no (quest, state) pair: the 457 agree |
| Dialog files with an entry | 610 | 641 | 7 of the 12 files above had an entry (603 remain); 38 more files get one through a dialog response of -N, which resumes the script at line N (and may call the script of another file) and which the inventory did not follow |
| Roots | 1809 | 1811 | `rules/map.patch` attaches 2 more scripts, which the inventory did not apply |
| Quests set by a script, script writes | 117, 161 | 118, 168 | the same responses (6 writes) and the map patch (1 write) |
| Quests set by a dialog file | 155 | 155 | the inventory counts every file; the check only files with an entry (154 without the responses above) |
