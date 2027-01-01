# Baselines before the code split (ARC-DEV-5905)

Numbers of commit `f796abcf0` (main of 2026-12-25), before the first source file moves into a topic folder. The checkpoint of epic
[#5894](https://github.com/Simarglok/arcanum-steamwoven/issues/5894) compares with them. Everything here was measured on that commit alone;
the frame times come from it with one local commit of measuring code on top. The runs' own lines are in [`split-baselines-runs.txt`](split-baselines-runs.txt).

| Question | Answer before the split |
| --- | --- |
| Does a fresh agent find the deciding method? | 160 of 160 answers right |
| What does it read for one answer? | 13,670 tokens, 4.4 tool calls (mean) |
| Frame time, walking and scrolling | p95 3.66 ms (3.47-5.67 in three runs) |
| Allocations, walking and scrolling | 440 KiB a frame (435-470) |
| Complete smoke, data-checks | 32 of 33 steps passed; data-checks passed |

**Two limits for the checkpoint.** New load runs cannot be set beside this table: three runs of one build differ by more than the 2 % of the stop
rule in most measures, so the checkpoint [runs both sides in turn](#comparing-at-the-checkpoint). And no answer was wrong, so the questions can show
that finding code got cheaper or dearer, or that it got worse, but not that more answers became right.

## Finding the code

Sixteen questions of the form "where is this behaviour decided?", four for each area, in
[`questions.json`](../../tools/code_questions/questions.json) with the right file and method.

- **Drawn, not chosen.** [`draw.py`](../../tools/code_questions/draw.py) lists the game tasks merged in the 30 days to 2026-12-25 that changed one of the four areas (with several, the one of
  the four with most added lines), in an order given by a hash of a fixed seed and the PR number. The first four of each area are taken. Six were passed over
  for one of two stated reasons (the decision lies outside the area's files, or the task changed no behaviour); the file lists them. One of the six is debatable: #5719 decides a part inside the AI files.
- **Fixed first.** Questions and answers are commit `b8975ee72`; the first agent was asked after it. They were written from the PR texts and the code
  by one session, and their wording was not changed afterwards.
- **Asked** by [`ask.py`](../../tools/code_questions/ask.py): each answer is a new process of `claude-opus-5-6`, effort `low` (Claude Code 2.1.357), with Read, Grep
  and Glob only. It works in a plain copy of the commit without git history, questions or this page, and loads the commit's CLAUDE.md as every session does.
  The copy keeps the answers out of sight; reads outside it are not blocked, and the transcripts were not kept, so it is not proven that none happened. Documents of the commit
  name some of the methods, as in any session.
- **Ten agents a question**, in two runs of 3 and 7: after three the areas were still uncertain by 4-11 %. Both runs are kept in
  [`baseline-f796abcf0.json`](../../tools/code_questions/baseline-f796abcf0.json). One trial answer to S2 (right), made to test the tool, is not in it.

| Area | right | tokens read | all tokens | tool calls | standard error of tokens read |
| --- | --- | --- | --- | --- | --- |
| Session | 40 of 40 | 14,041 | 85,239 | 4.0 | 4.3 % |
| Client | 40 of 40 | 9,496 | 76,986 | 3.6 | 5.2 % |
| World scripts | 40 of 40 | 17,694 | 103,481 | 5.2 | 3.4 % |
| AI | 40 of 40 | 13,449 | 84,584 | 4.8 | 5.2 % |
| **All** | 160 of 160 | 13,670 | 87,572 | 4.4 | 2.2 % |

**Weak questions**, found by the review after the answers and left as they were. A1: `Occupancy` in `AreaAiHostOccupancy.cs` is as right as the fixed answers. S2: `PlayCheckRefusal` decides a part. Both
now count as right (`found_right_later`). P1 and P2: their files hold several methods with the right name, and the grading by file and name cannot tell them apart. No answer given
so far is touched: all ten agents named the same method for every question.

"Tokens read" is what the context grew by from the first message to the last: the search itself, and the number to compare. "All tokens" adds every
message's re-reading of the context, the 19,000 tokens of instructions included. Between two such measurements a change of about 6 % overall,
or 10-15 % in one area, is twice the standard error, so the 15 % of the stop rule is only just visible in a single area.

Repeat, about 5 minutes; after a move only the file names in `answers` follow it:

```sh
python3 -B tools/code_questions/ask.py run --commit COMMIT --out FILE.json
python3 -B tools/code_questions/ask.py table tools/code_questions/baseline-f796abcf0.json FILE.json
```

The rule compares with the state after stage 1, so the same command runs once more then.

## Frame time and allocations

The load scenario of [#3380](https://github.com/Simarglok/arcanum-steamwoven/issues/3380) as [used for .NET 10](../research/dotnet10-performance.md#method): release export, HD look, save
`slot0014`, fullscreen 2560x1440, separate render thread, frame limit and vsync off, 25 s of settling. One `--kind solo --take-focus` place on 2026-12-25 held a
warm-up and three runs; the window kept the focus in every frame. Median (lowest-highest); the spread is the range divided by the median.

| Phase | p95, ms | spread | allocated a frame, KiB | spread | allocated a second, MiB | fps |
| --- | --- | --- | --- | --- | --- | --- |
| Standing, 10 s | 3.05 (2.96-3.18) | 7 % | 401 (395-414) | 5 % | 147 (135-150) | 377 (335-389) |
| Walking, 20 s | 3.56 (3.21-3.61) | 11 % | 429 (429-454) | 6 % | 168 (160-171) | 401 (361-407) |
| Scrolling, 20 s | 3.36 (3.17-3.73) | 17 % | 407 (398-408) | 3 % | 172 (160-174) | 433 (412-436) |
| Walking and scrolling, 20 s | 3.66 (3.47-5.67) | 60 % | 440 (435-470) | 8 % | 171 (161-177) | 398 (350-415) |
| Across map windows, 60 s | 2.25 (2.20-2.29) | 4 % | 273 (272-276) | 2 % | 150 (149-152) | 565 (559-565) |

Allocations a frame are the whole process's, divided by the frames: part of them goes by time, not by frame, so the figure rises when the frame
rate falls.

### Which difference these runs can show

Two groups of three such runs must differ by about the whole spread (lowest to highest) of a measure before the difference is twice its
standard error. This is a rough figure: a spread taken from three runs may itself be wrong by a factor of two.

| Phase | median frame | p95 | fps | processor time of the main thread a frame | allocated a frame | allocated a second |
| --- | --- | --- | --- | --- | --- | --- |
| Standing | 17 % | 7 % | 14 % | 1 % | 5 % | 10 % |
| Walking | 13 % | 11 % | 12 % | 14 % | 6 % | 7 % |
| Scrolling | 8 % | 17 % | 6 % | 30 % | 3 % | 8 % |
| Walking and scrolling | 4 % | 60 % | 16 % | 69 % | 8 % | 9 % |
| **Across map windows** | **0.6 %** | 4 % | **1.1 %** | 3 % | **1.6 %** | 2 % |

Steady enough for a 2 % rule: the median frame, fps and allocations a frame **across map windows**. Its p95 needs about twice the rounds. No other phase is
steady enough. The processor time is printed in steps of 0.01 ms, 1.6 % of its value there, so it supports a finding and does not make one.

### What the spread comes from

Read from the lines the game prints every second:

- **The place on the route** moves the frame rate most inside a phase (walking: 283 to 449 fps within the first run), in about the same seconds of every run, so a p95 over 20 s
  hangs on a few such seconds.
- **The start cells differ a little.** Standing, walking and scrolling began at the same cells in every run. Walking and scrolling began at X = 136 in run 1 and 134 in the others, across map
  windows at (137, 97) in run 1 and (135, 103) in the others: the hero goes on from where the walk before it ended. The steady measures across map windows stayed close all the same. The comparison
  runs that phase alone, so it begins where the save stands.
- **Run 3 was slowed from outside.** From the fifth second of walking and scrolling to the end of the phase the main thread took about twice the processor time for the same
  frames, and the collector's pauses grew too; the first four seconds, and the next phase, were as in the other runs. That alone makes the 60 %. What ran then is not known: the
  queue lets no other run start, but agent sessions, their searches and the system's own services are not in the queue. macOS reported no thermal warning,
  and its log shows no Time Machine backup at that time.
- **Run 1 stood slower, but not by processor time.** While standing it fell from 353 to 326 fps with the same or less processor time a frame, so the time went
  to the graphics side or the display. It followed a warm-up of only 10 s of play, which ended at a load of 20 from the runs before; the later runs ended at 4 to 5.

Cheap remedies, now in the script: the warm-up is one whole run, the sides take turns so that a slow spell hits both, and every 20 seconds the busiest
other processes are printed beside the run. The order of the sides turns and reverses, so none always follows the same one. Not tried yet: their effect is not measured.

### Comparing at the checkpoint

[`scenario.py`](../../tools/load_scenario/scenario.py) builds and runs the comparison; today's numbers are not its base. Three sides run in one solo place on one day, once in
each round in turning order: `f796abcf0`, a copy of the same package as a control, and the new commit.

```sh
python3 -B tools/load_scenario/scenario.py build f796abcf067a1d3cb2047e77300d6f06f8352817 WORK/base
cp -cR WORK/base WORK/control
python3 -B tools/load_scenario/scenario.py build NEW_COMMIT WORK/new
python3 -B tools/load_scenario/scenario.py settings
./arcanum run --kind solo --take-focus --fullscreen --timeout 60 --estimate 2400 --start-within 0 --label "load scenario" -- \
  python3 -B tools/load_scenario/scenario.py run WORK base control new --rounds 6
python3 -B tools/load_scenario/scenario.py table WORK base control new
python3 -B tools/load_scenario/scenario.py settings --delete
```

- **Length:** only the phase across map windows, about 2 minutes a start with the rest between: 19 starts, about 40 minutes.
- **Enough rounds:** six should bring twice the standard error of the three steady measures to 1.1 % or less, by today's spread. For p95 it would be about 3 %.
- **What decides** (wording of the epic): the median frame, fps and allocations a frame across map windows. The p95 is reported beside them, and a clear
  jump of it beyond the spread of the control copy is looked into before the checkpoint is closed.
- **Judging:** the table gives the mean difference inside the rounds with twice its standard error. "Over the limit" and "within the limit" are said only when the error allows it; otherwise more rounds are
  needed. The control must come out near zero and within its error. If it does not, the day's noise is larger than thought and the table decides nothing.
- **Disturbed runs:** a run that did not reach its end, lost the focus, was held at the display's rate or had a busy process beside it is marked before its numbers are shown and repeated once at the end. It stays in the table, the repeat is
  judged, and a round without a clean run of both sides is left out ([the rule](../architecture/stage-2-checkpoint.md#frame-time)). Only a bad run without a mark stops the table. The script reads the game's own log; in the captured output of one run here
  another line had cut a line of numbers.
- **A slow run** is not taken out by hand after its numbers are seen. Run the whole block again when the printed processes show a cause.
- **The base can always be built again.** The measuring code is in the repository ([`measuring-code.txt`](../../tools/load_scenario/measuring-code.txt)); on `f796abcf0` the script
  makes the source measured here (compared by its git tree; since ARC-DEV-6138 without the kit install tool, so that packing an old commit does not write into the shared kit). `settings` clones the player's own folder, so the save `slot0014` must still be the same file (SHA-256 begins `563e188916ae`).
- **After the split** the measuring code may need new names: it reads private fields of the client. Such an edit must leave what it measures alone.

## Complete smoke and data-checks

Both ran on 2026-12-26 in a clean checkout of `f796abcf0`.

- `./arcanum smoke complete`: **32 of 33 steps passed.** The step `ruins` (the default stages on the elven ruins) failed in the `ranged` stage:
  "the target died before the arrow arrived, without blood" (`AREA_RANGED_SMOKE_FAILED`). Its process ended there, so its `resources` stage did not run.
  Run once more alone (`./arcanum smoke map "elven ruins"`) it failed at the same shot, so it looks repeatable rather than a chance failure
  ([#5967](https://github.com/Simarglok/arcanum-steamwoven/issues/5967)).
- `./arcanum smoke data-checks`: **passed**, 208 of 209 tests, no finding and no known failure. The skipped one, `Complete_original_owner_matches_independent_full_area_oracle_and_repeats`,
  needs a private manifest.

Known on clean main then but outside this set of steps: the `resources` stage after the wide core group (repaired with [#5918](https://github.com/Simarglok/arcanum-steamwoven/issues/5918)).
