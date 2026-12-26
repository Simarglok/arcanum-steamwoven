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

- **Base** `ed1f9f33d`, the main before `SessionCore` and `ViewerScene`. **Control**: a copy of the same package. **New**: PENDING.
- **What lies between base and new** is not the cuts alone: everything merged in between is in it, pictures of the interface kit, the balance options and repairs too.
- **What does not lie between them**: the state classes of the session were closed (#6015 to #6021) before the base. Their cost, if any, is in both sides and this block cannot show it.

PENDING

## Finding the code

The sixteen questions of [the baselines](../verification/split-baselines.md#finding-the-code), ten new agents each, all answers in [`tools/code_questions/`](../../tools/code_questions/).

| Tokens read for one answer | Before stage 1 `f796abcf0` | After the folders `03b8169c0` | After stage 1 `2ee1b74b7` | After stage 2 PENDING |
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
| PENDING | now | | |

The stages overlap: the state classes, by the plan a part of stage 2, were closed before stage 1 ended. They took more lines from the session than PENDING.

## Ways back

PENDING

## What the pilots showed

- **A window in a common shape** (the Fate window, [#6087](https://github.com/Simarglok/arcanum-steamwoven/issues/6087)). It has 12 ways back. The shape takes closing and the resets of the scene away from whoever adds a window, but the files that a
  new window touches fall only from 8 to 7. Of three other windows held against it the logbook (29) and the schematics (38) fit the limit of 40, the sleep window (58) does not.
- **One plan for a change a script makes** (destroy, kill, toggle state, [#6088](https://github.com/Simarglok/arcanum-steamwoven/issues/6088)). The case is decided once instead of twice, and the two long methods lost 78 and 88 lines; `src/` grew by 57 lines. The
  pilot itself recommends not to go on as a task of its own: move another kind when game work changes its cases anyway.

## Defects

PENDING

## Recommendation

PENDING
