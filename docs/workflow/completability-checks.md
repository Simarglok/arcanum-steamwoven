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

## The regular run (ARC-DEV-5365)

```sh
./arcanum smoke data-checks
```

`tools/local_dev/data_checks.py` runs the three checks of this page and every quest scenario class (`QuestScenario*RealDataTests`, [quest scenarios](quest-scenarios.md); a new file joins by its name) as
one `dotnet` place of the launch queue: one build, then three test processes side by side.

- **Data.** `DAT_ROOT` when it is set, else the installed game where the package smoke looks for it. Without one the command prints `DATA-CHECKS NOT RUN` and exits 3: not a pass. The caller's `ARC_*`
  switches (such as `ARC_PINS_WRITE`) are dropped.
- **Verdict.** Read from the result files: a failed test, a skipped (inconclusive) test, a class without a result and a test process whose exit does not fit its results (a crash, a kill) each print `DATA-CHECKS FINDING ...` with the test and its
  message and fail the run (exit 1). For a pinned check the message names the added, lost or changed pin line.
- **Known failures.** `tools/local_dev/data_checks_known.json` lists tests that are red on main: `test` (`Class.Method`), `symptom` (a regular expression its message shows), `task` and `since`. Such a
  failure prints `KNOWN` and does not fail the run, and every other failure still does. The entry does not apply when the message lacks the symptom, or unless GitHub says that the issue of its task is open (closed or unreadable counts as a finding). A listed
  test that passes prints `STALE`: the PR that repairs it drops its entry.
- **Place: `./arcanum daily`** ([daily package build](packaging.md#daily-package-build-arc-dev-062)), not the merge gate. Measured on 2026-12-23 with other lanes' runs beside it: the three
  generated checks take 57 s of test time (quest states 10 s, dialog walk 20 s, dead ends 26 s), the 47 scenario classes 27 min 40 s; the whole command, in three parts, 14 min 40 s with the build. A
  merge gate may add at most about two minutes to a PR, and the zones these checks cover (Data, Scripting, Session, World and Presentation) are touched by nearly every code PR. The three generated
  checks alone would fit, but they stay with the scenarios: one command, one verdict and one known list. A PR that changes a check, or a rule one of them covers, runs that class or the whole command by hand.

## Quest states (ARC-SCRIPT-5362)

`QuestStateReachRealDataTests`, about 4 s plus the build; the synthetic tests are `QuestStateReachTests`.

```sh
DAT_ROOT=/Applications/Arcanum ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.Presentation.Tests \
  --filter "FullyQualifiedName~QuestStateReachRealDataTests" -v q --nologo --logger "console;verbosity=detailed"
```

For each quest a script or dialog file names, the check lists every state the data writes and the setters (`scr N`, `dlg N`) a root can reach. A script setter counts when its line is reached; a dialog
setter counts when its file has an entry (a root some map holds reaches the script of its number, or a placed object's dialog-override point names it). A state with no such setter is the finding
`quest-state-unreachable QUEST:STATE`, with its unreached setters.

Not covered: which record of a dialog file a talk reaches (the [dialog walk](#dialog-walk-arc-script-5363) opens each record by itself), whether the conditions on the way can hold, and trap scripts as roots (left out as in the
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

Quest 1066 is only read: see the [dead-end report](#dead-end-report-arc-script-5364).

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

## Dialog walk (ARC-SCRIPT-5363)

`DialogWalkRealDataTests`, about 30 s plus the build (four files at a time; the step limit per file bounds it); the synthetic tests are `DialogWalkTests`.

```sh
DAT_ROOT=/Applications/Arcanum ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.Presentation.Tests \
  --filter "FullyQualifiedName~DialogWalkRealDataTests" -v q --nologo --logger "console;verbosity=detailed"
```

- **Stage.** `DialogStage` opens a dialog file without a map: one invented NPC (the synthetic holder, whose dialog script bears the file's number) and the pre-made hero on an empty field, with the game's own session,
  inventory, combat, AI and conversation hosts and dialog flow. Every file is walked this way, with or without an entry on a map.
- **Walk.** `DialogWalk` opens every NPC record once as the file has it (its line and action run, its replies are planned) and chooses every player's response once, each on a new stage. A response is chosen whether or not its
  gender, intelligence and condition would offer it: its record is opened as a plain line with that one reply, and the reply's own action and transition run. The next record's line and action run too, and a "return to script" resumes the installed
  script. This is record coverage, not every combination of choices.
- **Limit.** At most 4096 steps per file (a step is one opened record or one chosen response); a file that needs more is the finding `step-limit`. None does.
- **Files.** All 709, with the data fixes of the Steamwoven mode; `-unnamed` marks a file no script's name leads to.
- **Log watchdog.** The flow's log lines of each talk go to the game's `SessionWatchdog`, one per talk.

Result: 709 files, 15291 records opened, 39472 responses of which 39104 were chosen, 25979 effects tried of which 20 were refused, 20 watchdog hits. The other 368 responses cannot be chosen: 191 are blocked, 172 lead to a
record that stops, 5 are never shown.

### Known findings

| Finding | Count | Cause |
| --- | ---: | --- |
| `response-stops` 1718:66 | 1 | Data slip of the original, [#5426](https://github.com/Simarglok/arcanum-steamwoven/issues/5426): the reply asks for an expert teacher, and its own response, which the reply after the refusal follows, is a Player record (73, its twin has 72) |
| `response-blocked` ... `jo` or `uw` as operation 0 or 1, `UnsupportedOperation` | 47 | Defect [#5410](https://github.com/Simarglok/arcanum-steamwoven/issues/5410): the forced join and unwait are not admitted |
| `response-blocked` ... `gf`, `lf` or `rp` as operation 2 or 3, `UnsupportedOperation` | 66 | Defect [#5411](https://github.com/Simarglok/arcanum-steamwoven/issues/5411): operations after a final line are not admitted |
| `response-blocked` ... `TargetUnsupported` with no operation | 25 | Defect [#5412](https://github.com/Simarglok/arcanum-steamwoven/issues/5412): a final line that is a generated insult line |
| the other `response-blocked` | 53 | Defect [#5413](https://github.com/Simarglok/arcanum-steamwoven/issues/5413): damaged operations are read strictly |
| `record-stops` | 42 | Defect [#5413](https://github.com/Simarglok/arcanum-steamwoven/issues/5413): the same, in a condition, action or text that stops the whole record |
| `response-target-stops`, `watchdog` | 172, 20 | Follow from `record-stops`: the responses that lead to such a record, and the talks that fail before their window (`dialog-without-node`) |
| `response-not-shown` `u:12` | 5 | As the original: the repair service reply is never offered (ledger DSV1, DSV2) |
| `effect-refused` `ReputationCommand Skipped` | 20 | Data: a reputation number the session does not hold; recorded as skipped and the talk goes on ([dialog runtime](../scripting/dialog-conversation-runtime.md)) |
| `script-refused` 1311:32, 1311:35, 1311:47 | 3 | Data: script 1311 opens dialog node 0 (line 18), which its file does not have |
| the other `script-refused` | 11 | Limit of the stage, which has no hosts for them: the resumed script stops a spell (action 130), damages or heals (60, 75, 138), makes prone (93), removes an effect from an object (78), transforms into a critter (40) or asks for a wielded weapon's type (70). A map's script refusals are the [script refusal census](../research/script-refusal-census.md)'s |

Not covered: whether a talk reaches a record, the female hero's lines, the steps inside a generated talk (trainer, healer, rumor, directions, newspaper) beyond its first screen, whether an installed NPC would join, wait or attack (the holder agrees to follow, waits when a
response unwaits it, holds a healing item and never turns on the hero by itself), and where a teleport leads (the stage takes every one unchecked). A `record-stops` line names the first refusal of its record only: another damaged reply of the same record shows when the first is
mended (#5413).

## Dead-end report (ARC-SCRIPT-5364)

`DeadEndsRealDataTests`, about 25 s plus the build (it runs the dialog walk for the blocked replies); the synthetic tests are `DeadEndsTests`.

```sh
DAT_ROOT=/Applications/Arcanum ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.Presentation.Tests \
  --filter "FullyQualifiedName~DeadEndsRealDataTests" -v q --nologo --logger "console;verbosity=detailed"
```

`DeadEnds` lists, and the test pins:

- **`quest-only-read QUEST`**: a script or dialog file tests the quest and nothing in the module writes it. Verdict: data.
- **`quest-state-never-written QUEST:STATE`**: a test a root can reach asks for a state no reachable setter gives. `+` marks a test for "at least" (`qa`); `game-wide` marks a test of the shared state (condition 7). The states the game gives by itself count as
  given: the hero's quest starts unknown (0), the shared one accepted (2) and follows the hero's completion or botch, and a quest a script completed for everyone becomes "completed by another" (5) for the hero (ledger QL2, SQ2, SQ7, SQ17). Verdict: data.
- **`dialog-no-way-out FILE:RECORD`**: some hero (either gender, intelligence 1 to 20; the entry names them) can never leave the talk from this record, even when every condition answers well. Ways out: a response of 0 or a script line, an operation or a window that ends
  the talk, and the game's own farewell when no reply is offered (every reply has a condition, or none is for this hero). Only the first five replies count, and a reply may lead to a player's record, as in the original (0x416AB0, 0x414E60). Verdict: data.
- **`dialog-no-way-out-steamwoven FILE:RECORD`**: the same, but only because Steamwoven blocks the replies that lead out (`response-blocked` and `response-target-stops` of the dialog walk). Verdict: a defect; the entry names its issue and the blocked replies.

The count `dialog-records-exit-only-on-condition` is no finding: in these records some hero stays as long as the conditions of the replies answer against them. Whether they can is not checked.

Result: 151 quests read, 155 written; 1 quest only read, 17 states never written, 0 records without a way out in the data, 39 without one in Steamwoven.

| Finding | Verdict |
| --- | --- |
| 1066 (dlg 1305) | Data: one dialog file tests the quest, no script or dialog file sets it |
| 1006:3, 1007:3, 1124:2 | Data: the setters are the unreached ones of [Known data facts](#known-data-facts) |
| 1022:1, 1043:1, 1111:1, 1134:1 | Data: the quest is never only "mentioned"; the reachable setters start at 2 |
| 1041:3, 1138:3 | Data: the quest has no "achieved" step; the setters give 1, 2, 4 and 6 |
| 1118:6, 1125:6, 1126:6, 1127:6, 1129:6 | Data: no setter botches the quest |
| 1112:5, 1114:5, 1137:5+ | Data: "completed by another" needs the shared state completed before the hero completes the quest, and no script does that for these quests |
| 28 records of 1046, 1074, 1089, 1620, 1646, 1761 and 2343 | Defect [#5413](https://github.com/Simarglok/arcanum-steamwoven/issues/5413). In 1046:552 and 1646:326 the only reply joins the party at a node that is a player's record; the original takes it as a line |
| 7 records of 2194 | Defect [#5411](https://github.com/Simarglok/arcanum-steamwoven/issues/5411) |
| 4 records of 1066, 1270 and 1352 | Defect [#5410](https://github.com/Simarglok/arcanum-steamwoven/issues/5410) |

A test that never holds only keeps its own branch closed; the quest's other states are not affected.

Not covered: whether a talk reaches the record, whether a condition on the only way out can hold, the nodes inside a generated talk (trainer, rumor and the like count by the reply's own response), a join, unwait or lesson the NPC refuses (the check follows the hero who is accepted), and a
hero's intelligence above 20.
