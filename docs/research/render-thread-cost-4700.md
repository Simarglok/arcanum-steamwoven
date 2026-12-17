# Frame-time cost of the safe rendering thread on macOS Metal (ARC-DEV-4700)

Scope: what the packaged game would lose in frame time if it ran with `--render-thread safe` instead of the separate
rendering thread that leaks native memory on Metal ([#4696](https://github.com/Simarglok/arcanum-steamwoven/issues/4696),
[the memory study](memory-growth-4590.md)). A measurement only: no setting and no code changed, and the choice of the
fix is the owner's. NOT covered: Windows, the Original look, other displays, combat and heavier scenes than these, a
frame rate above the display's 180 Hz, GPU time, power, input latency.

## Result

- **Frames per second: no difference.** In every scenario both models hold the display's 180 Hz (medians 175-180 fps,
  the two models at most 0.9 fps apart), median and p99 frame time differ by under 0.4 ms, p95 by under 0.7 ms.
- **Main-thread time: the safe model costs 0.5-0.7 ms a frame in play** (median, slot0032 and the load scenario; about
  1 ms at the main menu). Its p95 is 0.3-0.5 ms higher in play and 1.3 ms higher at the menu, and the share of frames
  whose main-thread time passes 5.5 ms (the 180 Hz budget is 5.56 ms) is 0.7-1.5 points higher in play.
- **Memory: the separate thread grows** 0.74-1.27 MiB a second at about 180 fps (all malloc zones), safe -0.14 to
  0.24. The higher rate than #4590's 0.26 MiB a second (at 60 fps)
  partly follows the frame rate: three times that covers the menu (0.74-0.78), but play grows faster (1.05-1.27;
  cause not examined).
- **Compared with #3420** (2026-11-26, the same load scenario, HD, vsync on): walk was 87 fps safe against 143
  separate, scroll 91 against 138, walk and scroll 64 against 105, with main-thread p95 of 14.7-23.3 ms against
  6.4-9.7 ms. On today's main the safe model holds 180 fps in the same phases with p95 5.4-6.0 ms: the draw cost on
  the main thread that the separate thread used to take away is mostly gone (`draw` p95 about 0.8-1.1 ms safe against
  about 0.1 ms separate in play). Which of the later changes did it was not measured.

The headroom is small in both models: main-thread p95 is 4.6-5.7 ms (separate) and 5.1-6.0 ms (safe) of a 5.56 ms
budget, so a heavier scene than these could show the 0.5 ms as lost frames. That is an inference, not measured.

## Inputs

- Package: `origin/main` dcdefdd08 plus a local measurement scaffold (never pushed), built by
  `tools/local_dev/package.py mac --ref <sha> --no-fetch --no-smoke --output <scratch>` through
  `./arcanum run --kind export`. The scaffold is the #3380 load scenario (`ARC_PERF_AUTOLOAD`, `ARC_PERF_SCRIPT`,
  `ARC_PERF_UNCAPPED=1`), moved to today's main, with a main-menu mode and the 8.3 / 16.7 / 40 ms counts.
- Machine: M4 Pro, 24 GB, macOS, 2560 x 1440 at 180 Hz, fullscreen, HD look, .NET server collector. The window was
  focused and the screen unlocked in every run.
- Own user folder `Arcanum Steamwoven Perf4700`, a clone of the player's folder with the launcher hidden and
  fullscreen; its `arcanum.cfg` is restored from one copy before every run.
- Game arguments: `--render-thread safe|separate --audio-driver Dummy -- --skip-startup-movies --render-thread-restart`;
  only the thread model differs between the two.
- Scenarios (seconds per phase): main menu `stand:120`; save `slot0032` idle `warm:45,stand:120`; save `slot0014`
  load `warm:45,stand:20,walk:40,scroll:30,walkscroll:30,window:12` (walk: a square around the start cell, 13 walks
  in the walk phase of every run; in walk + scroll 13 in the first safe run and 10 in the other three, so that
  first run's hero path differs from there on; none refused; scroll: arrow keys turned every 1.5 s; window: the inventory opened and closed). The
  menu runs have no `warm` phase: the first heap snapshot fell inside their measured phase.
- Twelve runs through `./arcanum run --kind solo`, two per model and scenario, the models alternating
  (separate, safe, separate, safe) inside one ticket per scenario. Runs of other sessions could run between tickets,
  never during one.
- The engine is asked for no cap and no vsync, but the fullscreen window on this Mac is still paced at 180 Hz, so fps
  and frame time cannot show a gain above 180; the main-thread time is what shows the difference.

## Frame times

Percentiles and CPU columns are the mean of the two runs (the median of two); fps and the counts are given per run.
`Frames > N ms` counts frames of the phase. Main-thread time is the thread CPU clock of one frame. In the menu rows
one frame of about 2-3 s (1.9-3.2 s) per run is the first heap snapshot stopping the process; it is counted in all three columns.

| Scenario | Model | fps | Frame p50 / p95 / p99, ms | Frames > 8.3 / 16.7 / 40 ms (run 1; run 2) | Main-thread CPU p50 / p95 / p99, ms | CPU > 5.5 ms, % |
| --- | --- | --- | --- | --- | --- | --- |
| Main menu idle (120 s) | safe | 176.7 / 176.8 | 5.56 / 6.23 / 7.21 | 59 / 9 / 2; 72 / 6 / 3 | 1.60 / 2.21 / 2.45 | 0.0 |
| Main menu idle (120 s) | separate | 175.0 / 176.8 | 5.55 / 6.38 / 7.48 | 94 / 11 / 3; 96 / 7 / 1 | 0.64 / 0.94 / 1.09 | 0.0 |
| slot0032 idle (120 s) | safe | 179.5 / 179.5 | 5.56 / 6.12 / 8.04 | 148 / 15 / 0; 129 / 15 / 0 | 2.79 / 5.62 / 7.05 | 5.7 |
| slot0032 idle (120 s) | separate | 179.6 / 179.6 | 5.56 / 6.09 / 7.97 | 168 / 16 / 0; 176 / 15 / 0 | 2.27 / 5.28 / 6.88 | 4.2 |
| Load: stand (20 s) | safe | 179.8 / 179.9 | 5.56 / 6.13 / 8.47 | 44 / 0 / 0; 43 / 0 / 0 | 2.80 / 5.33 / 7.88 | 4.2 |
| Load: stand (20 s) | separate | 179.9 / 179.9 | 5.56 / 6.44 / 8.45 | 37 / 0 / 0; 43 / 0 / 0 | 2.19 / 4.94 / 7.61 | 3.2 |
| Load: walk (40 s) | safe | 179.7 / 179.7 | 5.55 / 6.19 / 8.38 | 81 / 1 / 1; 78 / 1 / 1 | 2.82 / 5.42 / 7.65 | 4.8 |
| Load: walk (40 s) | separate | 179.8 / 179.8 | 5.55 / 6.25 / 8.11 | 56 / 1 / 1; 68 / 2 / 1 | 2.25 / 4.92 / 7.32 | 3.6 |
| Load: scroll (30 s) | safe | 179.7 / 179.8 | 5.56 / 6.98 / 8.43 | 73 / 1 / 0; 56 / 1 / 0 | 2.77 / 6.04 / 7.63 | 6.4 |
| Load: scroll (30 s) | separate | 179.8 / 179.8 | 5.56 / 6.35 / 8.17 | 54 / 1 / 0; 45 / 1 / 0 | 2.18 / 5.69 / 7.50 | 5.5 |
| Load: walk + scroll (30 s) | safe | 179.9 / 179.9 | 5.55 / 6.37 / 8.24 | 51 / 0 / 0; 48 / 0 / 0 | 2.79 / 5.71 / 7.32 | 5.5 |
| Load: walk + scroll (30 s) | separate | 179.9 / 179.9 | 5.56 / 6.22 / 8.22 | 48 / 0 / 0; 53 / 0 / 0 | 2.23 / 5.39 / 7.17 | 4.8 |
| Load: inventory open and closed (12 s) | safe | 179.3 / 179.3 | 5.56 / 5.97 / 8.37 | 28 / 1 / 0; 20 / 1 / 0 | 2.84 / 5.11 / 7.54 | 3.5 |
| Load: inventory open and closed (12 s) | separate | 179.1 / 179.5 | 5.55 / 6.10 / 8.60 | 28 / 1 / 1; 21 / 1 / 1 | 2.17 / 4.63 / 6.87 | 2.4 |

## Malloc growth

`heap -s <pid>`, the `All zones` line, read once after the load and once after the last phase (the snapshot's own
stall is in the unmeasured `warm` and `end` phases, except for the menu's first one).

| Scenario | Model | Run | All zones at start, MiB | At end, MiB | Seconds between | Growth, MiB/s | Growth, blocks/s |
| --- | --- | --- | --- | --- | --- | --- | --- |
| menu | safe | 1 | 88.9 | 88.0 | 101 | -0.01 | -131 |
| menu | safe | 2 | 102.2 | 88.0 | 100 | -0.14 | -132 |
| menu | separate | 1 | 136.6 | 214.1 | 100 | 0.78 | 2850 |
| menu | separate | 2 | 133.6 | 208.6 | 102 | 0.74 | 2334 |
| idle | safe | 1 | 161.5 | 179.4 | 182 | 0.10 | 67 |
| idle | safe | 2 | 162.2 | 179.2 | 182 | 0.09 | 62 |
| idle | separate | 1 | 178.1 | 372.2 | 184 | 1.05 | 3699 |
| idle | separate | 2 | 178.4 | 382.6 | 192 | 1.06 | 3720 |
| load | safe | 1 | 158.6 | 205.3 | 197 | 0.24 | 510 |
| load | safe | 2 | 162.2 | 205.3 | 196 | 0.22 | 507 |
| load | separate | 1 | 175.2 | 427.8 | 199 | 1.27 | 4238 |
| load | separate | 2 | 175.1 | 432.3 | 204 | 1.26 | 4235 |

The safe model's growth in the slot0032 and load runs (0.09-0.24 MiB a second) is not the #4696 leak (the separate
thread adds about 0.8-1 MiB a second on top); what it is was not examined, and two runs of 3 minutes cannot tell a
cache from growth. Longer runs later showed it levelling off
([ARC-DEV-4715](native-memory-safe-thread-4715.md)).

## Repeating it

    ./arcanum run --kind export -- python3 -B tools/local_dev/package.py mac --ref <full sha> --no-fetch --no-smoke --output <pkg>
    ./arcanum run --kind solo --timeout 30 --start-within 0 -- <script that runs the four launches of one scenario>
    heap -s <pid>        # after the log says the save is loaded, and again in the last phase

The scaffold and scripts stay local; the run logs hold `PERF SUMMARY` lines per phase.
