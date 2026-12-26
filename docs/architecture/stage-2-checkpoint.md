# The checkpoint at the end of stage 2

Epic [#5894](https://github.com/Simarglok/arcanum-steamwoven/issues/5894) cut the first classes out of `GameSessionOwner` and `TerrainViewerApp`. Its stop rule says when that
ends: a defect of a pilot that escaped every proof, a reading cost in the pilot areas that fell by less than 15 % against the state after stage 1, or a game over 2 % slower. This page holds the numbers,
answers the rule point by point and recommends. The decision is the owner's (ARC-DEV-6138).

**In short.** PENDING

## The stop rule

| Point | Answer | From |
| --- | --- | --- |
| A pilot defect that escaped every proof | PENDING | [Defects](#defects) |
| Reading cost in the pilot areas at least 15 % lower than after stage 1 | **Not met.** -0.8 %, 95 % range -11.2 to +11.3 | [Finding the code](#finding-the-code) |
| The game not over 2 % slower | PENDING | [Frame time](#frame-time) |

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
5 s on end in the measured part. Time Machine, XProtect and Spotlight count together as one process with the lower limit of 20 %, because they also load the disk. Such a run is repeated once after the last round, when the block is not over 60 minutes yet. Every run stays in the table; the repeat is what is judged, and a round without a clean run of both sides is
left out. The window server and the kernel do not count as another process, because they work for the game's own frames; their load is logged by itself.

What the sides differ by is every change of `src/` merged between them, not only the work it is meant to show:

- **First to base**: the seven steps that closed the state classes of the session (#6015 to #6021), the ports of the AI scene that have to be made (#6032), the file and folder moves of the AI host, the session and the
  client (#5907, #5909, #5910), the seams and the trace for the tests (#5898, #5901, #5912), and three repairs: a trace of swallowed host errors (#5903), a map and a session that are over are let go (#5918, #6012).
- **Base to new**: `SessionCore` and `ViewerScene` (#5913, #5914), the cuts, both pilots, the connections of the script world (#6033), the moves in `Arcanum.World` (#5906, #5908), and work that is no part of the split: the rows of
  the first frame (#6027), three balance options (#6063, #6120) and the interface kit's pictures (#5888, #5920, #5969).

PENDING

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

The stages overlap: the state classes, by the plan a part of stage 2, were closed before stage 1 ended. From before stage 1 the session lost 3,031 lines (7.2 %) and the client 2,411 (6.9 %). Of the session's, 1,224 were gone before the first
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
- **The client classes lean on the client much more**, 22 to 27 members each (the Fate window 12): easier to find, but not free of `TerrainViewerApp`.

## What the pilots showed

- **A window in a common shape** (the Fate window, [#6087](https://github.com/Simarglok/arcanum-steamwoven/issues/6087)). It has 12 ways back. The shape takes closing and the resets of the scene away from whoever adds a window, but the files that a
  new window touches fall only from 8 to 7. Of three other windows held against it the logbook (29) and the schematics (38) fit the limit of 40, the sleep window (58) does not.
- **One plan for a change a script makes** (destroy, kill, toggle state, [#6088](https://github.com/Simarglok/arcanum-steamwoven/issues/6088)). The case is decided once instead of twice, and the two long methods lost 78 and 88 lines; `src/` grew by 57 lines. The
  pilot itself recommends not to go on as a task of its own: move another kind when game work changes its cases anyway.

## Defects

PENDING

## Recommendation

PENDING
