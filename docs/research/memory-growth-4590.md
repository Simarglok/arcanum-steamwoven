# Memory growth over a long play session on macOS (ARC-DEV-4590)

Scope: why the packaged game's memory grew during the owner's 77-minute session of 2026-12-13 (#4590), measured on
one Mac over two travel and return-to-menu cycles. This is an investigation: the one confirmed defect is filed as
[#4696](https://github.com/Simarglok/arcanum-steamwoven/issues/4696) and is not fixed here. NOT covered: Windows,
other maps than Shrouded Hills and Dernholm, combat, a session longer than 13 minutes, the engine's source.

## Result

| Owner of the growth | What it is | Rate or size | Verdict |
| --- | --- | --- | --- |
| Native malloc, the separate rendering thread | Metal command buffers, their encoders and `CAMetalDrawable`s left in memory every frame | 0.25-0.30 MiB a second at the 60 fps menu cap, linear, also idle at the main menu | **Confirmed defect** (technical bug), [#4696](https://github.com/Simarglok/arcanum-steamwoven/issues/4696) |
| Native malloc, steps | Steps at the second load and the second travel on top of the line | About 25 of the 122 MiB retained between the two menus | Not attributed; two cycles cannot tell a cache from growth |
| .NET committed memory | The server collector keeps freed heap memory committed | 455 MiB at the start, 1 149 and 1 257 MiB at the two returns to the menu in run 2 (1 165 and 1 055 in run 1) | Observed growth only; no plateau shown in two cycles |
| .NET live objects | Caches of the first game kept at the main menu (#4597) | About +390 MiB at the menu after the first game, +14 MiB from the first to the second return | Small in these cycles |
| Graphics memory (IOAccelerator, owned graphics) | Textures and buffers | +5 MiB between the two returns to the menu | No growth |

The owner's working set rose 813 MiB in 3383 s (t=1219 to 4602 s), 0.24 MiB a second, close to the rate of the
rendering-thread leak; the owner's launcher settings have the separate rendering thread on. Over 77 minutes the leak
is about 1.1-1.4 GiB at 60 fps and grows with the frame rate. It does not account for the owner's whole report: their
.NET live bytes rose 460 MiB in the same span (668 to 1129 MiB), which these two cycles do not reproduce or explain. The 8.56 GB the owner read is Activity Monitor's
memory column, which counts compressed and graphics memory the working set does not; it is not the same measure.

The original game has no counterpart: this is the engine's rendering thread on Metal, a technical bug fixed in both
rule modes without a switch ([rule modes](../world/rule-modes.md#what-is-a-mode-difference)).

## Inputs

- Package: `origin/main` 78ddfce37 (2026-12-16) plus a local measurement scaffold (never pushed; commits e747b4baa and
  7a4f8746f), built by `tools/local_dev/package.py mac --ref <sha> --no-fetch --no-smoke --output <scratch>` through
  `./arcanum run --kind export`. The base already holds #4617 (route plan overlay once per plan), #4625 (step
  evidence) and #4660 (AI host lookups); the numbers of the [correlation study](perf-correlation-4597.md) predate all
  three.
- Machine: M4 Pro, 24 GB, Metal, a 1280 x 800 window; the .NET server collector with 4 heaps
  ([the game's collector](../workflow/mac-performance-monitoring.md#the-games-garbage-collector-arc-render-3414)).
- Own user folder (an APFS clone of the #4597 measurement folder, `config/custom_user_dir_name.steamwoven_package`
  changed in the scaffold commit), save `slot0032` at Shrouded Hills (90228,84155).
- Every run through `./arcanum run --kind solo`, the game started as
  `"<pkg>/Arcanum Steamwoven.app/Contents/MacOS/Arcanum Steamwoven" --render-thread separate -- --skip-startup-movies --render-thread-restart`
  (the owner's setting); the control run changed only `--render-thread separate` to `--render-thread safe`.
- The texture counter is invalid on Metal (#3333) and is never read as memory here.

### The scaffold

The #4597 scaffold ([what it records](perf-correlation-4597.md#the-measurement-scaffold-local-only)) with three
additions: every 5 s sample and every checkpoint also reads `malloc_zone_statistics` for all zones (bytes in use,
bytes allocated, blocks); a scenario mode `ARC_CORR_4590=<cycles>`; and `ARC_CORR_FOCUS=1`, which keeps the viewer's
own focus flag set (the window was in the background in the first run, so the world map key did nothing there).

The scenario: at the main menu a checkpoint; then per cycle: load `slot0032`, 20 s, checkpoint; world map, teleport to
Dernholm, 30 s, checkpoint; world map, teleport to Shrouded Hills, 30 s, checkpoint; quit to the main menu, 10 s,
checkpoint. A checkpoint waits 10 s, forces two compacting full collections, waits 5 s and reads. At the main menu
checkpoints (and the last return to Shrouded Hills) the run pauses 90 s while an outside script takes
`vmmap --summary`, `footprint` and `dotnet-gcdump collect` of the process.

## Checkpoints of the travel run

Run 2 (2026-12-16, scaffold 7a4f8746f, focus kept, both travels arrived). MiB after the forced collections;
"malloc" is the bytes in use of all malloc zones.

| Checkpoint | Time (s) | Footprint | Resident | .NET live | .NET committed | Malloc | Malloc blocks | Godot objects |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| main menu at the start | 57 | 987 | 881 | 151 | 455 | 102 | 335 803 | 2 020 |
| cycle 1 loaded | 189 | 1 458 | 1 266 | 452 | 662 | 183 | 705 955 | 6 111 |
| cycle 1 at Dernholm | 237 | 1 889 | 1 681 | 522 | 1 069 | 199 | 790 882 | 6 404 |
| cycle 1 back | 286 | 2 033 | 1 831 | 508 | 1 193 | 213 | 834 029 | 6 055 |
| cycle 1 main menu | 312 | 2 001 | 1 816 | 542 | 1 149 | 210 | 816 966 | 5 347 |
| cycle 2 loaded | 437 | 2 151 | 1 951 | 578 | 1 218 | 279 | 1 122 325 | 5 591 |
| cycle 2 at Dernholm | 486 | 2 191 | 1 999 | 603 | 1 252 | 292 | 1 180 620 | 5 646 |
| cycle 2 back | 534 | 2 227 | 2 041 | 590 | 1 280 | 303 | 1 209 974 | 5 294 |
| cycle 2 main menu | 650 | 2 242 | 2 051 | 556 | 1 257 | 333 | 1 308 018 | 5 347 |

Retained between the two returns to the main menu (338 s apart): footprint +241 MiB. `footprint` places it in the
malloc regions (Malloc Small +121 MB, Malloc Large +5 MB) and in the untagged regions (+109 MB, 1 317 to 1 426 MB,
where the .NET heap lives: its committed bytes rose 108 MiB); graphics regions +5 MB. Of the malloc growth (+122 MiB in
use), the 5 s samples show a line of about 0.28 MiB a second through the menu, the load, both travels and the menu
again, about 95 MiB in 338 s; the rest are steps at the second load (around 405 s) and the second travel (around
445 s). The .NET live bytes rose 14 MiB; the Godot object, resource and node counts at the two menus are equal
(5 347, 48, 530).

Run 1 (the same cycles with the window in the background, so no travel happened) gave the same picture: malloc 98 to
128 MiB in the first 100 s at the main menu before any game was loaded, then the same slope to 333 MiB at the end;
.NET committed 1 165 then 1 055 MiB at the two menus (it goes down as well as up).

The heap snapshots of `dotnet-gcdump` 9.0.661903 sum to 58.9 of 554.7 MiB (c2-menu) and name the large objects only as
`UNKNOWN`, as in #4597, so they do not size managed types; the managed side is judged from the checkpoints.

## The growing owner: Metal objects of the separate rendering thread

Control runs of the same package without the scaffold (`ARC_CORR_LOG` unset), idle at the main menu, read with
`heap -s` ("All zones" bytes and blocks, then one row per class of the live malloc blocks). The matched pair
(pair-separate and safe1) ran the same script: `heap -s` at about +40 s and +220 s after the menu appeared, nothing
else attached, only `--render-thread separate` or `safe` changed. menu1 also had `MallocStackLogging=lite`, eight
`heap -s` readings 20 s apart and a `malloc_history` dump, so it gives the stacks but is not part of the comparison.

| Run | Thread model | Instrumentation | First reading | Last reading | Growth |
| --- | --- | --- | --- | --- | --- |
| pair-separate | separate | two `heap -s` | 129.00 MiB, 361 881 blocks | 176.31 MiB, 536 950 blocks (183 s later) | 0.26 MiB and 957 blocks a second |
| safe1 | safe | two `heap -s` | 109.29 MiB, 285 075 blocks | 109.29 MiB, 285 206 blocks (182 s later) | none |
| menu1 | separate | stack logging, nine `heap -s`, `malloc_history` | 134.03 MiB, 362 093 blocks | 217.57 MiB, 636 854 blocks (332 s later) | 0.25 MiB and 830 blocks a second |

In pair-separate the new blocks are the same classes as in menu1 below (`AGXG16XFamilyCommandBuffer` +21 812,
18.6 MiB; its `_impl` 13.3 MiB; `AGXG16XFamilyRenderContext` and `AGXG16XFamilyBlitContext` +21 812 each;
`CAMetalDrawable` +10 906), at 60 frames a second about two command buffers and one drawable a frame.

In menu1 the new blocks are, per class (count added in 332 s, about 59 frames a second): `AGXG16XFamilyCommandBuffer`
(+34 360, 33.6 MiB), its `_impl` (+34 360, 21.0 MiB), `AGXG16XFamilyBlitContext` and `AGXG16XFamilyRenderContext`
(+34 360 each), a resource-usage table of the same encoders (+34 360), `CAMetalDrawable` (+17 180), `NSMutableArray`
(+34 361), `IOSurfaceSharedEvent` and `NSNumber` (+17 180 each), `@autoreleasepool content` (+2.7 MiB): about two
command buffers and one drawable a frame. `malloc_history` puts the command buffers under
`-[AGXG16XFamilyCommandQueue commandBuffer]` on a thread the engine started (not the main thread, not a .NET thread);
the engine binary has no symbols, so the engine function is not named.

What is shown: with the same package and the same instrumentation, the separate rendering thread leaves these Metal
objects in memory every frame and the safe thread model does not. Why is a hypothesis, not checked in the engine's
source: the driver hands these objects out autoreleased, and a rendering thread loop without an autorelease pool
drain would keep them all, while the main thread's run loop drains its pool every turn. The engine (Godot 4.7.2 .NET) is pinned and not patched by the project, so
the fix choices (ignore the setting on Metal, or an engine-side fix, or a recheck on Godot 4.8, #3864) are in #4696.

**Fix (ARC-DEV-4696, owner decision 2026-12-16).** On macOS with the Metal driver the separate rendering thread setting is
not applied ([viewer doc](../rendering/terrain-viewer.md)). Check: a release package of the fix (commit 598c5928c plus a
local commit changing only the user folder name), the stored setting on, idle at the main menu, started with no engine
argument: the log reports `ARC-DEV-4696 separate rendering thread not applied`, the process kept its command line (no
restart), and `heap -s` "All zones" read 98.61 MiB about 60 s after the start and 98.63 MiB 180 s later (+26 KB), with
2 `CAMetalDrawable` in both readings.

## Limits and what was not reproduced

- One machine, one save, two cycles of 13 minutes in all; the owner's 77 minutes were not replayed. #4597's three
  cycles showed the .NET live bytes flat after the second cycle but did not record the committed bytes, so whether the
  committed memory and the malloc steps level off is not shown.
- Both "travels" are teleports on the main map (Dernholm and Shrouded Hills are areas of it), so they move the map
  window and do not load another map file.
- The scaffold keeps the viewer's focus flag set; the window itself stayed in the background (the machine was in use),
  so frames took the background path of the operating system's compositor. The leak was measured in both runs with
  the same rate, and the owner's foreground rate matches it.
- `dotnet-gcdump` reports do not size types (see above); `dotnet-counters` does not work on the package
  ([monitoring](../workflow/mac-performance-monitoring.md#why-dotnet-counters-shows-nothing-does-not-work)).

## Reproducible checks

The commands of a run, with `<pkg>` the scratch package folder and `<pid>` the game process:

    ./arcanum run --kind export -- python3 -B tools/local_dev/package.py mac --ref <full sha> --no-fetch --no-smoke --output <pkg>
    ./arcanum run --kind solo --timeout 20 --expect "ARC-DEV-047 build" -- <script that starts the game as above, then:>
    heap -s <pid>                                   # at +40 s and at +220 s; compare "All zones" and the class rows
    malloc_history <pid> -callTree -invert -collapseRecursion   # only with MallocStackLogging=lite set at the start

The class comparison of two `heap -s` readings: the rows are `COUNT BYTES AVG CLASS_NAME TYPE BINARY`; subtract the
first reading's bytes per class from the second's and sort. The method is also in
[Mac performance monitoring](../workflow/mac-performance-monitoring.md#native-memory-growth-arc-dev-4590).
