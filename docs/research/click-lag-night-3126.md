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
- Click latency is about **28 ms plus 25-30 ms per 45-degree turn step**. A click that needs no turn starts the step in 2 frames; a
  reversal waits for four turn steps (goal 53, `HeroInputRules.RotateStepMs` = 30 ms each, read from the executable in S10a/S10b-2a,
  GT102; the walk's node 6 pushes it, S10b-2b). This note does not claim the original does the same: that is #4843.
- A click while the hero is mid-step waits for the step's end (ARC-DEV-163); not measured here.
- The Windows build was not measured; the owner's feel check in both looks stays a human gate, so #3126 stays open.
- An earlier series (series 1: same scenario, fixed click offsets, one trial) agreed in direction (Original click median 39-41 ms
  with mostly straight clicks, HD about 100 ms with reversals); its log was not kept, so none of its numbers is used above.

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
