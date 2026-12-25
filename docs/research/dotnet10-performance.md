# .NET 10 against .NET 8 in the player's build (ARC-DEV-3857)

Slice 5 of epic [#3853](https://github.com/Simarglok/arcanum-steamwoven/issues/3853), measured 2026-12-24 and 2026-12-25 on the owner's Mac
(Apple M4 Pro, 24 GB, macOS 27.3, 2560x1440 at 180 Hz).

**Answer: for the player .NET 10 is as fast as .NET 8.** The frame rate is equal, the slow frames of a walk and of scrolling are slightly
shorter, and garbage collection takes less time. It costs 0.2-0.4 GB more memory. Three runs on .NET 10 also ended with an abort inside
Godot's managed bridge and none on .NET 8 did. ARC-DEV-5686 later found the cause of the two in play: a race that aborts on both runtimes
([an image disposed under the rendering thread](../workflow/toolchain.md#an-image-disposed-under-the-rendering-thread-arc-dev-5686)).

## What was compared

| Name | Commit | Runtime |
| --- | --- | --- |
| .NET 8 | 481ba72c8, the last main on .NET 8 | 8.0.31 |
| .NET 10 | 91288ed91, the switch (#5621) | 10.0.16 |
| .NET 10 + #5644 | 91288ed91 with only PR #5662 added | 10.0.16 |

PR #5662 (#5644) gives back array memory that .NET 10 kept after an area load. No side of this table is `main` itself: the third side stands
in for main after #5644 and differs from the second in that one PR only. Main as it was after #5644 (c4a045642, with every other
change up to then) ran only the travel scenario of the #5481 baseline and shows in this note only under [aborts](#aborts). All three are release exports with one local scaffold commit, never
pushed. The exported game runs the **server collector with 4 heaps** in all three, concurrent collection on, read from the running process.
.NET 10 also reports `GCDynamicAdaptationMode=1`; by its documentation the mode does not act when the heap count is set, as it is here.

## Frame times and garbage collection

Three complete runs of each side: median (lowest-highest). Milliseconds, except fps. "GC pauses" is the sum over the phase, "longest pause" the
most pause time inside one frame.

| Phase | | .NET 8 | .NET 10 | .NET 10 + #5644 |
| --- | --- | --- | --- | --- |
| Standing, 10 s | fps | 405 (401-405) | 405 (404-405) | 404 (385-404) |
|  | median | 2.46 (2.45-2.46) | 2.45 (2.45-2.45) | 2.46 (2.46-2.59) |
|  | p95 | 3.31 (3.26-3.36) | 3.13 (3.07-3.15) | 3.16 (3.09-3.19) |
|  | p99 | 4.09 (4.00-4.82) | 3.90 (3.83-3.94) | 3.99 (3.89-4.00) |
|  | longest | 9 (8-9) | 10 (8-10) | 10 (10-10) |
|  | GC pauses | 48 (48-52) | 45 (43-45) | 44 (44-44) |
|  | longest pause | 2.5 (2.2-2.5) | 2.2 (2.0-2.4) | 2.2 (1.9-2.4) |
| Walking, 20 s | fps | 440 (440-440) | 441 (441-442) | 440 (438-442) |
|  | median | 2.22 (2.21-2.22) | 2.22 (2.22-2.23) | 2.23 (2.22-2.23) |
|  | p95 | 3.21 (3.21-3.23) | 3.04 (3.02-3.04) | 3.06 (3.02-3.09) |
|  | p99 | 4.21 (4.17-4.25) | 3.77 (3.76-3.83) | 3.82 (3.81-3.83) |
|  | longest | 40 (40-45) | 42 (39-42) | 43 (43-43) |
|  | GC pauses | 108 (108-110) | 94 (88-94) | 90 (88-90) |
|  | longest pause | 2.5 (2.4-2.6) | 2.1 (1.9-2.7) | 1.8 (1.7-1.9) |
| Scrolling, 20 s | fps | 466 (462-468) | 467 (457-469) | 468 (457-469) |
|  | median | 2.15 (2.11-2.18) | 2.14 (2.13-2.19) | 2.14 (2.13-2.19) |
|  | p95 | 3.11 (3.09-3.14) | 2.98 (2.98-3.08) | 3.03 (2.97-3.07) |
|  | p99 | 3.89 (3.85-3.92) | 3.66 (3.56-3.75) | 3.68 (3.56-3.79) |
|  | longest | 14 (10-15) | 14 (12-15) | 15 (14-18) |
|  | GC pauses | 112 (105-115) | 95 (93-95) | 98 (97-100) |
|  | longest pause | 2.7 (2.1-2.9) | 2.0 (1.9-2.6) | 2.1 (2.1-2.1) |
| Walking and scrolling, 20 s (the 180 fps load scenario of #3380) | fps | 464 (459-465) | 461 (449-465) | 456 (450-458) |
|  | median | 2.23 (2.22-2.25) | 2.25 (2.23-2.32) | 2.29 (2.25-2.32) |
|  | p95 | 3.07 (2.98-3.16) | 2.94 (2.93-3.00) | 2.95 (2.95-3.02) |
|  | p99 | 3.82 (3.64-3.93) | 3.66 (3.62-3.67) | 3.61 (3.59-3.61) |
|  | longest | 9 (9-11) | 11 (10-11) | 10 (10-12) |
|  | GC pauses | 118 (113-121) | 99 (93-103) | 97 (94-99) |
|  | longest pause | 2.5 (2.5-2.6) | 2.0 (1.9-2.6) | 1.9 (1.9-2.3) |
| Across map windows, 60 s | fps | 554 (543-557) | 562 (562-563) | 555 (555-561) |
|  | median | 1.76 (1.75-1.76) | 1.74 (1.74-1.75) | 1.77 (1.75-1.77) |
|  | p95 | 2.37 (2.29-2.39) | 2.21 (2.20-2.22) | 2.24 (2.22-2.25) |
|  | p99 | 3.42 (3.22-4.08) | 3.16 (3.14-3.18) | 3.19 (3.14-3.23) |
|  | longest | 103 (66-140) | 62 (58-71) | 57 (57-120) |
|  | GC pauses | 608 (518-699) | 402 (400-426) | 416 (353-433) |
|  | longest pause | 64.0 (34.6-98.8) | 60.6 (54.0-69.6) | 52.7 (38.2-56.7) |

Collections per phase, median, generation 0 / 1 / 2:

| Phase | .NET 8 | .NET 10 | .NET 10 + #5644 |
| --- | --- | --- | --- |
| Standing | 47/0/0 | 39/0/0 | 39/0/0 |
| Walking | 103/8/0 | 88/3/0 | 89/4/1 |
| Scrolling | 108/1/0 | 93/1/0 | 93/0/0 |
| Walking and scrolling | 111/4/0 | 94/1/0 | 94/2/0 |
| Across map windows | 88/23/7 | 37/11/5 | 41/9/4 |

## Memory

MiB, median (lowest-highest). The heap in use and the resident memory are read at the end of the phase. The committed memory is the value the runtime
kept from its last collection, so the heap in use, which has grown since, can be the larger number.

| Phase | | .NET 8 | .NET 10 | .NET 10 + #5644 |
| --- | --- | --- | --- | --- |
| Standing | managed heap in use | 1048 (1026-1055) | 1150 (1132-1185) | 1187 (905-1644) |
|  | committed, at the last collection | 1398 (1195-1461) | 1605 (1599-1800) | 1816 (1619-1885) |
|  | resident memory of the game | 2266 (2065-2319) | 2472 (2449-2656) | 2670 (2487-2743) |
| Walking | managed heap in use | 1075 (1069-1078) | 1188 (1180-1188) | 1004 (945-1223) |
|  | committed, at the last collection | 1398 (1195-1461) | 1605 (1599-1800) | 1816 (1611-1871) |
|  | resident memory of the game | 2338 (2137-2398) | 2545 (2522-2728) | 2743 (2552-2805) |
| Scrolling | managed heap in use | 1091 (1088-1094) | 1206 (1178-1214) | 1024 (939-1206) |
|  | committed, at the last collection | 1398 (1195-1461) | 1605 (1599-1800) | 1816 (1611-1871) |
|  | resident memory of the game | 2396 (2195-2449) | 2603 (2581-2785) | 2795 (2605-2863) |
| Walking and scrolling | managed heap in use | 1073 (1060-1090) | 1210 (1203-1221) | 1031 (953-1232) |
|  | committed, at the last collection | 1398 (1195-1461) | 1605 (1599-1800) | 1804 (1611-1871) |
|  | resident memory of the game | 2450 (2250-2503) | 2657 (2638-2838) | 2837 (2658-2916) |
| Across map windows | managed heap in use | 1503 (1196-1641) | 1954 (1322-2269) | 2142 (1795-2249) |
|  | committed, at the last collection | 1407 (1379-1526) | 1819 (1801-1986) | 1834 (1795-1918) |
|  | resident memory of the game | 2660 (2619-2785) | 3073 (3050-3233) | 3120 (3100-3159) |

## What the tables say

- **Frame rate and median frame:** equal for a player. 91288ed91 is outside the spread of .NET 8 twice, by 0.3 % while walking and 1.5 % across map
  windows; with #5644 neither shows, and walking and scrolling is 1.8 % slower than on .NET 8 (456 against 464 fps), outside the spread.
- **Slow frames:** p95 is about 5 % lower on .NET 10 while walking (3.21 against 3.04 ms) and p99 about 10 %. Scrolling points the same way. On a
  180 Hz screen a frame has 5.6 ms, so a player does not see this.
- **Longest frame across map windows:** 103 ms on .NET 8 against 62 and 57 ms, but the ranges overlap (one run with #5644 had 120 ms): no conclusion.
- **Garbage collection:** 13-16 % less allocation in play (walking 175 against 203 MiB a second, scrolling 183 against 211, both together 185 against
  217), 11 % less across map windows (149 against 168) and, across map windows, about a third less pause time.
- **Memory:** the game holds more on .NET 10: 91288ed91 about 0.2 GB in the first four phases and 0.4 GB across map windows (3.07 against 2.66 GB), with
  #5644 about 0.4 GB in all five. The medians with #5644 are about 0.2 GB higher than those of 91288ed91 in the first four phases, but the ranges overlap. An
  improvement by #5644 is not visible: the end of a phase does not show what it corrected, memory held for about 30 s after a load.
- **What the extra memory is:** most of it appears to be memory the collector has committed. Across map windows that is 1819 MiB against 1407, 412
  more, and the whole game holds 413 more. The remainder (engine, textures, native libraries, compiled code; not split further) is about the
  same, 1253 and 1249 MiB. This is an estimate: the two readings are of different moments, and the same subtraction gives
  1329-1342 MiB for the workstation collector, so the remainder is not free of collector memory.
- **Not known:** how much of the larger heap is live data and how much is garbage not collected yet (no heap dump was taken), and whether the
  difference goes on growing in a long session (the runs last three minutes).
- **Why more memory:** a likely cause, not tested, is how full the runtime believes the machine to be. .NET 8 read a memory load of 86-96 %, .NET 10
  one of 21-25 %, on the same Mac with about 70 % free. The feasibility trial expected this change
  ([what it means for the switch](dotnet10-feasibility.md#what-it-means-for-the-switch)); a collector that sees free memory gives less back.

## The ordinary workstation collector on .NET 10

The package ".NET 10 + #5644" with `DOTNET_gcServer=0`, three runs in one round of their own, so not alternated with the server collector.

| Phase | | server, 4 heaps | workstation |
| --- | --- | --- | --- |
| Walking | p95 / p99 | 3.06 / 3.82 | 3.11 (3.09-3.11) / 4.15 (4.13-4.21) |
| | GC pauses, ms in 20 s | 90 | 443 (420-448) |
| | longest pause in one frame, ms | 1.8 (1.7-1.9) | 2.0 (1.9-2.1) |
| | resident memory, MiB | 2743 | 2291 (2135-2300) |
| Across map windows | p95 / p99 | 2.24 / 3.19 | 2.40 (2.40-2.41) / 3.79 (3.76-3.84) |
| | GC pauses, ms in 60 s | 416 | 1777 (1754-1788) |
| | longest pause in one frame, ms | 52.7 (38.2-56.7) | 12.2 (11.5-13.9) |
| | longest frame, ms | 57 (57-120) | 80 (63-130) |
| | resident memory, MiB | 3120 (3100-3159) | 2822 (2819-2938) |

It takes 0.3-0.45 GB less memory. Across map windows its longest pause is a quarter as long; while walking the two are alike. The price is 4 to 5
times the total pause time and a higher p99, by 9 % while walking and 19 % across map windows:
about what .NET 10 gained over .NET 8 while walking, and more than twice that gain across map windows.
The blocking collections of 50-115 ms that led to the server collector on .NET 8 (#3414) did not appear. Nothing was changed: which collector
the game should use on .NET 10 is open ([#5693](https://github.com/Simarglok/arcanum-steamwoven/issues/5693)). A Mac with 8 GB, the target of epic #3377, was not measured.

## Aborts

| Run | When | Thread |
| --- | --- | --- |
| .NET 10, round 2 | in play, 4 s into the walk | main |
| .NET 10 + #5644, round 3 | at process end, all phases reported | finalizer |
| main c4a045642, round 6 | in play, 88 s into the walk across map windows | main, the same engine frames as the first |

All three: `SIGABRT`, `mutex lock failed: Invalid argument`, below a managed call into the engine. Counting every start of the measurement, warm-ups
and pilots included, that is 3 of 21 on .NET 10 and 0 of 23 on .NET 8. Ten of the .NET 8 starts and one of the .NET 10 ones lasted about a minute instead of two to three, and chance alone
would put all three on the .NET 10 side in about one such split of ten (a hypergeometric count of the starts). Counting only the long
runs (20 on .NET 10, 13 on .NET 8) it is about one of five. So these counts neither blame nor clear the runtime. ARC-DEV-5686 cleared it for the two aborts in play
([the race](../workflow/toolchain.md#an-image-disposed-under-the-rendering-thread-arc-dev-5686)); the one at process end stays open in #2680. This is not the evidence of ten daily runs that #3134 needs.

## Method

- **Build:** `package.py mac --no-smoke --output` into a scratch folder; commit and runtime checked in each `BUILD.txt`. A user folder of its own, cloned from the
  player's, HD look, separate render thread, audio driver Dummy, fullscreen.
- **Run:** save `slot0014`, 25 s of settling after the load so that the AI runs, then the phases of the table. Frame limit and vsync off, so
  the figures show headroom; the player's game stays at the display's rate. Timing probe on.
- **Order:** one `./arcanum run --kind solo --take-focus` ticket per round, every side once (round 9: only .NET 10 of the three, to replace its aborted run), in changing order, a short warm-up first, 15 s of rest between
  runs. Inside the ticket a script starts the app binary. Rounds used: .NET 8 1, 2, 8; .NET 10 1, 8, 9; .NET 10 + #5644 1, 2, 8. The
  one-minute load at the end of each measured run was 6 or less. The window kept the focus in every run but one (.NET 8, round 2, across map windows: 313
  of 32,583 frames without it).
- **Discarded:** rounds 3, 4 and 7. macOS had put its "quit unexpectedly" dialog of the abort before over the game, and all sides then ran at exactly
  180 fps. Close that dialog after an abort, before the next run.
- **Not compared:** fights and crowds; no critter was fighting the hero in these runs. Other saves and Macs were not tried either.
- **Pins:** the switch (#5621) reported no moved real-data pins; none was rewritten here.
- **Other results of the series:** the change of [#5515](https://github.com/Simarglok/arcanum-steamwoven/issues/5515#issuecomment-8047660703)
  in a crowded town and the [#5481](https://github.com/Simarglok/arcanum-steamwoven/issues/5481#issuecomment-8048280163) baseline of a window swap.
