# The checkpoint at the end of stage 2

Epic [#5894](https://github.com/Simarglok/arcanum-steamwoven/issues/5894) cut the first classes out of `GameSessionOwner` and `TerrainViewerApp`. Its stop rule says when that
ends: a defect of a pilot that escaped every proof, a reading cost in the pilot areas that fell by less than 15 % against the state after stage 1, or a game over 2 % slower. This page holds the numbers,
answers the rule point by point and recommends. The decision is the owner's (ARC-DEV-6138).

**In short.** PENDING

## The stop rule

| Point | Answer | From |
| --- | --- | --- |
| A pilot defect that escaped every proof | PENDING | [Defects](#defects) |
| Reading cost in the pilot areas at least 15 % lower than after stage 1 | PENDING | [Finding the code](#finding-the-code) |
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
5 s on end in the measured part. Such a run is repeated once after the last round, when the block is not over 60 minutes yet. Every run stays in the table; the repeat is what is judged, and a round without a clean run of both sides is
left out. The window server and the kernel do not count as another process, because they work for the game's own frames; their load is logged by itself.

What the sides differ by is every change of `src/` merged between them, not only the work it is meant to show:

- **First to base**: the seven steps that closed the state classes of the session (#6015 to #6021), the ports of the AI scene that have to be made (#6032), the file and folder moves of the AI host, the session and the
  client (#5907, #5909, #5910), the seams and the trace for the tests (#5898, #5901, #5912), and three repairs: a trace of swallowed host errors (#5903), a map and a session that are over are let go (#5918, #6012).
- **Base to new**: `SessionCore` and `ViewerScene` (#5913, #5914), the cuts, both pilots, the connections of the script world (#6033), the moves in `Arcanum.World` (#5906, #5908), and work that is no part of the split: the rows of
  the first frame (#6027), three balance options (#6063, #6120) and the interface kit's pictures (#5888, #5920, #5969).

PENDING

## Finding the code

The sixteen questions of [the baselines](../verification/split-baselines.md#finding-the-code), ten new agents each, all answers in [`tools/code_questions/`](../../tools/code_questions/).

| Tokens read for one answer | Before stage 1 `f796abcf0` | After the folders `03b8169c0` | After stage 1 `2ee1b74b7` | After stage 2 `bd3912ff0` |
| --- | --- | --- | --- | --- |
| All sixteen | 13,670 | 14,199 | 13,413 | |
| Session | 14,041 | 15,403 | 14,563 | |
| Client | 9,496 | 9,055 | 8,444 | |
| World scripts | 17,694 | 17,899 | 17,045 | |
| AI | 13,449 | 14,439 | 13,600 | |
| Right answers | 160 of 160 | 160 of 160 | 160 of 160 | |

- **Stage 1 did not make finding code cheaper.** All sixteen: -1.9 % with an error of 7.2 % (twice the standard error, as everywhere on this page). No area moved by more than its error; the client
  came nearest, -11.1 % ± 14.1. The page [where is what](where-is-what.md) and the topic folders are both in that state.
- **The questions hardly touch the pilots.** They were drawn from game tasks before the cuts were chosen. Only C1 (`ViewerEyeCandy`) and C3 (`ViewerSound`) have their answer in a class that was cut out; no question asks for
  flights, object flags, the spell run table, item weight or the bodies.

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
