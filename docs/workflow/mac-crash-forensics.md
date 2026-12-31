# Mac crashes during play: how to read them (ARC-DEV-2274)

The owner's Mac (M4 Pro, 24 GB, macOS 27.2) has four WindowServer watchdog
reports (2026-11-08 about 13:32, 2026-11-12 about 20:21, 2026-11-15 about
18:00 and 2026-11-21 about 14:13 local time); the last three happened while the packaged game was open and
the 11-12 one ended in a panic. This page keeps the diagnosis so the next incident is read in
minutes. The mitigation work is [#2273](https://github.com/Simarglok/arcanum-steamwoven/issues/2273)
(viewer cap, "owner is playing" mode, panic forensics); the investigation is
[#2274](https://github.com/Simarglok/arcanum-steamwoven/issues/2274); the fourth incident is
[#3115](https://github.com/Simarglok/arcanum-steamwoven/issues/3115), and
[`tools/local_dev/windowserver_report.py`](../../tools/local_dev/windowserver_report.py) reads a report's wait chain
(see "How to read the next incident").

## Finding

The game is **not the proximate cause**; it is the victim of a hang in the
system. Our process-start rate may be a trigger (see the context below). In the first
three reports (the fourth, 2026-11-21, has the same signature: see "Fourth incident" below):

1. `/Library/Logs/DiagnosticReports/.WindowServer-DATE.ips` (a hidden file; the
   JSON is cut off, so append the missing closing braces to parse it) says the watchdog found the
   WindowServer main thread unresponsive for 40 seconds. On 2026-11-12 the Mac
   then panicked (`panic-full-*.panic`: "userspace watchdog timeout: no
   successful checkins from WindowServer"); on the other two WindowServer was
   restarted.
2. In the stackshot, the WindowServer main thread is blocked on a
   `runningboardd` thread (`client-workloop`), which waits on its
   `RBAssertionManagerCallOut` thread, which sits in an **uninterruptible kernel
   wait** (`TH_UNINT`) on the same wait event as a **freshly forked child**
   (`zsh` or `python3`, resident size 49200 bytes or about 48 KB, which suggests
   forked and not yet executed) that had been stuck for 36 to 144 seconds
   (2026-11-08: `zsh`, 11-12 and 11-15: `python3`). powerd, launchservicesd,
   mDNSResponder and others queue behind the same thread.
3. The kernel stack of the stuck child is identical in the 2026-11-12 and
   2026-11-15 reports (not compared for 11-08). This points to a macOS kernel or
   RunningBoard hang around process creation rather than a leak or a GPU fault
   in our code; it is not proven, and no kernel symbols were available.
4. The game then aborts (`abort()` in `CGLFlushDrawable`, probably an
   Objective-C exception when its window server connection goes away). The
   `Arcanum Steamwoven-DATE.ips` in `~/Library/Logs/DiagnosticReports` is the
   consequence.

Context at the time: the game had been running only 7, 16 and 14 minutes
(resident size 1.2 to 1.4 GB); 2026-11-08 had about 150 `dotnet` processes, and
2026-11-15 about 60 `bash`/`sh`/`zsh` starts per minute for half an hour while
other threads ran smoke viewers (several short-lived Godot windows opening per
minute). The Jetsam reports (`JetsamEvent-*.ips`) only show per-process-limit
kills of unrelated daemons.

## Game memory check

A 10-minute idle run of the packaged build at its main menu (launched with
`open -g -n`, sampled every 30 s with `ps` and `footprint`; the planned 20
minutes ended when the game process disappeared without a crash report or a
quit message; see "A game that vanished without a crash report" below) was flat after the
first two minutes: physical footprint 366 MB, IOAccelerator 13 MB, IOSurface
16 MB, threads 33 to 34. A read-only code review of the creation editor and art
path found no unbounded cache and no per-frame texture allocation (the font,
chunk and mapping caches are capped or weak-keyed). Not covered by that run: a soak inside
the character-creation window itself and runs longer than 10 minutes; see "Soak in the
creation window" below ([#2279](https://github.com/Simarglok/arcanum-steamwoven/issues/2279)).

## Soak in the creation window (ARC-DEV-2279)

The viewer has a development soak, switched on by environment variables (no argument, so the launchers and the
player's build do not change):

| Variable | Meaning |
|---|---|
| `ARC_SOAK_LOG` | Turns the soak on: a CSV file (rewritten at the start) that gets one row of counters at the start and every interval. |
| `ARC_SOAK_WINDOW` | `new-character` (menu window 12) or `editor` (window 14, the character editor in creation mode). The viewer takes the player's route over the main menu (Single Player, New Game, New Character, and for the editor its Accept, held until the start map is loaded) and leaves the window idle. Without it the counters run wherever the viewer stands. |
| `ARC_SOAK_INTERVAL` | Seconds between rows, 1 to 3600, default 30. |
| `ARC_SOAK_MINUTES` | Optional: the viewer ends itself after that many minutes (exit 0), after a last `# ARC-DEV-2279 soak summary` row in the log; without it the run goes on until the window is closed. |

Columns: `elapsed_s`, `window` (the menu window at the reading, `none` while no menu stands), `fps`; Godot's
`texture_bytes`, `video_bytes`, `buffer_bytes` (`RenderTextureMemUsed`, `RenderVideoMemUsed`, `RenderBufferMemUsed`),
`objects`, `resources`, `nodes`, `orphan_nodes` (`ObjectCount`, `ObjectResourceCount`, `ObjectNodeCount`,
`ObjectOrphanNodeCount`) and `godot_static_bytes` (`MemoryStatic`); the .NET side's `gc_heap_bytes` (includes garbage not yet
collected, so it saw-tooths), `gc_live_bytes` (what survived the last full collection: the leak signal), `gc0`, `gc1`, `gc2`
(collection counts); on the Metal driver `texture_bytes` is `-1` and the resource line says `texture=n/a(metal)`, because Godot's
counter underflows there ([#3333](https://github.com/Simarglok/arcanum-steamwoven/issues/3333)); the process's `working_set_bytes` and `threads`. A leak is a counter that only climbs after the first
two minutes (the summary leaves those out); `gc_heap_bytes` rising between two `gc2` steps is not one.

The documented command runs the viewer from the checkout's source through the launch queue (one `window` run; the build step comes
first; the game folder is the one `./arcanum setup` recorded, `/Applications/Arcanum` here; the `*_TEST_PATH` variables keep the
run's settings away from the owner's files, as a smoke does). The `./arcanum area` build is not used because it needs a fresh
ARC-DEV-015 export of the same commit.

```sh
./arcanum run --kind dotnet -- sh -c 'dotnet restore tools/terrain-viewer/Godot/Arcanum.TerrainViewer.Tools.sln --locked-mode -v q && dotnet build tools/terrain-viewer/Godot/Arcanum.TerrainViewer.Tools.sln --no-restore -v q --nologo'
```

```sh
G=/Applications/Arcanum; D=$(mktemp -d); ./arcanum run --kind window --estimate 2200 --timeout 40 --expect '^ARC-DEV-059 viewer start mode=area' --start-within 120 -- env __GODOT_SHELL_ENV_SET=1 DOTNET_ROOT=$(python3 -B tools/local_dev/sdk.py) PATH=$(python3 -B tools/local_dev/sdk.py):/usr/bin:/bin:/usr/sbin:/sbin ARC_SOAK_LOG=$D/soak.csv ARC_SOAK_WINDOW=editor ARC_SOAK_MINUTES=30 GAME_SETTINGS_TEST_PATH=$D/game_settings.cfg AUDIO_VOLUMES_TEST_PATH=$D/audio.cfg ALWAYS_RUN_TEST_PATH=$D/always.cfg LAUNCHER_SETTINGS_TEST_PATH=$D/launcher.cfg /Applications/Godot_mono.app/Contents/MacOS/Godot --path tools/terrain-viewer/Godot -- --mode area --module $G/modules/Arcanum.dat --resource $G/arcanum2.dat --source-id local-original --actor-resource $G/arcanum1.dat --game-root $G --area-map Arcanum1-024-fixed --main-menu true
```

The soak is an automated run: the Master audio bus is muted as in a smoke (ARC-DEV-403; the sounds still play into the muted bus, so the audio memory is still measured), and `ARC_SMOKE_SOUND=1` lets it be heard.

Limits: the end check runs at the interval's ticks, so the viewer ends up to one interval after `ARC_SOAK_MINUTES` (keep the queue
`--timeout` at least ten minutes above it). The counters `godot_static_bytes` and `orphan_nodes` read 0 in a release template
(the command above uses the editor binary). The window opens only on the start map the New Game route accepts (the Crash Site start
map of the command); when the route is refused or the menu is busy the viewer logs `ARC-DEV-2279 soak: ...` or the log's `window`
column stays `Main`, and the run is no soak of the creation window. (The first line of the run log says `ARC-DEV-2279 soak start pid=...`; `footprint <pid>` beside it gives the physical footprint and
the IOAccelerator size the 2274 idle run quoted, which the in-process counters cannot read.) The unit tests of the settings and the
summary are `ViewerSoakTests`; a one-minute trial with `ARC_SOAK_INTERVAL=5 ARC_SOAK_MINUTES=1` shows the window opening within seconds.

### Resource line in the log and the bug report (ARC-DEV-1398)

Every viewer run except a self-test prints one line every 30 s (the soak's interval when `ARC_SOAK_INTERVAL` is set) with the counters above in
a form a person reads, `grep "ARC-DEV-1398 resources"` in the log:

```
ARC-DEV-1398 resources t=90s fps=59.9 texture=40.0MiB video=56.3MiB buffer=0.0MiB objects=3781 resources=22 nodes=378 orphans=0 godotStatic=44.0MiB gcLive=283.0MiB gcHeap=300.1MiB gc=8/3/2 workingSet=1200.0MiB threads=34 openFiles=61 frameMs=17.2/21.5/84.0 gcRate=0.40/0.13/0.07/s over=30s
```

`fps` is Godot's count of the last second, so one slow second can read 23 while the typical frame is 47 fps (ARC-DEV-3128). The tail gives the true frame cost over
the last 30 s: `frameMs=avg/p95/max` is the gap between frames in ms (what the player sees; the idle cap of 60 fps counts as a 16.7 ms frame), and
`gcRate=g0/g1/g2/s` is the .NET collections per second of generation 0, 1 and 2 over the same span (`over=`; `frameMs=?` before two frames are held).
The window is a fixed ring filled once per frame without allocation (`ViewerFrameWindow`); the soak CSV keeps its columns.

`openFiles` is the number of file descriptors the process holds (the listing of `/dev/fd`, which counts its own descriptor: a constant one more; `?` on
Windows, where there is no such folder). The bug report (Ctrl+B) carries the log's last 120 s, so four of these lines, and a fresh reading as its
`Resources` fact. The CSV of the soak has the same numbers as the column `open_files` (the last one). A leak that the 2274 idle run could not see
(a window that is opened and closed, a save and load, a map change) is looked for by the `soak` smoke stage
([toolchain](toolchain.md)): it plays those steps in a loop for a chosen number of minutes and fails when a counter grows past its allowance.

### Soak results

**2026-11-15, 15 minutes (stopped by hand to free the queue for another run).** Viewer from the
checkout's source (Debug, Godot 4.7.2 .NET) on the Crash Site start map, `ARC_SOAK_WINDOW=editor`, 30 s rows, sound on (this run
predates the mute). The editor was open from the first minute to the 15th. After the first two minutes every counter was flat:
render textures 40.0 MiB, video memory 56.3 MiB, objects 3,781, nodes 378, resources 22, orphan nodes 0, Godot static memory 44 MiB,
threads 34 to 36, live .NET heap 283 MiB (the full-collection survivors, 296.7 MB, unchanged to the byte from minute 2 to minute 15), 17 to 19
full collections. The .NET heap including garbage saw-toothed between 298 and 304 MiB with 8 to 9 gen0 collections a minute: an
idle editor allocates short-lived garbage, not retained memory. The working set came down from 848 MiB (minute 2) to 530 MiB
(minute 8) as the OS reclaimed pages, and stayed there. The 1-minute trial earlier showed the same plateau within 12 s of the
window opening (texture 40 MiB, nodes 378). Not a leak in this window for 15 minutes.

**2026-11-16, 30 minutes (the documented command, sound muted).** Same setup, 61 rows over 1,827 s, the editor open from the first
minute to the last. Render textures 40.0 MiB, Godot static memory 44.4 MiB, objects 3,800, resources 23, nodes 387 and orphan nodes 0
did not move at all after the first three minutes; threads 35 to 36. Two things moved, both as one step and not as a climb:
video memory rose from 58.3 to 76.6 MiB (+18.3 MiB) between 587 s and 620 s and stayed there to the end, and the live .NET heap
(survivors of the last full collection) rose from 265.5 to 285.5 MiB in the same window (278.4 MB at 188 s, 299.4 MB from 741 s,
unchanged to the megabyte for the last 18 minutes). The working set fell from 495 to 442 MiB over the run (the OS reclaimed pages; it
ranged 247 to 518 MiB). The frame rate was about 30 instead of 60 because other threads' smoke runs shared the machine. Reading:
**no leak in the creation editor over 30 minutes**: a counter that leaks climbs steadily, and here the last 18 minutes were flat
in every counter. The single step at about 10 minutes was not traced to its cause (one late first-use allocation, not a per-frame
one; it did not repeat in 20 minutes). A run longer than 30 minutes, the New Character window alone and the Crash Site in play are
not covered. The viewer's exit prints three Godot `Texture with GL ID ...: leaked` lines at shutdown, as in the 1-minute trial: not a
runtime counter, and the soak does not look into them.

### Soak allowances (ARC-DEV-2734)

**2026-12-03, 45 minutes, the `soak` smoke stage with the main map's window moves** (`./arcanum smoke pr --stages soak --env
ARC_SOAK_STAGE_MINUTES=45`, Debug viewer from the checkout, Godot 4.7.2 .NET, Mobile renderer on Metal, other workers' runs in the queue):
205 cycles, 1,020 window moves and 410 map loads, 2,700 s, PASS (judged then by the older, looser allowances). The *largest rise* is the most
any later reading stood above an earlier one after the 120 s warm-up (`ViewerSoakReport.LargestRise`, in the summary line as `rise`), so it
bounds what a first-to-last comparison over any shorter span of that run could have seen. The rule (`ViewerSoakLimits.FromRise`): twice the
largest rise, a rise under one unit (1 MiB, or a count of 1) taken as one unit, rounded up to a whole unit.

| Counter | Range after warm-up | Largest rise | Allowance |
| --- | --- | --- | --- |
| live .NET heap (`gcLive`) | 548.0 to 557.1 MiB | 9.1 MiB | 19 MiB |
| Godot static memory | 62.4 to 62.7 MiB | 0.3 MiB | 2 MiB |
| video memory | 129.7 to 135.5 MiB | 5.8 MiB | 12 MiB |
| working set (floors of 120 s, [own run](#working-set-that-jumps-arc-dev-6883)) | 1,163 to 1,519 MiB | 126.3 MiB | 253 MiB |
| objects | 5,387 to 5,388 | 1 | 2 |
| resources | 38 | 0 | 2 |
| nodes | 518 | 0 | 2 |
| orphan nodes | 0 | 0 | 2 |
| threads | 43 to 47 | 4 | 8 |
| open files | 101 to 103 | 2 | 4 |

The render texture counter is not judged: on Metal it wraps below zero after the first map load (a temporary signed reading in a
run of 2026-12-03 showed it still falling with each load, about 350 MiB a cycle, while video memory stayed flat), so the viewer
does not report it there ([#3333](https://github.com/Simarglok/arcanum-steamwoven/issues/3333); older logs show
8796093022208.0 MiB, 2^63 bytes); the video memory, which holds the textures, is judged. Two shorter
runs of the same day (4 minutes; 11 minutes, ended by a fault of the walk that this task fixed: a slow window load let the hero reach the
goal before the move after it had begun) showed the same ranges for these counters. To retune: run the stage for 30 to 60 minutes, take
each counter's `rise` from the `ARC-DEV-2279 soak summary` line (not the working set's: [its floors](#working-set-that-jumps-arc-dev-6883)), put it into `ViewerSoakLimits.Allowances` (the number `FromRise` is given)
and replace this table; `ViewerSoakTests` pins the results.

### Video memory between two levels (ARC-DEV-6403)

On 2026-12-27 the `soak` stage failed with "video grew by 29868032" in a run that drew at 400 to 990 fps in most cycles. Its video memory went
between 140 and 168.5 MiB from the third cycle to the last and did not rise; the first reading after the warm-up stood on the lower level, the last
on the upper. The repeat at about 100 fps stood at 140 MiB.

**The cause of the step is not known.** It was thought to be two more screen buffers of 2560 x 1440, but that is the monitor: the stage's window is
1280 x 800, about 4 MiB a buffer. A trial of 2026-12-31 (4 minutes, display sync switched every second cycle) read 141.5 to 145.7 MiB with sync
on and off alike, at about 100 fps, and never the step. So no size of step is excused.

`ViewerSoakLimits.VideoGrowth` compares **floors** instead of two single readings: the least reading of the first 90 s after the warm-up with that of
the last 90 s, against the same 12 MiB. In the failed run the lower level stayed away for at most about 80 s.

| Series after the warm-up (default 6 minutes, a cycle of 13 s) | Verdict |
| --- | --- |
| two levels of any distance in any order, the lower one seen in the last 90 s | pass |
| a level that rises once for a while and falls again | pass |
| a steady leak of 1.5 MiB or more a cycle, also under two levels of which the lower one returns at least every fifth cycle | fail |
| a step of more than 12 MiB that stays, seen in the whole of the last 90 s | fail |

A step that stays cannot be told from a leak of that size, so it fails; a run that moves to the upper level for its last 90 s would be a false red.
The cycle lines show which it is: run the stage again, longer. What the check does not see: growth that has not added 12 MiB by 90 s before the end,
so in the default 6 minutes a steady leak below about 5 MiB a minute (it was 3; a longer run, `ARC_SOAK_STAGE_MINUTES`, narrows it), and growth up
to the distance of the levels plus the 12 MiB when the first 90 s stand wholly on the upper one, less of it when the lower level comes late in them.
A run of 4 minutes, the shortest, keeps about 120 s after the warm-up, so its two floors lie only about 30 s apart: it sees no leak below about 24
MiB a minute and no step in its last 90 s. Use 6 minutes or more to judge video memory. The other counters but the
working set are judged as before, and `soak-moves` keeps its own floors of 60 s.

### Working set that jumps (ARC-DEV-6883)

On 2026-12-31 the `soak` stage failed with "workingSet grew by 243761152" (queue run 174531), while the live .NET heap, objects, nodes, video and
Godot's static memory were flat. The working set is what the system leaves resident: it moved between 875 and 1,320 MiB, by up to 225 MiB within ten
seconds. Two single readings compare chance: in the 30-minute run below they differ by more than the old allowance of 190 MiB in 9 of 220
stretches of 4 minutes, the length that a 6-minute run judges.

`ViewerSoakLimits.WorkingSetGrowth` compares **floors**: the least reading of the first 120 s after the warm-up with that of the last 120 s (of half
the readings' span when a run is too short for two of them). Run 174531 grows by 37.5 MiB so, the passing run 174597 after it by 31.8 MiB. Floors of
90 s were tried on the same readings: 144.1 MiB in run 174531, since the set stayed high for its last minute and a half.

**The allowance**, measured on 2026-12-31, 30 minutes (`./arcanum smoke pr --stages soak --env ARC_SOAK_STAGE_MINUTES=30`, queue run 174611, Debug
viewer, other workers' runs in the queue, PASS): 271 cycles, 1,350 window moves; the working set went from 1,163 to 1,519 MiB, its first floor was
1,235.5 and its last 1,198.4 MiB, and the largest rise of a later floor above an earlier one was 126.3 MiB. `FromRise` makes 253 MiB of it. The
rises of the other counters stayed within those of the table above.

What it finds: a steady rise from about 127 MiB a minute in the default 6 minutes, whose floors lie two minutes apart (by the old rule nominally from
48, but chance of that size hid or feigned it), from about 10 MiB a minute in 30 minutes, and only from about 253 in 4 minutes; a step of more than
253 MiB that stays for the whole last 120 s. The jumps move that bound: with a leak added to the 220 stretches of run 174611 the stage finds it from
126 MiB a minute in the median, 157 in nine of ten and 197 in all; in the whole 30 minutes from 12. A slower leak of the heap, of Godot's memory or of video memory is found by those counters, whose
allowances are 2 to 19 MiB; a slow leak of other native memory needs the longer run. To retune: take the largest rise of the 120 s floors from the
cycle lines of a run of 30 to 60 minutes.

### Soak of window moves (ARC-DEV-3845)

The `soak` stage reads its counters after two whole map loads, so what a map unload frees is never judged, and it runs without the AI host.
The `soak-moves` stage ([toolchain](toolchain.md)) walks the main map's window moves alone, with the AI host on (69 NPCs in the town window, one
host kept and rebound at each move) and no map unload, and reads the counters between the walks. Sound voices come and go with real time and the AI
changes what is drawn, so single readings jump (up to 146 objects and 33 nodes in the run below); the stage therefore judges each counter's
**floor**, the least reading of 60 s (`ViewerSoakReport.Floors`): the last floor after the warm-up against the first.

**2026-12-03, 45 minutes** (`./arcanum smoke pr --stages soak-moves --env ARC_SOAK_STAGE_MINUTES=45`, Debug viewer from the checkout, Godot 4.7.2
.NET, Mobile renderer on Metal): 495 cycles, 990 window moves, 990 rebinds of one AI host, 40,299 AI goal steps, 5 walks that took another goal,
no map load after the start. First floor to last floor nothing climbed (objects 4,039 to 4,035, nodes 261 to 260, live .NET heap 485.8 to 486.5 MiB).
The *largest rise* below is the most any later floor stood above an earlier one (`rise` in the `ARC-DEV-3845 soak floors` line); most of it is the
return from a lower stretch, not growth. The allowance is `ViewerSoakLimits.FromRise` of it, as above.

| Counter (floors) | Range of the floors after the warm-up | Largest rise | Allowance |
| --- | --- | --- | --- |
| live .NET heap (`gcLive`) | 485.5 to 486.9 MiB | 1.5 MiB | 3 MiB |
| Godot static memory | 52.4 to 54.8 MiB | 2.4 MiB | 5 MiB |
| video memory | 99.8 to 108.3 MiB | 8.5 MiB | 17 MiB |
| working set | 724 to 923 MiB | 198.3 MiB | 397 MiB |
| objects | 3,982 to 4,072 | 90 | 180 |
| resources | 20 | 0 | 2 |
| nodes | 259 to 269 | 10 | 20 |
| orphan nodes | 0 | 0 | 2 |
| threads | 40 to 43 | 3 | 6 |
| open files | 102 to 104 | 2 | 4 |

Limits: one run, one sector, one machine. A run of the default 6 minutes makes about 120 window moves, about 60 of them between its first and last
floors, so it sees one node or one 1024x1024 texture kept per move, but not one bare object per move (that needs a run of about 12 minutes). To retune: run the stage for 30 to 60 minutes, take each counter's
`rise` from the `ARC-DEV-3845 soak floors` line into `ViewerSoakLimits.MoveAllowances` and replace this table; `ViewerSoakTests` pins the results.

## A game that vanished without a crash report (ARC-DEV-2280)

In the 2274 idle run the game (pid 8604, opened with `open -g -n` at 18:14:44, outside every queue
process group) disappeared at 18:25:34 on 2026-11-15. The unified log shows it was **not killed**:

- `runningboardd`: `termination reported by launchd (0, 0, 0)` and `Firing exit handlers ... <RBSProcessExitContext | voluntary>`:
  exit status 0 and no signal; a SIGKILL, a Jetsam kill or a crash reads differently (a signal, a Jetsam reason or an `.ips` report).
- `launchservicesd`: `SETFRONT: pid=8604 ... foreground=1` at 18:25:32.93 (the window was activated; the previous front
  process, 758, is `SystemUIServer`, the "nothing in front" process), then `QUITTING: pid=8604` at 18:25:34.60, 1.7 s later,
  and Music became the front app at once. The first line of the run's start has the same shape (activation from 758).
- No `osascript`, `pkill`, `killall`, quit or kill line in the log between 18:25:30 and the exit, and the game's render loop was
  running normally 0.6 s before it.

Reading: a normal exit with status 0 shortly after the window was activated, most likely a quit by hand (Cmd+Q, the close
button, Dock Quit or the main menu Exit). The log cannot tell those apart, and it also fits a quit the code itself makes with
status 0 (a smoke or self-test end, the HD pack problem box "close game"); those are flag-driven and not expected at an idle
main menu, but they are not ruled out by the log. The activation shows that a window was brought to the front, not who did it.

No tool in the repository can have done it: no script under `tools/` or `./arcanum` (and no C# under `tools/` or `src/`)
kills by name or sends an Apple event, and the queue signals only the process group of a command it started with
`start_new_session`; a game opened with `open` belongs to launchd and shares no group. (Ad-hoc commands typed by a Claude
session or the owner are not covered by any scan.)
[`test_foreign_kill_guard.py`](../../tools/local_dev/test_foreign_kill_guard.py) keeps it so, and `_signal_group` now refuses a
pid that does not lead its own group and the queue's own group. The viewer logs `ARC-DEV-2280 window close request at HH:MM:SS`
when the window gets a close request (not yet seen with a real Cmd+Q, close button or Dock Quit in a built game; the first
time one is pressed tells which arrive; since ARC-DEV-2270 an interactive window asks the quit question after it, and the line ends "the quit question follows" with `ARC-DEV-2270 quit yes` or `quit held key` when the game then exits), and the main menu Exit logs `ARC-UI-011 main menu exit`, so the next incident can be
read from the game's own log. The packaged game logs to `~/Library/Application Support/Arcanum Steamwoven Game/logs/godot.log`
(the profiling package: `.../Arcanum Steamwoven Profiling/logs/`); no smoke viewer writes there (the package build's own native smoke passes `--log-file` into its work folder), and the package keeps 100 logs
instead of Godot's five ([#2285](https://github.com/Simarglok/arcanum-steamwoven/issues/2285)). Only a source-run or export
viewer uses `app_userdata/Arcanum Terrain Viewer/logs/`, shared with the smoke viewers, which keep the last five.

Recipe for any vanished process (replace the pid; `YYYY-MM-DD HH:MM:SS` is a few seconds either side of the exit):

```sh
/usr/bin/log show --start 'YYYY-MM-DD HH:MM:SS' --end 'YYYY-MM-DD HH:MM:SS' --info --debug --predicate 'eventMessage CONTAINS "PID" AND (process == "runningboardd" OR process == "launchservicesd" OR process == "launchd")'
```

## Fourth incident, 2026-11-21 (ARC-DEV-3115)

Black screen, no input, forced power-button reboot (about 14:14; new boot 14:15:01); local time +04:00. Same signature as the
three before; **the game is a victim, not the cause**.

- 13:49:14 the packaged game started (Steamwoven rules, Crash Site area); 9 Ctrl+B reports 13:50-14:09. Its resource counters
  stayed bounded (texture 206-430 MiB, video 261-476 MiB, working set 1.4-1.7 GB, 130 fds, no climb).
- About 14:12:25 a freshly forked `Python` child (resident 49200 bytes, forked and not yet executed) entered an uninterruptible
  kernel wait (`TH_WAIT|TH_UNINT`). Ancestry: `Python <- Python <- bash <- codex <- Codex (Aperitif) <- ChatGPT`, a shell
  command of the Codex app, **not** our launch queue.
- `runningboardd` (assertion call-out thread), `ArcanumQueue-*` (our menu-bar app), `com.docker.backend` and `spindump` sat in
  the same uninterruptible wait on the **same wait event** as that child. The WindowServer main thread (`ws_main_thread`)
  blocked on `runningboardd` (turnstile, 3 hops).
- 14:13:19 watchdogd: "unresponsive work processor(s): WindowServer main thread, 40 seconds since last successful checkin" ->
  `/Library/Logs/DiagnosticReports/.WindowServer-2026-11-21-141319.ips` (bug_type 409, displayState OFF).
- 14:13:20 the game aborted: an Objective-C exception in `-[NSCGLSurface flushRect:]` under `NSOpenGLContext flushBuffer` (its
  window-server connection went away), `Arcanum Steamwoven-2026-11-21-141322.ips`, SIGABRT; the same consequence as 11-12 and 11-15.
- About 14:14:00 WindowServer was relaunched (pid 93747) but the system stayed wedged (airportd: "gRunLoop Health check NOT
  alive"); the unified log stops at 14:14:18; no panic file (the forced reboot came before the userspace-watchdog panic).
- The 14:09 Ctrl+B report ("periodic freeze with a location refresh, music restarts, camera re-centres") is game-side and
  nothing ties it to the hang; it goes to the usual Ctrl+B triage.

### Cross-incident comparison

| Incident | Stuck forked child (rss 49200) and its origin | Fellow waiters | Game | Godot/dotnet | VM |
|---|---|---|---|---|---|
| 11-08 13:32 | zsh <- claude (Claude Code) | runningboardd | **not running** | 154 dotnet | 1.9 GB VM |
| 11-12 20:21 | Python <- zsh <- claude | runningboardd, sysmond, spindump, replayd | yes | 16 dotnet | 1.5 GB VM |
| 11-15 18:00 | python3.14 <- ... <- claude | runningboardd | yes | 0 | none |
| 11-21 14:13 | Python <- bash <- codex (ChatGPT app) | runningboardd, ArcanumQueue, docker backend, spindump | yes | **0 (queue idle)** | 4.8 + 2.5 GB VMs |
| 11-25 21:34 (27.2.1) | Python child of an agent shell, exec target `magick` (pid seen twice: dying task rss 49200, new task `magick`) | runningboardd, spindump, docker backend, Claude tokio, configd, watchdogd, sysmond, `ps` from Orca and Docker | yes (OpenGL; 2 min 47 s old) | 0 Godot windows besides the game | not read |
| 11-28 17:57 | python3.14 child of a launcher test (our own root check, queue) | runningboardd (`coalition_policy_set`), ArcanumQueue, spindump | yes, **Metal** (it had quit to restart when the report was taken) | 0 Godot; dotnet check of the root set | not read |

The first eight kernel frames of the stuck child are **identical in all four reports (and in the sixth of 11-28, below)** (frame offsets 599200, 593904, 6429656,
6429112, 6428256, 6506048, 746152, 160372), and `runningboardd`'s are identical too (..., 746152, 339328). Process counts
616-874; 10-39 Claude Code CLI processes each time.

### Hypotheses, ranked

1. **macOS 27.2 kernel or RunningBoard deadlock around process creation (most likely).** A fork from an agent shell (Claude Code
   or Codex) gets stuck before exec; the `runningboardd` assertion call-out waits on the same kernel event; WindowServer waits
   on `runningboardd`; the watchdog kills WindowServer and the relaunched one wedges too. Evidence: 4 of 4 identical kernel
   stacks, different spawning programs, one incident read as having no game (11-08; superseded by the 2026-11-25 owner finding below: the game was probably open), no GPU fault. The trigger probably scales with the
   process-spawn rate (many agent threads running shells).
2. **Memory pressure as an aggravator (possible, not proven).** 11-21 had two Virtualization VMs (7.3 GB resident), the Claude
   renderer 2 GB and the game 2.1 GB: summed resident sizes 33 GB on a 24 GB machine (overcounts shared pages). No Jetsam
   report near 14:13, so not a memory-exhaustion kill. 11-15 had 21 GB summed and no VM, so pressure is not required.
3. **Parallel Godot smoke runs (ruled out as necessary).** On 11-21 the queue was idle (no Godot or dotnet process in the
   stackshot), so the "owner is playing" mode of #2273 would not have helped.
4. **GPU, Metal or OpenGL driver hang (open; being tested by the Metal build, #3145).** WindowServer's main thread waits on `runningboardd`, not on IOGPU; no
   GPU-restart report; the game's OpenGL abort comes after the watchdog fired.
5. **Our game leaking resources (ruled out for 11-21).** Counters bounded over 20 minutes; 11-08 was first read as happening without the game (see the 2026-11-25 section).

### Owner note, 2026-11-24

No hang has happened while the agents (Claude Code, Codex) were off. macOS 27.2.1 has not yet been tested with agents on, so a
fix there is neither confirmed nor ruled out.

### Fifth incident and the renderer change, 2026-11-25 (ARC-DEV-3145, #3145)

The fifth hang (macOS 27.2.1, 26B131) repeated the signature: a forked agent child stuck in `exec` of `magick`, the
WindowServer watchdog, the game aborting afterwards in `-[NSCGLSurface flushRect:]`. Owner finding: every one of the five hangs had
the game open (owner statement, 2026-11-25, a new observation beside the 11-24 note that no hang happened while the agents were off), and with the game closed the Mac stays stable for days under the same agent load, so the game is treated as a
necessary co-factor (hypothesis 4 above is no longer "unlikely"; the 11-08 "no game" reading came only from the absence of the
packaged game process). The game's per-frame coupling to WindowServer is the OpenGL path (the Compatibility renderer on macOS is Apple's
deprecated OpenGL-over-Metal layer, flushing an `NSOpenGLContext`): a hypothesis under test, not a measured cause. The game's own
`NSCGLSurface` abort comes after the watchdog fired, so it is a consequence, not the trigger.

First experiment (owner decision): the macOS game on **Metal** (Godot Mobile renderer, Metal driver; Windows unchanged). The setting
is `renderer/rendering_method.macos="mobile"` and `rendering_device/driver.macos="metal"` in the viewer's `project.godot`;
the run log's second line must read `Metal 4.0 - Forward Mobile`, not `OpenGL` (Godot may fall back to OpenGL if the Metal device fails to start, which would void the A/B; `./arcanum package mac` checks it since ARC-DEV-3345: the `smoke-menu` step prints `renderer <line>` and fails the package unless the line is `Metal ... - Forward Mobile`. The line is in the package's `artifacts/packages/logs/macos/smoke-menu.log` and, for the packaged game, in `logs/godot.log` of its user folder, second line). Look check on four scenes (menu, cave night and
day relight, map with HUD) on the owner's M4 Pro (one machine): at most 1 level of 255 a channel apart from OpenGL, apart from the digits of the
load time in the diagnostic text. One smoke check, ARC-UI-070 (menu text blend against the original's integer blend), measures 3
levels on Metal where OpenGL stayed within 2 (cause not analysed); its tolerance is 3 on macOS and 2 elsewhere.

**A/B protocol and result record (owner side).** Play with agents on as before, on the Metal build, for several days; record here
the dates, whether a hang happened and the package commit. A hang with the game on Metal rules the renderer out as the co-factor
(then the synthetic fork-load A/B of #3145 and the Feedback Assistant report with the five stackshots remain); no hang over a span
in which the OpenGL build hung several times confirms it. Result: **the sixth hang (2026-11-28) happened on the Metal build**, so the
renderer is ruled out as the co-factor (see the sixth incident below); the game was open at the onset of every hang (on 11-28 it had exited before the watchdog), so what the game contributes besides
the renderer is open.

**Evidence-loss note.** macOS purges `/Library/Logs/DiagnosticReports/.WindowServer-*.ips` (all four earlier reports were gone by
11-24, probably at an update). After the reboot copy them at once: double-click `tools/local_dev/Copy hang reports.command` (ARC-DEV-3495; it runs
`tools/local_dev/copy_hang_reports.py`, see [the script](#copy-script-for-the-evidence-arc-dev-3495)), then read the copies with
`python3 -B tools/local_dev/windowserver_report.py`.

**Fifth incident in numbers (ARC-DEV-3316, `.WindowServer-2026-11-25-213438.ips` and `panic-full-*.panic`).** macOS 27.2.1 (26B131)
did **not** fix the hang. The stuck child was a Python process of an agent shell whose exec target was `magick`. The chain was
WindowServer main thread -> `runningboardd` `client-workloop` -> `RBAssertionManagerCallOut`; five threads shared the last wait event.
The game was the victim, 2 min 47 s old. Memory pressure was false and all cores were idle; no Godot window besides the game.
In this report `turnstileInfo` and `waitInfo` are per-process lists (`"thread N: blocked on E, hops: 3"`, `"... owned by thread M"`),
and 782 `TH_UNINT` threads were `kernel_task` idle workers that hid the victims; `windowserver_report.py` reads both since #3316,
lists the threads on the chain's last wait event first, summarises `kernel_task`, and reads `panic-full-*.panic` (panic string,
memory state, runnable threads, `TH_UNINT` groups, pids seen twice). The reports were copied at once this time.

### Godot instances at hang time (ARC-DEV-3499, #3499)

Hypothesis tested: the hang needs **several Godot processes at once** (the owner's game plus a smoke or queue run), not only
the game beside agent shells. The count is the Godot processes in the stackshot's process list (the packaged game's binary is
named `Arcanum Steamwoven`; a smoke or viewer run is named `Godot`), checked against the game logs, the unified log slice and
the queue state. The queue itself never runs two Godot runs at once ([launch queue](toolchain.md#launch-queue-arc-dev-033)), so
the largest count is two, assuming only one game (opened with `open`, outside the queue) and no other launch by hand: the game plus one queue run.

| Hang | Godot at hang time | Kinds | Queue state | First stuck process | Evidence |
|---|---|---|---|---|---|
| 11-08 13:32 | not recorded (0 seen; the game was probably open, see above) | not known | 154 `dotnet` (no queue state kept) | `zsh` <- claude | evidence lost (report purged; this page's first reading only) |
| 11-12 20:21 | 1 | the owner's packaged game | 16 `dotnet` (a build or test run), no second Godot listed | `Python` <- zsh <- claude | doc text of the first reading; report lost |
| 11-15 18:00 | 1 | the owner's packaged game | no `dotnet`; smoke viewers had run earlier (short-lived, one at a time), none alive in the stackshot | `python3.14` <- claude | doc text; report lost |
| 11-21 14:13 | 1 | the owner's packaged game | idle (no Godot or `dotnet` in the stackshot) | `Python` <- bash <- codex (ChatGPT app), outside the queue | stackshot read in #3115 (cross-incident table); report purged later |
| 11-25 21:34 | 1 | the owner's packaged game (OpenGL; 2 min 47 s old) | one `dotnet` check running (16 `dotnet` processes), the queue's menu-bar app only; no Godot run | `Python` <- `Python` <- zsh <- claude | `.WindowServer` stackshot process list (918 processes, one `Arcanum Steamwoven`, no `Godot`), game crash report |
| 11-28 17:57 | 1 at the first stuck fork (17:55:26), 0 at the stackshot | the owner's packaged game (Metal; its restart for the separate rendering thread never started a new instance) | `dotnet` check of the root set (`run_tests.py`, 4 jobs) running; no Godot run since the 17:48 viewer run ended | `python3.14` child of a launcher test (not Godot) | stackshot (806 processes, no Godot), game logs (17:48 run ended at the main menu exit, 17:55 run is the game), unified log slice (one `Arcanum Steamwoven` pid) |

Findings:

- The counts above are **observed at the stackshot** (11-12, 11-15, 11-21, 11-25) or, for 11-28 only, rebuilt for the first stuck
  fork from the game logs and the unified log. In those five incidents the Godot process seen was **exactly one, the owner's
  game, never a second one**. For 11-12 and 11-15 a short smoke viewer that had exited before the stackshot cannot be excluded
  at the fork onset (the context section records smoke viewers opening on 11-15), so the table limits itself to the sampled
  moment there; the same holds for 11-21 (queue idle at the stackshot, about 54 s after the onset). Continuous evidence of a
  single Godot at the onset exists for 11-28 alone (no queue Godot run since 17:48).
- The only other process kinds around were `dotnet` checks (11-12, 11-25, 11-28) or nothing (11-15, 11-21); the stuck child came
  from an agent shell or, on 11-28, from our own launcher tests, never from Godot.
- 11-08 (the first reading had no game; the owner later said the game was open) cannot be counted: the report is gone and no
  queue log from that time is kept.

Verdict: **refuted as a necessary condition** (11-28 is a continuous counterexample: one Godot, the game alone, with no queue Godot
run; the four sampled rows agree). **Not decidable** whether several Godot instances raise the odds: six incidents, no hang counted with two Godots and no
control sample of "two Godots, no hang" is recorded (that would need the queue's `window` run history, whose history the queue cuts at
5000 lines, about a day). The 11-28 hang was on the Metal build, so it also answers the renderer A/B of #3145 (recorded in the sixth incident below). The mitigation order of #3496 therefore does not need to wait for a Godot-count rule: the common factors stay
a forked agent or test child plus the game open.

### Sixth incident, 2026-11-28, the first on Metal (ARC-DEV-3495, #3495)

macOS 27.2.1, 26B131; local time +04:00; panic written. Read-only analysis of the `.WindowServer` stackshot, the panic file, the
unified log, the game log and the queue log. Stackshot times come from thread and process ages, so they are good to about 0.5 s.

| Time | Event |
|---|---|
| 17:52:47 | an agent's root check starts in the launch queue (`dotnet`, then `tools/local_dev/run_tests.py`, 4 jobs) |
| 17:55:03 | the packaged game (main c0ed1dee14, **Metal**) is opened |
| 17:55:15 | Play on the launcher screen; the separate rendering thread setting (ARC-RENDER-3420) is on |
| ~17:55:26.0 | a forked `python3.14` child of a launcher test enters `TH_UNINT` before exec (rss 49200); most likely `test_run_queue`, the first result missing from the queue log, which never grows after 17:55:06 |
| ~17:55:26.6 | `runningboardd` (`RBAssertionManagerCallOut`) blocks in `coalition_policy_set` on the same kernel wait event; `ArcanumQueue`, `spindump` and others follow |
| 17:55:26.9 | the game quits to restart with the separate rendering thread; the launch request returns nothing, the old process exits at 17:55:47, no new instance ever starts |
| ~17:56:36 | the WindowServer main thread, registering a new app, blocks in a synchronous XPC call to `runningboardd` |
| 17:57:09 | watchdog report; 17:58:32 panic "no successful checkins from WindowServer (2 induced crashes) in 120 seconds"; reboot |

- The first eight kernel frames of the stuck child are the same as in the earlier incidents (599200, 593904, 6429656, 6429112,
  6428256, 6506048, 746152, 160372): the same macOS deadlock a sixth time.
- **Metal A/B result:** the first hang with the game on Metal. By the protocol of #3145 the OpenGL renderer is **ruled out as the
  co-factor** (the Metal build hangs the same way).
- New detail: the stuck `runningboardd` call is `coalition_policy_set` (userspace symbols resolved on the same OS build).
- The rendering thread restart is not shown to be a cause: `runningboardd` was already stuck when the game began to quit (small
  margin). It explains why the hang looked like a hang at game start.
- The stuck child came from **our own launcher tests** this time; earlier children came from other agent shell commands,
  including ones outside the queue.
- `windowserver_report.py` stops at the WindowServer main thread here (it waits on XPC, with no turnstile), and the report is cut
  off at the stuck child, which is its last record (related: [#3316](https://github.com/Simarglok/arcanum-steamwoven/issues/3316)).
- No newer macOS update was offered by `softwareupdate --list` on 2026-11-28.

### Copy script for the evidence (ARC-DEV-3495)

`tools/local_dev/Copy hang reports.command` (double-click in Finder; the first time use right-click, Open) runs
`tools/local_dev/copy_hang_reports.py`. It copies the `.WindowServer-*.ips`, `panic-full-*.panic` and `ResetCounter-*` reports of
`/Library/Logs/DiagnosticReports`, the game logs (the packaged game's and the viewer's `logs` folders) and a unified log slice
(`--hours N`, default 3) into a **new** `~/Desktop/hang-reports-YYYY-MM-DD-HHMMSS` folder (a taken name gets `-2`, `-3`), with a
`COPY-REPORT.txt` that counts the copies and names every source that was missing. It only reads the sources, never overwrites or
deletes, and a clash inside the folder gets a numeric suffix. Run it before the next smoke run (the viewer log folder keeps five
logs). Its test (`test_copy_hang_reports.py`) uses synthetic files only.

### Verdict per candidate conflict (ARC-DEV-3145, #3145)

The four candidates of #3145 for "the game raises the odds of the fork hang", with the evidence read so far (six incidents). A verdict
says what the evidence excludes: **necessary** (the hang cannot happen without it) is a different claim from **raises the odds**, which six incidents cannot settle.

| # | Candidate | Verdict | Evidence |
|---|---|---|---|
| 1 | OpenGL compatibility renderer vs WindowServer | **Ruled out as necessary**; an effect on the odds is not shown | The sixth hang (11-28) happened on the Metal build ([sixth incident](#sixth-incident-2026-11-28-the-first-on-metal-arc-dev-3495-3495)); the renderer was changed by #3334, the package checks the renderer line since #3345. One Metal hang does not say whether OpenGL hung more often. |
| 2 | Memory pressure slowing the fork path | **Not required; an aggravator stays possible** | 11-15 had no VM and 21 GB summed resident ([hypotheses](#hypotheses-ranked), item 2), no Jetsam report near 11-21 14:13. For 11-25 the issue comment of #3145 records `memoryPressure: false` in the panic, about 8 GB free pages and no Jetsam report near 21:34 (the panic file itself is not in git). The game's counters stay bounded ([soak](#soak-results)). |
| 3 | RunningBoard state churn from the game | **No game-side cause found** | On 11-21 the game's lines were 873 of 134,839 in `runningboardd` for 13:50-14:13 (counted from the owner's unified log, not stored in git; launchservicesd 4,817, MenuBarAgent 2,479, Safari 1,564), 41 visibility switches in 23 minutes. The stuck `runningboardd` call-out on 11-28 is `coalition_policy_set` on the same kernel wait event as the stuck child ([sixth incident](#sixth-incident-2026-11-28-the-first-on-metal-arc-dev-3495-3495)); a shared wait event alone does not say which process the call was made for, so this row states only the observed share: 0.65 % of the log lines in the sampled interval (lines count neither work nor time). |
| 4 | The game's own process starts | **Not the first stuck process in any evidenced hang** | Known starts by reading the code: `/bin/ls -lO` once per HD folder (cached) and `ffmpeg`/`ffprobe` for movies; no periodic start was found (a code reading, not a process trace). The first stuck process was an agent or launcher-test child each time; on 11-28 no new Godot instance started ([Godot instances](#godot-instances-at-hang-time-arc-dev-3499-3499)). That does not exclude a game start raising the odds. |

What stays: the owner's observation that every hang had the game open and that the Mac is stable for days with the game closed. The game is
therefore a co-factor in the sense of "present", but no game-side share (renderer, memory, RunningBoard load, own forks) that we could
remove has been found; whether the game raises the odds is open. The one test that could still separate the game from the agent load is the synthetic fork-load A/B (alone, game idle, game
in play): not run, because it may hang the Mac and needs the owner's go ([#5326](https://github.com/Simarglok/arcanum-steamwoven/issues/5326)). The mitigation (holding process-heavy
agent checks while the game is open) is [#3496](https://github.com/Simarglok/arcanum-steamwoven/issues/3496). The evidence-loss item is done: see the copy script above.

### Next steps (owner side unless noted)

- At the next hang do **not** press the power button at once; wait about 3 minutes. The userspace watchdog then panics and
  writes `panic-full-*.panic` with the kernel stack (as on 11-12), which Apple needs.
- Right after the reboot: the copy script above, then `sudo sysdiagnose -u -b -f ~/Desktop`, then a Feedback Assistant report (macOS, "system hang / WindowServer
  watchdog") with the `.WindowServer-*.ips` files, the panic file and the sysdiagnose.
- Install any macOS 27.2.x update (`softwareupdate --list` shows them, no sudo), then play with agents on and note the result here.
- Optional: symbolicate the kernel frames with the Kernel Debug Kit for build 26B123 (free Apple developer download) to name the
  kernel function.
- Mitigation to decide (owner): hold shell-heavy agent work (Claude Code and Codex threads) while the owner plays, not only the
  queue's own runs; the queue's playing mode covers only our queue (#3115 AC3, open).

## A crash in Array::size (ARC-DEV-6801)

One smoke process ended by SIGBUS on 2026-12-31 at 01:47, 5 s after its start, while `tarant sewers-02` loaded. The report fits a
known fault of Godot 4.7.2 .NET that a call of ours ran into; no other kept Godot report on this Mac (2026-12-24 to 2026-12-31) holds
its two frames.

- **The two engine frames**, read from the arm64 code of the installed editor (the run used the editor, not the release template;
  same image UUID as in the report) against the public 4.7.2 source: 0x4afb054 is the first instruction of `Array::size()`, called
  from 0x133c820 in `godotsharp_array_size`, the last entry (237th) of the table of calls the C# side is given.
- **The fault.** C# `Array.Count` passes that function the address of a field of the managed wrapper and does not pin it. During the
  call the garbage collector may move the wrapper. The report fits it: the address read is the argument itself, in a region of
  memory with no access rights, right after a region that has them, as the collector leaves memory it gave back. The move
  itself is inferred: the report shows no collection.
- **Our call:** `AreaFollowerPortraits.RedrawTextures`, a `foreach` over `FindChildren`, from the panel's `_Ready` (`Place`,
  `PlaceMenu`) when the viewer adds the panel. The report has no managed names. One ordinary run of the same process with
  .NET's method map gave them: the methods lie in the order of their first call, and after one common shift ten of the 13
  managed frames between the two engine calls fall inside that chain, from the panel's `InvokeGodotClassMethod` to the native call. The other three lie
  in other areas of memory and are not named.
- **Upstream:** [godot#124016](https://github.com/godotengine/godot/issues/124016), open, the same function;
  [godot#125385](https://github.com/godotengine/godot/issues/125385), closed for its form, explains the mechanism. Godot 4.8 no longer calls
  the engine for the count ([godot#121334](https://github.com/godotengine/godot/pull/121334)). The release of `Array`, `Dictionary`, `StringName`, `NodePath` and `Variant`
  passes such a pointer too, writes through it and is not repaired in 4.8. That fits the crashes on the finalizer thread
  ([#2680](https://github.com/Simarglok/arcanum-steamwoven/issues/2680)), which is a hypothesis: none of those was read this way.
- **What we avoid.** `Count` is what fails, and with it every `foreach`, LINQ call, index, `Contains` and `IndexOf` of an `Array`. `Dictionary` and
  the array's `Add`, `Clear`, `Max` pass the engine a copy on the stack and are safe
  from the move; the typed `Array<T>.Max` never releases the entry it is given, so ask the untyped array. The client and the smoke and test code walk nodes with `ChildNodes`
  (`ChildList`, `Descendants`), which makes no engine array. The connected pads, which the world asks for in every frame, are kept in `ConnectedPads`: read once
  at the start, then changed by the engine's connection signal. The HD font reader (`AreaHdFontRaster.Shape`) takes the one glyph out of
  `ShapedTextGetGlyphs` with `Max`, after `ShapedTextGetGlyphCount` said there is one ([#6845](https://github.com/Simarglok/arcanum-steamwoven/issues/6845)).
- **What is left.** One count of the pads at the start, and in the self-test the engine's own lists the client's are held against and the number of a signal's
  connections. `GodotArrayReadTests` names each and fails on a new `GetChildren`, `FindChildren` or another method of its list in `src/Arcanum.Godot` and `tools/terrain-viewer`.
- **Reading such a report again.** Set `DOTNET_PerfMapEnabled=3` and `DOTNET_PerfMapJitDumpPath=FOLDER` in the shell before the smoke command
  (`--env` takes upper-case names only); `perf-PID.map` then lists each method's address and size. Compare distances between
  frames, not addresses. It works for methods called for the first time shortly before the crash.

## How to read the next incident

System reports (`.WindowServer-*.ips` is hidden, so `-A`; also `panic-full-*`
and `ResetCounter-*`), then the game's own crash report, then the unified log.
Use `/usr/bin/log`, because zsh has a builtin named `log`.

```sh
ls -At /Library/Logs/DiagnosticReports | head
```

```sh
ls -At ~/Library/Logs/DiagnosticReports | head
```

```sh
/usr/bin/log show --start 'YYYY-MM-DD HH:MM:SS' --end 'YYYY-MM-DD HH:MM:SS' --style compact --predicate 'process == "WindowServer"'
```

- Read the wait chain with the tool instead of by hand (it only reads the file and writes nothing; it repairs the cut-off JSON,
  prints the WindowServer main-thread chain, every `TH_UNINT` thread with its ancestry, resident size, wait event and first kernel
  frames, and marks the threads that share the wait event of the chain's last thread; `--frames N` sets how many kernel frames):

  ```sh
  python3 -B tools/local_dev/windowserver_report.py /Library/Logs/DiagnosticReports/.WindowServer-DATE.ips
  ```

  It also reads `panic-full-*.panic` and per-process `turnstileInfo`/`waitInfo` lists (27.2.1); `kernel_task` idle workers are summarised, not listed.
  Its unit test uses synthetic fixtures only (`test_windowserver_report.py`); no real report is stored in git. The field names it
  reads were taken by hand from the four reports; a missing field prints `?`. Check the tool's output against the raw report the
  first time a new macOS version writes one.
- By hand, in the `.WindowServer` stackshot, `stackshot.processByPid` holds each
  process with `threadById`, `turnstileInfo` (who blocks on whom) and
  `waitEvent`. Follow `blocked on` from the WindowServer main thread until the
  thread has no turnstile, then list every thread with the same `waitEvent`.
- A kernel log line `process_is_plugin_host: running binary "bash"` is written
  for every shell start; counting them per minute gives the start rate.
- Count the Godot and `dotnet` processes alive and the packaged game's age at
  the time.

## What we can do

- Keep the number of simultaneous viewers and the process start rate low while
  the owner plays (#2273).
- The owner can send the four `.WindowServer` stackshots and `sysdiagnose` to Apple through
  Feedback Assistant (macOS 27.2, RunningBoard / process creation hang); this
  is an owner action.
