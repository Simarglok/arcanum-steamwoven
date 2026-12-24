# .NET 10 with Godot 4.7.2: feasibility trial (ARC-DEV-3854)

Slice 1 of epic [#3853](https://github.com/Simarglok/arcanum-steamwoven/issues/3853), run on 2026-12-24 at commit
`943e06def` (Apple M4 Pro, macOS 27.3). Trial only: at that commit the project still built with SDK 8.0.425 and `net8.0`;
ARC-DEV-3775 made the switch the same day ([the SDK folder](../workflow/toolchain.md#the-sdk-folder-of-a-checkout-arc-dev-3775)). All trial
edits were made in scratch copies and are not in git.

**Answer: Godot 4.7.2 .NET imports, builds, runs and exports this project with SDK 10, for `net8.0` and for `net10.0`
targets. Only `net10.0` puts the repaired runtime into the exported game.**

## The runtime

SDK **10.0.405** with runtime **10.0.16** (2026-12-08, the newest .NET 10 release that day; long-term support until 2028-11-14).
The release notes do not name the two fixes, so they were checked in the source:

| Fix | In `v10.0.10` | In `v10.0.11` and `v10.0.16` |
| --- | --- | --- |
| [dotnet/runtime#131099](https://github.com/dotnet/runtime/pull/131099), generic dictionary layout | no | yes |
| [dotnet/runtime#130224](https://github.com/dotnet/runtime/pull/130224), GC handle barrier | no | yes |

The installed `libcoreclr.dylib` names its source commit (`70751fcf86` of `dotnet/dotnet`); the changed lines of both
fixes are in the files of that commit. So 10.0.11 is the lowest acceptable runtime.

The SDK was installed with Microsoft's `dotnet-install.sh` into its own folder `~/.local/share/arc-3854` (no password, no `PATH` or profile
change; SDK 8.0.425 untouched), about 650 MB. It is left there for the next slice; to remove it, delete that folder.

## Results

Each time is from one run, on a Mac that other work was using: the times show the order of size, not a comparison.

| Step | SDK 8.0.425, `net8.0` (today) | SDK 10, `net8.0` | SDK 10, `net10.0` |
| --- | --- | --- | --- |
| Locked restore | pass | pass, lock files unchanged | `NU1004` until the lock files are regenerated |
| New warnings that `TreatWarningsAsErrors` makes errors | - | 0 | **6** |
| Root solution build | 38 s | 32 s | 30 s, with the 6 as warnings |
| Viewer tools solution build after it | 17 s | 16 s | 14 s, the same |
| Godot import, both projects | 7 s | 7 s | 5 s |
| Headless self-test, no code change | pass, 35 s | **fails** after 1 s | **fails** after 1 s |
| Headless self-test, one type corrected | - | pass, 23 s | pass, 29 s |
| Root tests without real data | not run in full | not run in full | 12,020 pass, 3 fail (below) |
| Viewer tests | not run | not run | 73 pass |
| macOS export of the tool project | not run | pass | pass |
| That app's own headless self-test | not run | pass | pass |
| macOS export of the player's client | not run | pass | pass |
| Player's client started headless for 30 s | not run | starts, launcher check passes | the same |
| Runtime inside the exported app | not run | **8.0.34** | **10.0.16** |

The exported apps ran without `DOTNET_ROOT`, on the runtime they carry; both self-tests used the corrected type. One more run
of the `net8.0` app failed at `AREA options`, because it was given the settings folder of its earlier run, which held Always Run on; with a
fresh folder it passed. The client was exported with the packager's icon step but without its text fonts and interface kit; a first
export without that step had failed for both targets (`app-icon.png` missing). It found the installed game and loaded the menu's
map; its main menu check did not report without a window in either column, and SDK 8 was not tried for comparison, so the menu on screen
stays unchecked. All 27 `self-test PASS` lines of the SDK 8 source run are present in every passing SDK 10 run.

`Godot.NET.Sdk` stayed at 4.7.2. Its `GodotSharp` library is built for `net8.0`, which a `net10.0` project can reference.

## What broke

1. **Six compiler findings** (`net10.0` only), all in our code: `CS9336` in `TerrainObstructionModels.cs:25`; `CA2264` in
   `ItemSpellTriggerEvents.cs:156`, `AreaObjectRunEnds.cs:21` and `:43`, `AreaUseScripts.cs:1892` and `:1942`. The first strict
   build stops at `CS9336` and `CA2264`. The research probes and the labs were not built.
2. **JSON of a movement event** (runtime 10, both targets). The first error is `InvalidOperationException: The type
   'System.ReadOnlySpan'1[System.String]' is invalid for serialization`, from the `ARC-WORLD-003 event=` line of
   `TerrainViewerApp.PublishWorldAdvance`. The event holds a `StepAssessmentTiming`, whose constructor takes `ReadOnlySpan<string>`;
   the .NET 10 serializer also examines constructor parameters when it only writes. In the trial a private `[JsonConstructor]`
   without parameters was enough. The self-test found this one; other such places outside its reach are possible.
3. **Oracle receipts** (SDK 10, both targets). `EveryF3RowMatchesItsOracleReceipt` fails: the new compiler emits other IL for an
   unchanged method, and a receipt holds the hash of the IL. The test stops at the first difference (`0x420110`), so how many of
   the 48 receipts change is not known; at worst every function with an oracle is run again.
4. **One test fixture** (runtime 10, both targets). `Zlib_valid_empty_and_nonempty_entries_finish_with_exact_output` compresses an
   empty array with `ZLibStream`; .NET 10 writes 0 bytes for it, where .NET 8 wrote a valid empty stream. The game reads archives with SharpZipLib, which does not change.

The third failing root test, `EveryAddressNamedMethodIsMarkedExemptOrPending`, is not a .NET 10 finding: it lists files tracked by
git, the scratch copy has none, and it fails there on SDK 8 too.

### After the preparation (ARC-DEV-5602, 2026-12-24)

Items 1, 2 and 4 are corrected on .NET 8. In a scratch clone with SDK 10.0.405 and `net10.0`, all 35 projects of the repository (root,
viewer tools, research probes, labs) then built with 0 warnings, and of all their tests without real data one failed: item 3. It is now counted:
the IL hash of **24 of the 48 receipts** changes (Debug build), so the switch runs the oracle again for these functions: `0x420110`, `0x4518D0`,
`0x4521A0`, `0x452F20`, `0x453410`, `0x4534E0`, `0x4537B0`, `0x453EE0`, `0x453FA0`, `0x4545E0`, `0x455550`, `0x456A10`, `0x457110`, `0x4A68B0`,
`0x4A6900`, `0x4B1790`, `0x4B5810`, `0x4C62E0`, `0x4C6410`, `0x4C69F0`, `0x4CC380`, `0x4CFCD0`, `0x4F2D20`, `0x4F40B0`.
The Godot editor, the smoke stages, exports and real-data tests were not run on `net10.0` this time.

## What it means for the switch

- **SDK 10 with `net8.0` targets does not solve the problem for the player.** An export carries the runtime of its target, here
  8.0.34, which has neither fix. Builds, tests and source runs of the viewer would get runtime 10, the game would not.
- **Two SDKs in one `DOTNET_ROOT` are not isolated.** Godot 4.7.2 starts the newest runtime it finds there
  (`GodotPlugins.runtimeconfig.json`: `rollForward: LatestMajor`) and then looks for the SDK of the same major version. SDK 10 put into
  `~/.local/share/dotnet` would move the Godot source runs of every worktree to runtime 10 at once, and a branch without
  the correction of item 2 would then fail its self-test. A folder of its own avoids that.
- **Slices 2 and 3 cannot be split by project.** `Directory.Build.props` and the root solution already include the client, and a
  `net8.0` tool project cannot reference `net10.0` libraries: the target changes for all of them in one PR.
- **The collector behaves differently.** On macOS .NET 8 counts only free pages as available memory, the reason for the server
  collector in the client's project file (#3414). Runtime 10 asks the system for its memory level instead
  (`GetAvailablePhysicalMemory` in `gcenv.unix.cpp`), so the reason may be gone; it also turns on
  `GCDynamicAdaptationMode` by default, except where `System.GC.HeapCount` is set, as in our Mac client. Neither was measured.

## Recommendation

**Go to `net10.0` directly, on Godot 4.7.2, and skip the `net8.0`-on-SDK-10 step as a goal.** In tasks:

| Order | Task | Content | Risk |
| --- | --- | --- | --- |
| 1 | Preparation, still on .NET 8 | items 1, 2 and 4 above; harmless on .NET 8 | low |
| 2 | The switch: #3775 and #3855 in one PR | `global.json`, target framework, 41 lock files, receipts, launcher and package pins (`package.py`, the validate scripts), where the SDK is installed, complete smoke, real-data tests | medium: every open branch must merge `main` after it |
| 3 | Packages: #3856 | macOS and Windows packages, daily | medium: the Windows export was not tried |
| 4 | Measuring: #3857 | frame time, memory, whether the server collector is still wanted | medium: unknown until measured |

**What could still stop it later:**

- Frame time or memory could be worse with the new collector; nothing was measured here.
- The game was not played on runtime 10: no window run, no map smoke, no real-data test, no Windows export.
- Godot 4.7.2 itself is built for `net8.0`; it runs on 10 because its settings allow it, not because Godot promises it.
  Godot 4.8 (stable since 2026-12-10) builds its own C# library for `net10.0`. It is the way out if 4.7.2 shows a fault on 10,
  but an engine upgrade is a decision and a task of its own, better not mixed into this switch.
- Neither fix is proven to be the cause of our crashes (#3134, #2997). The switch removes two known defects of the runtime that fit
  them; only running on it afterwards shows whether the crashes stop.
