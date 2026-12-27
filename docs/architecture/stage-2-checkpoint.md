# The checkpoint at the end of stage 2

Epic [#5894](https://github.com/Simarglok/arcanum-steamwoven/issues/5894) cut the first classes out of `GameSessionOwner` and `TerrainViewerApp`. Its stop rule says when that
ends, and one of three is enough: a defect of a pilot that escaped every proof, a reading cost in the pilot areas that fell by less than 15 % against the state after stage 1, or a game over 2 % slower. This page holds the numbers,
answers the rule point by point and recommends (ARC-DEV-6138).

**In short.** Two of the three points stop the cuts: finding code in the pilot areas did not become cheaper (-0.8 %, wanted -15 %), and one defect of a pilot, the balance options, passed every proof into `main` ([#6120](https://github.com/Simarglok/arcanum-steamwoven/issues/6120), repaired
46 minutes after the merge). The game is not slower. No defect of a class that was cut out is known, though game work has not tested that yet.
Recommended: no more class cuts for their own sake; what was cut stays; go on with stage 3 as the epic describes it. Apart from the rule, the pauses of the garbage collector are about a third longer than before the whole work, not through the
cuts ([#6224](https://github.com/Simarglok/arcanum-steamwoven/issues/6224)).

**Decided.** The owner took the recommendation on 2026-12-27 (relayed by the coordinator), word for word: «да, принимаю, закрывай этап 2 и запускай игровые задачи и 6224» ("yes, I accept it, close stage 2 and start the game tasks and 6224"). So:

- The result of the frame time block is accepted, with the longer collector pauses, which #6224 looked into, and with the processor time of a frame, which the block leaves undecided (+2.3 % ± 1.5 against a limit of 2 %).
- No more separate cuts of the two large classes. A part is taken out only together with game work that touches it, and the epic's limit still holds for it.
- Stage 2 of the epic ends with this page, and game work goes on.

When the owner decided, the page still said that no defect of a pilot was known. The review found #6120 to be one; it speaks for the same decision.

## The stop rule

| Point | Answer | From |
| --- | --- | --- |
| A pilot defect that escaped every proof | **One: #6120**, in the balance options, repaired. None known in a class that was cut out; the epic looks again after 7 days of game work | [Defects](#defects) |
| Reading cost in the pilot areas at least 15 % lower than after stage 1 | **Not met.** -0.8 %, 95 % range -11.2 to +11.3 | [Finding the code](#finding-the-code) |
| The game not over 2 % slower (median frame, fps, allocation a frame) | **Met**, against `f796abcf0` and against `ed1f9f33d` | [Frame time](#frame-time) |

## Frame time

The walk across map windows, 60 s a run, as [the baselines](../verification/split-baselines.md#comparing-at-the-checkpoint) describe it.

Four sides ran in turning order in one block:

- **First** `f796abcf0`, the main before the whole work, the base of the checkpoint by the baselines. Against it the stop rule is answered.
- **Base** `ed1f9f33d`, the main before `SessionCore`, `ViewerScene` and the cuts. Against it stands what the cuts cost alone. **Control**: a copy of the same package, the noise of the block.
- **New** `bd3912ff0`, the main with all cuts.

One warm-up of the first side, then six rounds. Every side has the same mean place, and in the first four rounds each stands once right after each other one:

| Round | 1st | 2nd | 3rd | 4th |
| --- | --- | --- | --- | --- |
| 1 | first | base | new | control |
| 2 | base | control | first | new |
| 3 | control | new | base | first |
| 4 | new | first | control | base |
| 5 | first | base | new | control |
| 6 | control | new | base | first |

**Disturbed runs, fixed before the block.** The script marks a run as soon as it ends, before its numbers are shown: focus lost, held at the display's rate, no whole run, or another process over 50 % of a core for more than
5 s on end in the measured part. Time Machine, XProtect and Spotlight count together as one process with the lower limit of 20 %, because they also load the disk.
Such a run is repeated once after the last round, when the block is not over 60 minutes yet. Every run stays in the table; the repeat is what is judged, and a round without a clean run of both sides is left out. The window server and the kernel do not count as another process, because they work for the game's own frames; their load is logged by itself.

What the sides differ by is every change of `src/` merged between them, not only the work it is meant to show:

- **First to base**: the seven steps that closed the state classes of the session (#6015 to #6021), the ports of the AI scene that have to be made (#6032), the file and folder moves of the AI host, the session and the
  client (#5907, #5909, #5910), the seams and the trace for the tests (#5898, #5901, #5912), and three repairs: a trace of swallowed host errors (#5903), a map and a session that are over are let go (#5918, #6012).
- **Base to new**: `SessionCore` and `ViewerScene` (#5913, #5914), the cuts, the three pilots (the Fate window #6087, script changes #6088, the balance options #6063 with the repair #6120), the connections of the script world (#6033), the moves in `Arcanum.World` (#5906, #5908), and work that is no part of the split: the rows of
  the first frame (#6027), the scale of the sleep and fate windows in HD (#6067) and the interface kit's pictures (#5888, #5920, #5969).

**The block** ran in the night to 2026-12-27 on a Mac where no other agent session worked. 23 of 24 runs were clean; base in round 5 lost the focus and was repeated clean.

| Difference of the rounds, with twice its standard error | Whole work: new against first | Cuts alone: new against base | Noise: control against base |
| --- | --- | --- | --- |
| fps | -0.3 % ± 0.3 | -0.1 % ± 0.5 | -0.1 % ± 0.4 |
| median | +0.1 % ± 0.3 | +0.1 % ± 0.5 | -0.2 % ± 0.6 |
| p95 | +0.1 % ± 0.6 | +0.2 % ± 0.6 | +0.3 % ± 0.7 |
| KiB a frame | +0.1 % ± 0.1 | +0.1 % ± 0.2 | +0.2 % ± 0.3 |
| processor time a frame (not in the rule) | +2.3 % ± 1.5 | -0.3 % ± 1.0 | +0.0 % ± 0.9 |

- **Nothing the rule names is over 2 %**, and the cuts alone cannot be told from the noise.
- **Processor time a frame** went from 0.58 to 0.60 ms between first and base. Whether that is over 2 % the block does not decide; the frame rate does not show it.

**Longer pauses of the garbage collector.** Means of six runs, the smallest and the largest in brackets:

| A run of 60 s | First | Base | Control | New |
| --- | --- | --- | --- | --- |
| Sum of the pauses, ms | 374 (345 to 400) | 507 (473 to 541) | 537 (522 to 558) | 495 (455 to 544) |
| Longest pause, ms | 48 (35 to 59) | 73 (57 to 92) | 87 (71 to 113) | 84 (57 to 112) |
| Longest frame, ms | 57 (51 to 68) | 84 (60 to 102) | 97 (81 to 117) | 94 (73 to 120) |
| Frames over 40 ms | 2.8 (1 to 5) | 5.3 (5 to 6) | 4.7 (4 to 6) | 4.5 (3 to 6) |
| Frames over 100 ms, all six runs | 0 | 1 | 3 | 2 |

From first to base the sum grew by 133 ms ± 21, while two copies of one package differ by 30 ± 27; from base to new it did not grow (-12 ± 28). So it came with the work before the cuts, by a cause not known yet. The rule does not name it.
**This measure was added after the numbers were seen**: the plan did not hold it, and the pauses were compared because the long frames had differed. It was filed as [#6224](https://github.com/Simarglok/arcanum-steamwoven/issues/6224), closed on 2026-12-27.
Added after this page was written: heap dumps show that merge #6031 left replaced values of old map windows alive, which is the likely cause; that is repaired ([what is alive](../workflow/mac-performance-monitoring.md#what-keeps-the-pauses-short-what-is-alive-arc-dev-6224)). Whether the pauses are short again is not measured yet; [#5693](https://github.com/Simarglok/arcanum-steamwoven/issues/5693) measures it.

Every run, in the order it ran. The last four columns are the other processes in the measured 60 s, in percent of one core: the mean of all together, the busiest one in any look of about 2.6 s, the mean of the window server with the kernel, and the
mean of Time Machine, XProtect and Spotlight. [Every look](../verification/stage-2-checkpoint-load.txt) is kept as numbers.

| Round | Side | fps | median ms | p95 ms | p99 ms | over 40 ms | over 100 ms | KiB a frame | processor ms | collector pauses ms | others % | busiest % | drawing % | jobs % | Marked |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | first | 552.7 | 1.77 | 2.28 | 3.15 | 3 | 0 | 275.3 | 0.57 | 385 | 34 | 16 | 52 | 2 |  |
| 1 | base | 558.4 | 1.75 | 2.26 | 3.03 | 5 | 0 | 274.1 | 0.59 | 487 | 36 | 35 | 51 | 2 |  |
| 1 | new | 554.4 | 1.76 | 2.29 | 3.09 | 5 | 0 | 275.3 | 0.60 | 455 | 41 | 38 | 51 | 2 |  |
| 1 | control | 556.0 | 1.75 | 2.27 | 3.11 | 4 | 1 | 275.7 | 0.59 | 522 | 37 | 37 | 51 | 2 |  |
| 2 | base | 554.2 | 1.76 | 2.29 | 3.10 | 5 | 0 | 275.5 | 0.60 | 541 | 35 | 9 | 51 | 2 |  |
| 2 | control | 551.1 | 1.76 | 2.33 | 3.34 | 6 | 0 | 275.9 | 0.60 | 528 | 50 | 64 | 52 | 2 |  |
| 2 | first | 555.5 | 1.76 | 2.28 | 3.10 | 3 | 0 | 274.6 | 0.58 | 400 | 36 | 38 | 51 | 2 |  |
| 2 | new | 552.8 | 1.77 | 2.28 | 3.09 | 6 | 0 | 275.0 | 0.59 | 544 | 32 | 15 | 51 | 2 |  |
| 3 | control | 553.4 | 1.76 | 2.29 | 3.16 | 5 | 2 | 275.8 | 0.60 | 558 | 35 | 25 | 51 | 2 |  |
| 3 | new | 554.2 | 1.76 | 2.29 | 3.09 | 4 | 0 | 275.6 | 0.60 | 498 | 31 | 16 | 51 | 1 |  |
| 3 | base | 553.5 | 1.76 | 2.29 | 3.09 | 6 | 0 | 274.6 | 0.60 | 497 | 33 | 13 | 51 | 2 |  |
| 3 | first | 557.5 | 1.76 | 2.27 | 3.08 | 2 | 0 | 275.6 | 0.58 | 345 | 33 | 16 | 51 | 2 |  |
| 4 | new | 554.8 | 1.76 | 2.27 | 3.06 | 4 | 1 | 275.7 | 0.59 | 516 | 36 | 38 | 50 | 2 |  |
| 4 | first | 555.9 | 1.75 | 2.30 | 3.21 | 3 | 0 | 275.8 | 0.58 | 376 | 37 | 29 | 52 | 2 |  |
| 4 | control | 554.6 | 1.75 | 2.29 | 3.12 | 4 | 0 | 275.1 | 0.60 | 543 | 36 | 14 | 50 | 1 |  |
| 4 | base | 550.4 | 1.78 | 2.28 | 3.07 | 5 | 0 | 276.3 | 0.60 | 472 | 33 | 16 | 51 | 2 |  |
| 5 | first | 555.7 | 1.76 | 2.27 | 3.06 | 1 | 0 | 274.6 | 0.59 | 364 | 35 | 18 | 51 | 2 |  |
| 5 | base | 526.4 | 1.79 | 2.44 | 3.71 | 7 | 1 | 283.4 | 0.63 | 606 | 118 | 115 | 55 | 5 | focus lost in 225 frames |
| 5 | new | 553.8 | 1.76 | 2.28 | 3.12 | 5 | 0 | 275.7 | 0.60 | 485 | 36 | 15 | 51 | 2 |  |
| 5 | control | 555.4 | 1.76 | 2.26 | 3.11 | 4 | 0 | 275.2 | 0.59 | 543 | 32 | 13 | 51 | 0 |  |
| 6 | control | 553.2 | 1.76 | 2.28 | 3.08 | 5 | 0 | 275.5 | 0.60 | 525 | 33 | 16 | 51 | 0 |  |
| 6 | new | 552.7 | 1.76 | 2.30 | 3.17 | 3 | 1 | 275.4 | 0.59 | 474 | 34 | 19 | 51 | 0 |  |
| 6 | base | 556.1 | 1.75 | 2.28 | 3.04 | 6 | 1 | 274.9 | 0.59 | 529 | 32 | 15 | 51 | 0 |  |
| 6 | first | 555.5 | 1.76 | 2.29 | 3.09 | 5 | 0 | 275.0 | 0.59 | 376 | 31 | 16 | 51 | 0 |  |
| 5r | base | 553.9 | 1.76 | 2.28 | 3.08 | 5 | 0 | 275.1 | 0.60 | 516 | 30 | 16 | 51 | 0 |  |

## Finding the code

The sixteen questions of [the baselines](../verification/split-baselines.md#finding-the-code), ten new agents each, all answers in [`tools/code_questions/`](../../tools/code_questions/).

| Tokens read for one answer | Before stage 1 `f796abcf0` | After the folders `03b8169c0` | After stage 1 `2ee1b74b7` | After stage 2 `bd3912ff0` | Stage 2 against stage 1 (95 % range) |
| --- | --- | --- | --- | --- | --- |
| All sixteen | 13,670 | 14,199 | 13,413 | 13,527 | +0.8 % (-6.6 to +8.8) |
| Session | 14,041 | 15,403 | 14,563 | 15,435 | +6.0 % (-9.3 to +23.2) |
| Client | 9,496 | 9,055 | 8,444 | 7,383 | -12.6 % (-23.0 to +0.3) |
| **Session and client, the pilot areas** | 11,768 | 12,229 | 11,504 | 11,409 | **-0.8 % (-11.2 to +11.3)** |
| World scripts | 17,694 | 17,900 | 17,045 | 18,219 | +6.9 % (-5.2 to +21.9) |
| AI | 13,449 | 14,440 | 13,601 | 13,071 | -3.9 % (-19.0 to +13.7) |
| Right answers | 160 of 160 | 160 of 160 | 160 of 160 | 160 of 160 | |

The mean of the questions' means; the range by drawing the ten agents of each question again 4,000 times (bootstrap). Model and effort were the same each time, Claude Code 2.1.357 for the first column and 2.1.358 for the others.

- **The pilot areas did not become cheaper**, and 15 % less lies outside the range: this point of the rule is answered, not open.
- **The client alone looks cheaper**: -12.6 % against after stage 1, at the edge of what the questions can show, and -22.2 % (-31.1 to -12.5) against before the split.
- **But that does not come from the cuts.** Two of the sixteen questions have their answer in a class that was cut out, C1 (`ViewerEyeCandy`) and C3 (`ViewerSound`). As an observation, not as a new rule:

| Tokens read | Before stage 1 | After stage 1 | After stage 2 | Stage 2 against stage 1 |
| --- | --- | --- | --- | --- |
| C1 and C3, in classes that were cut out | 10,057 | 8,797 | 9,312 | +5.9 % (-6.2 to +20.3) |
| C2 and C4, in window classes that no cut touched | 8,936 | 8,092 | 5,455 | -32.6 % (-46.3 to -13.0) |

  The whole gain of the client in stage 2 is in C2 and C4, the list of saves and the character sheet. Why is not known. Two questions a side are few, and groups made after the numbers were seen prove nothing.
- **Most of what was cut is not asked for.** The four session questions still have their answers in `GameSessionOwner` or in the spells' host, which stayed where they were. No question asks for flights, object flags, the spell run table, item weight,
  the reading of a save, the bodies or the Fate window. The questions were drawn from game tasks before the cuts were chosen.
- **Stage 1 did not make finding code cheaper either**: -1.9 % for all sixteen, inside the error. The topic folders and the page [where is what](where-is-what.md) are both in that state.
- **What the questions do not measure**: how safe or how quick a change is. They ask only where something is decided, and every answer was right from the beginning.

## Sizes

Lines and files of the parts of each class, comments and blank lines included.

| Commit | State | `GameSessionOwner` | `TerrainViewerApp` |
| --- | --- | --- | --- |
| `f796abcf0` | before stage 1 | 41,957 lines, 187 files | 34,916 lines, 189 files |
| `ed1f9f33d` | session state closed, the base of the frame time | 40,733 lines, 188 files | 34,918 lines, 189 files |
| `c587fd0ee` | `SessionCore` and `ViewerScene` in, before the first cut (stage 2) | 40,729 lines, 188 files | 34,912 lines, 189 files |
| `bd3912ff0` | after stage 2 | 38,926 lines, 181 files | 32,505 lines, 175 files |

The stages overlap: the state classes, by the plan a part of stage 2, were closed before stage 1 ended. From before stage 1 the session lost 3,031 lines (7.2 %) and the client 2,411 (6.9 %). Of the session's, 1,228 were gone before the first
cut and 1,803 went with the cuts and the other work since. Both are still the two largest classes by far: the cuts took out what fits the limit, not the bulk.

## Ways back

Measured on `bd3912ff0`; what is passed is named [on the page of the cuts](stage-2-cuts.md#the-classes-after-the-cut).

| Class | Limit, for what is kept | Kept | Passed with calls |
| --- | --- | --- | --- |
| `FlightDomain` | 10 | 2 | 0 |
| `CarryDomain` | 10 | 3 | 0 |
| `ObjectFlagDomain` | 10 | 0 | 0 |
| `SpellRunDomain` | 10 | 3 | **31** |
| `SessionRestore` | 10 | 0 | 1 |
| `ViewerSound` | 40 | 26 | 1 |
| `ViewerEyeCandy` | 40 | 22 | 1 |
| `ViewerBodies` | 40 | 25 | 0 |
| `ViewerFallenBodies` | 40 | 25 | 0 |
| `FateWindow` | 40 | 12 | 0 |

- **Every class is inside its limit by what it keeps.** Four of the five session classes stand nearly alone.
- **The spell runs are the exception.** 31 further members come in with the calls, and the host behind them holds the whole session: through them the spells still reach the rest of the game. The owner accepted that on 2026-12-26 for this class only.
- **The client classes lean on the client much more**, 22 to 26 kept members each (the Fate window 12): easier to find, but not free of `TerrainViewerApp`.

## What the pilots showed

- **A window in a common shape** (the Fate window, [#6087](https://github.com/Simarglok/arcanum-steamwoven/issues/6087)). It has 12 ways back. The shape takes closing and the resets of the scene away from whoever adds a window, but the files that a
  new window touches fall only from 8 to 7. Of three other windows held against it the logbook (29) and the schematics (38) fit the limit of 40, the sleep window (58) does not.
- **One plan for a change a script makes** (destroy, kill, toggle state, [#6088](https://github.com/Simarglok/arcanum-steamwoven/issues/6088)). The case is decided once instead of twice, and the two long methods lost 78 and 88 lines; `src/` grew by 57 lines. The
  pilot itself recommends not to go on as a task of its own: move another kind when game work changes its cases anyway.

## Defects

**One defect of a pilot escaped the proofs; none of a cut is known.** Looked through on 2026-12-27: the "Found (open)" parts of the pull requests of all cuts and pilots, and the issues filed since the first of them.

- Three defects were found while working on the window and the script pilot, and all three were there before: [#6115](https://github.com/Simarglok/arcanum-steamwoven/issues/6115) and [#6116](https://github.com/Simarglok/arcanum-steamwoven/issues/6116) in the script engine,
  [#6121](https://github.com/Simarglok/arcanum-steamwoven/issues/6121) in the Fate window. The pilots kept the behaviour, as they had to.
- **[#6120](https://github.com/Simarglok/arcanum-steamwoven/issues/6120) was new and passed every proof.** The balance options ([#6063](https://github.com/Simarglok/arcanum-steamwoven/issues/6063)) are a pilot by the epic's list. Their pull request merged on 2026-12-26 with the session trace, the tests, the smoke and its review passed; a second
  review found four minutes later that a kill experience option below 100 % loses experience on small hits. It showed only with such an option set, was not seen in a run, and was repaired 46 minutes after the merge. By the letter of the rule it
  counts. It is no defect of a cut: it was in a new rule, not in code that was moved.
- **This says little yet.** The last cut is a day old and nobody has played on it. For the cuts the point is answered after 7 days of game work.

## Recommendation

The rule asks for one failed point, and there are two: reading cost and #6120. It was fixed before the cuts so that nobody argues with it afterwards, so the recommendation follows it:

1. **No more class cuts as tasks of their own.** They cost about two pull requests each, stage 2 took 4 % of the session and 7 % of the client, and an agent reads as much as before to find code.
2. **What was cut stays.** It does not slow the game, every class is inside its limit, and putting it back would cost as much again. The numbers give no reason for it.
3. **Go on with stage 3 as the epic has it**: a class is cut out only when game work goes there anyway and it fits the limit. The same for the window and the script pilot: a window takes the common shape, and a script change takes the plan, when its code is changed
   anyway.
4. **Find the cause of the longer collector pauses first** ([#6224](https://github.com/Simarglok/arcanum-steamwoven/issues/6224)), before more state is moved in the session: they came with the work before the cuts, and stage 3 goes on with that kind of work. Done: likely cause found and repaired in [#6230](https://github.com/Simarglok/arcanum-steamwoven/pull/6230).
5. **Look at the defects again after 7 days of game work.** A defect of a cut then would confirm the stop; none would not lift it.

What speaks against stopping: the questions do not measure how safe a change is, no question asks for most of what was cut, and four of the five session classes stand nearly alone (0 to 3 ways back). Whoever weighs that higher than the reading cost
can decide otherwise; the numbers here do not show it.
