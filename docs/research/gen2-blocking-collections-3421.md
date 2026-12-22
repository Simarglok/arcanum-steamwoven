# Blocking gen2 collections on macOS (ARC-RENDER-3421)

Scope: whether the exported Mac game still has blocking collections of the old generation (gen2) of 40-90 ms while the
player walks and scrolls a busy map ([#3421](https://github.com/Simarglok/arcanum-steamwoven/issues/3421)), with the
server collector the package already runs ([PR #3462](https://github.com/Simarglok/arcanum-steamwoven/pull/3462),
[the setting](../workflow/mac-performance-monitoring.md#the-games-garbage-collector-arc-render-3414)). A measurement
only: no setting and no code changed. NOT covered: Windows, the Original look, other saves, memory-pressure behaviour
under a loaded Mac (the free memory read 62-65 % in every run), an 8 GB Mac.

## Result

The packaged game has **no collection pause of 33 ms or more** in the #3380 scenario: three runs with the package's
server collector had a longest pause of **5.2 ms** (no gen2 pause over 5.2 ms). The workstation collector, the
package's state before PR #3462, had a longest pause of **32.0 ms** in three runs (one run 11.8 ms, one 8.4 ms), also
under 33 ms: the 40-90 ms blocking collections of the issue did not recur in this session, with either collector. The
package's setting is the fix the issue's option 2 describes; option 1 (`DOTNET_GCTotalPhysicalMemory` through
`LSEnvironment`) is **not built**: it is not needed for the pauses and it would stop the collector reacting to real
memory pressure on the 8 GB target of [#3377](https://github.com/Simarglok/arcanum-steamwoven/issues/3377).

| Collector (3 runs each) | Pauses per run | Longest pause per run (ms) | Gen2 pauses per run | Longest gen2 pause (ms) | Peak resident memory (MiB) |
| --- | --- | --- | --- | --- | --- |
| Server, 4 heaps (the package) | 465-467 | 5.2, 4.5, 4.0 | 17-18 | 5.2, 0.2, 1.5 | 1585, 1441, 1499 |
| Workstation (`DOTNET_gcServer=0`) | 2676-2746 | 11.8, 32.0, 8.4 | 21-26 | 0.1, 15.6, 0.1 | 1459, 1113, 1116 |

The server collector paused about 6 times less often, with fewer but longer typical pauses (99th percentile 3.1 ms
against 0.06 ms, all runs pooled); it costs about 300-400 MiB of peak resident memory over the workstation
collector (medians 1499 against 1116 MiB), as the issue's option 2 predicted. Frame times were the same within the
spread of identical runs: walk 164-166 fps (workstation 158-166), scroll 173-174 (164-177), walk and scroll 166-171
(165-176), and the frame p95 about 8-9 ms in both.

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
  `runtimeconfig`; the pause count (about six times higher) confirms the workstation collector ran.

## Limits

- The 40-90 ms pauses of the issue came with a memory load that .NET read as 94-99 %; this session's free memory was
  62-65 % and the reading was not logged, so the "before" runs may simply not have met the condition. The 38 minute run
  of [the correlation study](perf-correlation-4597.md) read 99 % and had no pause over 29 ms with the server collector.
  What the runs show is the shipped state, not a reproduction of the old failure.
- Frame maxima of 45-70 ms (server) and up to 178 ms (workstation, in the scroll phase) are not collection pauses (no
  pause over 5.2 ms with the server collector); they belong to [#3413](https://github.com/Simarglok/arcanum-steamwoven/issues/3413)
  and the stall studies.
- Three runs per side are a small sample for a maximum; the workstation maximum of 32.0 ms shows that one long pause per
  three runs is possible there.
