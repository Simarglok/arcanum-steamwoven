# Shrouded Hills stalls, memory growth and Godot texture errors (ARC-DEV-4597)

Status: **Research**, work item ARC-DEV-4597 (#4597, 2026-12-15). One correlated investigation of six playtest
symptoms: [#4579](https://github.com/Simarglok/arcanum-steamwoven/issues/4579),
[#4153](https://github.com/Simarglok/arcanum-steamwoven/issues/4153),
[#4590](https://github.com/Simarglok/arcanum-steamwoven/issues/4590),
[#3421](https://github.com/Simarglok/arcanum-steamwoven/issues/3421),
[#4591](https://github.com/Simarglok/arcanum-steamwoven/issues/4591),
[#3333](https://github.com/Simarglok/arcanum-steamwoven/issues/3333). Evidence and checks only: no production code
changes, no runtime defaults changed. The owner's saves, logs, screenshots and the measurement logs stay local.

## Result in short

| Source issue | Classification | Confidence | Canonical issue |
| --- | --- | --- | --- |
| #4579 Shrouded Hills freezes before the robbery | **Independent cause, confirmed** (reconstruction slip, technical): every 0.5-0.75 s frame is one NPC's failed wander route plan, made expensive because the AI host rebuilds the occupancy overlay at every step the planner assesses | High | [#4617](https://github.com/Simarglok/arcanum-steamwoven/issues/4617) (new fix issue) |
| #4153 small freezes near the end of the robbery | **Shared cause likely** with #4579, not proven: the fight did not start in the controlled run | Medium | #4153 stays open; #4617 is its probable cause |
| #4590 memory growth over 77 minutes | **Unresolved**: no per-cycle growth after the second cycle in two runs; the main menu keeps about 400 MiB of managed game data the first game loaded; accounted for later in [ARC-DEV-4590](memory-growth-4590.md) (a native leak of the separate rendering thread, #4696) | Medium (for "no unbounded leak in these cycles") | #4590 |
| #3421 blocking gen2 collections of 40-90 ms | **Independent, not a cause** of the stalls: no collection pause of 40 ms or more in 38 minutes (largest 29 ms); .NET still reads the memory load as 99 % | High | #3421 (owner decision kept) |
| #4591 six empty image updates | **Independent cause, narrowed**: reproduced only with the separate rendering thread, at the first quantity window and the first performance overlay of a process; none in the same scenario on the safe thread model | High for the trigger, submitting path not named | #4591 |
| #3333 Metal texture counter 2^43 MiB | **Independent, confirmed** in every run (Metal, Mobile renderer) | High | #3333 |

A shared symptom (a long frame) or a shared time window did not decide any row: each association above has its own
control interval (the [timeline](#timeline-of-the-controlled-run) and [controls](#controls-per-association)).

## Build, machine and inputs

- Build: a release export (`tools/local_dev/package.py mac --no-smoke`) of a local measurement branch
  `ARC-DEV-4597-measure` (never pushed) = `origin/main` c26f92c2a plus the scaffold below; game folder `/Applications/Arcanum`
  (GOG 1.0.7.4); its own user folder (`Arcanum Steamwoven Perf4597`, an APFS clone of the player's folder with the
  launcher hidden at start), so the player's folder was not touched.
- Renderer: Metal 4.0, Forward Mobile, Apple M4 Pro; **separate rendering thread** (the player's launcher setting
  `separateRenderThread=true`, [ARC-RENDER-3420](../workflow/mac-performance-monitoring.md)), passed as
  `--render-thread separate ... --render-thread-restart` so the game did not restart itself outside the run queue.
  Windowed 1280 x 800 (the player's reports were 2560 x 1440; the stalls are game-update time, not drawing, so the
  size does not change them). .NET server GC, 4 heaps (the export's setting).
- Save: the player's `slot0032` (Ctrl+B report 2026-12-13 11:42, the reported cell (90228,84155), before the robbery).
- Runs, all `./arcanum run --kind solo` with the screen unlocked and the window focused (`focused=True` in every
  sample): the controlled run (38 min, queue ticket 96791), three loads in a row with a heap snapshot at the menu
  (8 min, 96801), the dialog rounds on the safe thread model (3 min, 96832), plus two short trials (96761, 96781).
- Clock alignment: the scaffold writes UTC milliseconds on every line; the slow-plan lines in the game's standard
  output carry UTC too; the resource line (`ARC-DEV-1398 resources`) counts seconds since the start. All three were
  aligned on the UTC of the phase marks (`ARC-DEV-4597 corr phase <name> utc=...`, also in the game log).

### The measurement scaffold (local only)

Turned on by `ARC_CORR_LOG=<file>`; nothing of it is in git. It records:

- every frame of 40 ms or more (`SPIKE`): the frame interval, the time the viewer's `_Process` took, the rest, the
  managed pause time and collection counts inside the interval (`GC.GetTotalPauseDuration`, `GC.CollectionCount`), the
  bytes allocated, the render CPU/GPU times of the viewport, the session revision change, whether the resource line's
  own reading ran in that frame, and the sections of the viewer's frame (`ProcessViewerFrame`, one mark after every call)
  that took 5 ms or 32 MiB or more;
- the allocation types inside each frame of 200 ms or more (runtime `GCAllocationTick` events);
- every collection's pause (`GCSuspendEEBegin` to `GCRestartEEEnd`) and the end of every gen1/gen2 collection;
- every 5 s the process footprint and resident size (`proc_pid_rusage`), the managed heap, committed and fragmented
  bytes, the live bytes after the latest full collection, .NET's memory load, `kern.memorystatus_level`, the Godot
  counters (static, video, texture, buffer, objects, resources, nodes, orphans);
- checkpoints: after 10 s of quiet, a forced compacting full collection, then a reading;
- every Godot error through a registered `Logger` (`OS.AddLogger`), with its thread and the managed stack;
- in the AI host, every route plan (`AreaAiHost.PlanRoute`) of 20 ms or more: the NPC, the path kind, from, to,
  found, and the callers.

The scenario (`CorrScenarioAsync`): 2 min idle at the main menu; load `slot0032`; 5 min idle at the reported cell (ten
30 s windows, #4579 AC1 asks four); 2 min walking between the cell and the bank front; a walk onto the robbery tile
(90248,84177); 5 min "robbery"; 2 min after; three rounds of the gold and the ammunition quantity window (asked and
cancelled) and the performance overlay through all its modes (Ctrl+F); then two cycles of: checkpoint, travel to
Dernholm (world map, teleport to the area's landing), 2 min there, back to Shrouded Hills, checkpoint, quit to the
main menu, load `slot0032` again, checkpoint, 2 min idle; last 3 min at the main menu.

### Unavailable or not reproduced

- **The robbery fight did not start**: the tile script 1303 ended at its line 1 (`ScriptEnded`, no teleport), so the
  save is from before Doc Roberts' robbery talk. "During the robbery" is not measured; #4153 stays on its earlier
  evidence.
- The player's whole session log of 2026-12-13 had rotated away; only the reports' 120 s `log.txt` windows and their
  resource rows remain (read with the script below). The six error lines #4591 cites could not be re-read.
- `dotnet-counters` gives no values for the package ([monitoring](../workflow/mac-performance-monitoring.md#why-dotnet-counters-shows-nothing-does-not-work));
  `dotnet-gcdump` 9.0.661903 wrote a snapshot (heap 583 MiB, 3.48 million objects) whose type report adds up to far
  less than the heap, so it ranks types but does not size them.
- The texture counter is invalid on Metal (#3333) and is never read as memory here.
- No native backtrace of the render thread (Godot calls the logger there with no managed frames).

## Timeline of the controlled run

Frames of 200 ms or more per phase (the run's `SPIKE` lines; "update" = the viewer's `_Process` took at least half of
the frame):

| Phase | Length | Frames >= 200 ms | Median / max (ms) | Update-dominated | Pause-dominated |
| --- | --- | --- | --- | --- | --- |
| start (engine, menu load) | 14 s | 1 | 8982 / 8982 | 0 | 0 |
| main menu idle | 135 s | 0 | | | |
| first load and settle | 51 s | 7 | 731 / 2493 | 6 | 0 |
| idle at the reported cell | 300 s | 26 | 718 / 741 | 26 | 0 |
| walking to the bank and back | 121 s | 8 | 713 / 724 | 8 | 0 |
| robbery tile, "robbery", after | 440 s | 0 | | | |
| quantity windows and overlay | 186 s | 0 | | | |
| two travel cycles and two reloads | 821 s | 0 | | | |
| main menu at the end | 196 s | 0 | | | |

39 frames after the load spent 100 ms or more in one section, `TickAreaClock` (the area clock's tick, which steps the
session's queue and the AI goal runs; 678-727 ms in the 38 frames of 0.5 s or more). Those 38 allocated 1.6-1.7 GB each
inside the frame and ran 38-43 gen0 and 11-13 gen1 collections, with at most 28 ms of collection pause in total. Their allocation types: `HashSet<AreaObjectKey>` entries (about 500 MiB per
frame), `Func<CellCoord, CellCoord>` closures, `AreaStepRequest`, `CellCoord[]` and the `Concat`/`Select` iterators of
`CellCoord`. 76 of the 79 route plans of 20 ms or more in the run were one NPC: a rabbit (`art/monster/bun`, goal 7
wander, tether (90233,84143), radius 4), planning a walk of 3-8 cells to (90229..90230, 84146..84149) that is never
found, alternately without and with passing critters, each plan 300-370 ms and 780-790 MiB, called from `WanderNode`
every 300 ms (`WanderRetryMs`). The plans ran from 18:30:20 to 18:37:55 UTC, 8-14 a minute; the last one was when the
hero walked into the bank. The frame spikes and the plans line up: the report puts 76 plans within 1.5 s before 38 of the
42 frames of 200 ms or more (two plans each, each plan counted once); the other four frames are the start and the
first load.

The resource line in the same run says the same as the player's reports: a 30 s window whose maximum frame is above
500 ms while its gen1 and gen2 counts do not move (the player's windows at t=1752 s, 1783 s and 2225 s), so the stall is
not a collection.

## The cause of the stalls (#4579)

`AreaRouteSource.Assess` asks its occupancy factory at every step the planner assesses (`occupancy?.Invoke()`), and the
AI host's factory is `() => Occupancy(id, target)` (`AreaAiHost.PlanRoute`), which builds a new `AreaOccupancy` from
`Movers.Moved`, `Movers.All` (with a `Concat`/`Select(ToChart)` per mover), the companions, the switched-on NPCs and the
removed set every time. A plan that finds its way asks few steps; a plan that fails spends the whole search budget
(`RouteLimits.BudgetMaximum`), so an unreachable wander target costs the full budget times the overlay. The search
itself is bounded as the original's is; what is not the original's is the cost of each step. The retry every 300 ms and
the second plan past critters are the wander node's own rules (#4161 covers the original's second request to a held
tile, a different matter).

Why only in the first session of a process: the same save loaded a second and a third time (run 96801: loads 2 and 3,
and run 96791: two reloads) gave no plan of 20 ms or more and no frame of 200 ms or more at the same cell. Not
explained; the fix removes the cost whatever makes the rabbit's target unreachable (the next check is in the handoff).

## Controls per association

- Stalls vs collections (#4579, #4153 vs #3421): inside the 39 stall frames the pause total was at most 28 ms against
  up to 740 ms of frame; in the whole run 3 347 gen0, 1 254 gen1 and 49 gen2 pauses, none of 40 ms or more (largest 29 ms,
  during the first travel's load), while .NET read the memory load as 24 330 of 24 576 MiB (99 %, threshold 90 %).
  Control: the 2 min main menu idle and the 14 min of travel and reloads (same collector, same load reading) had no
  frame of 200 ms. The 40-90 ms blocking gen2 collections of #3421 belong to the workstation collector before
  PR #3462; with the server collector they did not occur here.
- Stalls vs the resource reading itself (a 30 s timer): no reading took 5 ms or more, and no stall frame held one.
- Stalls vs position and walking: idle (26 in 300 s) and walking (8 in 121 s) had the same rate; at the same cell
  after a reload (135 s and 120 s idle) none.
- Texture errors vs the quantity window and the overlay (#4591): with the separate rendering thread, 4, 5 and 6 errors
  in three runs, every one within 10 ms of the first quantity window (gold or ammunition) or the first overlay show of
  the process, none in the second and third rounds; on the safe thread model, the same four rounds gave none (run
  96832). The errors come on the render thread (`_texture_2d_update`, `texture_storage.cpp:1617`, image null or empty),
  never with a frame spike, never near a stall or a memory step: no link to #4579 or #4590.
- Memory (#4590): the forced-collection checkpoints (live managed MiB / process footprint MiB):

  | Checkpoint | Run 96791 | Run 96801 |
  | --- | --- | --- |
  | main menu at the start | 151 / 1003 | 151 / 900 |
  | first load settled | 453 / 1354 | 461 / 1413 |
  | after the first travel | 512 / 2292 | 510 / 1778 |
  | after the first reload | 580 / 2974 | 580 / 2131 |
  | after the second travel | 592 / 2770 | 592 / 2471 |
  | after the second reload | 594 / 3175 | 594 / 2528 |
  | after the third travel | | 592 / 2478 |
  | main menu at the end | 564 / 2939 | 558 / 2345 |

  The live managed bytes stop growing after the second cycle (+12, +2, -2 MiB); the footprint varies by ±0.4 GiB
  between readings without a trend after the second cycle. Back at the main menu the process keeps about 400 MiB of
  managed data more than at the start; the snapshot ranks map-wide dictionaries keyed by visual keys (ambient channels),
  content candidates, the HD pack's sprite table, step terrain evidence and the DAT entry table first, which are caches
  built for the first game. The player's 8.56 GB is an Activity Monitor figure and their own working set was 3.8 GB at
  the same moment; the two are not the same measure (#4590's AC already says so).

## Worker handoffs

One independent confirmed cause gets a new fix issue; the other confirmed causes already have their canonical issue,
which gets the evidence as a comment. Source issues are not closed by this PR.

1. **[#4617](https://github.com/Simarglok/arcanum-steamwoven/issues/4617) (new, fix): NPC route plans rebuild the occupancy at every assessed step.** Bounded fix in `Arcanum.World`
   (`AreaAiHost.PlanRoute` and the other `AreaRouteSource` factories of the AI host, `AreaRouteSource`): build the
   occupancy overlay once per plan (or once per AI pass) and hand the planner that value; keep the planner, its budget
   and the step rules as they are. Regression checks: a unit test that a failed plan asks the overlay once; a test
   with a synthetic unreachable target whose allocation stays under a bound; the solo scenario on the player's
   `slot0032` with no frame of 200 ms or more in 5 min at (90228,84155) (`perf_correlate.py corr`). No dependency.
   Next check after the fix: why the rabbit's target is unreachable only in a process's first session (its wander
   tether against the step evidence of the sector after the first load).
2. **#4591 (reuse):** the trigger is the separate rendering thread at the first quantity window and the first overlay of
   a process. Next discriminating check: a native backtrace of the render thread at the error (a breakpoint on Godot's
   error print in the profiling package, which allows a debugger), then the bounded fix of the submitting control.
   Done without a backtrace: the errors are Godot's glyph atlas upload
   ([ARC-DEV-4591](godot-glyph-atlas-thread-4591.md), fix scope #4708).
3. **#3333 (reuse):** confirmed in every run; the bounded fix stays as the issue states.
4. **#4590 (unresolved):** next check: the same cycles across distinct maps (an encounter, an interior, Dernholm's
   inside) for more than three cycles, with a heap snapshot per cycle compared type by type, and the question whether
   the main menu should release the first game's caches.
5. **#4153 (resolved by [ARC-DEV-4153](robbery-freezes-4153.md)):** the reproduced stalls match #4579's plans and no longer reproduce on a build holding #4617 and #4664 (not attributed to one fix; the owner's 1036.8 ms frame itself was not identified). Next check was: the robbery with the plan log on: the player's earlier robbery save, or Doc
   Roberts' robbery talk driven first (the Shrouded Hills quest scenario steps), then the same phase table.
6. **#3421:** nothing to do here; the owner decision is unchanged.

## Reproducible checks

The correlation script reads any game log or Ctrl+B report folder and, for a scaffold run, its measurement log:

    python3 -B tools/local_dev/perf_correlate.py resources artifacts/packages/macos/reports/2026-12-13_*    # in the main checkout
    python3 -B tools/local_dev/perf_correlate.py corr <ARC_CORR_LOG file> --game-log <the run's queue log>

`resources` lists the 30 s windows, marks those with a frame at or over `--spike-ms` (200 by default), says when a
spike window had no gen1 or gen2 collection, and flags the invalid Metal texture counter. On the player's 2026-12-13
reports it finds 24 of 61 windows at or over 200 ms, the first at t=1219 s. Its tests are synthetic
(`tools/local_dev/test_perf_correlate.py`).

Commands of the controlled run (the package path is the scratch output of `package.py --output`):

    ./arcanum run --kind export -- python3 -B tools/local_dev/package.py mac --ref <full sha> --no-fetch --no-smoke --output <scratch>
    ./arcanum run --kind solo --timeout 90 --expect "ARC-DEV-047 build" -- env ARC_CORR_LOG=<file> \
      "<scratch>/macos/Arcanum Steamwoven.app/Contents/MacOS/Arcanum Steamwoven" --render-thread separate -- --skip-startup-movies --render-thread-restart

Limits: one machine (M4 Pro, 24 GB), one save, a 1280 x 800 window, one controlled run of 38 minutes plus four short
runs; the robbery fight and the player's other maps are not covered.
