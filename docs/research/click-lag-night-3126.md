# Click-to-action lag at night: re-measurement (ARC-RENDER-3126)

Status: **Research result**, work item ARC-RENDER-3126 ([#3126](https://github.com/Simarglok/arcanum-steamwoven/issues/3126), measured
2026-12-17/18). Measurement only: no production code changed. The owner's saves, logs and the measurement scaffold stay local.

## Result in short

- **fps target (AC2, night interior at 2560x1440 at least 90 fps): met** while the hero walks (167-171 fps) and with the frame
  limiter off (179-180 fps). Standing still the viewer holds its 60 fps idle cap, which is not headroom.
- **Click target (click to first hero step under 50 ms median): met only for clicks that need no turn.** Random directions
  measure about 124 ms (the alternating series), because the hero's turn toward the path's first direction runs before the first
  step. The cost is the same in the Original and HD looks and is not rendering: the issue's suspects (the animated-light
  lattice rebuild, fps) are cleared on this save. Whether the original also delays the first step by the turn is open:
  [#4843](https://github.com/Simarglok/arcanum-steamwoven/issues/4843). AC1's check B (main against the commit before #675) is superseded by this
  measured cause, and the noon repeat is not needed because the cause is not lighting.

| Measure (slot0014, night 01:00, 2560x1440 fullscreen, AI heartbeats running; series 2, two runs per look) | Original look | HD look |
| --- | --- | --- |
| Standing still (idle cap): fps / frame p95 | 59.8-60.0 / 22.1-22.2 ms | 59.8 / 22.1-22.2 ms |
| Walking: fps / frame p95 | 168.3-170.8 / 9.4-10.1 ms | 167.6-168.1 / 9.6-9.7 ms |
| Standing, frame limiter off: fps / frame p95 | 179.8-179.9 / 6.9-7.1 ms | 179.3-179.9 / 6.0-6.1 ms |
| gen1 collections per second | 0.00-0.12 standing, 0.33-0.38 walking | 0.00-0.05 standing, 0.15-0.20 walking |
| Click to first step, hero need not turn (turn 0), median | 25 ms (n=4) | 31 ms (n=39, max 51) |
| Click to first step, one 45-degree turn, median | 41 ms (n=2) | not sampled |
| Click to first step, three turns, median | 98 ms (n=4) | not sampled |
| Click to first step, reversal (four turns), median | 127 ms (n=4) | 128 ms (n=40) |
| Click to first step, all clicks, median | 97 ms (n=14) | 124.5 ms (n=79; the 80th click's turn was not logged) |

- The map has **no animated lights** (`ARC-DEV-367 perf light-anim ... lights=0`; 42 stationary and 105 object lights). AI
  events fire in every phase (about 160 per second of window), so there is no truly quiet state to compare.
- Click latency is about **28 ms plus 25-30 ms per 45-degree turn step**. A click that needs no turn starts the step in the first frame after the press (the 2 frames of the first series counted the injection frame; see [where the base latency goes](#where-the-base-latency-goes-step-1-2026-12-18)); a
  reversal waits for four turn steps (goal 53, `HeroInputRules.RotateStepMs` = 30 ms each, read from the executable in S10a/S10b-2a,
  GT102; the walk's node 6 pushes it, S10b-2b). This note does not claim the original does the same: that is #4843.
- A click while the hero is mid-step waits for the step's end (ARC-DEV-163); not measured here.
- The Windows build was not measured; the owner's feel check in both looks stays a human gate, so #3126 stays open.
- An earlier series (series 1: same scenario, fixed click offsets, one trial) agreed in direction (Original click median 39-41 ms
  with mostly straight clicks, HD about 100 ms with reversals); its log was not kept, so none of its numbers is used above.

## Where the base latency goes (step 1, 2026-12-18)

The issue text describes a 2-3 frame pipeline with a 16 ms poll (`HeroRequests.Apply` -> `AreaHeroRunsHost` poll -> goal nodes 3/4/5/6 ->
`GoalStepper` -> outbound). **The code does not work that way for a click that needs no turn: it is one frame** (at frame times above the 5 ms first-step delay; a much faster frame would put the step in the next one). `HeroRequests.Apply`
starts the walk run (first step due 5 ms later, `FirstGoalStepDelayMs`); in the next frame `TickAreaClock` steps the table, and the
nodes 3 (plan) -> 5 (step) run in one table step, because the step loop goes on until a node returns a delay; `ProcessWorld` of the
same frame then begins the step on the hero's body. The 16 ms poll that applies, `ExecutorHeroWalkGoals.HeroRoutePollMs`, is only the wait of a step that finds the route
still walking, not part of this path (`AreaHeroRunsHost.PollMs`, also 16, was unused and is removed, #4861). The hero's turn (goal 53) is the separate, faithful cost (GT228).

Measured with the same scaffold on a later `origin/main` (bd7e2abfa) plus local spans (never pushed), release package, slot0014, night,
one `--kind solo` run, 19 clicks with no turn. Medians in ms from the injected press (injected right after a frame, so it waits a whole
idle frame; a real press lands anywhere in it and waits half on average):

| Point in the frame after the press | ms (min-max) |
| --- | --- |
| frame start (the wait at the idle cap: `Engine.MaxFps` 60, corrected to about 87 by the pacing loop) | 23.9 (19.4-33.9) |
| after `TickAreaClock` (goal table step: plan and step start) | 26.3 (20.3-38.1) |
| before `ProcessWorld` | 26.5 |
| after `ProcessWorld` (the body begins the step) | 30.5 (22.2-41.1) |
| first frame whose phase is not `Settled` (as in the table above) | 32.8 (23.3-42.9) |

- About 24 of the 33 ms are the wait for the next frame at the idle cap (the scaffold's worst case); about 9 ms are the rule path in the
  frame: 2.4 ms in the clock tick (the first table step with the plan), 4 ms in `ProcessWorld` and about 2.5 ms of the rest of the frame up to the phase read, against about 0.6 ms for the original's
  path (0x423560 / 0x423C80) by reading, not measured. A real press therefore waits about 12 + 9 = 21 ms.
- No rule change removes the wait; only the idle frame cap does (above 60 while the window is focused), which is a frame-pacing policy and
  an owner choice (idle load against latency). Not changed here. The rule path's 9 ms is a separate trim without rule changes ([#4861](https://github.com/Simarglok/arcanum-steamwoven/issues/4861)).
- The base-latency part of #3126 is therefore measured and needs no code change; the owner's feel check in both looks remains the human gate.

## The rule path's 9 ms, spans and trim (#4861)

Measured as above (release package of `origin/main` 86186510d plus the local scaffold and finer temporary spans, never pushed; slot0014,
night, one `--kind solo` run per row, 40 clicks with no turn, medians in ms). Two details differ from the table above: the scaffold's window
cannot be focused from this session's shell, so the scaffold forces the focus flag (the spans inside the frame do not depend on it), and the
span totals are a frame's own work, not the wait at the idle cap. Run to run the same row moved by about 0.5 ms (three runs before: ProcessWorld
2.9-3.05, clock tick 1.75-2.15).

What the frame is made of before the trim:

| Part | ms |
| --- | --- |
| clock tick (`TickAreaClock`) | 1.75-2.15 |
| of it the table's pass (`ProcessEvents`: every due event and run of the scene, not only the hero's) | 1.1 |
| of it the hero's walk node: plan 0.1 (`RouteFollower.PlanWalk`), path to tiles ~0, first step given ~0, table bookkeeping | 0.4 |
| `ProcessWorld` | 2.9-3.05 |
| of it `PublishWorldSelection` (the moved hero and bodies handed to the canvas) | 1.1 (bodies 0.6, traits and moving 0.2, canvas ~0) |
| of it the area status line (`RefreshReadyStatus`, rebuilt at the click because the idle refresh interval of 1 s falls to 0.1 s) | 0.8-0.9 |
| of it the AI pass 0.3, companions 0.3, input and camera ~0.2 | 0.8 |

So the 2.4 ms of the clock tick are not the route: planning is 0.1 ms and the first step costs nothing measurable; the rest is the table
pass every frame pays. The route object allocation is below the clock's resolution (0.1 ms). In `ProcessWorld` one part is pure cost: the
area status line is a long diagnostic text built from about thirty status functions (0.9 ms a build, built at every event-driven refresh and
every 0.1 s while the hero is active, about four builds in the click's window), which only the diagnostic panel shows, and the panel is
hidden by default.

Trim: the area status line is not built while the panel is hidden in a non-automated run; the panel's opening rebuilds it
(`TerrainDiagnosticHud.PanelOpened`). Automated runs and the self-test show the panel, so they build it as before. No rule, node order or
test change.

| Median over 40 clicks | before | after |
| --- | --- | --- |
| `ProcessWorld` of the click frame | 2.9-3.05 (3 runs) | 2.1-2.35 (3 runs) |
| the whole frame from its start to the end of `ProcessWorld` | 5.0-5.5 | 4.25-4.55 |
| clock tick (unchanged) | 1.75-2.15 | 1.9-2.05 |

Before and after: the same scaffold and package build kind, slot0014, night, the diagnostic panel hidden (the player's default), one `--kind solo`
run each (the two further after runs in one queue run). The measured saving is about 0.6-0.8 ms of `ProcessWorld` and about 0.6-1.0 ms of the frame
(below the 0.9 ms of one build; the run-to-run spread is about 0.5 ms).

Nothing else in the path is pure cost: the remaining parts are the per-frame table pass, the canvas publication of the moved hero and the
AI pass, which every frame pays. The clock tick was left as it is.

## Method

- **Build.** A release export (`tools/local_dev/package.py mac --no-smoke`, through `./arcanum run --kind export`) of `origin/main` f03069ba0
  plus a local scaffold commit (never pushed; BUILD.txt a6286ba9), with the user folder renamed in `project.godot`
  (`config/custom_user_dir_name.steamwoven_package`) and cloned from the player's folder with `cp -cRp`, launcher hidden at start.
  The player's folder was not touched. Separate render thread as the player's launcher setting
  (`--render-thread separate -- --skip-startup-movies --render-thread-restart`), audio driver Dummy, `ARC_PERF_PROBE=1`.
- **Machine.** M4 Pro, 2560x1440 screen at 180 Hz, the window set to fullscreen by the scaffold, window focused. Every run through
  `./arcanum run --kind solo` (one command, four runs in order Original, HD, Original, HD), so no other Godot or build run overlapped.
- **Scenario.** The scaffold loads `slot0014` from the main menu (`ARC_PERF_AUTOLOAD`), then times phases from the load: quiet
  (3-16 s), standing with AI (25-65 s), walking a 4-cell square by `WalkRequest` (65-105 s), clicks (up to 40 sent), standing with the
  frame limiter off (20 s). Frame intervals are taken at the start of the viewer's frame; GC counts from `GC.CollectionCount`.
  The fps rows are the ranges of the four runs' own `PERF SUMMARY` lines (two per look).
- **Click latency.** A real left press and release is injected with `Input.ParseInputEvent` after the hero has stood still 1.5 s
  (so the viewer is back at the idle cap) and Home has centred the view. The timer runs from the injection to the first frame in
  which the hero's movement phase is no longer `Settled` (the `OutboundBeforeEntry` of the log's `event session` line, the step the issue
  names), and the click lines also give the end of that frame's draw (about 3 ms later). The click point is the screen point of the cell
  three steps away, alternating a reversal and straight ahead, and the turn is recorded (`State.Facing` before the click against the
  step's direction).
- **Original runs.** They hold 7 valid clicks each because a click on a dialog NPC opened a dialog that the scaffold did not close
  (scaffold only), so the Original click rows have small samples; the HD runs completed all 40 clicks each.

## Reproduction

`ARC_PERF_PROBE=1` prints the animated-light line and spans in any package. The scaffold (slot autoload, per-phase frame
percentiles, click injection) is a local branch `ARC-RENDER-3126-night-measure`; its predecessors are described in
[the correlation study](perf-correlation-4597.md#the-measurement-scaffold-local-only) and
[packaged-build measuring](../workflow/mac-performance-monitoring.md). Frame times in a package standing still are capped at 60 fps by
design, so compare walking or limiter-off numbers for headroom.
