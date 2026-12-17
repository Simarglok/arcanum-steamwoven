# Native memory in play on the safe rendering thread (ARC-DEV-4715)

Scope: whether the native malloc growth that [the thread-model measurement](render-thread-cost-4700.md) saw with
`--render-thread safe` (0.09-0.24 MiB a second over 3 minutes) goes on in a longer run. Two runs of about 21 minutes of
a release package on one Mac, one per scenario. NOT covered: Windows, exploring new areas (the walk repeats one square),
combat, map changes and loads (see [the memory study](memory-growth-4590.md)), the real audio driver, sessions longer
than 23 minutes, a growth below the noise given below, managed (.NET) memory.

## Result

**The growth levels off in both scenarios. No unbounded native growth was found, and no fix issue was filed.**

| Scenario | All zones, first sample | Where it levels off | Fitted slope after that | Range after that |
| --- | --- | --- | --- | --- |
| slot0032 idle | 160.6 MiB at 60 s | 159 MiB from the first sample on | 0.00002 MiB/s from 396 s to 1281 s (15 samples) | 159.16-159.30 MiB |
| slot0014 walk and scroll | 179.1 MiB at 60 s | 231-236 MiB from about 460 s | 0.003 MiB/s from 521 s to 1346 s (14 samples) | 231.19-236.14 MiB |

- **Idle:** flat. The block count rose by about 1 a second (554 885 to 555 759), with no change in size.
- **Walk and scroll:** 179 MiB at 60 s, 222 MiB at 251 s, a last step of 11 MiB before 458 s, then flat. The fitted
  0.003 MiB a second (about 2.5 MiB in 14 minutes) is inside the 5 MiB swing between samples; a growth of about
  10 MiB an hour cannot be excluded by a run of this length. The 4700 rate for this scenario (0.22-0.24) would have
  added about 190 MiB over the same 14 minutes.
- **What filled during the walk run** (60 s to 521 s, +53.0 MiB): +50.0 MiB are blocks the heap tool lists as
  `non-object from Arcanum Steamwoven`, the engine binary's own allocations (it has no symbols); +1.9 MiB Metal
  textures; all other classes together +1.1 MiB net. From 521 s to 1346 s the total changed by +1.1 MiB.
- **Process footprint** (`footprint`) did not rise: idle 2 260 MB at 60 s and 2 018 MB at the end, walk 2 479 and
  2 144 MB.
- **The #4696 leak is absent:** the last samples hold 1-2 `AGXG16XFamilyCommandBuffer` and 2-3 `CAMetalDrawable`.

The 0.09-0.10 MiB a second that 4700 saw idle did not reproduce either (161.5 to 179.4 MiB in 182 s there, flat
here). Why is not examined. Differences of this run: a newer `main`; `MallocStackLogging=lite`; and a smaller
measurement scaffold, without the .NET allocation event listener and the per-viewport render-time queries that the
4700 scaffold turned on. Either of those two could itself allocate native memory; that is a hypothesis, not checked.

## Inputs

- Package: `origin/main` f03069ba0 plus a local measurement scaffold (never pushed; BUILD.txt commit e34204ef6, date
  2026-12-17), built by `tools/local_dev/package.py mac --ref <sha> --no-fetch --no-smoke --output <scratch>` through
  `./arcanum run --kind export`. The scaffold is the [4700 load scenario](render-thread-cost-4700.md#inputs) (load a
  save, walk, scroll, open the inventory) without its allocation listener, draw hooks and render-time queries.
- Machine: M4 Pro, 24 GB, macOS 27.2.1, exclusive fullscreen at 2560 x 1440, vsync off and no frame cap (60.9-179.9
  frames a second per phase, the sampler's own stalls included: about 3 s a heap sample and 17 s a `malloc_history`
  call).
- Own user folder `Arcanum Steamwoven Perf4715`, a clone of the player's folder with the launcher hidden and
  fullscreen, its settings restored from one copy before each run; HD look.
- Game: `MallocStackLogging=lite`, `--render-thread safe --audio-driver Dummy -- --skip-startup-movies --render-thread-restart`.
- Scenarios (seconds): slot0032 `warm:45`, ten times `stand:120`, `end:90`; slot0014 `warm:45,stand:20`, eleven times
  `walk:40,scroll:30,walkscroll:30,window:12`, `end:90`. The hero walked a square around the start cell; 256 walk
  requests were accepted and none refused.
- One `./arcanum run --kind solo` ticket for both runs (2 843 s), with `caffeinate`.
- Sampling: `heap -s <pid>` and `footprint <pid>` about every 63 s from the load; "All zones" MiB and blocks are the
  sums of the class rows of `heap -s`. Also one `malloc_history -callTree` of the live blocks at about 250 s and one
  in the last phase of each run, not analysed. Fitted slopes are least squares over the samples named.

## Repeating it

    ./arcanum run --kind export -- python3 -B tools/local_dev/package.py mac --ref <full sha> --no-fetch --no-smoke --output <pkg>
    ./arcanum run --kind solo --timeout 60 --start-within 0 -- <script that runs both scenarios and samples the game>
    heap -s <pid>        # every minute; sum the BYTES column of the class rows

The scaffold, the script, the samples and the run logs stay local.
