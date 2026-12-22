# Blocking gen2 collections on macOS (ARC-RENDER-3421)

Scope: whether the exported Mac game still has blocking collections of the old generation (gen2) of 40-90 ms while the
player walks and scrolls a busy map ([#3421](https://github.com/Simarglok/arcanum-steamwoven/issues/3421)), with the
server collector the package already runs ([PR #3462](https://github.com/Simarglok/arcanum-steamwoven/pull/3462),
[the setting](../workflow/mac-performance-monitoring.md#the-games-garbage-collector-arc-render-3414)). A measurement
only: no setting and no code changed. NOT covered: Windows, the Original look, other saves, memory-pressure behaviour
under a loaded Mac (the free memory read 62-65 % in every run), an 8 GB Mac, the memory load .NET read (not logged).

## Result

In the #3380 scenario no collection pause reached 33 ms with the package's server collector, and no **blocking gen2
collection** was longer than 5.2 ms (three runs). The workstation collector, the package's setting before PR #3462, had
blocking gen2 collections of at most 15.6 ms (three runs); its longest pause of any kind was 32.0 ms, a gen1 collection.
The 40-90 ms blocking gen2 collections of the issue were **not reproduced** with either collector, so AC1 is met for
the shipped setting (none over 33 ms) but the session shows no before/after improvement of the old failure: it did not
occur here. Option 1 (`DOTNET_GCTotalPhysicalMemory` through `LSEnvironment`) is **not built**; nothing here needs it,
and the issue names an untested risk of it: the collector would stop reacting to real memory pressure (the runs, with free memory at 62-65 %, did not test either).

Per run (a "blocking" collection is a gen2 collection of GC type 0 or 2, a "background" one is type 1, whose two short
suspensions are the only pause; the pause is the time from `GCSuspendEEBegin` to `GCRestartEEEnd`):

| Run | Blocking gen2: count, longest (ms) | Background gen2: suspensions, longest (ms) | Longest gen1 pause (ms) | Longest pause of any kind (ms) | Pauses in total | Peak resident memory (MiB) |
| --- | --- | --- | --- | --- | --- | --- |
| Server 1 | 7, 5.17 | 10, 0.22 | 2.86 | 5.17 | 467 | 1585 |
| Server 2 | 5, 0.16 | 12, 0.12 | 1.47 | 4.52 | 465 | 1441 |
| Server 3 | 6, 0.16 | 12, 1.49 | 2.06 | 3.98 | 466 | 1499 |
| Workstation 1 | 14, 0.10 | 12, 0.02 | 11.84 | 11.84 | 2746 | 1459 |
| Workstation 2 | 13, 15.58 | 8, 0.02 | 31.97 | 31.97 | 2713 | 1113 |
| Workstation 3 | 15, 0.10 | 8, 0.02 | 8.36 | 8.36 | 2676 | 1116 |

The server collector paused about six times less often; the runs with the workstation collector held one gen1 pause of
32 ms and one blocking gen2 pause of 15.6 ms. The server collector costs about 300-400 MiB of peak resident memory over
the workstation one (medians 1499 against 1116 MiB). Frame times were the same within the spread of identical runs: walk
164-166 fps (workstation 158-166), scroll 173-174 (164-177), walk and scroll 166-171 (165-176), and the frame p95 about
8-9 ms with both.

## Method

- Build: a release export (`tools/local_dev/package.py mac --no-smoke`, through the export queue) of `origin/main`
  fe96e5b66 plus a local scaffold that was never pushed: the #3380 scenario of
  [the load scenario](render-thread-cost-4700.md#inputs) (load slot 14 from the main menu, stand 20 s, walk 40 s between
  nine-cell targets, scroll 30 s with held arrow keys, walk and scroll 30 s, open and close the inventory over 12 s;
  25 s settle after the load) and an in-process `EventListener` on the runtime's GC keyword that records every
  suspension (`GCSuspendEEBegin` to `GCRestartEEEnd`, the true pause) with its generation and type; the peak resident
  size is `getrusage` `ru_maxrss` at the end of a run.
- Machine: M4 Pro, 24 GB, macOS, Metal, the player's launcher settings (separate rendering thread, HD look, full screen,
  audio driver Dummy, start-up movies skipped), a clone of the player's user folder under another name, so the owner's
  folder was not touched. Every run was `./arcanum run --kind solo` with the window focused, about 3 min each; the three
  server runs went first, the three workstation runs after them.
- Before and after on one package: the "before" runs set `DOTNET_gcServer=0`, which overrides the package's
  `runtimeconfig`; the six times higher pause count agrees with the workstation collector having run (the collector mode
  itself was not logged).

## Limits

- The 40-90 ms pauses of the issue came with a memory load that .NET read as 94-99 %; this session's free memory was
  62-65 % and the reading was not logged, so the "before" runs may simply not have met the condition. The 38 minute run
  of [the correlation study](perf-correlation-4597.md) read 99 % and had no pause over 29 ms with the server collector.
  What the runs show is the shipped state, not a reproduction of the old failure.
- Frame maxima of 45-70 ms (server) and up to 178 ms (workstation, in the scroll phase) are not collection pauses (no
  pause over 5.2 ms with the server collector); they belong to [#3413](https://github.com/Simarglok/arcanum-steamwoven/issues/3413)
  and the stall studies.
- Three runs per side are a small sample for a maximum; the workstation runs held one pause over 30 ms in three runs.
- The measured build is `origin/main` fe96e5b66 plus the scaffold; this branch sits on a later `origin/main` (31 more
  commits, 18 files). The client project file (the collector setting), `TerrainViewerApp.cs` and `TerrainViewerPacing.cs`
  are identical in both; the other changed files were not compared with the scenario.
