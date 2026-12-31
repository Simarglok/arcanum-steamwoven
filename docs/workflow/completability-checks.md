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
- A finding is checked against the original data first. A fact of the data is pinned; a defect of Steamwoven gets an issue. The causes known so far stand below, a new one goes into
  [a file of its own](completability-causes/README.md). To rewrite a pins file after that check, run the test once with `ARC_PINS_WRITE=1` (it ends inconclusive) and review the diff
  ([real-data pins](toolchain.md#real-data-pins-arc-data-1435), also after a merge conflict).
- The results below name the pins file and do not copy its numbers, which would conflict here too: `grep '^count' tests/Arcanum.Presentation.Tests/*.pins.txt` prints them. The numbers in
  [differences from the inventory](#differences-from-the-inventory) explain a comparison of 2026-12 and are not kept up to date.

## The regular run (ARC-DEV-5365)

```sh
./arcanum smoke data-checks
```

`tools/local_dev/data_checks.py` runs the three checks of this page and every quest scenario class (`QuestScenario*RealDataTests`, [quest scenarios](quest-scenarios.md); a new file joins by its name) as
one `dotnet` place of the launch queue: one build, then three test processes and the lane of the area inputs side by side ([where the time goes](#where-the-time-goes-arc-dev-5510)).

- **Data.** `DAT_ROOT` when it is set, else the installed game where the package smoke looks for it. Without one the command prints `DATA-CHECKS NOT RUN` and exits 3: not a pass. The caller's `ARC_*`
  switches (such as `ARC_PINS_WRITE`) are dropped.
- **The area inputs (ARC-DEV-5620).** Beside the three processes a fourth lane runs the real-data tests that read an `ARC_AREA_*` or `ARC_CAVE_*` input (Data, Presentation, Session and World projects, one after another). They
  skip themselves with `DAT_ROOT` alone, so nine were red on main unseen. The command sets every variable from the launcher's roles (`GAME_ROLES` in `tools/local_dev/launch.py`): `ARC_AREA_RESOURCE1` is `arcanum1.dat`, `ARC_AREA_RESOURCE2` is `arcanum2.dat`.
  A test class joins by the variable its file names. `python3 -B -m tools.local_dev.data_checks --area` runs only this lane. An input the installation lacks is a finding. A test whose input no installation holds (`NO_INPUT`: the private manifest `ARC_AREA_ORACLE`)
  prints `DATA-CHECKS SKIPPED` with the input it needs and is counted in the last line.
  Cost, measured on 2026-12-24 with other lanes' runs beside both: the whole command took 157 s on main and 183 s with this lane (its own 112 s run beside the three processes of 141 to 147 s; the rest is the build of three more
  test projects), so it stays here and not in a step of its own. This lane alone took 127 s with a first build. The memory of the fourth lane was not measured.
- **Verdict.** Read from the result files: a failed test, a skipped (inconclusive) test, a class without a result and a test process whose exit does not fit its results (a crash, a kill) each print `DATA-CHECKS FINDING ...` with the test and its
  message and fail the run (exit 1). For a pinned check the message names the added, lost or changed pin line.
- **Known failures.** `tools/local_dev/data_checks_known.json` lists tests that are red on main: `test` (`Class.Method`), `symptom` (a regular expression its message shows), `task` and `since`. Such a
  failure prints `KNOWN` and does not fail the run, and every other failure still does. The entry does not apply when the message lacks the symptom, or unless GitHub says that the issue of its task is open (closed or unreadable counts as a finding). A listed
  test that passes prints `STALE`: the PR that repairs it drops its entry.
- **Host errors.** Each error of a host the session caught and went on from in these tests prints `DATA-CHECKS HOST-ERROR xN ...` with its place, first message and one test. It is a warning and never fails the run
  ([log watchdog](toolchain.md#log-watchdog-arc-dev-4150)).
- **Place: `./arcanum daily`** ([daily package build](packaging.md#daily-package-build-arc-dev-062)), not the merge gate. Measured on 2026-12-24 with other
  lanes' runs beside it: the whole command, with an up-to-date build, takes about 3 minutes (2:33 to 3:08; 3:03 with the lane of the area inputs); on 2026-12-31, with more scenarios, 3 to 14. A
  merge gate may add at most about two minutes to a PR, and the zones these checks cover (Data, Scripting, Session, World and Presentation) are touched by nearly every code PR. The three generated
  checks alone would fit, but they stay with the scenarios: one command, one verdict and one known list. A PR that changes a check, or a rule one of them covers, runs that class or the whole command by hand.

### Where the time goes (ARC-DEV-5510)

Measured on 2026-12-24, three runs before and three after the change, alternating, at a load average of 12 to 19 on 14 cores; the 103 tests are the same.

| | Before | After |
| --- | ---: | ---: |
| Whole command, median (three runs) | 668 s (617, 668, 682) | 179 s (153, 179, 188) |
| Processor time of the three test processes | 2226 and 2436 s (the third reading was lost) | 633 to 728 s |
| Highest resident memory of the three together | 7.5 to 8.2 GB | 4.6 to 4.9 GB |
| The three parts, first pair of runs | 397, 407, 612 s | 146, 156, 173 s |

Seconds per test in the first pair of runs. The set-up is the time of the map loads (the `load.worker` span of `ARC_PERF_PROBE`) in a separate run of the old build with fewer processes beside it, so its
seconds are lower; the rest of a test is its work: game time, scripts and assertions. Where a profile gives the share instead, the row says so.

| Test | Map loads | Before | After | Set-up before |
| --- | ---: | ---: | ---: | --- |
| `NpcThrow.A_free_NPC_throws_its_lent_dagger_which_flies_lands_and_hurts_by_the_decided_check` | 1 | 398 | 126 | 0 % of the profiled 40 s |
| `WindowWalk.The_hero_walks_the_full_route_to_the_town_through_every_window_move` | 73 | 153 | 42 | 69 of 89 s (78 %) |
| `ShroudedHills.The_Shrouded_Hills_chain_with_the_original_rules_from_the_payment_talk_on` | 1 | 47 | 10 | 1 of 28 s (3 %) |
| `MapChange.A_script_teleport_takes_the_hero_to_another_map_and_back` | 3 | 33 | 7 | 11 of 20 s (54 %) |
| `DeadEnds.Every_dead_end_of_quests_and_dialog_records_is_a_pinned_one` | 0 | 31 | 26 | no map |
| `ShroudedHills.The_Shrouded_Hills_chain_runs_as_the_original_does` | 1 | 31 | 8 | 1 of 25 s (4 %) |
| `ShroudedHills.Doc_settles_at_the_day_post_from_the_reported_payment_cell` | 1 | 30 | 7 | 1 of 15 s (5 %) |
| `DialogWalk.Every_response_of_every_dialog_record_runs_but_the_pinned_ones` | 0 | 27 | 0 | no map |
| `MapChange.A_released_follower_carried_to_another_map_goes_home_by_the_frames_ping` | 3 | 25 | 5 | 2 of 13 s (16 %) |
| `WindowWalk.The_hero_walks_the_sample_route_through_every_window_move` | 12 | 24 | 7 | 13 of 17 s (78 %) |
| `Inventory.Taken_and_looted_items_stay_hidden_and_no_pickup_target_across_map_changes_and_window_moves` | 7 | 23 | 6 | 4 of 16 s (26 %) |
| `AiCastPass.Every_AI_list_spell_cast_by_an_NPC_settles_and_leaves_no_run_behind` | 1 | 21 | 17 | not measured |
| `ItemAim.Lockpicks_on_the_nearest_locked_container_walk_the_hero_to_it_and_the_session_picks_its_lock` | 1 | 21 | 5 | 1 of 19 s (6 %) |
| `Inventory.The_heros_items_and_worn_slots_are_unchanged_across_a_window_move_a_save_and_a_map_change` | 6 | 21 | 6 | 9 of 21 s (44 %) |
| `MapChange.An_exit_used_on_the_main_map_leads_out_and_an_exit_there_leads_back` | 3 | 21 | 3 | 3 of 9 s (31 %) |
| `WindowWalk.A_window_move_keeps_the_maps_ai_host_and_the_session` | 3 | 17 | 3 | 3 of 10 s (26 %) |
| `NpcDoor.An_npc_walks_across_a_closed_door_it_opens_and_across_a_locked_one` | 1 | 15 | 9 | not measured |
| `CompanionCarry.Transfer_carries_the_follower_who_talks_gives_fights_and_keeps_its_body_on_the_other_map` | 5 | 15 | 11 | not measured |
| the other 85 tests, each under 15 s before | 89 | 465 | 181 | in the profile: `HeroShot` 79 to 100 %, `Halfling` 22 to 91 % |
| All 103 | 211 | 1418 | 478 | |

What the run does about it, with no check, limit or assertion changed:

- **Optimized code.** The run builds the `DataChecks` configuration (`Directory.Build.props`): optimized like the shipped game, with the `DEBUG` constant, so `Debug.Assert` still holds. It has its own `bin` and `obj` folders.
- **One archive index per process.** `InstalledDataSharing` turns on `ContentStack` sharing, as the viewer does at its start, when `DAT_ROOT` is set. Only the immutable index and the facts kept with it are shared, never a world, a session or a host.
- **One dialog walk.** `DialogWalkRealDataTests` and `DeadEndsRealDataTests` read one immutable report, so they go to the same part (`TOGETHER` in `data_checks.py`).
- **Dropped worlds are collected.** The process-wide script refusal record held every `QuestWorld` a scenario did not dispose, with its map; it now holds it weakly.
- **Balance.** `SECONDS` in `data_checks.py` holds the measured seconds of the classes from 5 s on; a class without a row counts 2 s. Every run prints the seconds of its three parts. When the longest took more than 1.5 times the shortest it also
  prints `DATA-CHECKS UNBALANCED` with the measured seconds of every class from 5 s on: copy them into `SECONDS` (ARC-DEV-5844). `./arcanum daily` repeats both lines in its report. The warning does not fail the run, because the load of the Mac moves the seconds.

Until ARC-DEV-5515 `AreaObjectTargets.Gone` took 27 to 47 % of the `NpcThrow` frame, in the game too ([kept sets](../world/object-damage-runtime.md)).

On 2026-12-25 (.NET 10) `NpcThrow` takes about 6 s and no longer bounds the run: the longest single test is the full route of `WindowWalk`, 34 s, and the three parts take 74, 168 and 153 s. In the frame-heavy scenarios
the largest cost was the kit's own scan for a walking body's visual, 13 to 14 % of `AiCastPass` and `ShroudedHills`; since ARC-DEV-5579 `QuestWorld` keeps the bodies of its area by object, and it is 0.1 % or less.

Since ARC-DEV-5844 the table holds the seconds of that day: the three parts took 68, 192 and 164 s with the old rows and 161, 156 and 163 s with the new ones (one run each, other lanes beside both). The whole command took 236 s, the first build
of a new worktree included, and then 171 s with an up-to-date build, so only the longest part (192 to 163 s) compares directly. The 208 tests are the same.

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

Result: the counts and findings in `tests/Arcanum.Presentation.Tests/QuestStateReachRealDataTests.pins.txt`.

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
- **Files.** All 709, with the [data fixes](../formats/data-fixes.md) of the Steamwoven mode (DF6 mended the last `response-stops`, 1718:66; DF7 gives the join of 1605:294 its node 300, in both modes, a departure from the original by the owner's decision of 2026-12-23, ARC-SCRIPT-5437); `-unnamed` marks a file no script's name leads to.
- **Log watchdog.** The flow's log lines of each talk go to the game's `SessionWatchdog`, one per talk.

Result: the counts and findings in `tests/Arcanum.Presentation.Tests/DialogWalkRealDataTests.pins.txt`. The responses that were not chosen are the blocked ones and the ones never shown.

Since ARC-SCRIPT-5413 no record stops: damaged operations are read as the original's scanner reads them ([DSC1–DSC7](../research/ledger/scripts.md#damaged-dialog-operations-arc-script-5413)).

Since ARC-SCRIPT-5411 the operations behind a final line run ([FLT1–FLT3](../research/ledger/scripts.md#operations-behind-a-final-line-arc-script-5411)).

### Known findings

| Finding | Cause |
| --- | --- |
| `response-blocked` 1000:305 | Limit of the walk: the quest reply `Q:1001` shows the record 306 behind it, which the walk leaves out when it opens a response alone; the talk itself offers it |
| `response-not-shown` `u:12` | As the original: the repair service reply is never offered (ledger DSV1, DSV2) |
| `effect-refused` `ReputationCommand Skipped` | Data: a reputation number the session does not hold; recorded as skipped and the talk goes on ([dialog runtime](../scripting/dialog-conversation-runtime.md)) |
| `script-refused` 1311:32, 1311:35, 1311:47 | Data: script 1311 opens dialog node 0 (line 18), which its file does not have |
| the other `script-refused` | Limit of the stage, which has no hosts for them: the resumed script stops a spell (action 130), damages or heals (60, 75, 138), makes prone (93), removes an effect from an object (78), transforms into a critter (40) or asks for a wielded weapon's type (70). A map's script refusals are the [script refusal census](../research/script-refusal-census.md)'s |

Not covered: whether a talk reaches a record, the female hero's lines, the steps inside a generated talk (trainer, healer, rumor, directions, newspaper) beyond its first screen, whether an installed NPC would join, wait or attack (the holder agrees to follow, waits when a
response unwaits it, holds a healing item and never turns on the hero by itself), and where a teleport leads (the stage takes every one unchecked).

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

Result: the counts and findings in `tests/Arcanum.Presentation.Tests/DeadEndsRealDataTests.pins.txt`.

| Finding | Verdict |
| --- | --- |
| 1066 (dlg 1305) | Data: one dialog file tests the quest, no script or dialog file sets it |
| 1006:3, 1007:3, 1124:2 | Data: the setters are the unreached ones of [Known data facts](#known-data-facts) |
| 1022:1, 1043:1, 1111:1, 1134:1 | Data: the quest is never only "mentioned"; the reachable setters start at 2 |
| 1041:3, 1138:3 | Data: the quest has no "achieved" step; the setters give 1, 2, 4 and 6 |
| 1118:6, 1125:6, 1126:6, 1127:6, 1129:6 | Data: no setter botches the quest |
| 1112:5, 1114:5, 1137:5+ | Data: "completed by another" needs the shared state completed before the hero completes the quest, and no script does that for these quests |

A test that never holds only keeps its own branch closed; the quest's other states are not affected.

Not covered: whether a talk reaches the record, whether a condition on the only way out can hold, the nodes inside a generated talk (trainer, rumor and the like count by the reply's own response), a join, unwait or lesson the NPC refuses (the check follows the hero who is accepted), and a
hero's intelligence above 20.
