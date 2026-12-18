# Click-to-action lag at night: re-measurement (ARC-RENDER-3126)

Status: **Research result**, work item ARC-RENDER-3126 ([#3126](https://github.com/Simarglok/arcanum-steamwoven/issues/3126), measured
2026-12-17/18). Measurement only: no production code changed. The owner's saves, logs and the measurement scaffold stay local.

## Result in short

The issue's targets (AC2: night interior at 2560x1440 at least 90 fps; click to first hero step under 50 ms median) are met,
with one qualification. The remaining click latency is **not rendering**: it is the hero's turn toward the path's first
direction, which runs before the first step. Both looks (Original and HD) measure the same.

| Measure (slot0014, night 01:00, 2560x1440 fullscreen, AI heartbeats running) | Original look | HD look |
| --- | --- | --- |
| Standing still (idle cap 60 fps): fps / frame p95 | 60 / 22 ms | 60 / 22 ms |
| Walking: fps / frame p95 | 168-174 / 8.2-10 ms | 167-171 / 9.2-10.3 ms |
| Standing, frame limiter off: fps / frame p95 | 180 / 6-7 ms | 180 / 6-6.4 ms |
| gen1 collections per second | 0-0.1 standing, 0.2-0.4 walking | 0-0.1 standing, 0.15-0.35 walking |
| Click to first step, hero need not turn (turn 0), median | 25 ms (n=4) | 31 ms (n=39, p95 51) |
| Click to first step, one 45-degree turn, median | 41 ms (n=2) | not sampled |
| Click to first step, three turns, median | 98 ms (n=4) | not sampled |
| Click to first step, reversal (four turns), median | 127 ms (n=4) | 128 ms (n=40) |

- The standing 60 fps is the viewer's idle cap (`FramePacingPolicy`), not headroom: with the limiter off the same scene draws at the
  180 Hz screen rate with a 6 ms p95, and while the hero walks the viewer paces at the display rate.
- The map has **no animated lights** (`ARC-DEV-367 perf light-anim ... lights=0`; 42 stationary and 105 object lights), so the
  issue's first suspect (the animated-light lattice rebuild) does not apply to this save. AI events fire in every phase
  (about 160 per second of window), so there is no truly quiet state to compare.
- Click latency is about **28 ms plus 25-30 ms per 45-degree turn step**. A click that needs no turn starts the step in 2 frames; a
  reversal waits for four turn steps (goal 53, `HeroInputRules.RotateStepMs` = 30 ms each, read from the executable in S10b-2a, GT102;
  the walk's node 6 pushes it, S10b-2b). A click sequence of random directions therefore has a median well above 50 ms
  (all HD clicks of the alternating series: 124 ms); the 50 ms target holds for straight-ahead clicks. Whether the original also
  delays the first step by the turn is open: [#4843](https://github.com/Simarglok/arcanum-steamwoven/issues/4843).
- A click while the hero is mid-step waits for the step's end (ARC-DEV-163); not measured here.
- The Windows build was not measured; the owner's feel check stays a human gate.

## Method

- **Build.** A release export (`tools/local_dev/package.py mac --no-smoke`, through `./arcanum run --kind export`) of `origin/main` f03069ba0
  plus a local scaffold commit (never pushed; BUILD.txt 77b30e77 for series 1, a6286ba9 for series 2), with the user folder
  renamed in `project.godot` (`config/custom_user_dir_name.steamwoven_package`) and cloned from the player's folder with `cp -cRp`,
  launcher hidden at start. The player's folder was not touched. Separate render thread as the player's launcher setting
  (`--render-thread separate -- --skip-startup-movies --render-thread-restart`), audio driver Dummy, `ARC_PERF_PROBE=1`.
- **Machine.** M4 Pro, 2560x1440 screen at 180 Hz, the window set to fullscreen by the scaffold, window focused (`focused=True` in
  every per-second line; a 3 s defocus once in series 1 is in the standing phase of one Original run). Every run through
  `./arcanum run --kind solo`, so no other Godot or build run overlapped.
- **Scenario.** The scaffold loads `slot0014` from the main menu (`ARC_PERF_AUTOLOAD`), then times phases from the load: quiet
  (3-16 s), standing with AI (25-65 s), walking a 4-cell square by `WalkRequest` (65-105 s), clicks (up to 40 sent, 330 s limit),
  standing with the frame limiter off (20 s). Frame intervals are taken at the start of the viewer's frame; GC counts from
  `GC.CollectionCount`.
- **Click latency.** A real left press and release is injected with `Input.ParseInputEvent` after the hero has stood still 1.5 s
  (so the viewer is back at the idle cap) and Home has centred the view. The timer runs from the injection to the first frame in
  which the hero's movement phase is no longer `Settled` (the `OutboundBeforeEntry` of the log's `event session` line, the step the issue
  names), and also to the end of that frame's draw (about 3 ms later). Series 1 clicked at fixed screen offsets, which differed in turning
  between the looks (the Original hero walked on, the HD hero went back and forth), so its click numbers are not comparable across
  looks; series 2 picks the screen point of the cell three steps away and alternates a reversal and straight ahead, and records the
  turn (`State.Facing` before the click against the step's direction).
- **Runs.** Series 1: Original once as a trial and once more, HD twice. Series 2: Original twice, HD twice. The Original runs of
  series 2 held 7 valid clicks each because a click on a dialog NPC opened a dialog and the scaffold did not close it (scaffold only).
  The fps rows are the medians of the runs' own summaries; the individual runs differ by under 5 % in fps and under 1.5 ms in p95.

## Reproduction

`ARC_PERF_PROBE=1` prints the animated-light line and spans in any package. The scaffold (slot autoload, per-phase frame
percentiles, click injection) is a local branch `ARC-RENDER-3126-night-measure`; its predecessors are described in
[the correlation study](perf-correlation-4597.md#the-measurement-scaffold-local-only) and
[packaged-build measuring](../workflow/mac-performance-monitoring.md). Frame times in a package standing still are capped at 60 fps by
design, so compare walking or limiter-off numbers for headroom.
