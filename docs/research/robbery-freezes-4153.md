# Freezes near the end of the Shrouded Hills bank robbery (ARC-DEV-4153)

Status: **Research, measured** (work item ARC-DEV-4153, [#4153](https://github.com/Simarglok/arcanum-steamwoven/issues/4153),
2026-12-17/18). Evidence and checks only: no production code changed. The owner's saves, logs and the measurement
logs stay local.

## Result in short

- **AC1:** the stalls **no longer reproduce** on the robbery case. In the release package, on two saves taken after the
  robbery, a build of the current `origin/main` has 0 frames of 200 ms or more in the 10 minutes after the load had
  settled (the build before [#4630](https://github.com/Simarglok/arcanum-steamwoven/pull/4630): 6 and 15), and the
  driven robbery fight has none in either state.
- **What the stalls match:** the reproduced stalls (0.4-0.84 s) are the same defect as
  [#4579](https://github.com/Simarglok/arcanum-steamwoven/issues/4579), found by
  [the correlation study](perf-correlation-4597.md): a rabbit's failed goal-7 wander route plans (to cells next to
  (90229,84148)) rebuilt the occupancy overlay at every assessed step, 0.2-0.47 s and 640-930 MiB per plan. In the
  before runs every plan of 20 ms or more in the package runs but one (a 22 ms plan of another NPC) is that rabbit's (the old headless logs add plans of 22-33 ms of other NPCs); the robbery's own
  scripts, dialogs and fight produce no frame of 200 ms or more.
- **What is not shown:** the build after the fix contains #4617 (PR #4630) **and** #4664 (the step evidence of route
  plans, #4625) and the other work between the two builds (0c7bbb53e..f03069ba0), so the gain is not attributed to
  #4617 alone. The owner's own frame of 1036.8 ms (report 2026-12-05 21:12, package 2ce077cca) was **not identified**:
  its resource line gives only a 30 s maximum, so the match to the rabbit's plans is by shape (frames of 0.4-0.84 s
  in pairs of plans, no collection pause of consequence), not frame by frame.
- **AC2:** the matching cause was fixed before this measure (#4630, #4664); nothing is left to fix or file for the
  freezes. No new defect found.

## How the robbery was driven

Two ways, because the fight has to be seen both as game logic and in the real build:

1. **Headless, the whole robbery.** The quest scenario of the Shrouded Hills chain
   ([quest scenarios](../workflow/quest-scenarios.md), `The_Shrouded_Hills_chain_runs_as_the_original_does`) runs the
   entry, Doc Roberts' talks, the robbery talk (replies 153 and 266), the tile script 1303, the fight with Virgil and
   the payment talk, 2 754-2 773 game frames of 50 ms. A local scaffold timed every `QuestWorld.Frames` frame (the
   frame driver's tick and the hosts it feeds) and every `AreaAiHost.PlanRoute` of 20 ms or more.
2. **Release package, saves from the end of the robbery.** The robbery fight cannot be started from the viewer without
   a driver for the dialog and the fight, and the owner's saves from 2026-12-13 and 2026-12-05 hold the state after it:
   - the Ctrl+B report save of the owner's play check of 2026-12-05 21:12 (the report that shows
     `frameMs=6.6/11.6/1036.8`, hero at (90247,84181) near the bank, robbers' corpses searched, Doc not yet back) as
     `slot0090`;
   - the owner's `slot0033` of 2026-12-13 11:47 ("Doc Roberts did not reach home", after the robbery).
   Each was loaded in a fresh process, 30 s of settling, 240 s idle at the saved cell, 240 s of walks between
   (90240,84183), (90228,84155), (90248,84177) and (90247,84181) (three rounds of four, 20 s each) and 120 s idle.

The robbery talk from `slot0032` was not driven in the viewer: `slot0032` is the save of the
[#4597 study](perf-correlation-4597.md) (before Doc's robbery talk), and the headless chain covers the same events
(talk, tile script, fight) over the real hosts.

## Method and builds

- Release exports (`tools/local_dev/package.py mac --no-smoke --output <scratch>`), run through
  `./arcanum run --kind solo` (own queue slot, screen unlocked; the window was focused in every sample but two: at 91 s of the slot0090 before run
  (idle phase) and one at 32 s of the slot0090 after run (menu phase)), own
  user folder `Arcanum Steamwoven Perf4153` (an APFS clone of the player's folder, launcher hidden; removed after the
  work), `--render-thread separate --audio-driver Dummy`, window 1280 x 800 (the owner's reports were 2560 x 1440; the
  freezes are game-update time, not drawing), .NET server GC as exported, Apple M4 Pro, 24 GB.
- **After:** `origin/main` f03069ba0 plus the local scaffold (BUILD.txt commit `507a885`, local branch
  `ARC-DEV-4153-measure`, never pushed). **Before:** main just before PR #4630 (0c7bbb53e, still holding the owner's
  freezes) plus the same scaffold (BUILD.txt commit `684a51d`, local branch `ARC-DEV-4153-measure-base`). The scaffold is
  the one of [#4597](perf-correlation-4597.md#the-measurement-scaffold-local-only) (every frame of 40 ms or more with
  the viewer's update sections, collections, and every route plan of 20 ms or more) with a shorter scenario; the report
  is `python3 -B tools/local_dev/perf_correlate.py corr <ARC_CORR_LOG> --game-log <run log>`.
- Headless: `dotnet test -c Release` of the chain, twice per code state, with a stopwatch around each host frame.
- The slow-plan log was on in every run; no frame time of the standard resource line was used (its 30 s maxima are
  shown in [the 2026-12-05 report](#the-owners-original-report)).

## Package, saves of the end of the robbery

Each run has the engine start (2 frames of 438-9 498 ms), the load (2 frames of 246-2 703 ms) and 30 s of settling
after it; those frames are the game's own start and load, equal before and after, and are not counted below. The
rabbit's plans start during the settling, so plans and extra stalls are split by phase.

| Run | Save | Frames >= 200 ms after the load: settling (extra) / gameplay | Gameplay max (ms) | Slow plans (>= 20 ms): settling / gameplay | Gameplay plan median (ms / MiB) |
| --- | --- | --- | --- | --- | --- |
| before the fix | slot0090 (2026-12-05 report) | 0 / 6 (all in the walks) | 673.5 | 1 (22 ms, 14 MiB, another NPC) / 12 | 322 / up to 771 |
| after the fix | slot0090 | 0 / 0 | 46.2 | 0 / 0 | - |
| before the fix | slot0033 (2026-12-13) | 3 (945, 770, 809 ms) / 15 (all in the idle) | 842.3 | 6 / 30 | 367 / up to 933 |
| after the fix | slot0033 | 0 / 0 | 148.8 (next 61.1) | 2 (34.5 and 23.6 ms, 3 and 1 MiB) / 0 | - |

Every slow plan of the before runs but that one is one NPC (`oid:e215f4a2...`, the rabbit of the study: goal 7, kind
`ToTile`, `found=False`, targets (90229..90230,84146..84149)). In the phase table of `perf_correlate.py corr` 18 of 22
spikes (slot0033) and 6 of 10 (slot0090) follow two of its plans within 1.5 s; the heaviest update section inside the
spikes is `TickAreaClock` (13.7 s summed over the spikes of slot0033, 3.9 s of slot0090). In the before runs the pause
total inside a stall frame reaches 38.8 ms (slot0090) and 44.6 ms (slot0033) of frames of 0.4-0.84 s
(`gc-pause-dominated=0` in every phase): the stall is the plan, not a collection, as in the study.

Frames of 100 ms or more in the settled gameplay of the after runs (the settling holds 136.1 and 160.4 ms ones): one, 148.8 ms at the walk (t = 316 s) of slot0033, with
the viewer's update at 1.3 ms; the before run of the same save has a similar frame (159.9 ms) at the same moment. The
whole-frame allocation counted for both (145-147 MB) cannot say where it was made, so no cause is named; it is 150 ms,
not a second, and it does not change the result.

## Headless robbery chain (the fight itself)

| Code state | Frames | p50 / p95 / p99 (ms) | Max (ms) | Frames >= 200 ms | Frames >= 500 ms |
| --- | --- | --- | --- | --- | --- |
| before the fix (0c7bbb53e), run 1 / run 2 | 2 773 | 1.7 / 5.1 / 12.5 and 1.7 / 5.0 / 11.9 | 561 / 605 | 2 / 2 | 1 / 1 |
| after the fix (f03069ba0), run 1 / run 2 | 2 754 | 2.2 / 6.6 / 10.9 and 2.2 / 6.4 / 10.7 | 179 / 157 | 0 / 0 | 0 / 0 |

Before the fix the two long frames are frame 113 (561-605 ms, 1.3 GB allocated, 6 collections of gen 0) and frame 639
(411-418 ms, 1.3 GB); both come from two plans of the rabbit (645-680 MiB each, 200-410 ms) and fall into the entry and
the walk of Doc to the bank front, before the robbery talk (reply 153 at frame 1 210 before the fix, 1 184 after) and the tile script 1303 (frame 1 304
before, 1 278 after). In the robbery fight (those frames on) no frame is 200 ms or more in either state; after the
fix the long frames are the world's first frame (frame 2, 157-179 ms, the load, also the peak of the run) and frame 149
(107-121 ms, 107 MB, no plan of the rabbit).

## The owner's original report

The report of 2026-12-05 21:12 (package `2ce077cca`, before the fix) has the 30 s resource lines `frameMs=6.2/9.8/613.3`,
`6.5/10.7/1036.8` and fps 46 in the window of the second: a few frames of 0.6-1 s inside a window whose p95 is 10 ms,
while its gen1 counts are 0-3. The same shape was found in the headless and package runs of the before state
(frames of 0.4-0.84 s, pairs of 320-410 ms plans, pause totals of at most 44.6 ms in those frames). Whether the
1.04 s frame is the same two plans on the owner's 2560 x 1440 build of that day is likely but not shown. `perf_correlate.py resources` marks 17 of the 25 windows of the
reports of 2026-12-05 and 2026-12-13 as at or over 200 ms.

## What this does not cover

- The robbery fight in the real viewer (a driven dialog and combat) was not run: the headless chain covers the fight
  with the real hosts, and the package runs cover the after-robbery state where the owner's frames were seen.
- One machine, one window size, saves of two of the owner's heroes (Aviendha and Ailrien), one rabbit; the rabbit's target is
  unreachable only in the first session of a process (not explained, [study](perf-correlation-4597.md#the-cause-of-the-stalls-4579));
  after the fix its two slow plans (34.5 and 23.6 ms) came during the settling and none in the 10 minutes of gameplay.
- The owner's in-game check of #4579 and #4153 on a package built after #4630 stays theirs.
