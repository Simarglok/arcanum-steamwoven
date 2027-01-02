# Toolchain and verification entry points

Configuration is authoritative: [global.json](../../global.json) pins .NET SDK `10.0.405` with roll-forward disabled; [Directory.Build.props](../../Directory.Build.props) targets `net10.0`; [Directory.Packages.props](../../Directory.Packages.props) centralizes package versions. Godot adapters/labs use `Godot.NET.Sdk/4.7.2`, Godot **4.7.2 .NET** and matching .NET export templates. Development currently targets macOS. Version changes require a separate scoped decision; do not replace retained shared installations implicitly.

The player's local HD interface pack (staging build, diff-only update, backup, rollback) has its own page: [HD pack workflow](hd-pack.md) (ARC-DEV-329, `tools/hd_pack/hd_pack.py`; tests `python3 -B -m unittest tools.hd_pack.test_hd_pack`).
The Steamwoven kit manifest (ARC-DEV-2454, `tools/steamwoven_ui/kit.json`, made from the [census](../ui/steamwoven-interface-census.md) by `python3 -B tools/steamwoven_ui/kit/build_kit.py`, `--check` fails on drift) is validated by `python3 -B tools/steamwoven_ui/kit/kit_check.py` (`KIT CHECK PASS`); tests `python3 -B -m unittest tools.steamwoven_ui.kit.test_kit_check`. These three are task checks, run by a change to the manifest, the census tables or these tools, and are not in the root check list. `python3 -B tools/steamwoven_ui/kit/production_check.py` (ARC-UI-6869, tests `tools.steamwoven_ui.kit.test_production_check`, in the tooling tests) fails when an art of B-HARDWARE, B-BUTTONS or B-SCHEMATIC has neither an accepted part nor a verdict, or a part without a picture has none ([tables](../ui/steamwoven-interface-census.md)); a new part needs its row there. It holds identifiers, sizes and verdicts only, never pixels.
The Steamwoven context tone check (ARC-RES-2455, `tools/steamwoven_ui/shared/tone_check.py`, [SWI-GEN-9](../ui/steamwoven-interface-trd.md); masks `tools/steamwoven_ui/prompts/tone_masks.json`) is standard library only: `python3 -B tools/steamwoven_ui/shared/tone_check.py batch --originals local/steamwoven-ui/refs --results local/steamwoven-ui/outbox/style-anchors-contexts` (about 5 s per screen; exit 1 = a region over a limit) and `... fit SCREEN ORIGINAL RESULT OUTPUT --material paper`; tests `python3 -B -m unittest tools.steamwoven_ui.shared.test_tone_check` (about 55 s, also in the batched `run_tests.py` set). The glyph tools (ARC-UI-3058, standard library only; [what they do](../ui/steamwoven-kit-pilot.md)): `tools/steamwoven_ui/controls/glyph_cells.py mask|cells|plate` draws a button glyph by rule from the original's frame and the kit plate with a soft shadow, `glyph_tone.py measure|fit|report` fits the tone; their synthetic-image tests are in `run_tests.py`.
The Steamwoven material cut-outs and tiles (ARC-RES-2455, `tools/steamwoven_ui/materials/cutouts.py`, [SWI-GEN-10](../ui/steamwoven-interface-trd.md); list `tools/steamwoven_ui/prompts/cutouts.json`) are standard library only: `check`, `cut` (the cut-outs, the context crop of each small one, the provenance record), `tiles-inbox` (then `codex_batch.py run style-anchors-tiles`) and `tile-check`; tests `python3 -B -m unittest tools.steamwoven_ui.materials.test_cutouts` (task check, under a second).
The Steamwoven kit assembly tool (ARC-DEV-2972, `tools/steamwoven_ui/kit/assemble.py`, [page](../ui/steamwoven-kit-assembly.md)) is standard library only; its tests `python3 -B -m unittest tools.steamwoven_ui.kit.test_assemble` also run in the batched `tools/local_dev/run_tests.py`. Its sibling `tools/steamwoven_ui/kit/pack_plan.py` (ARC-UI-3077, standard library only, tests `python3 -B -m unittest tools.steamwoven_ui.kit.test_pack_plan`, batched the same way) writes the pack importer's plan and alpha masks from the assembled frames ([workflow](hd-pack.md#kit-assembled-frames-in-the-pack-arc-ui-3077)).
The Steamwoven kit fit tool (ARC-DEV-2459, `tools/steamwoven_ui/shared/fit.py`, [section](#steamwoven-kit-fit-arc-dev-2459)) is standard library only; its tests `python3 -B -m unittest tools.steamwoven_ui.shared.test_fit` (about 5 s) also run in the batched `tools/local_dev/run_tests.py`.
The schematic record constructor (ARC-UI-4229, `tools/steamwoven_ui/schematics/schematic.py`, [as built](../ui/steamwoven-interface-trd.md#schematic-constructor-as-built-arc-ui-4229)) needs numpy, scipy and Pillow: they are installed from `schematic.requirements.lock` with hashes into `local/steamwoven-ui/schematic-venvs/<lock hash>` of the main checkout on first use (one folder per lock hash, installed under a lock file `<venv>.lock`; ARC-DEV-4808); tests `python3 -B tools/steamwoven_ui/schematics/schematic.py self-test`. Its other commands for the record batches (`inbox`, `items`, `refused`, `edit-check`; ARC-UI-4480) are described there too.
Fps, frame time, GPU time and memory of the packaged game on a Mac, with outside tools: [performance monitoring](mac-performance-monitoring.md) (ARC-DEV-3378).

## Process-local environment

Use the existing canonical tools. These paths are the established macOS convention, not an installation command. Operational installation/ownership records remain local, outside Git.

```sh
DOTNET_ROOT="$(python3 -B tools/local_dev/sdk.py)"  # the folder of the SDK this checkout pins
DOTNET="$DOTNET_ROOT/dotnet"
GODOT="/Applications/Godot_mono.app/Contents/MacOS/Godot"
godot_canonical() {
  env __GODOT_SHELL_ENV_SET=1 DOTNET_ROOT="$DOTNET_ROOT" \
    PATH="$DOTNET_ROOT:/usr/bin:/bin:/usr/sbin:/sbin" "$GODOT" "$@"
}
"$DOTNET" --info
```

The sentinel prevents Godot editor shell startup from replacing the launch PATH. Before accepting an export, inspect the verbose editor build bridge: the SDK of `global.json` and the canonical dotnet executable must be selected, with no Homebrew build/publish path. A direct dotnet build alone does not prove editor/export selection. Use the component's export recipe, including its fresh build/import and exact-candidate evidence requirements.

For Gamepad, Display and the bounded Terrain endpoint, configure the ignored artifact root once with `tools/arcanum-local configure add-artifact-root --id ID PATH`, then export with `ARCANUM_LOCAL_ROOT_ID=ID`. Their validation commands acquire the exact candidate's `.export-lease.lock` before export and retain it through every successful gate, v2 manifest/evidence inventory validation, local registry mutation, and v2 current-pointer update. Do not call `builds register-export` as a substitute for an endpoint; that command validates an already complete candidate but cannot retroactively cover an export that ran without the lease. A failed validation does not register or select an artifact.

The terrain endpoint exports the viewer with the release template (`--export-release "macOS"`, ExportRelease assemblies). `Directory.Build.props` turns on compiler optimization for every project built in ExportRelease, because the plain SDK optimizes only `Release` and Godot would otherwise ship the referenced Data/Core/Simulation assemblies unoptimized. Source runs and the labs (`ExportDebug`) keep Debug assemblies.

Supply effective `TMPDIR` explicitly for these endpoints. Preflight proves export/temp/workspace/NuGet/Godot-cache destinations and checks the full budget per distinct device; it does not measure the configuration volume as a proxy. Output comes from a verified accepted/current payload plus 10% or `ARCANUM_OUTPUT_BYTES` and `ARCANUM_ESTIMATE_MANIFEST` for ONE complete configured payload, never aggregate history/source `du`. Validation exports/tests/codesigns without writing a manifest; the endpoint freezes baseline/periodic/final capacity observation, then invokes only the manifest writer. Temporary cache attribution remains unavailable unless all temporary writes are proved isolated; a fallback/history estimate is not an observation. Do not rerun a finalized same-head endpoint: it rejects intact. Inspect immutable artifacts read-only. See [local workflow](local-development.md) for exact observation/protection semantics.

If the editor bridge selects another executable or SDK, stop before export. Do not replace retained SDKs, change global shell startup files, use `TERM` as a workaround, or weaken macOS security. Resolve the mismatch within the accepted toolchain scope and local installation registry.

Godot references: [C# prerequisites](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html), [renderer selection](https://docs.godotengine.org/en/stable/tutorials/rendering/renderers.html), [macOS export](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_macos.html).

## Checking that a run started (ARC-DEV-029)

A run is evidence only when it ran what was intended. After starting any Godot or launcher run (viewer mode, native smoke, self-test, lab, export, `./arcanum ...`), check within the first minute that it started the intended mode, and stop it if it did not. A run started through the [launch queue](#launch-queue-arc-dev-033) may first wait for its turn: check its `ARCANUM_QUEUE` lines first, then these:

- **Started:** the log shows the mode's own startup and stage lines (a viewer prints `ARC-RENDER-004 load stage=begin` and a native smoke prints its stages as it goes; an export or a headless self-test prints its own progress lines), and a windowed run shows the viewer or lab window with its HUD. When the log is written only at exit (output redirected to a file can be buffered), check the process instead: its command line (`ps -o pid,args -p PID`) and its window.
- **Not started:** the Godot project manager or an empty editor window (Godot did not get `--path` or its arguments); an argument failure on the viewer's HUD (`failure stage=Arguments code=Usage`, drawn on the window and not printed to the log, so the stage lines above never appear); "unrecognized arguments" from the launcher; a log without the expected mode's lines and no viewer window. An interactive viewer that has finished loading may idle at low CPU; that is not a failed start.
- **Then:** stop only the process you started (check its PID and working directory first), fix the command and run it again. Never leave a stuck or wrong window on the owner's screen, and never report a result, PASS or failure, from a run that did not start the intended mode.

### The launcher's start check (ARC-DEV-059)

A quiet `./arcanum run` (the default; not `--verbose`, not a run nested in another one) does this check itself, so run
it blocking in one step and read its result; this satisfies the one-minute rule. From the moment its command starts
(after any wait for its turn), the wrapper reads the run's log as it fills, until the command's **start line**:

| Outcome | Wrapper output | Exit |
|---|---|---|
| A start line within the window (default 60 s) | `ARCANUM_QUEUE started ticket=N after=Ss line=LINE` on stderr; the run goes on to its end as before | the command's |
| A start failure line before it | `ARCANUM_QUEUE start-failed ticket=N line=LINE`; the command gets 5 s to exit by itself or print its start line (then the failure line was a harmless early line and the run goes on), then its process group is stopped | the command's own non-zero exit, or 125 |
| No start line in the window | the process group is stopped | 125 |
| The command ended non-zero before any start line | | the command's |
| The command ended with 0 before any start line | `ARCANUM_QUEUE note: ticket=N ended with 0 before a start line; its mode was not checked` (an import, the WORLD settings test): check its log yourself when the mode matters | 0 |
| The run's own limit (`--timeout`) came first | as for any timeout | 124 |

A failed start adds `start check: REASON` under the `FAIL` line on stdout, before the log lines. Fix the command and run
it again; a failed start is never a result of the change under test.

- **Start lines.** Each log line is checked in order (a line rewritten with `\r` counts as a line). For `window`, `headless`, `export` and `quick` runs: the viewer's `ARC-DEV-059 viewer start mode=M map=NAME main-menu=B smoke=B`
  (printed when its arguments resolved a mode; check that `M`, `NAME` and `smoke` are the intended ones, since a viewer
  that did not get its arguments starts from the launcher settings instead), `ARC-RENDER-004 load stage=begin` (a build
  from before ARC-DEV-059), the self-test's first `ARC-DEV-043 self-test stage`, the phase lines of the export
  endpoint (`export-endpoint: validate ...`), the terrain export (`validate-macos: step NAME`) and the player package
  (`package: ...`), never their failure lines, and Godot's import progress (`[  0% ] ...`, for `--import`). Godot's banner and the `ARC-DEV-047 build` line are not start lines:
  the project manager and a start that then fails print them too. `dotnet` runs have none (a build or test ends by
  itself and its quiet output may print nothing for minutes), so they are not checked.
- **Start failure lines.** An argparse usage error (`usage: `, `PROG: error: unrecognized arguments ...`), the viewer's
  `failure stage=Arguments` or `failure stage=GameFolder` (the viewer now also prints every failure it draws on its HUD
  as `ARC-DEV-059 viewer failure TEXT`, except in the self-test's bootstrap apps, whose failures are expected), the shell's or `env`'s own `command not found` or `No such file or directory`
  (`zsh: command not found: Godot`, `sh: ./x: No such file or directory`; an engine line about a missing file is not
  one), Python's `can't open file` and Godot's `Invalid project path` or `Couldn't load project`. A failure after the start line is the run's result, not a start failure.
- **World fault lines (ARC-DEV-065).** An `InvalidOperationException`, `ArgumentException`, `OverflowException`,
  `GridReplayCapacityException` or `TerrainViewerException` inside the viewer's world step (input, the frame's world advance,
  the AI host, combat) ends the run: `ARC-WORLD-003 lifecycle=observation-fault-disposal`, then the line
  `ARC-DEV-065 observation-fault type=T at M1 < M2 < ...` naming the exception's type and its methods, innermost first (no
  message, no file paths), then the HUD failure `failure stage=ActorPlan code=ActorPlan`; so a player's `godot.log` or a bug
  report's `log.txt` shows the failing code.
- **`--expect REGEX`** replaces the default start lines (a Python search on each log line), and gives a `dotnet` run a
  check. A command that runs longer than the window and whose output does not reach the run's log by then needs it,
  or `--start-within 0`: a wrapper that
  sends Godot's output to its own file (send it to stdout, or `tee` it, instead), the WORLD validation
  (`world_validate.py` prints only its summary at the end), a lab that prints none of the lines above.
- **`--start-within SEC`** changes the window; `0` turns the check off.

Tests: `python3 -B -m unittest tools.local_dev.test_start_check` (the start lines of each program and that the
programs still print them, failure lines, stopped and ended runs, `--expect`, `dotnet`, `--verbose`).

Known pitfalls:

- zsh, the default shell on the owner's Mac, does not split an unquoted `$ARGS` string into words: pass arguments as separate words or an array (or run the line under `bash`), and check the started command line.
- The exterior AREA mode rejects `--game-root` (a map-mode argument) with a Usage failure on its HUD and leaves its window open.
- A windowed native smoke needs its window visible: a hidden or covered window is one cause of a stop at the first pixel stage (`AREA_CLASS_PIXEL_NOT_OBSERVED`). Since ARC-DEV-045 a minimized window keeps drawing in an automated run ([minimized window draw](#minimized-window-draw-arc-dev-045)), so a minimized window is no longer this cause; a covered window may still be. Make the window visible and rerun; a stop there with the window visible and unobstructed is a result. Before ARC-RENDER-029 the exterior smoke also stopped there with its window focus simulated on (the camera follow moved the sampled view back to the actor); its samplers now hold the camera and refuse a moved view with a `..._CAMERA_MOVED` code ([map mode](../rendering/area-map-mode.md#camera-held-during-smoke-samples-arc-render-023)). A run with real window focus was not observed; if the stop persists with a visible window, compare with `main` before blaming the change.
- A native smoke owns its window focus: under the simulated focus (`_worldFocusSimulationForSelfTest`) the viewer ignores the window's real focus, and the actor's safety gate opens only while the smoke has set `_worldFocused = true`, so a smoke sets it (and the simulated pad) **before its first placement** and keeps it **through its last**, the target search of a combat stage (`AreaSmokeFightableStartAsync` places the hero) and a placement in a `finally` included. Until ARC-DEV-133 `cast` and `turn-based` set it after that search, and `frame clock` placed the hero again after restoring the window's own focus, so they passed only while the window really had the focus and stopped with `AREA_SMOKE_GATE_CLOSED` when it did not (the log showed `focused=False` with the simulation on, or off in the `finally`); the log line `ARC-DEV-133 smoke placement gate closed: focused=... window=... uiFocus=...` now names which condition keeps the gate shut.
- A stage that fails only after another one is a leaked-state trap, not a product failure (ARC-DEV-401): check the reducer arming, the simulated pad, `_worldTestTime` and the pointer first. The input reducer is armed only by two complete neutral frames after a quarantine, and an earlier stage leaves it quarantined (pad release, focus change), so the `inv-ui` scroll steps feed neutral frames first; before this the group `inv-ui,loot-room,pickpocket` stopped with `the arrow key scrolled the view under the dialog` while `inv-ui` alone passed. In an automated run the window's real mouse enter/exit notifications are ignored and `WorldPointerForSelfTest(position)` puts the test pointer inside the window (`HoverAtForSelfTest(null)` still leaves it outside until a `HoverReleaseForSelfTest()`).
- A command given to the owner is one you ran yourself, or one checked with the launcher's `--dry-run` (on `area`, `world` and `map`) or `--help` and [the launcher docs](local-development.md#project-launcher). A dry run checks the launcher's command and build, not the viewer's own arguments: a viewer argument is checked by a run.

## Smoke runner (ARC-DEV-061)

Which checks a change needs and how to read them: the skill [`arc-checks`](../../.claude/skills/arc-checks/SKILL.md). This page holds the detail.

The viewer's smokes on the original data run through one shared runner; do not write a scratch smoke script (the queue
history held about 500 runs of such copies of one template).

    ./arcanum smoke pr [--stages S,...] [--map NAME] [--hero H] [--sector X,Y] [--main-menu] [--env NAME=VALUE] [--all] [--crash-site]
    ./arcanum smoke pr --auto [--base REF]     # the zones the diff against origin/main selects (ARC-DEV-396)
    ./arcanum smoke pr --auto --missing        # of these only the units verify-pr names as missing or stale
    ./arcanum smoke pr --zones core,walk,...   # named zones: core, walk, container-click, crash-site, census, complete
    ./arcanum smoke full                       # the full map smoke chain (the batteries)
    ./arcanum smoke complete                   # the nightly run: the chain, then every stage
    ./arcanum smoke pr --one-at-a-time ...     # no second step beside the first (ARC-DEV-5512)
    # pr and complete also take --retry / --no-retry (default: off for pr, on for complete)
    ./arcanum smoke map NAME [--stages S,...] [--hero H] [--sector X,Y] [--main-menu] [--env NAME=VALUE] [--all]
    ./arcanum smoke crash-site [--hero H] [--env NAME=VALUE]   # the Crash Site smoke alone
    ./arcanum smoke menu-hd                    # the HD readbacks of the menu windows alone (a step of complete)
    ./arcanum smoke self-test [--headless] [--env NAME=VALUE]  # the viewer's synthetic --self-test
    # each also takes --no-build, --keep-settings, --take-focus and --dry-run; pr and map also --no-config-check

- **Waits in smoke code (ARC-DEV-3671)**. Native smokes run uncapped, so a wait on real time or a background read is
  bounded by the clock (`SmokeWaiting`, `TerrainViewerSmokeWaits.cs`), never by a count of frames. A counted loop that
  awaits and can end early stays only where the count is what bounds it, with `// frames: <why>` on the line above;
  `tools/local_dev/test_smoke_waits.py` fails any other, whether the loop header or its body steps the counter, in a
  `for`, `while` or `do ... while` loop (ARC-DEV-3780), whatever the counter starts at, whichever way it steps and
  wherever it is declared (ARC-DEV-3806). It is a text scan: only `++`, `--`, `+=`, `-=` and `x = x +/- y` count as
  steps, and beside `SmokeWaiting` only an `if` that looks at a count is read, not a ternary `throw`.
  A wait that only its bound (5 s or more) ended prints `ARC-DEV-7091 wait ran out FILE:LINE after N ms`, and the smoke's summary repeats it
  (`STEP: a wait ran out: ...`): what it waited for never came, so each run pays the whole bound. Check after the loop what it waited for.
- **Smoke windows, focus and sound (ARC-DEV-403)** <a id="smoke-windows-and-focus-arc-dev-403"></a>. A smoke opens a real Godot
  window, and Godot makes itself the foreground application when it starts (it asks for it through `TransformProcessType`,
  `setActivationPolicy:`, `activateIgnoringOtherApps:` and `makeKeyAndOrderFront:`), which took the keyboard focus from the
  owner on every smoke, and every lane's smoke does it again. Window flags do not stop that (Godot's `no_focus` and
  `unfocusable` act after the application is already active; a minimized window stops drawing). So on macOS each
  `./arcanum smoke` builds one small native library from `tools/local_dev/focus_guard_native/arcanum_nofocus.m` (clang,
  about a second, into the run's settings folder, ad-hoc signed; clang's own temporary folders go with the build, ARC-DEV-6400) and loads it into the Godot process of each window
  smoke with `DYLD_INSERT_LIBRARIES` (the Godot app's entitlements allow it; a headless run does not need it). The library
  turns those calls into a background-only process: it is never the active application, shows no Dock icon and no window
  on the screen, and keeps drawing, so the viewer's own frame readbacks (viewport textures) work as before; the smokes
  drive the viewer with synthetic input and simulate the window focus themselves. No player package or hand-started
  viewer loads it (the owner's own `./arcanum map|area|...` launches, priority front, never do). What it does not cover: a check that reads the real screen or needs a visible
  window (none of the smokes does); watch a smoke by hand with `--take-focus`, which runs the old way. Off macOS the run is unchanged and silent; without
  clang or when the build fails, it prints `SMOKE note: ...; the smoke windows may take the focus` and goes on without
  the guard. The guard needs the Godot build's `allow-dyld-environment-variables` entitlement (the app in `/Applications` has it; a
  `GODOT=` override without it would run unguarded, so ARC-DEV-4498 checks it: the queue reads the Godot binary's entitlements
  with `codesign -d --entitlements` (cached by path, mtime and size in `run-queue/focus-guard/entitlements.json`, so a run
  pays nothing after the first), and a build without the entitlement is recorded as `focusGuard: none` with the reason, the
  run prints `focus guard NOT loaded (none): ...` and `./arcanum queue --unguarded` lists it. The run still runs, smokes
  included: refusing would stop every lane on a wrong build. Fix: use the Godot app of `/Applications`, or re-sign the build with
  `com.apple.security.cs.allow-dyld-environment-variables` (never by changing the installed app). Only a hardened-runtime build needs the entitlement: an unsigned or ad-hoc build without the `runtime` flag (a local scons build) loads the guard and counts as entitled. A script or a missing
  file as the Godot command is not judged), and a `--env DYLD_INSERT_LIBRARIES=...` replaces it. Smokes of
  other checkouts get the guard once their branch has this change.
  **Every automated window run is guarded (ARC-DEV-4491).** Besides `./arcanum smoke`, the queue itself loads the guard into
  every `window` and `solo` run that does not carry it (an ad-hoc `./arcanum run --kind window|solo -- ...`, a lab, a probe,
  a validator, a capture script): the wrapper adds `DYLD_INSERT_LIBRARIES` to the command's environment (the library is built
  once per version of its source into the queue folder, `run-queue/focus-guard/`; it changes only a process named `Godot*` or
  `Arcanum Steamwoven*`, anything else loads it and does nothing). dyld drops `DYLD_*` when it starts a system program
  (`/bin/sh`, `bash`, `env`, `/usr/bin/python3`), so the command must start Godot or a non-system interpreter itself, or set the
  variable again below the system program (`env DYLD_INSERT_LIBRARIES=... godot`, as the smokes do): a queued run whose command
  is a system program is recorded as `sip` and listed as unguarded. `solo` runs are guarded too; a measurement that must not run
  as a background-only window takes `--take-focus`. `./arcanum package` loads it into the exported app of its native smoke
  (a window the queue's `export` run opened unguarded before; the library guards a process named `Godot*` or
  `Arcanum Steamwoven*`). Not guarded: the owner's own launches (priority front), a run with `--take-focus` (`./arcanum run --take-focus`,
  `./arcanum smoke pr --take-focus`, or `ARCANUM_TAKE_FOCUS=1`), a run on another system, a run whose command sets its own
  `DYLD_INSERT_LIBRARIES=` (state `replaced`, said on the run's line) and a run whose guard could not be built (state `none`,
  the reason on its line); headless, quick, dotnet and export runs open no window. A wrapper of a checkout before this change
  does not add the guard to an ad-hoc run (its smokes carry their own, from ARC-DEV-403).
  **An agent's run never takes the screen (ARC-DEV-7082).** The queue gives every command but the owner's own launches
  `ARCANUM_WINDOWED_RUN=1`, which also passes through a shell script: the game then stays in its window of 1280 x 800, whatever its settings say;
  `./arcanum run --fullscreen` leaves the mark out. `./arcanum run --kind window` refuses a command that drops the guard (`bash`, `env`, a shell
  script) before it starts, with exit 118; `--allow-unguarded` starts it, recorded as `sip`. A `solo` run is not refused: its script may open no window.
  To measure the start of the launcher, make the game itself the command, one queued run per start, with its variables set before `./arcanum run`:
  `LAUNCHER_SETTINGS_TEST_PATH=FILE ./arcanum run --kind window -- "<app>/Contents/MacOS/Arcanum Steamwoven"`, never a shell script of starts.
  **Seeing the unguarded runs.** Each `window` and `solo` line of `history.jsonl` in the queue folder has `focusGuard`: `smoke`
  (the command carried it), `queue` (the wrapper added it), `owner`, `take-focus`, `other-os`, `replaced`, `none` or `sip`.
  `./arcanum queue --unguarded [YYYY-MM-DD]` counts a day's runs per state and lists those that were not guarded
  (`replaced`, `none`, `sip`, and `unrecorded`: a line from before the field whose command does not show the guard) by checkout and
  command. A Godot window that did not go through the queue is not in it: its process shows as `Foreground` (not
  `BackgroundOnly`) in `lsappinfo list` while it runs, which is how the guard is checked by hand (the frontmost application is
  not a reading while the Mac is at its login window).
  **Sound.** An automated run of the viewer (a smoke, a windowed self-test) mutes the Master audio bus at start (the log
  line `ARC-DEV-403 automated run: Master bus muted`), so the tests are not heard: the audio device stays the real one,
  the sounds still start and play, and the audio checks (`audible=True`, the loop and voice "is playing" checks) hold, as
  they would not under the Dummy driver. `--env ARC_SMOKE_SOUND=1` on a smoke lets it be heard.
  **Gamepads.** An automated run reads no controller connected to the machine (ARC-DEV-3487): not at start, not per frame
  and not by its events or its connection notifications; the smokes drive their own simulated pads, whose device ids no
  connected pad can take (ARC-DEV-3675: Godot gives connected pads ids 0 to 15; a test names `SimulatedPadId` or
  `SimulatedOtherPadId` for its simulated pads, never a literal id, and an automated run drops a joypad event whose device id
  is below `MachinePadIdCount`).
  `--env ARC_SMOKE_MODULE=NAME` (ARC-RENDER-3107) names another module archive of the same installation (`<game>/modules/NAME.dat`, for example `Vormantown`) for the viewer's `--module`;
  the launcher reads it, the file must exist and not be a link (it is not pinned by size and hash like the configured module), and the viewer's area load still opens the Arcanum module only (the Vormantown maps do not load yet, see the town-map note).
- **Click and walk changes** ([smoke scope](tasks.md#smoke-scope), ARC-DEV-239). A PR that changes click or walk handling
  always runs `./arcanum smoke pr --stages map` and `./arcanum smoke self-test` (both, every such PR).
- **Sampled stages (ARC-DEV-395, owner decision 2026-11-11; `slides` since ARC-DEV-3116, 2026-11-24).** `container-click` and `walk` took 675 s and 525 s of the
  one Godot slot in that report (600 s and 363 s on an idle Mac when re-measured here) (ARC-DEV-384, deleted; the result is in this section), so by default they check a
  sample (since ARC-DEV-4490 `walk` is a stub in every run and its whole route a headless test); `--all` (on `pr` and `map`, with a run of one of them by `--stages` or its zone; it sets the viewer's `ARC_SMOKE_ALL=1`) runs the
  full stage; the nightly `complete` run and `--zones complete` always run `container-click` (and `slides`) in full. `container-click` clicks at most 3 containers of the window (ARC-DEV-4417: one admitted rubbish bin, one locked container and one other opening one; the sample was 8 and took 332 s, it takes about 40 s), spread over the (prototype, admitted open
  outcome) groups (every bin only with `--all`) (`ARC-DEV-395 container-click SAMPLE n of N` names them); `walk` (a stub always since ARC-DEV-4490, `--all` does not change it) plans and walks the
  route to a goal one window move from the start; the whole route of 71 moves runs headless in `QuestScenarioWindowWalkRealDataTests` (opt-in `DAT_ROOT`, about 99 s). What the sample no longer proves: for
  `container-click`, the click path of the containers left out (a pick lost behind another object or a roof, a wrong
  hover, a refused or locked answer of that container) and the "every rubbish bin opens" rule over the whole window (held headless by `QuestScenarioContainerRealDataTests`, ARC-DEV-4417: the loot open of every container of the town window against the session's open attempt, in about 6 s of the dotnet queue; the viewer's click calls the same `AreaContainerOpening`); for `walk`, nothing of the game state (the whole route is headless); the drawn window of moves after the first and the background load under a moving window are covered only by that one drawn move. Run `--all` when a change touches picking, containers or the click
  path (`container-click`); a change to the route planner, the follower or the far end of the route runs `QuestScenarioWindowWalkRealDataTests` (opt-in `DAT_ROOT`),
  and before reporting a stage that failed as sampled as fixed. The sampled run reads the same zones: `--auto` selects the `walk` and `container-click` zones as before; `container-click` runs as a sample unless `--all`, `walk` is the stub always. `slides` is the third sampled stage (ARC-DEV-3116, owner decision 2026-11-24: the installed endings' movies play 148 s of its 230 s in real time): its PR run ends each installed movie by the real key-skip path of the movie cover once the movie's checks are done (frames drawn, clocks frozen, audio, frame size), about 90 s; it still asserts the queue, the end game, the slides and the reset, and the movies count as skipped, none as failed. With `--all`, `--env ARC_SMOKE_ALL=1`, the nightly `complete` run and so `./arcanum daily`, every movie plays to its own last frame and the stage asserts they ended by themselves (played, none skipped, none failed), about 230 s. The stage prints `slides smoke mode skip|full|movies passed over` and its PASS line carries `Mode`. What the skip run no longer proves: the movie's last frames and its natural end (the full run does). Without ffmpeg the movies are passed over in both modes, as before.
- **Scope** ([smoke scope](tasks.md#smoke-scope)). `pr` is the per-PR run: only the stages the change touches or is
  directly related to (`--stages`, the viewer's `ARC_AREA_MAP_SMOKE_ONLY` names; checked against its
  `MapSmokeStageNames` before anything waits for the queue) on `--map` and `--sector` when given, else on the
  configuration each stage needs (stage configurations below; most run on
  `Arcanum1-024-fixed` opened at the Crash Site), with the Crash Site smoke first only when the change is related to it
  (`--crash-site`); with neither it refuses (nothing to run). `full` is the chain of batteries: the Crash Site smoke, then the whole map battery (no stage list) on the main map with
  `--hero human-male` at the Crash Site, at the town sector (1409, 1314) and at the generated wilderness sector
  (1384, 239), and on `elven ruins` with `--hero elf-female` (the elf-male's boomerang cannot break a container for
  the junk pile stage). The daily package build (`./arcanum daily`, [daily package build](packaging.md#daily-package-build-arc-dev-062),
  when main changed since the last package) runs `complete`: that chain, then every stage ([smoke zones](#smoke-runner-arc-dev-061)).
- **Stage order matters (ARC-DEV-394).** The stages of one process run in the viewer's order, and a stage can leave the world's test
  time set (`RestoreWorldTestTime` keeps it at the session's time when that is ahead of the wall clock); while it is set,
  `ProcessWorld` returns early in a native smoke, so the frame never reaches `ProcessAreaAi`, and a later stage that waits for frames
  to sync the AI host sees nothing. A stage that needs the frame's AI work asks for it itself (`AreaAiHostNow()` in its wait, as
  `created-critter` does, and `script-critters` runs `ProcessAreaAi` in its settle frames for the tile notifications, ARC-DEV-405); a stage
  that passes alone and fails after others can be this. The test time is not reset between stages: its floor is what keeps the next
  observation from being refused as late (`RestoreWorldTestTime`, ARC-WORLD-025). `summon-wall` and `summon-undead` read the hero's hit points before
  and after the burn and failed once in the long list (`25 -> 30`, not reproduced alone or in shorter chains); it now checks the
  hit-point damage the hero carries, which the wall's burn would raise (ARC-DEV-405).
- **Synthetic frame clock (ARC-DEV-1251).** `./arcanum smoke self-test` failed now and then with `GRID_OBSERVATION_NONMONOTONIC` in the
  hover and inventory stages, only on a busy machine. The cause: a synthetic frame (`WorldFrameForSelfTest`) was stamped at the actor
  session's time plus a tenth of a second, and that session time is a wall-clock stamp taken when the session was made; before the first
  frame the world still reads the wall clock, so `OpenHoverGate`'s pad selection (a quarantine) was observed at the later wall time, and
  when the setup took more than 0.1 s between the two, the first frame was older than the queue's newest observation. The frame's time
  is now `SelfTestFrameClock.Next`: a step after the test time, or after `GridInputQueue.Newest` when that is later. `OpenHoverGate`
  waits 150 ms in a self-test so the order shows on every run, not only under load. A new self-test stage that observes before its first
  synthetic frame needs nothing more.
- **Direct frame wait under load (ARC-DEV-3297, #3672).** The headless self-test's direct frame stage failed now and then beside a
  build (`ARC-RENDER-3002 direct frame self-test: a whole scale 3 of a 4x pack is resampled to 24x12`, or the LRU check `1.8 went`). While a
  new scale pends, the earlier scale's copy keeps drawing, so "a copy draws and nothing is pending" was true when the worker ended between
  the two reads. The wait now requires the drawn copy's own scale (`HdInterfaceTexture.AreaScale`), and the stage holds the workers
  (`InterfaceHd.HoldDirectWorkers`) once to check that a pending scale is not taken for done on every run.
- **Item pictures' order of copies (ARC-DEV-6567).** The headless self-test failed once on GitHub (`ARC-UI-6180 item pictures self-test: the copies
  of the sizes gone through are let go (1384 bytes, then 784)`). The client was right: a picture the stage last drew at 0.95 of the size kept
  its copy beside the full size's. It passed otherwise only because the full size's copy had been put out of the list, and the copy for 0.95 has
  as many bytes. Which copy went depended on whether a worker ended between two reads. The stage now holds the workers for the first read, takes
  the new copy after, draws that picture at the size of the others and compares the kept copy's scale, not only its bytes.
- **Direct frame waits of the native smoke (ARC-DEV-3698).** The same gap without a seen failure: the Steamwoven and town-map smoke waited
  for one read of `InterfaceHd.DirectPending == 0`, and a later draw may ask for a new scale while the earlier copy keeps drawing. The
  shared wait (`InterfaceHd.WaitDirectDrawnAsync`) now ends only after a two-frame window in which nothing pends and no resample starts
  (still bounded to about 1800 frames), and the town-map tile check (`TownMapHd.Check`) refuses an area copy of another scale than the
  tile's window claims; its smoke waits for that on every tile. Both are checked on every headless self-test with held workers.
- **Literal frame time under load (ARC-DEV-2005).** The Crash Site smoke failed now and then, only while other builds and smokes ran, with
  `GRID_OBSERVATION_NONMONOTONIC` (`ARC-DEV-065 observation-fault ... WorldFrameForSelfTest`, then `viewer failure stage=ActorPlan`, and the
  `ARC-RENDER-007 frontier=InvalidOperationException` / `native-smoke failure stage=Upload` pair every smoke fault ends with). It was an ordering
  bug that the machine's load only exposed, not a wall-clock stall: `AreaSmokeClick` stamped the click with `SimulationTime.At(_areaSmokeTime)`,
  and a scaled stage (`_areaSmokeTime *= 20`) counts twentieths of a second, so the attack stage's click read 1347 as 1347 seconds while its
  frames were at 67. Whether that stamp reached the grid queue depended on the input safety gate and the UI focus at that moment (a quarantine
  or a callback observation), which the machine's timing decides; when it did, every later literal frame was older than the queue's newest
  observation. The fixes: a click keeps the stage's own test time (`_worldTestTime ??= ...`); and a literal frame time is lifted to what the queue
  or the session has already seen when it lags by at most 5 s (`SelfTestFrameClock.Frame`), so a wait loop that moved the test time on or any
  other small skew between a helper and a stage's frames no longer fails a run (each lift prints `ARC-DEV-2005 frame-lifted`, the first five); a lag over 5 s (a wrong scale) stays refused. A smoke fault now
  prints `ARC-DEV-2005 clock-state` (the stamp, test, session and newest times and the last eight observations) and
  `ARC-DEV-2005 frontier-fault` (the type, the message without the folders of a path, and the methods: `PublicationFault`; in the player's build too since ARC-WORLD-6380), so the next failure names itself. A failed Crash Site smoke whose
  log holds neither line and no GRID_ code is a different failure: read its first `FAIL` line, do not rerun it blind.
  A stage also began behind the live clock (ARC-DEV-6747): between stages the world runs on the live clock (unless a stage ended ahead of it), and a session that starts or
  loads there carries its time (7.93 s in a small set), while the stages' frame count stood at 0 or where the stage before left it. In
  `foe-begins,ai-follower` the first frame came at 0.05 s, more than the 5 s lift, and was refused; other sets passed when an earlier stage
  had moved the count on. `SmokeStageBoundary` now raises the count to what the world has seen (`SelfTestFrameClock.StageStart`, printed as
  `stage-clock before NAME: OLD -> NEW s`). A stage that then waits on the live clock for more than 5 s before its first frame must raise it itself,
  as `pad-turn` does. In play no test time is ever set, so the observations and the session share one clock that never goes back.
  The same Crash Site run failed a second way under load, in the wall-fade check after the change of place into the cave
  (`AREA_WALL_FADE_NOT_OBSERVED ... unstable=7200 unstable-box=490,770-789,793`): the 300x24 block was the controller prompt strip, an
  overlay on its own canvas layer that follows the device in hand after a hysteresis on the host's clock, so it appeared or went away between
  the check's three captures when frames ran slow. The check now hides that layer (as it hides the HUD) and reports the box of unstable pixels.
  A third way (ARC-DEV-2294, from 2026-11-15, after the relit look of ARC-RES-2000 and the HD profile in the stage) failed on every run with the same numbers
  (`unstable=92006 unstable-box=17,313-601,799`: 92006 pixels of lit terrain, inside a 584x486 box, a few levels apart, `outside` 0 or 90480 with the third capture
  differing from the first only there): the stage runs the check right after the switch to HD, while the HD frames of the terrain chunks were still
  decoding, so the first capture drew the Legacy chunks and the third the HD ones; a Legacy run, or an HD run whose decodes had ended, passed (so it looked like a
  time of day). Each capture of the check now waits for the visual switch and every HD decode to end (the wait of the HD smokes, printed as
  `ARC-DEV-2294 wall capture waited N frames for HD decodes`; `AREA_WALL_HD_NOT_SETTLED` after 1800 frames) and is taken once two consecutive captures are
  identical; a failing fade compare (`AREA_WALL_FADE_NOT_OBSERVED`) with `ARC_AREA_TRANSITION_CAPTURE` set saves the three captures as `-walls-fail-faded|opaque|again.png`.
- **The cave transition of map 79 (ARC-DEV-1900).** The `frontier=InvalidOperationException` / `stage=Upload` failure right after
  `ARC-WORLD-009 transition` to map 79 (seen 2026-11-13 and 2026-11-14, also in #2058) was most likely the wall-fade check above; those logs kept no
  message, so this is an inference. The check follows that line, its fault carries details after the code
  (`AREA_WALL_FADE_NOT_OBSERVED visible=...`), which the frontier line then printed as the bare exception type, and ARC-DEV-2005 reproduced the pair
  with the prompt strip. ARC-DEV-2005 removed that cause and ARC-DEV-2294 made each capture wait for two identical frames; ten Crash Site runs in a
  row passed on 2026-12-02/03. ARC-DEV-2005's `GRID_OBSERVATION_NONMONOTONIC` ends in the same pair and is told apart by its `observation-fault`
  line. The frontier line now prints a message's leading `AREA_` code when the message ends there or goes on after a space or a colon
  (`SmokeFrontier.Of`, also in a map census's load failure). The `ARC-DEV-2005 frontier-fault` line keeps the methods and the message, cut at
  400 characters and without the folders of a path (ARC-WORLD-6380).
- **Stage boundary reset (ARC-DEV-408, ARC-DEV-1187).** A stage that passes alone and fails after others had a second cause besides the test
  time: what the earlier stages left in the shared session. `TerrainViewerSmokeStageSet` calls `SmokeStageBoundary`
  (`TerrainViewerSmokeStageReset.cs`) at every change of stage in the viewer. The first call with a hero and a session saves a baseline into a
  private save folder (the production save path) and takes the roll sequence's position (`GameSessionOwner.QueryRandom`); every later call
  loads that baseline back through the production quick-load path and prints `ARC-DEV-408 stage-reset PREVIOUS -> NEXT: session(loaded from
  the baseline), random(...)`. The load puts back everything the session holds: the hero (cell, combat mode, life), every NPC and its life
  (a killed or wounded NPC), the party (the barter merchant joins in `life` and in the opening talk; `companion-click` and `ai-follower` need a free
  speaker, `pickpocket` a living one), doors, containers, clocks. The roll sequence is restored after the load (`RestoreRandom`), because a
  load does not give the baseline's position back. Limits: (1) what the viewer holds outside the session (its windows, caches, the world
  map's open state) is not reset; (2) the load runs only while the shown window still holds the baseline's hero cell (a map change or a
  window move by `transfer`, `roundtrip`, `stream` publishes the scene on a later frame, which a stage boundary cannot wait for); then the
  narrow reset runs instead (the hero's combat mode, the hero's cell when it is on the shown map, the party members a stage took in, the roll
  position; the NPCs a stage killed, wounded or moved stay as they are), so a stage that needs the start window runs before the stages that move it; (3) a loaded session is not the fresh
  one in what the viewer computes per frame: the town map's tile under the hero is revealed once per session instance, which cost every
  loaded session one more revision on its first frame (`inv-arrange` counts the revisions of a press), so the baseline takes that reveal
  before it is saved and every load repeats it at once (`RevealWalkedTownMapCell`; it needs the town files open, which is not certain at the very first boundary). A new kind of leak outside the session is one more line in `SmokeStageBoundary`, not a
  change to one stage. `placement-census` also leaves out an NPC that follows the hero (a companion body is not an NPC the host places).
  `ARC_SMOKE_STAGE_RESET=0` (as `--env`) switches the reset off, to tell a leak from a stage's own failure; `=narrow` selects the narrow
  reset only. The boundary also compares the session's game time with the baseline's (ARC-DEV-5001) and prints `clock(+N ms after STAGE)` in the stage-reset line for a stage that moved it: the baseline load puts it back (a clock still moved after a load that ran fails the run with `SMOKE_STAGE_RESET_CLOCK_MOVED`); without the load (`=narrow`, a refused load, a stage off the shown map) nothing restores it and an `ARC-DEV-5001 stage-reset WARNING clock moved` line names the stage. A process stops at its first failing stage, so a leak fixed here can show the next one that was hidden behind it. Before the load the boundary also draws an eye candy part of its own (ARC-DEV-4355): the load must take the replaced session's drawn parts off with it, else the run fails with `ARC-DEV-4355 stage-reset FAIL`.
  **The test clock (ARC-DEV-2259).** The reset does not clear the test clock (`_worldTestTime`): a stage that runs frames itself (`life` and others) leaves it set, and
  while it is set a native smoke's `ProcessWorld` returns at once, so no per-frame step runs between a stage's own frames (the scenery step, which builds the
  loaded session's host and reads the art fields, among them). `object-art` failed only in the `stages-main-alone` chain for that reason (`the view draws
  the new art where the T0 body stood`); the stage now calls `ProcessAreaSceneryAnimation` itself in its settle, as the scenery smokes and `barter`
  do (ARC-DEV-2042). A stage that reads the result of a per-frame viewer step must drive that step itself, never rely on `ProcessWorld` running.
- **A stage waits for a state, not for a time (ARC-DEV-1193).** `bar` failed by chance (`feedback settles to Hover with combat
  still on`) because it waited a fixed 0.15 s after a quick click and then read the button: the panel keeps Down for 80 ms
  counted from the first frame actually drawn, and on a loaded machine that draw comes late (the failing run showed 24 ms since
  the draw after the 150 ms wait; reproduced by keeping every CPU core busy). The stage now polls frames until the expected
  frame shows, up to 2 s, and prints a line when that took 200 ms or more; a Down that never ends still fails. A new stage that
  expects feedback after an input waits for that state the same way; to reproduce a load-dependent failure, run the stage in a loop
  with every core busy.
- **A smoke reads a pointer's effect before the next frame (ARC-UI-3902).** A smoke window is a real window, and its engine
  can take a view's GUI hover, and a held press, away at any frame. No frame runs between a pushed motion and the hover or
  hint check, nor between a press and its release; a look that outlives frames goes to the view itself or to the control's
  own signals (`BarSmokePointer`). A frame is waited for only where the state read is not the GUI's hover (a pane's parts
  following the message mode). To check a new smoke, add for one local run a node whose `_Process` sets the viewport's
  `GuiDisableInput` true and then false in automated runs, run its stage, and remove the node.
- **Every requested stage runs (ARC-DEV-063).** `PASS` means each requested stage ran: a map smoke passes only when
  its log holds the `PASS` line of every stage in its list (`STAGE_PASS` in `tools/local_dev/smoke.py`, checked against
  the viewer's sources by the tests), the whole map battery (`full`, `map` without `--stages`) that of `map` and
  `resources`; a stage the viewer skipped (silently, as the AI stages without a hero, or with a `NONE`/`SKIP` line)
  makes the step `FAIL exit=3` with `FAIL exit=3 stages not run: ...` and up to three of the log's `NONE`/`SKIP`
  lines (the missing stages' own first). A stage whose own `PASS` line is not the whole check also needs the lines of `STAGE_ALSO_PASS` (ARC-DEV-1556): `transfer` needs the carried companion's `PASS` after its own, so a run where no companion joined fails it (ARC-WORLD-6380: and that of the companion whose cast began just before an exit, a window move and a landing; ARC-DEV-5816: and that of the hero's place in its tile over an exit and a load of the other map's save). The battery's other stages may report `NONE` where the map lacks what they
  need (a whole map has no window to stream), so it vouches only for those two. Before
  anything runs: a stage that needs a hero (`map` and the whole battery, `cast`, `turn-based`, `knockdown`, `ranged`,
  `container`, `junk`, `hover`, `barter`, `life`, `floaters`, `ai`, `ai-turn-based`, `foe-begins`, `ai-follower`, `premade`, `pickpocket`, `loot-worn`, `inv-arrange`, `loot-room`, `transfer`, `follower-home` and the rest of `HERO_STAGES` in `tools/local_dev/smoke.py`) gets
  the full chain's hero of that map (`elf-female` on `elven ruins`), else `--hero human-male`, when no `--hero` is
  given, and says so (`SMOKE hero human-male (auto): ...`); with
  `--main-menu` (no hero) it is refused. A menu stage (`menu`, `scene`, `options`, `bar`, `death`, `pad-start`, `start-screen`, `perf-menu`) needs no
  `--main-menu`: it gets its own menu process. The stages the viewer runs only without `map` (`barter`, `menu`, `scene`, `options`, `plants`, `bar`,
  `life`, `floaters`, `death`, `ai`, `guard-witness`, `ai-turn-based`, `foe-begins`, `ai-follower`, `premade`, `hd-text`, `interface-fonts`, `pad`, `pad-map`, `direct-warm`, `scenery-use`, `door-talk`, `stick-door`, `stick-door-inside`, `press-key`, `pad-target`, `pad-target-menu`, `pad-choice`, `pad-covered`, `pad-slots`, `pad-start`, `start-screen`, `pad-turn`, `pad-town`, `stick-walk`, `press-ladder`, `pickpocket`, `loot-worn`, `inv-arrange`, `loot-room`, `wreck`, `altar`, `npc-roof`, `npc-tile`, `npc-wander`, `tile-ghost`, `surround`, `container-click`, `fire-order`, `indoor-fade`, `roof-walls`, `npc-shot`, `npc-throw`, `npc-cast`, `critter-fall`, `raised-body`, `disintegrate`, `companion-click`, `sheet-cycle`, `sheet-tabs`, `fidget`, `please-move`, `walked-offset`, `worldmap-interior`, `wading`, `placement-census`, `hold-hero`, `movement`, `sleep`, `bed`, `bed-blow`, `created-scenery`, `object-art`, `worn-light`, `critter-light`, `eye-light`, `summon-flash`, `summon-wall`, `summon-undead`, `tech-craft`, `tech-products`, `item-aim`, `disarm`, `eat-food`, `perf`, `perf-menu`) get a run of their
  own (step `stages-alone`, or `map-alone`) when `map` is in the list too. The former `healer-talk` and `spirit-talk` stages are the headless `QuestScenarioTalkRealDataTests` ([quest scenarios](quest-scenarios.md), ARC-DEV-4422). The former `kerghan-talk` stage is also a scenario of `QuestScenarioTalkRealDataTests` (ARC-DEV-4758); the movies it asks for are drawn by `movies` and `slides`. `tech-craft` (ARC-DEV-362, technology audit slice T-a) needs the bullets the map's bodies hold, so it runs on the cave: `./arcanum smoke map "crash site cave" --stages tech-craft` (on a map with no bullets of the crafted gun's type it fails with that message; its steps are the helpers of `TerrainViewerTechCraftHarness.cs`). `bed` (ARC-WORLD-1162) runs on the cave (`./arcanum smoke map "crash site cave" --stages bed --hero human-male`): the cave's beds counted by script, a bed with no script refuses (message 8), an occupied one (10), the scripted bed seats the hero and a one-hour rest in it heals twice the ground's, the close empties the bed. `bed-blow` (ARC-COMBAT-2167, `./arcanum smoke map "crash site cave" --stages bed-blow --hero human-male`) seats the cave's living non-companion NPC with the most hit points in a drawn, pickable, attackable cave bed (the occupancy seat and the sleeping flags, as the host's standpoint seat writes them), has the hero in combat mode Alt-click the bed from a neighbouring cell, and checks the hero's first blow takes the sleeper out of the bed (the occupied frame goes) and strikes it through the combat path with the check modifier -30, then that the next blow goes the object path on the empty bed (no second critter strike, the goal goes on; the bed's damage changes unless the data makes it invulnerable, as the cave's is, where the object path itself is all that is observed); NONE without a reachable bed or a living NPC with combat values. `tech-products` (ARC-MAGIC-051, technology audit slice T-s) is `tech-craft`'s sibling on the same cave (`./arcanum smoke map "crash site cave" --stages tech-products`): it buys Therapeutics degrees 1 and 2 and Chemistry degree 1, assembles their first records, eats the two stat potions (the hero's effect list grows, record 158 adds +2 strength), uses the poison on a living NPC through the item cursor, reads the module's found schematic documents of those two disciplines through the inventory's Read button (each registers and is destroyed, a second copy of a known one is kept) and assembles the first found record the hero's expertise reaches from the window's Found tab, buys intelligence and Electric degrees up to 6, assembles the power cells (Chemistry degree 2), the powered shield (Electric degree 3: worn, its 15 s deferred call takes one cell and schedules the next) and the maintained armour (degree 6, record 168: a cell a tick), has the cave NPC assemble a learned record from its own list into its own list through the window queued the way the dialog's `su` queues it (the stage gives that NPC a Herbology degree and intelligence 8: the cave's NPCs have no degree, so this shows the window and session path for a crafter, not a real crafter), throws an assembled Explosives degree-1 grenade (record 219) at the cave NPC (a flight that lands off the tile is aimed again, up to three grenades; the item event starts the run and a cave NPC is damaged or resists), and F7/F8 keep effects, items, worn items, cells and the NPC's list (same harness helpers; it needs a living NPC in the cave). `take-return` (ARC-WORLD-3122; the Crash Site, `--hero` and `--debug-mode`, own process) takes ground items and loots body items, gives one to a living NPC, goes through a map exit and back twice and moves the window away and back through the world map; the taken items must stay hidden, unpickable and off the session's ground. `item-aim` (ARC-DEV-365, technology audit slice T-g) opens the item cursor with a script trap device from the use icon and presses a tile (goal 41) and an NPC (goal 39); it needs a hero and a map with a living NPC. `disarm` (ARC-SKILLS-1156, E6-a second half) arms the hotkey bar's Disarm traps entry (skill cursor, interface mode 2), presses a container the stage makes trapped (the native script 30001 written as a map change) with the trap unknown (nothing rolled) and known (a fated press removes it); it needs a hero and a map with a container drawn in its window (NONE without one, or when the content's script 30001 is no trap script). A run whose stages include `debug-travel`, `follower-far` or `inv-carry`
  starts the viewer with `--debug-mode` (the stage needs the debug mode, ARC-DEV-050; ARC-WORLD-120).
- **The `launcher` stage (ARC-DEV-3447)** runs the launcher screen's native smoke from source: the viewer gets no input
  arguments, only `--native-smoke --launcher`, and the step's own `LAUNCHER_SETTINGS_TEST_PATH` file does not exist yet,
  so it detects the game folder as a player's first start does (at `GameFolderLocator`'s fixed candidates, not the
  configured inputs: with no game there the stage fails) and the focus guard applies as for every window run. Its start
  line is `ARC-UI-014 launcher open reason=Requested`. The step asks the viewer for `launcher,menu` and passes only with
  both `ARC-UI-014 native-smoke launcher PASS` and `ARC-UI-011 native-smoke main menu PASS`, so Play really started the
  game. It is a process of its own, takes no `--map` or `--sector` of another place and no `ARC_SMOKE_MODULE`, and is in the
  `core` zone, so `smoke pr --auto` runs it for any launcher screen change.
- **The `sheet-tabs` stage (ARC-UI-4560)** draws the three tabs of the hero's sheet (arts 34, 35, 36) idle, hovered and
  pressed with the HD option on, over a synthetic kit of the character window's parts alone, so it needs no HD pack and no
  baked kit. In each state the redraw must lay the tab's kit face, symbol, overlay of that state and ring
  (`SheetTabLook`) and show each layer's own colour; a state drawn from the pack's frame fails. The control, a set
  without one symbol (the window falls back whole), must be found faulty in all nine. One redraw under a content-scale stretch of 5/6 checks that each ring's corner stays on a
  whole device pixel and its opening on the dome (ARC-UI-4561). It is in `core`, so `smoke pr --auto`
  runs it for any viewer or presentation change, and is portable: it adds seconds to a running process. The kit smoke of
  the `bar` stage makes the same check at every size (`CheckKitSheetTabStatesAsync`).
- **Stage configurations and grouping (ARC-DEV-391).** A viewer process fixes its map, start sector, hero, main menu and
  debug mode at launch, so only stages with the same configuration share a process. `STAGE_NEEDS` in
  `tools/local_dev/smoke.py` is the one table that says which configuration each of the viewer's stages runs in (default
  map and sector; whether another map or sector fails it, so `only_map`/`only_sector`; main menu, debug mode; a process of
  its own; portable). `--stages` reads it: with no `--map`, `--sector` or `--main-menu` each stage gets its own
  configuration, the stages are grouped into the fewest processes (one per configuration, in order of first appearance;
  the step is named `stages-main`, `stages-wild`, `stages-town`, `stages-shrine`, `stages-crash-site-cave` ... when there
  are several, `stages` when there is one), a *portable* stage (`map`, `resources`, `report`, `knockdown`, `inv-arrange`,
  `created-*`, `stun-stand`, `summon-*`, `disarm`, `sheet-tabs`) rides in a process that already exists on its map (else it gets one), and the stages that end a game,
  measure a fresh process or run long (the menu family, `walk`, `census`, `container-click`, `perf`,
  and the rest of the table in [the steps of a full set](#steps-of-a-full-set-arc-dev-5513)) each get a process of
  their own (`stages-main-walk`). `--map`, `--sector` and `--main-menu` pin that dimension for every stage; a pinned
  value a stage cannot pass in is refused before anything waits for the queue (`stage plants does not run at --sector
  1452,1291: it needs map ... at sector 1384,239`), and so is `--main-menu` with a stage that needs a hero or a session.
  `--no-config-check` runs the request as given (the grouping stays). The table holds only what is known: where a stage
  was only seen to pass in one place its default is that place and another one is not refused. `junk` runs on the
  ruins (the main map has no container with two items), `critter-light` on `tulla interior - battle - conveyance` (an NPC
  there carries a light; `NONE` on the main map, the town, the ruins and the cave), `walked-offset` on `crematorium-lev 1` (an NPC there has a pixel offset), `worldmap-interior` on the same map of Tulla as `critter-light` (a map with an area that is not the start map and has no town map; it ends on the start map). A new stage needs a row
  (the tests fail without one) and one line of its own in each list that names it, beside the stage it is most like and not at the end, so that two branches that each add a stage merge; the zones below are built on this table.
- **Stage times (ARC-DEV-399, Q3 of the diagnosis).** The viewer's map smoke times each stage it runs
  (`TerrainViewerSmokeStageSet`: the chain's own question "does this stage run" is the stage's start, the next one its end) and prints
  `ARC-DEV-399 stage-time NAME ms=N` as each ends (a failing run prints the interrupted stage's too; a whole-battery run with no
  `--stages` times its `map`, `resources`, `transfer`, `roundtrip`, `stream` and `worldmap` parts, `map` being about eighty sub-smokes in one). After
  each step the runner (`tools/local_dev/smoke_history.py`) reads those lines from the step's log and appends one line to
  `smoke-stages.jsonl` in the launch queue's folder, next to `history.jsonl` and keyed by the same ticket number (`seq`): the step
  name, kind, checkout, the requested stages, `stageMs` (each stage's milliseconds in run order), `waitSeconds` (enqueue to start:
  the queue wait), `ranSeconds`, `outsideStagesSeconds` (the process start, the map load and the exit, which no stage clock covers),
  the exit code, and for a failed step `failure` (ARC-DEV-3170): at most 3 lines of at most 200 characters saying why (from the log's
  first `FAIL` line, else its first error line, else its last lines; for a run that exited 0, the stages without a PASS line; a timeout or a failed start is named on
  the first of them), with the home folder written as `~`; it stays when the log itself is removed ([old logs are pruned](#quiet-output-arc-dev-037)). The summary of `./arcanum smoke` prints the same as `SMOKE times`; `python3 -B -m tools.local_dev.smoke_history [N]`
  prints the last N recorded steps. The queue itself (`run_queue.py`) and its `history.jsonl` are unchanged (its labels stay
  `smoke STEP-NAME`; the stage list lives in this file), and a failure to write the record is a note, never a failed smoke. The
  file keeps the newest 5,000 lines once it passes 2 MB. `stages` lists the requested stages (for a battery run the PASS names the step requires), `stageMs` the parts the viewer timed, so
  for a battery step the two differ; a stage's clock also holds the short work after it up to the next stage's start; a step stopped by a timeout or a signal prints no stage times (`stageMs` is empty). Only the map smokes print stage times: the Crash Site smoke, the self-test, the build and the import show their
  wait and run time only.
- **Smoke zones (ARC-DEV-396).** Option A of the smoke speed diagnosis (ARC-DEV-384, deleted),
  in `tools/local_dev/smoke_zones.py`. A zone is a set of stages a change can break together: `core` is every cheap stage (every
  stage no heavy zone holds, so a stage the viewer gains lands there until a heavy zone claims it; grouped by configuration into
  24 processes, ARC-DEV-5513), and the heavy zones are `walk` (the stage `walk`, a stub of about 5 seconds since ARC-DEV-4445, with or without `--all`; the whole route is the headless `QuestScenarioWindowWalkRealDataTests`, ARC-DEV-4490), `container-click`
  (the stage of that name, under a minute as a sample since ARC-DEV-4417, about 10 with `--all`), `crash-site` (the Crash Site smoke, not a stage) and `census` (the stage `census`, a windowed sample of three maps; the whole catalogue runs headless in `AreaMapCensusRealDataTests`, opt-in `DAT_ROOT`, ARC-DEV-4416).
  `--zones core,walk` runs those; `complete` stands for all of them and runs what `./arcanum smoke complete` runs: the Crash Site
  smoke and the batteries of `full`, then every stage but `map` and `resources` (the batteries vouch for those) grouped as
  usual, the heavy stages last, then `menu-hd`, the menu stage again with the
  [HD readbacks](../rendering/terrain-viewer.md#hd-readbacks-of-the-menu-windows-arc-dev-2293) on the installed HD pack
  (ARC-DEV-3836; skipped with a line when no pack is installed). That is what `./arcanum daily` runs, so the daily run now checks every stage the viewer accepts
  (before, 15 of 76), and a stage that fails on main (see the known failures) blocks the day's packages as any failure does.
  `--zones` and `--stages` combine (the union); `--map`, `--hero`, `--sector`, `--main-menu` and `--env` go with `--stages` only: with zones
  chosen they apply to the `--stages` group (its own step `stages`) and the zones' stages keep their configurations (step `zones-...`);
  without `--stages`, or with `complete`, they are refused. The batteries of `complete` vouch only for `map` and `resources`, so the
  other stages they also run (`cast`, `ranged`, ...) run again in their groups.
  **`--retry`** (ARC-DEV-396; default on for `complete` and for the zone `complete`, off for other `pr` runs; not after a viewer that did not start, exit 125): a viewer process ends at its first failing stage, so the
  stages after it never ran, and a stage can fail only because of what the stages before it left behind (the 2026-11-11 daily run:
  `ai-cast` and `npc-door` failed in their groups and passed alone). With `--retry`, a failed stage process is followed by one
  process per unfinished stage (steps `STEP-retry-STAGE`; the failing stage included); the summary says `passes alone, so it fails
  only after the other stages of STEP` or `fails alone too`. The failed step stays failed
  unless every unfinished stage passed alone: then it is **order-dependent** (owner decision 2026-11-12), the summary shows it as
  `ORDER` with an `order-dependent:` line naming the step and its stages, the run and `./arcanum daily` pass (the daily report adds
  `smoke order-dependent ...` for a fix thread, and no package is blocked), and the final line says `(N order-dependent, each stage
  passes alone)`. A stage that fails alone too, a group that timed out (exit 124) and a failure with nothing unfinished still fail the run as before; the
  `map-smoke` line of BUILD.txt then ends with `order-dependent (STEP)`. No stage goes
  unchecked behind a failure and an order-dependent stage is named.
  **`--auto`** reads the diff: the merge base with `--base` (default `origin/main`; fetch first) to the working tree, untracked
  files included, and picks the zones by the table `TRIGGERS` (all matching rows of a path, as a union; a "no smoke" row such as `tests/` or
  `experiments/` beats the generic project-file rows `*.csproj`, `*.sln`, `*.props`, `*.tscn` and the lock files): ordinary game and
  viewer code (`src/Arcanum.Simulation|Session|World|Presentation|Scripting|Input|Godot`, `tools/terrain-viewer`) selects `core`, the files of a
  heavy zone add that zone (route, movement, residency, window load and hero walk files: `walk`; picking, hover, roofs, locks and
  container loot: `container-click`; the Crash Site profile, transitions, portals and area start: `crash-site`; the census stage
  and the map row readers: `census`), a file of the shared data readers, the shared folders of the presentation, the save schema (`GameSaveLibrary`,
  `GameSessionSnapshot*`), the render and shared UI files or a project, package or build file selects `complete`, and so does a
  file no row names (a missing row is a safe miss, never a silent skip; at a PR `complete` runs as core + the Crash Site smoke, see the PR floor below). A file no smoke can cover (documents, unit tests, research,
  HD, oracle and inspect tools, the launcher tooling but the runner itself, the HD review viewer) selects nothing; a diff of
  such files prints `no smoke zone covers this diff` and the run passes without building anything. The viewer's start and stage
  dispatch file and its stage list file also hold shared logic, so for them a change to a line that is more than a stage's
  registration adds `complete` or `walk`. `--auto` prints each zone with the files that chose it (the three first), the PR report
  names the zones (the last line `SMOKE zones: ...`), `--crash-site` and `--stages` add to them, and `--dry-run` shows the
  plan. A click or walk change still runs `--stages map` and `smoke self-test` as before (`core` holds `map`; the self-test is its
  own target). A new heavy stage or a new path gets a row in `TRIGGERS` in the same PR (the tests check that every row matches a
  tracked file and that every stage is in exactly one zone).
  **A file split out of another one** names it in a comment line of its own, `// smoke zones: as src/Arcanum.Godot/Maps/TerrainViewerArea.cs`
  (one line for each origin), and then selects what that file selects besides its own rows (ARC-DEV-5895). `test_zone_origins.py`, one
  of the `mac-tests`, reads the diff against `origin/main` and fails for a new client or session file that took its lines from a
  file with more zones than `core` and does not select them. A row that names a file holds in every subfolder of the row's folder, so moving
  a file into a topic folder changes no zone; when an origin is gone, the file gets rows of its own.
- **Known failures on main (ARC-DEV-391).** `tools/local_dev/smoke_known_failures.json` lists failures seen on clean
  `origin/main`: the stage (or `crash-site`), a regex for the line its log holds, the owning task (`ARC-TYPE-NNN` or
  `unassigned`) and the day. A failed step whose requested stage did not pass and whose log holds that line is reported
  `known on main, not this PR` (with the task), and the summary adds `only known failures on main` when every missing stage is
  listed; the step and the run still fail and the exit code is the same, so the PR report names the stage as a known
  failure and goes on ([smoke scope](tasks.md#smoke-scope)). A failure with another line, or another stage failing beside
  it, is not hidden. Add an entry only for a failure seen on clean main with its exact log line, and delete it in the PR
  that fixes the failure.
- **`npc-door` failed once in a `pr --auto` run (ARC-DEV-4523, known flake, cause not found).** On 2026-12-11 the stage
  failed once, reported as a Godot teardown error, in a run of #4419 (PR #4520) and passed alone and in the rerun (47/47). The log
  was rotated out of `run-logs/` (200 files) before it was read, so the first error is not known. What was checked: the stage
  already has a Godot process of its own (`own=True` in `STAGE_NEEDS`, so no stage of its group leaves state in its process, and
  the stage before it in the step order is another process); ten runs of `smoke pr --stages npc-resident,saved-runs,npc-door`
  through the queue (the stages that run before it in the town group) gave 10 passes, each log ending in
  `engine teardown background=0 left=0`, and the 138 teardown lines of the retained logs show no unfinished work at
  exit. The queue journal holds three `npc-door` steps with exit 143 (SIGTERM, 2026-12-11, 59 to 92 s, no stage time
  recorded): a stopped run, not a teardown crash (six other steps, five of other stages and one dotnet, ended 143 the same day; the stage is the longest
  window stage, about 70 s, so a stop may meet it more often). A recurrence is not retried by hand: read its run log at once
  (`run-logs/run-<ticket>-window.log`, the first error and the lines after the last `PASS`), and if it ends in a crash with a
  Godot type's `Finalize` the runner has already rerun the step once (ARC-DEV-2412); then file the log's first error
  with the stage order. Until then the stage may fail once without a regression and is named in the PR, not investigated.
  Since ARC-DEV-4734 the stage is retired: its observation is `QuestScenarioNpcDoorRealDataTests` (headless, no Godot process,
  so a teardown crash cannot fail it); the note stays for the record of the flake.
- **Targets of the combat stages (ARC-DEV-089).** The stages that fight an NPC (`attack` in `map`, `cast`, `ai`) do not take the
  map's weakest NPC blindly: they take the first one (weakest first, at most 24 tried) the hero can stand next to and, with the hero placed there,
  see (`AreaSmokeFightableStartAsync`: a roof-covered or walled-in NPC is skipped; `attack` also skips one the hero has no way to and `cast` one it has no line of fire to, and each fails when it sees some but reaches none), and print `NO-TARGET` when none is, which the battery tolerates (so a regression that hides every target shows only in a `--stages` run, which reports the stage as not run; a limit). A stage
  whose content is the Crash Site's (`wreck`, `altar`: Virgil's home and a script tile) prints `NONE` in any other window, not a failure; asked for with
  `--stages` on such a window the runner reports it as not run. `ai-follower` takes the first speaker of the map that can heal with the skill and fight (not undead, mechanical, invulnerable or nigh-invulnerable: the original's heal skill check and danger setter refuse those, ARC-DEV-129) and prints `NO-FOLLOWER` when there is none (the unlit mine `bessietoonesmine-fixed` has only an undead, invulnerable speaker), which a `--stages` run reports as not run. Its last part (ARC-AI-1622) force-joins the first living NPC without a dialog script that has combat values (what Dominate Will does) and requires it to be a group companion the AI host runs that walks up to the hero; it prints `ARC-AI-1622 native-smoke ai-led-npc NONE` when the map has no such NPC. The AI stages put the hero's life back at their end, a dead hero resurrected, so a stage after them never starts with a dead hero. The viewer's `HoverPointAsync` scans only the screen rectangle of the body (its T0 command and the moving command drawn for it).
- **The Crash Site smoke** is the viewer's pinned Crash Site exterior regression (`--mode area` without
  `--area-map`, with the ARC-WORLD-009 cave input, so it also goes into the cave and back), with `--hero dwarf-male`;
  it needs the pinned Crash Site inputs that `./arcanum setup` recorded.
- **Steps.** Each step is its own quiet run of the [launch queue](#launch-queue-arc-dev-033) from this checkout: the
  viewer build (`dotnet restore` and `build` of `tools/terrain-viewer/Godot/Arcanum.TerrainViewer.Tools.sln`, kind
  `dotnet`; `--no-build` skips it when the checkout's viewer is already built), a project import (kind `quick`, beside the Godot slot)
  when the project was never imported (no `.godot` folder), then each smoke as a `window` run (the self-test with
  `--headless` as a `quick` run). The viewer arguments come from the launcher configuration
  (`launch.map_arguments`, `launch.terrain_arguments`), as for `./arcanum map`.
- **Start check.** A smoke's start line is the viewer's `ARC-DEV-059 viewer start mode=area map=NAME
  main-menu=B smoke=True` with the intended map (`-` for the Crash Site smoke) given as `--expect`
  ([start check](#the-launchers-start-check-arc-dev-059)), so a viewer that started another map, or not as a smoke,
  fails its start (exit 125); the self-test keeps the default start lines.
- **Own settings and environment.** Each smoke gets its own folder in a fresh `arcanum-smoke-*` folder under the system
  temporary folder, with every settings file pointed into it (`ALWAYS_RUN`, `AUDIO_VOLUMES`, `GAME_SETTINGS`,
  `LAUNCHER_SETTINGS`, `WORLD_DIAGNOSTIC_SETTINGS`, `WORLD_DIAGNOSTIC_ZOOM` `_TEST_PATH`); the
  folder is removed after every run, also a failed or stopped one ([ARC-DEV-6400](local-data.md#our-entries-in-the-temporary-folder-arc-dev-6400)), and kept only with `--keep-settings`
  (as `arcanum-smoke-kept-*`; its user removes it); the viewer's own temporary files lie in it too (`ARCANUM_VIEWER_TEMP`). The owner's variables
  (`DAT_ROOT`, `ARC_*`, `ARCANUM_*` except the queue's own, the settings paths) are dropped from the viewer's
  environment, and Godot starts as `godot_canonical` does (the sentinel, the pinned SDK, a plain `PATH`). `--env
  NAME=VALUE` adds one variable (a capture or probe switch) to the stages' smoke (not `PATH`, `DOTNET_ROOT`, `HOME`,
  `GODOT`, the stage list or the settings paths).
- **Census captures** (ARC-UI-2489, the windows of the [Steamwoven interface census](../ui/steamwoven-interface-census.md#screenshots); each is a
  local PNG through `--env`, never committed; run with `--env ARC_AREA_WINDOW_ART=legacy` and the HD option off for the Original look; all but
  the cursor sheet read the viewport, so the smoke's diagnostic text overlay is in the frame):

  | Window | Switch | Stage and configuration | File |
  | --- | --- | --- | --- |
  | H10 load indicator (clock art 601 on the load screen) | `ARC_AREA_LOAD_SCREEN_CAPTURE=PATH.png` | `transfer` (hero, main map); saves only while the load is still going, else prints `load screen capture skipped`. In the `menu` stage the same switch saves the "Last Save" screen and the list load's standing window (ARC-UI-3503) | `PATH.png`; `menu`: `PATH.png`, `PATH-list.png` |
  | H13 cursors | `ARC_AREA_CURSOR_CAPTURE=PATH.png` | `hover` (hero, main map); the cursor art sheet composed from the game's art (the framebuffer holds no cursors): one row per art, its frames left to right, a red cross on each hot point; prints `cursor sheet NONE` without the game folder | `PATH.png` |
  | H14 hidden-interface compact UI | `ARC_AREA_LIFE_CAPTURE=PREFIX` | `life` (hero, main map); the bars off, only the compact life panel | `PREFIX-compact.png` |
  | Explosive Decoy | `ARC_AREA_DECOY_CAPTURE=PREFIX` | `created-critter` (hero, main map); the thrown item on the ground, the decoy among three people, its blast, what is left | `PREFIX-item.png`, `PREFIX-decoy.png`, `PREFIX-blast.png`, `PREFIX-spent.png` |
  | Illuminated Decoy | `ARC_AREA_LIT_DECOY_CAPTURE=PREFIX` | `created-critter` (hero, main map), at a night hour; the item on the ground, the decoy as a companion with its light, the same after a walk | `PREFIX-item.png`, `PREFIX-decoy.png`, `PREFIX-walked.png` |
  | G04 See Contents (mode 4) | `ARC_AREA_CONTENTS_CAPTURE=PATH.png` | `item-aim` (hero, `--sector 1409,1314`, the town); the Identify-container step; nothing saved, silently, when the town has no container or the window is not in the art look (run with `ARC_AREA_WINDOW_ART=legacy`) | `PATH.png` |
  | G10 NPC character sheet of the dialog | `ARC_AREA_SHEET_CAPTURE=PATH.png` | `map` (hero, main map; not together with `bar`, which reads the same variable as a folder) | `PATH-npc.png`, `PATH-npc-spells.png`, `PATH-npc-schemes.png` |
  | M02 single-player menu, M03 new-game menu | `ARC_AREA_MENU_CAPTURE=PATH.png` | `menu` (`--main-menu`, main map) | `PATH.png` (main window), `PATH-before.png`, `PATH-single.png`, `PATH-newgame.png` |
  | M11 quit box | `ARC_AREA_QUIT_CAPTURE=PATH.png` | `scene` (`--main-menu`, `--map "crematorium-lev 1"`) | `PATH.png` |

- **Limits.** A whole map battery (`full`, `map` without `--stages`) may run 60 minutes, any other step the queue's
  default for its kind (30 for a smoke).
- **Result.** A failed smoke does not stop the chain; a failed build or import, or a stopped run, does. Each step
  prints the queue's `PASS`/`FAIL` lines with its log, then `SMOKE summary` lists every step (`PASS exit=0` or
  `FAIL exit=E`, and the steps not run) and the last line is `SMOKE PASS N of N steps passed` or `SMOKE FAIL ...`, which ends with
  ` - STEP: REASON` of the first failed step (the same lines as `failure` above, so output filtered to this line still says why);
  the exit is 0 only when every step passed. `--dry-run` prints each step's command and start line and runs nothing
  (it still checks the stage names and the configured inputs). Run `./arcanum smoke` on its own, never inside
  `./arcanum run` (it refuses: each smoke takes its own place and checks its own start).
- **Godot** is `/Applications/Godot_mono.app/Contents/MacOS/Godot`, or `$GODOT`. The import writes a
  `NAME.cs.uid` beside every viewer script that lacks one; every script's file is tracked
  ([Godot script ids](#godot-script-ids-arc-dev-3837)), so an import of a clean checkout leaves `git status` clean.

Measured speed of the smoke runner, the queue and each stage, and the options for faster runs and per-task zones: the smoke speed diagnosis (ARC-DEV-384, deleted); its results are the sections above.

- **PR floor check (ARC-DEV-2223, owner decision 2026-11-15).** `./arcanum smoke verify-pr [--base REF]` (`tools/local_dev/smoke_verify.py`)
  starts no smoke and needs no Godot or queue place: it takes the diff against the merge base with `origin/main` (fetch first), selects the
  zones as `pr --auto` does and lists the units a PR must have run: each stage of each zone (`core` is every cheap stage), the Crash Site
  smoke when `crash-site` is selected, and for click or walk files (the `walk` and `container-click` rows) the `map` stage and `smoke
  self-test`. `complete` is taken as **core + the Crash Site smoke** at a PR (also in `pr --auto` itself: it runs those two, while `--zones
  complete` by hand still runs everything); the heavy zones and the map batteries are the daily build's (the [rolling main smoke](#rolling-smoke-on-main-arc-dev-2226)
  runs `core` on `origin/main` every couple of hours). It reads `smoke-stages.jsonl` of the queue folder. Each step's line there now holds `asked` (the stages the step
  was asked for; a battery asks for none) and `tree`, the git tree hash of the checkout's working files when the step ended (HEAD plus every
  changed and untracked file, made in a private temporary index, the real index untouched). Both that hash and the `--auto` diff name the checkout as git's working tree (ARC-DEV-3831: on 2026-12-03
  a `core.worktree` leaked into the config the worktrees share by a test run with repository variables, fixed by ARC-DEV-3829,
  made steps of several checkouts record one other folder's tree). A unit has a passing run when a step of this
  checkout ended with exit 0 and asked for the stage (or is the step `crash-site` or `self-test`) and its `tree` (taken when the step started)
  equals the current one, or no file that chose a zone differs between the two trees (a merge of main or an edited document or test does not
  void a run; a change to a file that selected a zone does). A step that failed only with failures of `smoke_known_failures.json`
  (`knownOnly` in the line) counts, with a note to name it in the PR; the stages a failed process still passed before it stopped (`passed`) count, so a failure in the middle of a group voids only the failing stage and the ones after it (run `pr --auto --retry` to run those one to a process; a stage that fails only after others, as `object-art` in #2015, then shows as `order-dependent` and passes alone); a pinned run (`custom`: `--map`, `--hero`, `--sector`, `--main-menu`,
  `--env`, `--no-config-check`, `smoke map NAME`) never counts, since it is not the stage on its own configuration. A battery step (`full`,
  `complete`) asked for `map` and `resources`, so it counts for those two. A step of the journal without `tree` (older lines) does not count. A path no `TRIGGERS` row names selects `complete` (fail closed) and
  is named in the output of both `pr --auto` and `verify-pr`. Exit 0 prints `SMOKE verify-pr PASS`; exit 1 lists the missing or stale units
  (first twelve) and what to run, for the smoke units `./arcanum smoke pr --auto --missing`; exit 2 is a git or stage-list error. For a diff that is not docs-only it also names the
  holder of the [merge turn](tasks.md#merge-turn) and exits 1 while another checkout holds it (ARC-DEV-5841), and
  requires the root .NET, viewer and tooling tests, the self-tests and `docs_check.py` of exactly HEAD from [GitHub](#tests-on-github-arc-dev-5855) (ARC-DEV-5855) and
  `smoke mac-tests` on these files (ARC-DEV-5856). It also fails on a new comment that begins with a task code and on a raised number of the
  [code structure's list](../architecture/code-structure.md). Threads run it before every code merge ([PR floor](tasks.md#smoke-scope)).
- **Only what is missing** (owner decision 2027-01-01): `./arcanum smoke pr --auto --missing [--base REF]` runs exactly the stages, the Crash
  Site smoke and the windowed self-test `verify-pr` would name as missing or stale for this checkout, in the processes each stage needs (one
  function for both: `smoke_verify.smoke_report`, `unpassed`). It asks neither GitHub nor the merge turn. With nothing left it starts no process, not
  even the build, and prints `SMOKE PASS nothing to run: no smoke unit of this diff is missing or stale`. When the runs cannot be read it runs
  every unit the diff requires, and when the diff cannot be read either, every zone: an error never makes the run smaller. It takes no
  `--stages`, `--zones`, `--crash-site`, `--all` or pinned configuration; `--dry-run` shows the plan. Use: [merge turn](tasks.md#merge-turn).

#### Viewer tests gate (ARC-DEV-4303)

`./arcanum smoke viewer-tests` (`tools/local_dev/viewer_tests.py`) runs `dotnet test` with `--filter "TestCategory!=RealData"` over `tests/Arcanum.World.Tests`,
`tests/Arcanum.Presentation.Tests` and `tests/Arcanum.TerrainViewer.Tests` through the `dotnet` queue (about 2 min, build included) and writes one line to the same journal as the smoke
steps (step `viewer-tests`, with the working-tree hash it started on). `smoke verify-pr` then also requires, for a diff that touches
a project folder the three test projects reference (derived, ARC-DEV-4306: `viewer_tests.project_folders` parses the `ProjectReference` items of their `.csproj` files, transitively, so today `Arcanum.Data`, `Simulation`, `Scripting`, `Session`, `Input`, `Executable`, `World`, `Presentation` and the tool code), one of the three test projects, `src/Arcanum.Godot/` or `tools/terrain-viewer/` (the last two are listed by hand, the tests do not reference them), or a shared build input (`global.json`, `Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`; the `packages.lock.json` files sit in the project folders), GitHub's green run of HEAD ([tests on GitHub](#tests-on-github-arc-dev-5855), the normal way since ARC-DEV-5855) or a passing line of this
checkout on the files as they are (a run stands until one of those gated files or a file that chose a smoke zone changes, like a smoke run; a failed run never counts
and the known-failure list does not apply). The cost per PR is that one run, only when those paths change; a docs-only or `tools/local_dev` PR does not trigger it. A new project reference widens the trigger by itself. A reference that does not resolve fails closed: every diff then requires the run and `verify-pr` names the broken reference. Why: five viewer tests
failed on main after a change to `AreaScriptFloat` because their project was then outside the root solution (#4301, #4303; ARC-DEV-4426 moved
most of them into the root solution's World and Presentation test projects).

#### Checks on the installed data (ARC-DEV-5365)

`./arcanum smoke data-checks` (`tools/local_dev/data_checks.py`) runs the generated quest and dialog checks, the headless quest scenarios and the real-data tests of the `ARC_AREA_*` and `ARC_CAVE_*` inputs (`python3 -B -m tools.local_dev.data_checks --area` runs only those) on the installed game through the `dotnet` queue; `./arcanum daily` runs it, `verify-pr`
does not ask for it. Verdict, known failures and run times: [the regular run](completability-checks.md#the-regular-run-arc-dev-5365). Tests: `tools.local_dev.test_data_checks`.

Tests: `python3 -B -m unittest tools.local_dev.test_smoke` (the stage names from the viewer, the per-PR and full plans,
the settings folders and dropped variables, the start lines, the chain going on after a failure and ending on a failed
build or a stopped run, the stage table, the grouping and the early error, the known failures file, the launcher command) and
`tools.local_dev.test_smoke_zones` (the zone table, the trigger rows, the selection from a diff, the zone and complete plans) and
`tools.local_dev.test_smoke_verify` (the floor check: a missing stage, a run on older files, an unmapped path, the complete selection, the self-test rule, the working-tree hash in a real temporary repository).

## Timing probe and the `perf` stages (ARC-DEV-367)

The standing probe of the performance diagnosis (O10 of [load time and window responsiveness](../project/status/tools.md)):
`PerfProbe` in `src/Arcanum.World/Diagnostics/PerfProbe.cs`, godot-free so the load worker and the viewer use the same one. It measures; it is not
a budget or a regression gate. Other optimisations are shown with it: run before and after, compare the lines.

- **Switch.** Off by default (a call is a flag test, a lap allocates one small object, nothing is printed). On with `ARC_PERF_PROBE=1` (a player's or a
  `./arcanum map` run, or `--env ARC_PERF_PROBE=1` on a smoke) or when the stage list names `perf` or `perf-menu`.
- **API.** `PerfProbe.Mark("name")` (a point in time), `using (PerfProbe.Span("name")) ...` (milliseconds, the managed bytes the
  thread allocated and the gen0/gen1/gen2 collections inside it), `PerfProbe.Measure(name, work)`, and `PerfProbe.Lap("group")` with
  `lap.Step("a")` for consecutive steps (a span `group.a`, `group.b`, ... and one `group`). Names are dotted.
- **Lines** (grep `ARC-DEV-367 perf` in the run's log): `mark name=N t=MS` and `span name=N ms=MS alloc-kib=KIB gc=G0/G1/G2 t=MS`;
  `t` is milliseconds since the process started. The funnel is instrumented: `load.begin`, `load.worker.{stack,plan,transitions,open,
  read,actor,lighting,verify,scene}` and `load.worker` (the worker, a map load), `load.decoded`, `publish.{checks,state,transitions,
  conversations,companions,binders,ambient,hero-body,selection,menu}` inside `load.publish` (the main thread), `load.first-frame`
  (the first frame drawn after a publication), `window.open.MODE` (the interface stack's opener, the panel's own open included),
  `menu.open`, `menu.open.WINDOW`, `menu.first-frame`, `game.new`, `game.load`, `window.open.SaveList`.
  ARC-DEV-380 adds the laps inside the publication's selection step, printed for the first selection after a scene publication: `selection.{ambient,walls,roofs,combat,ground,portals,moving,canvas}`,
  `canvas.publish.{chunks,upright,index,view}` (a new plan) and `canvas.view.{cull,chunks,upload,hd,items}` (its first view): the canvas's own work; `roofs.{bind,follow,publish}`, `walls.{bind,recalc}`,
  `hero-swap.{upload,profile,plan,select}` (the body swap, not the selection it triggers) and `ground.{stamp,frames,busted,extra-art,items,blood,created,critters}` (each time the ground bodies are
  computed from nothing, so also after a reset; a step names the region that follows it, so a first open of the extra art inside a busted-object loop counts under `busted`).
  ARC-RENDER-5116 adds `companions.{portals,fallen,unbind,portraits,party,visitors,bind,living,frames,levels,portraits-again,print}` (the publication's companion binding) and `visitors.{led,here,created}` (its visitor bodies); the publication's coverage checks run on a worker task after `load.worker` and before `load.decoded` (no span of their own), so `publish.checks` is only the generation check.
  ARC-RENDER-5117 adds `clear.{lifecycle,session,overlays,canvas,art,cache}` and `clear` (the scene clear before a publication, a window swap's too), `ai.rebind` (the AI host's rebind to a new window's scene) and `fallen.load` / `created-art.load` (one fallen-pose or created-critter body load; both read the held archives of `AreaArtArchives`, so an archive's directory is parsed once, not per load).
  ARC-RENDER-3458 adds `load.prepared` (the parts of the publication that follow from the load alone: body lookups, speakers, inventory seed, portals, transfer tables: `AreaPublishPrepared`; and the hero's ground indexes, `AreaHeroGround`), printed by the worker task after `load.worker`; the publication takes them over, so `companions.frames`, `companions.portals`, `transitions.{companion-templates,inventory,transfers}` no longer build them, and `companions.portraits` no longer indexes the terrain.
- **`perf`** (a hero stage, own run; needs a window with a map exit: the Crash Site window has none, so
  `./arcanum smoke pr --stages perf --sector 1409,1314`): `startup` (process to load begin, worker, publication and first frame),
  one `window` line per open of each window key I C L T W M, six each through the production key route (`open-sync` is the key's
  call, `to-first-frame` runs to the end of the next drawn frame; iteration 0 is the cold open, 1-5 are warm) and a `windows` line
  per key with the cold values and the warm medians, then `map-change` for a trip out through an exit and back (`total`, the worker,
  the publication and load begin to first frame). `PASS` means every measurement was taken: a window that did not open or a window
  without an exit fails it. `total` of a map change includes the stage's own placing, click and waiting for the use to be accepted
  (the load's lines are the load); `M`, the spell pane, is not on the interface stack and has no `window.open` span; a headless run prints `NONE` (no frame is drawn).
- **`perf-menu`** (a menu stage, `--main-menu`): `startup` to the main menu's first frame (`start-to-menu`) and a new game from the
  menu. `./arcanum smoke pr --stages perf-menu --main-menu`.
- **`soak`** (ARC-DEV-1398, a hero stage, own run, the zone `soak`; like `perf` it needs a window with a map exit: `./arcanum smoke pr --zones soak`
  or `--stages soak`; the stage pins the town sector 1409,1314 itself, so no `--sector`): a leak check on the main map. One cycle opens and closes the
  windows I C L T W M and S (the sleep window may refuse, which is counted, not a failure), takes a quick save (F7) and loads it (F8), walks out of
  the window's centre sector until the main map's window moves and back until it moves back (ARC-DEV-2734), then leaves the map by an exit and comes
  back (two whole map loads); the cycles go on for `ARC_SOAK_STAGE_MINUTES` (6 by default, 4 to 120, so the verdict has readings after the 120 s
  warm-up; set it with `--stages soak --env ARC_SOAK_STAGE_MINUTES=30`, the only way: a shell variable is dropped and `--env` does not go with
  `--zones`; the step's timeout and estimate follow it). Before each cycle a full collection runs and the counters are read (the same reading as the
  viewer's resource line, below); at the end the stage prints `ARC-DEV-2279 soak summary: ...` (each counter's first and last reading after the first
  120 s, the change, the maximum and the largest rise) and fails when a counter grew past its allowance (`ViewerSoakLimits` in
  `src/Arcanum.Presentation/ViewerSoak.cs`: live .NET heap 19 MiB, Godot static memory 2 MiB, video memory 12 MiB, working set 253 MiB, objects,
  resources, nodes and orphan nodes 2, threads 8, open files 4; derived from a measured run, [soak
  allowances](mac-crash-forensics.md#soak-allowances-arc-dev-2734); the texture counter is not judged, #3333; video memory is judged on its
  [floors of 90 s](mac-crash-forensics.md#video-memory-between-two-levels-arc-dev-6403), the working set on its
  [floors of 120 s](mac-crash-forensics.md#working-set-that-jumps-arc-dev-6883)). Limits: the counters of this stage are read
  once a cycle, after the two map loads, so what a window move retains only until the next map unload is not seen here, and the AI host is off, as in
  every native smoke; `soak-moves` covers both. The zone runs only when named: a
  diff never selects it and `complete` (the daily build) leaves it out. A headless run prints `NONE`. The viewer's own log carries the resource line
  in every run ([diagnosis](mac-crash-forensics.md#resource-line-in-the-log-and-the-bug-report-arc-dev-1398)).
- **`soak-moves`** (ARC-DEV-3845, a hero stage, own run, in the zone `soak`; `./arcanum smoke pr --stages soak-moves`, the same sector and
  `ARC_SOAK_STAGE_MINUTES`): the main map's window moves alone, with the map's AI host on and the game clock running. A cycle starts on the same cell,
  calms the NPCs, walks out until the window moves and back until it moves back; no map is unloaded and nothing is saved or loaded. Each cycle fails
  when the AI host is not the one built at the first cycle, when it was not rebound once per window move, or when it took no goal step. A walk on which
  the hero stays on one cell for 200 smoke frames (an NPC on its goal) takes another goal, at most three more per walk, and is counted in the PASS line
  (`WalkStalls`). Counters are read before each cycle and judged on their *floors*, the least reading of 60 s: the last floor after the 120 s warm-up
  against the first (`ViewerSoakLimits.ExceededFloors`, allowances [measured for this stage](mac-crash-forensics.md#soak-of-window-moves-arc-dev-3845));
  the AI's sound voices and overlays make single readings jump. The floors are printed as `ARC-DEV-3845 soak floors: ...`.
- **Resident art across map loads (ARC-DEV-375).** A map load keeps decoded frames and visual records for the next one ([design](../world/area-loader.md#resident-frames-and-visuals-across-map-loads-arc-dev-375)).
  The load worker's read prints `load.worker.read.{strict,scene,copy}` spans and `ARC-DEV-375 visuals ...` / `ARC-DEV-375 frames resident-hits=H read=R ...` lines
  (hits against frames actually read, the store's size). `ARC_AREA_RESIDENT=0` in the environment (`--env ARC_AREA_RESIDENT=0` on a smoke) turns both stores off
  for a before/after comparison; nothing else depends on it. The editor `.mob` facts (ARC-DEV-388) have their own store, off with `ARC_AREA_RESIDENT_EDITOR=0` or `ARC_AREA_RESIDENT=0`, and the worker prints `ARC-DEV-388 editor-records served=B ms=T ...`.
- **Dialog diagnostics (ARC-UI-2268).** A normal viewer shows the dialog as the original's reply band only (no header, outcome, effects ledger, hint or Leave). `ARC_DIALOG_DIAGNOSTICS=1` in the environment (`--env ARC_DIALOG_DIAGNOSTICS=1` on a smoke) draws the diagnostic panel with the plain reply stack and all of them again; nothing else depends on it.
- **Map transitions kept on the device (ARC-DEV-392).** The map's transitions and the map list's destinations are written to `map-cache/` in the device's
  Steamwoven folder (`~/Library/Application Support/Arcanum Steamwoven Game/map-cache/` on a Mac; not `user://`, which every smoke replaces with a temporary
  folder), so the next process, above all the next smoke run, skips the 1.8 s read ([design](../world/area-loader.md#map-transitions-kept-on-the-device-arc-dev-392)).
  The viewer's start line `ARC-DEV-392 map-cache folder=...` names the folder, and the load's `ARC-WORLD-031 load stage=transitions` line says `source=memory|device|content|content+stored`.
  `ARC_MAP_CACHE=0` (`--env ARC_MAP_CACHE=0` on a smoke) turns only this store off, `ARC_AREA_RESIDENT=0` turns it off with the resident stores, `ARC_MAP_CACHE_DIR=<folder>`
  names another folder; a smoke drops the owner's `ARC_*` variables, so pass them with `--env`. Deleting the folder only costs one read; at most 96 files are kept.
- **Animated-light line (ARC-RENDER-3126).** With the probe on, the viewer prints one line a second on every map, lit or not (`lights=0` without animated lights; not in a smoke):
  `ARC-DEV-367 perf light-anim switch=on|off lights=N frames=F fps-avg=A fps-engine=E pushes=P push-ms-total=T push-ms-max=M push-alloc-kib=K view-rebuilds=R view-ms-total=V view-ms-max=W gc=G0/G1/G2 t=MS`
  (`lights` = the map's animated lights, `pushes` = the lighting views the animated lights pushed in the window, `push-*` the main-thread time and
  managed bytes of `PushAreaAmbient` for them, which only stores the view; `view-*` the canvas's rebuilds of its visible view in the window (the lattice and body colours, made at the next draw, on the main thread) and `fps-avg` the frames counted in the window). `ARC_LIGHT_ANIM=0` is a diagnostic switch: the animation
  time still runs but no new pose is pushed (`switch=off`); any other value or none keeps the default behaviour. It is read once at start.
  `LightAnimationProbe` in `src/Arcanum.World`, tests `LightAnimationProbeTests`.
- **Reading the numbers.** The Mac is shared and a Debug source run is slower than the packaged build: the diagnosis took medians
  over several runs and looked at the load average. A packaged build needs the probe's switch in the environment (`ARC_PERF_PROBE=1`);
  HD runs need `ARC_HD_PACK` and settings files as the diagnosis's reproduction says.

Tests: `PerfProbeTests` (the probe off and on, the lap names, the thread's allocation, the environment switches) in
`tests/Arcanum.World.Tests`; `test_smoke` covers the stage kinds.

## Shared content index (ARC-DEV-372)

`ContentStack.Open` indexes every archive and walks the loose files of the game folder: about 87 MiB allocated and 0.3-0.4 s each (the allocation profile
of the performance diagnosis, O4), and the viewer used to open one per reader (the load worker's two, five in `StartAreaTransitions`, the portraits, twelve
background binders at once, the ground bodies, every window's art). The viewer's readers now call `ContentStack.OpenShared`:

- **Sharing is opt-in.** Off by default, so tests and tools open private indexes as before; the viewer turns it on at its start (`ContentStack.EnableSharing`,
  not in a self-test). With it on, `OpenShared(plan)` hands out a handle on the one index held for that mount plan (at most two plans are held), even when several threads
  ask together; each handle is disposed by its reader as before and the archives close with the last handle. A call with its own `ContentStackOptions` opens a private index.
- **Staleness.** The index is kept for the run (the original reads its static installation once). An archive whose size or modification time changed is read again;
  `ContentStack.ResetShared()` drops the held indexes (`PrototypeCacheMount.Use` calls it, since the launcher may have built files into that folder).
- **Measuring.** `./arcanum smoke pr --stages perf --sector 1409,1314 --env ARC_PERF_PROBE=1`; the publication's `transitions.NAME` steps print
  next to `publish.NAME`. Reading the numbers: the allocation columns are exact, the milliseconds move with the Mac's load.

## Launch queue (ARC-DEV-033)

Several threads work on the owner's Mac at once. Every Godot run, every export and every `dotnet` build or test goes
through one queue, so Godot windows never open over each other, timing-sensitive runs are not
starved, and an export gets a quiet Mac in its turn instead of waiting for one. Runs are ordered by arrival and their
declared length ([order](#queue-order-arc-dev-390)): a short run is not stuck behind a long one that arrived a little
before it. It replaces the earlier
`lockf /tmp/arcanum-godot-window.lock` rule, which was not a queue and covered windows only.

    ./arcanum run --kind window|headless|export|dotnet|quick|solo [--estimate SEC] [--timeout MIN] [--label TEXT] [--expect REGEX] [--start-within SEC] [--fullscreen] [--allow-unguarded] [--verbose] -- COMMAND [ARGS...]
    ./arcanum queue                 # the runs holding a place, then the waiters in order
    ./arcanum queue --history N     # the last N finished runs: waited, ran, exit
    ./arcanum queue --unguarded [DAY]  # the window and solo runs of a day (default today) without the focus guard, by checkout and command (ARC-DEV-4491)
    ./arcanum queue --pause         # no waiting run starts (running ones finish), for every checkout, until --resume (ARC-DEV-1344)
    ./arcanum queue --resume
    ./arcanum queue --playing [--for MIN]   # the owner is playing: no window or solo run starts until --not-playing or the limit (default 4 h; ARC-DEV-2272)
    ./arcanum queue --not-playing   # (the packaged game running turns the mode on by itself: ARC-DEV-2291)
    ./arcanum queue --with-group    # this checkout merges with a group or train: the list of tasks asks no runs of it; --alone takes it back (ARC-DEV-7088)
    ./arcanum queue --app           # start the menu-bar view of the queue now (a queued run starts it by itself)
    ./arcanum queue --wait [RUN_ID | --all] [--timeout MIN]   # block until that run (or the whole queue) has ended (ARC-DEV-1983)

| Kind | Use it for | Rule | Default limit |
|---|---|---|---|
| `window` | any Godot run with a window: native smokes, the viewer self-test, labs | a [Godot lane](#godot-lanes-arc-dev-400): the heavy lane when it declares more than 90 s, else a short lane, in [queue order](#queue-order-arc-dev-390) | 30 min |
| `headless` | `Godot --headless` that runs for a while (a lab, a long probe) | the same lanes | 30 min |
| `quick` (ARC-DEV-390) | a Godot run with no window that ends in seconds: a project `--import`, the headless viewer self-test (`./arcanum smoke` uses it for both) | two quick places beside the Godot lanes (it neither waits for nor holds a lane), one at a time per checkout; waits for an export that is running or next | 30 min |
| `export` | an export endpoint (`tools/arcanum-local ... export`, the validation commands that export) | alone: it waits for the running Godot runs of every lane; when it is next, new `dotnet` runs wait and running ones finish, then it runs alone | 180 min |
| `solo` (ARC-DEV-3443) | a frame-time or other timing measurement ([solo runs](#solo-runs-arc-dev-3443)) | alone: no Godot, `quick` or `dotnet` run beside it; waits as an export does | 60 min |
| `dotnet` | `dotnet restore/build/test`; give the root checks as one command (`sh -c '... && ... && ...'`) | two dotnet places (waits for a free one, [limits](#dotnet-memory-limits-arc-dev-300)); runs alongside Godot runs; waits for an export that is running or next; its `$TMPDIR` is a folder of the run that goes with it ([why](local-data.md#the-nameless-empty-folders-arc-dev-6415)) | 45 min |

- **Order and gaps.** Places are numbered as runs arrive and ordered as [described below](#queue-order-arc-dev-390); a
  waiter checks the queue every 0.25 s, so the next run starts within that of the previous one ending. An export has
  no priority: it waits for its turn like any run, and its turn always comes. Other commands (git, Python self-tests, reading logs) are not queued.
- **Start check.** The wrapper prints `ARCANUM_QUEUE queued ticket=N kind=K ahead=A waiting-for=#M ...` while it waits
  (again when its position changes), `ARCANUM_QUEUE start ticket=N kind=K waited=Ss` when the command starts, and
  `ARCANUM_QUEUE end ticket=N exit=E ran=Ss` at the end, on stderr; a [quiet](#quiet-output-arc-dev-037) run also
  prints `ARCANUM_QUEUE log ticket=N PATH` before it waits. A quiet run then checks its command's start itself
  ([the launcher's start check](#the-launchers-start-check-arc-dev-059)); for a `--verbose` run, check within the
  first minute that one of the `queued` or `start` lines is there and, after `start`, the command itself as
  [above](#checking-that-a-run-started-arc-dev-029).
  A queued run is not stuck: `./arcanum queue` shows what it waits for.
- **Waiting for a run (ARC-DEV-1983).** `./arcanum queue --wait RUN_ID` blocks until ticket `RUN_ID` (the number `./arcanum queue`
  lists and the `ARCANUM_QUEUE log|start ticket=N` line shows) has ended, prints the same quiet result as the run itself (`PASS`/`FAIL`
  with `ticket=N`, the exit code, the log path and the first error) and exits with the run's exit code; a run that ended earlier answers
  at once from `history.jsonl`. `./arcanum queue --wait` (or `--all`) blocks until no run holds a place or waits (the pause is not a
  run). Inside a queued run's command the wait is refused (exit 1): that run holds its place, so the runs behind it would wait for it
  while it waits for them. `--timeout MIN` gives up after MIN minutes with exit **123**
  and `TIMEOUT` on stdout without stopping anything (a run's own limit exits 124; a command that itself exits 122 or 123 cannot be
  told from these two, read the `PASS`/`FAIL`/`TIMEOUT`/`unknown` word, a run that is neither queued nor in the history
  exits 122, bad arguments 2, Ctrl-C 130). A waiter takes no place and changes no lane or ordering rule; it only reads the ticket
  files once a second (like every reader it drops dead tickets) and spawns no process (libproc, ARC-DEV-1401). Use it when a run was started in the background (`./arcanum run
  ... &`, or a Bash `run_in_background`) or the thread must wait for other threads' runs; never a `sleep` or polling loop. A thread
  waiting for its own foreground `./arcanum run` needs nothing: that call already blocks.
- **Limits.** A run that exceeds its limit has its whole process group stopped (SIGTERM, then SIGKILL after 10 s) and
  exits 124 with `ARCANUM_QUEUE timeout`. `--timeout MIN` changes the limit, `--timeout 0` removes it. Stopping the
  wrapper (Ctrl-C, SIGTERM, SIGHUP, a stopped background task) stops its command and gives up its place; the wrapper
  exits with 128+N when stopped by signal N, also when the signal arrives while the run is already ending. A stopped
  or timed-out run gives up its place only when its whole process group has ended: a member that outlives the command
  or ignores SIGTERM gets SIGKILL after the 10 s (ARC-DEV-3767); a process that must outlive its run starts a session
  of its own, as the launcher's detached viewer does. A wrapper killed with SIGKILL cannot stop its command: a Godot
  command then keeps the place until it ends or its limit passes, when the next waiter (or `./arcanum queue`) stops
  its process group the same way (a group that survives SIGKILL for 30 s, or one first looked at an hour late, is
  dropped); a `dotnet` command keeps running outside the queue. A wrapper killed during a stop it had begun leaves
  that stop in its ticket: for every kind, and also before the limit or without one, the next waiter finishes it, with
  SIGKILL 10 s after the stop began (ARC-DEV-3783). A wrapper from a checkout without it does not record its stop, and
  a waiter from such a checkout does not finish one: it waits for a Godot run's limit and may drop a `dotnet` ticket
  while its command still lives. A signal that raises while the wrapper takes
  or gives up the short lock of the queue itself (`queue.lock`) leaves no lock the wrapper would wait for: the lock is
  released at once, or at the latest when the same process takes it again (ARC-DEV-3824).
- **Crashes.** Each place is a ticket file in `~/Library/Application Support/Arcanum Steamwoven/run-queue/` (or
  `$ARCANUM_LOCAL_HOME/run-queue`) whose lock the wrapper holds; for Godot kinds the command holds it too, so a run
  whose wrapper was killed keeps its place until its command ends or runs out of time. The kernel drops the lock of a dead process, and a
  lock held only by a leftover descendant (a build server that inherited it) does not count, so a crashed run never
  blocks the queue. Process start times are compared in the C locale and UTC, so lanes with different locales agree;
  the start time is read through macOS libproc (`proc_pidinfo`), so a waiter spawns no process while it polls (ARC-DEV-1401;
  `ps`, cached 30 s, answers only where libproc is missing); when the time cannot be read, the run counts as alive, and a zombie (already dead, its lock released) counts as gone. Never delete ticket files by hand; `history.jsonl` there records every run.
  A process of a run that starts a command in a session of its own (a gamepad export gate) names that group in a
  `g-<ticket>-<group>.json` file there; if it ends without stopping the group, the queue stops it before the run's place
  is free (ARC-DEV-4079, [gate groups](build-retention.md)).
- **Nesting.** A queued command that calls `./arcanum run` again (or `./arcanum area|world|map`) runs inside its
  parent's place when that place covers it: an export or a solo run covers every kind, a `window` or `headless` run covers Godot,
  `quick` and `dotnet` runs, a `quick` run covers `quick` runs, a `dotnet` run covers `dotnet` runs. Any other nesting (an export inside a Godot run, a Godot
  run inside a `dotnet` run) would wait for its own parent and is refused: queue it on its own.
- **The owner's viewer.** `./arcanum area`, `world` and `map` take a Godot lane (a short one, as a `window` run with the default
  estimate) first in line (after the runs holding its lane), with no time limit, and keep it until the viewer window closes; the command stays in the terminal until then.
  Ctrl-C there, or closing the terminal, gives the place up while the viewer stays open. `--no-queue` starts at
  once, and `--dry-run` never queues.

Tests: `python3 -B tools/local_dev/run_tests.py test_run_queue test_merge_turn_order` (arrival and length order, lanes and their accounting, quick runs, gaps, export
quiet, crashed and killed runs, limits, nesting, locales); they use their own `ARCANUM_LOCAL_HOME`.

### Sleep during a queued run (ARC-DEV-3777)

Every `./arcanum run`, and so every smoke step, says when it overlapped system sleep or dark wake
(`tools/local_dev/sleep_state.py`; the daily's own mark and assertion are
[in packaging](packaging.md#daily-package-build-arc-dev-062)). A read of `pmset -g log` costs seconds, so the log is read
only when cheap readings show something: the clock that counts through sleep ran ahead of the one that stops, or
`pmset -g systemstate` showed no graphics (a dark wake) when the command started, when it ended or at a sample every 30 s.

- **A marked run** prints `ARCANUM_QUEUE ticket=N WARNING sleep: ...` on stderr and appends it to its quiet log; the
  PASS/FAIL line (`./arcanum queue --wait` too) ends in `WARNING-sleep` with the warning under it, and the history entry
  keeps it as `sleep`. When the clocks show sleep and the log cannot confirm it, the warning says so.
- **A smoke chain** lists each such step as `  sleep: STEP: WARNING sleep: ...` in its summary, ends its last
  `SMOKE PASS`/`FAIL` line with `(WARNING sleep: N step run(s) ...)` and records it in the step's history entry. Sleep
  while a step only waited for its place marks nothing.
- **The mark only**: exit codes, retries and `smoke verify-pr` are unchanged, no power assertion is held for these runs
  and no power setting is changed. A marked result or timing is not evidence: run it again. A nested run is covered by
  its parent's mark; a `--verbose` run has the stderr line and the history entry. A dark wake shorter than 30 s that
  begins and ends inside a run without any sleep is not seen.
- **Wrapper tests** whose runs expect exact result lines set `ARCANUM_QUEUE_SLEEP_WATCH=0` (ARC-DEV-3945): such a run
  starts no watch and reads no power state, so a Mac in dark wake does not change their result. Tests only; the mark has
  its own tests (`test_sleep_state`).

**Checked on a real sleep (ARC-DEV-3812, 2026-12-04, owner's Mac on AC power, times +0400).** The owner put the display
and then the Mac to sleep by hand during queued run #78601 (`--kind dotnet`; its command read `pmset -g systemstate` and
the sleep clock every 10 s for 12 minutes, 20:39:31 to 20:51:32).

| Phase | `pmset -g log` | `systemstate` samples, sleep clock | Mark |
| --- | --- | --- | --- |
| Display only | `Display is turned off` 20:39:50, `turned on` 20:41:04; no `Sleep` line | all keep `CPU Graphics Audio Network`; clock 0.0 s | none: #78604 (window, 20:39:46 to 20:39:57) is unmarked, and the marked runs count nothing before 20:41:21 |
| Apple menu, Sleep | `Entering DarkWake state due to 'Software Sleep` 20:41:21, `DarkWake to FullWake` 20:43:25; never asleep | 13 samples with `CPU Network` only (20:41:22 to 20:43:22), `Graphics` back at 20:43:32; clock 0.0 s throughout | right, below |

- #78601 ended `PASS exit=0 ran=727s ... WARNING-sleep` with `WARNING sleep: this run overlapped system sleep from
  2026-12-04 20:41:21 +0400: asleep 0 s, in dark wake 124 s of 721 s; its results and timings cannot be trusted`, the same
  line on stderr, in the quiet log and as `sleep` in its history entry. Start and 124 s match the log's two lines.
- Another checkout's smoke steps #78605 to #78610 (window) were marked too, from 38 s of 122 s (#78605, begun during the
  display-only phase) to whole runs begun inside the dark wake; all exited 0.
- Reading the log kept #78601's place about 6 s after its command ended (history 727 s, the warning's run 721 s). Only a
  run whose cheap readings show something pays this, so the slot handling stays as it is.
- **Not observed:** a Mac that really suspends (`asleep` above 0, the sleep clock ahead). Here Sleep stayed a dark wake;
  another application's `caffeinate -i -s` (`PreventSystemSleep`) was held, which is probably why. None of the 74 marked
  entries in the run history read that evening shows `asleep` above 0 or a clock sleep, so that path still rests on
  `test_sleep_state`'s synthetic readings.

### Solo runs (ARC-DEV-3443)

A frame-time measurement is spoiled by anything else that runs on the machine (#3417: a `dotnet` run of another checkout
started beside a measurement queued with `ARCANUM_QUEUE_LANES=0`, at a one-minute load average of 13.6). Queue it as `solo`,
not as an `export` and not with the lanes variable:

    ./arcanum run --kind solo [--estimate SEC] [--timeout MIN] --label "ARC-... measure" -- COMMAND [ARGS...]

- **Alone.** It waits for every running Godot run of every lane and for the running `quick` and `dotnet` runs (and for the
  Godot runs ahead of it in the order); once it is next, new `quick` and `dotnet` runs wait; while it runs, nothing else
  starts, the owner's own viewer launches included. A `./arcanum run` of any kind inside its command runs inside its place,
  so one solo run holds the builds and every launch of a measurement series.
- **Order and limit.** Default estimate 180 s, default limit **60 min**; the [queue order](#queue-order-arc-dev-390) is the
  ordinary one (it has no priority). `./arcanum queue --history` and `--lanes` show it as `solo`.
- **Start check.** The default start lines of the Godot kinds apply: a command that prints none of them (a measurement
  script of its own, a `dotnet` benchmark) gives `--expect REGEX` or `--start-within 0`.
- **Memory** (ARC-DEV-3681). .NET on macOS turns to blocking garbage collections when the system reads near full
  ([the game's collector](mac-performance-monitoring.md#the-games-garbage-collector-arc-render-3414), #3414), and idle
  agent sessions kept open in Orca hold memory. At its start (after its wait) a solo run reads the system-wide free
  percentage (`memory_pressure -Q`) and the pressure level (`sysctl -n kern.memorystatus_vm_pressure_level`: `normal`,
  `warning`, `critical`), writes the line `ARCANUM_QUEUE ticket=N memory free=72% pressure=normal` to stderr and to its
  log, and ends its PASS/FAIL line (`./arcanum queue --wait` too) with the same `memory ...` text; a `--verbose` or
  nested solo run says it on stderr only. The reading is low (ARC-DEV-3701) when the pressure level is `warning` or
  `critical`; a `normal` level is never low, whatever the free percentage. Only when the level cannot be read does the
  percentage decide: low below `FALLBACK_LOW_FREE_PERCENT` = 20 (`tools/local_dev/memory_state.py`), well under the
  33-58 % the owner's Mac reads on an ordinary day. A low reading's text ends in `(low)`, a `warning:` line follows and
  the run still starts. With `--strict-memory` (solo only) it refuses the run instead, on that same condition: the
  command is not started and the run exits **121** (the history keeps it as never started, as it does a solo run stopped
  before its command started). With neither value readable a run never warns, refuses or fails. The reading is one
  moment's: it says nothing about memory taken later in the run.
  What to do when it is low: turn on Orca's [agent hibernation](https://orca.dev/docs/agents/hibernation)
  (Settings > Experimental > Agent hibernation), close idle agent sessions, and see what holds the memory with
  `orca diagnostics memory`.
- **Focus and frame time** (ARC-DEV-4504). Every solo run loads the [focus guard](#smoke-windows-and-focus-arc-dev-403),
  which makes the game a background-only process, and the observed rate of such a window stayed at 120-180 fps,
  the display's own rate or below (the 180 Hz display of the owner's Mac gave 180 fps, then 120 fps in the next runs; whether the display's
  refresh rate adapted was not checked). The guard keeps the App Nap activity; the table cannot tell the present path from the scheduling, it shows what the
  guarded window delivers. Measured on a release export, the same fixed scenario (HD, the saved game `slot0014`,
  `ARC_PERF_UNCAPPED=1`, `ARC_PERF_SCRIPT=stand:20,walk:40,scroll:30,walkscroll:30`, own user folder, the packaged app
  binary itself as the solo command), three separate `--kind solo` runs each, alternating guarded and `--take-focus`
  (the run-to-run spread of `--take-focus` is under 12 %):

  | phase | guarded fps (median, range) | guarded p95 ms | `--take-focus` fps (median, range) | `--take-focus` p95 ms |
  | --- | --- | --- | --- | --- |
  | stand | 119.9 (119.9-179.7) | 9.51 | 386.3 (370.3-389.1) | 5.47 |
  | walk | 119.9 (119.9-179.4) | 9.48 | 368.4 (359.0-369.9) | 5.40 |
  | scroll | 120.0 (120.0-178.8) | 9.47 | 361.3 (344.7-385.3) | 5.40 |
  | walkscroll | 120.0 (120.0-179.7) | 9.44 | 340.3 (334.2-373.2) | 5.67 |

  The gap is far over the spread, so **a guarded solo run's fps and frame-time percentiles are not comparable with a
  `--take-focus` run's, and do not show the headroom** above 120-180 fps (the cause, the present path or the scheduling, was
  not isolated). The rule: a measurement of fps,
  frame time or headroom (the 180 fps load scenario of #3380 included) runs as `./arcanum run --kind solo --take-focus
  ...`, with `--fullscreen` when the game is to be measured in full screen (else it keeps its window of 1280 x 800, ARC-DEV-7082); the run is alone and does not start while [the owner is playing](#owner-is-playing-mode-arc-dev-2272), so it
  never takes the focus from a game of the owner, but it does take it from whatever the owner is doing at that moment
  (typing, reading): start it when the owner is away or has said it may start. A guarded solo run stays right for what the focus does not touch (memory,
  GC counts, allocation, a correctness or a start check), and the queue says so in its start lines
  (`focus guard loaded: ... --take-focus ...`, only for a game window as the command). Never compare a guarded figure with a `--take-focus` one, nor with
  figures from before ARC-DEV-4491 (those took the focus). A shell script as the command is `sip` (the guard is not
  loaded), and runs nested in a solo run are not in the history: run the app binary itself as the command.
- **Owner is playing.** Like a window run, it does not start while [the mode](#owner-is-playing-mode-arc-dev-2272) is on
  (the game beside it would spoil the figures, and its window would take the focus); the runs behind it go on.
- **Older checkouts.** The ticket is published as an `export` with the extra field `solo`, so every wrapper of a checkout
  from before this change keeps its runs out too, with no merge needed; while the playing mode holds it, it is published as
  a short `window` run. An older wrapper that sees the mode holds nothing behind it. One that cannot see it (the automatic
  mode of a running game, before ARC-DEV-2291) counts it as one short place: its exports, its Godot runs of the single slot
  (lanes `0`, or from before ARC-DEV-400), runs of the solo run's own checkout and, with one short lane, its short runs
  still wait until the mode ends. Older checkouts list it as `export/export` or `window/short`, the menu-bar app as
  `export/solo` or `window/short`.
- **Not covered.** A process started outside the queue (the owner's game, a hand-started `dotnet` or Godot, another app,
  the build-server shutdown a `dotnet` run does just after giving up its place) is not held. The one-minute load average
  still shows the runs that just ended: a measurement that needs a settled machine waits inside its own command.

### Owner is playing mode (ARC-DEV-2272)

Godot needs the keyboard focus, and a smoke window of an agent thread takes it from the packaged game the owner is playing
(owner report 2026-11-15, character creation). Headless, off-screen and background windows were tried and failed, so the answer
is that **no window run starts while the owner plays**, and no [solo](#solo-runs-arc-dev-3443) run; the pause stops
everything, this mode stops only the runs that open a window or measure.

    ./arcanum queue --playing              # on; ends by itself after 4 h
    ./arcanum queue --playing --for 90     # on for 90 minutes (also 30m, 2h; 0 or off: no limit)
    ./arcanum queue --not-playing          # off at once: the held runs start in their order

The menu-bar app has the same switch (`Owner is playing`, icon `gamecontroller` while on). The command prints the state and the time
left and `./arcanum queue` then starts with a `PLAYING` line; the switch takes effect at the next poll (a quarter of a second) of every waiter.

- **Held:** every queued `solo` run, and every ordinary `window` run: smoke stages (`./arcanum smoke`, `smoke pr`, `smoke complete`), labs, an ad-hoc
  `./arcanum run --kind window`, and the rolling `main-smoke` steps. A waiter says
  `waiting-for=owner playing (for ..., ends in ...; no window or solo run starts, headless/quick/dotnet go on; ./arcanum queue --not-playing)`,
  `./arcanum queue` shows `waiting ... (owner playing)`, and a smoke prints `SMOKE waiting: owner is playing (...)` before the step.
- **Not held:** `headless`, `quick`, `dotnet` and `export` runs (so builds, tests, imports and the headless self-test of every thread go
  on), the owner's own launches (`./arcanum area|world|map`, `package`: the front of the queue) and a run that already holds its
  window or a nested run inside it (it finishes; the mode does not stop a window that is open; a nested window inside a `headless` run is not held either). A held window run is not counted as
  waiting for a Godot place, so the runs queued behind it are not held by it.
- **`daily` and `main-smoke`** do not wait for hours: they print `SKIP owner is playing`, exit 0 and **record nothing** (no package, no
  green or red, `--force` does not override it), so the commit is picked up by the next run after the mode ended and no skipped run
  can be read as a green one. `daily` reads the mode again before its export gates, which the queue does not hold
  (`RESULT SKIP`, [daily steps](packaging.md#daily-package-build-arc-dev-062), ARC-DEV-3648), and a gate that fails after
  the mode was seen on while the export waited or ran is not recorded against the commit (ARC-DEV-3805). It starts no
  packaged app for its smoke (ARC-DEV-4053) and replaces no installed package while the mode is on ([daily steps](packaging.md#daily-package-build-arc-dev-062), ARC-DEV-3949).
- **Limit.** The manual mode expires after 4 h (`--for` sets it, `0`/`off` removes it): the holder process ends by itself at the
  deadline, nothing has to enforce it, and a crash of the holder or a reboot ends the mode too. `--playing` again renews the limit.
- **Old wrappers.** The mode is one valid ticket `t-playing.json` (seq 0, kind `window`, lane `single`, already started, flag
  `playing`) held by a `/usr/bin/lockf` process like the pause. A wrapper of this version holds back only the window and solo runs behind it.
  A wrapper of another checkout from **before this change** does not know the flag and reads it as a running exclusive Godot run, so
  it holds back every Godot kind (`window`, `headless`, `export`) of that checkout, but not `dotnet` or `quick` runs, and also the
  owner's own launches from that checkout, until that checkout has merged main. Nothing else is needed for the mode to hold there.
- **Automatic mode (ARC-DEV-2291).** While a process of the packaged game runs, the queue treats the mode as on, and releases it when
  the game quits: start `artifacts/packages/macos/Arcanum Steamwoven.app` and a queued window run says
  `waiting-for=owner playing (game running for ...; no window or solo run starts, headless/quick/dotnet go on; quit the game)`; quit the game and it
  starts within a few seconds (a minute at most). The game is any process whose program lies under the main checkout's
  `artifacts/packages/macos` or, ARC-DEV-3379, `artifacts/packages/macos-profiling` (also from a worktree: the main checkout is read from the `.git` file), found through libproc
  (`proc_listpids`, `proc_pidpath`, no process spawned: about 3 ms, cached 2 s per process). The rule is the same as the manual
  switch's: window and solo runs only, the owner's front launches and runs already holding their window go on, `daily` and `main-smoke`
  print `SKIP owner is playing (game running ...)`. The state is the game's process itself, so nothing is written to the queue folder and
  no limit applies; it counts once beside a manual switch (which keeps its limit and its `--not-playing`). `--not-playing` does not end it
  (the command says so); quit the game. `ARCANUM_QUEUE_AUTO_PLAYING=0` turns it off for a command or wrapper it is set on, and
  `ARCANUM_QUEUE_GAME_ROOTS` (a `:` list of folders) names other game folders; both are for tests and rare cases. Under
  `ARCANUM_LOCAL_HOME` (the tests' own queue folder) the mode reads nothing unless the roots are named. The menu-bar app reads the
  same process (`--game-root`, given by `menubar.py` and `queue --app`; the roots are fixed when the app starts) and shows `OWNER PLAYING (game running)` (its menu item does nothing while only the game holds the mode); `ArcanumQueue --game-root DIR --game-status`
  prints `game since <epoch>` or `no game`. A game started from another path (a copy, another machine) is not seen: use the manual switch.
  A wrapper from before this change does not see the automatic mode (it is in memory, not a file) and runs window runs as before.

Tests: `python3 -B -m unittest tools.local_dev.test_run_queue` (`playing` tests: admission rule, real wrappers, the command, the
limit, the automatic game mode with a stand-in game built by clang), `test_smoke`, `test_daily`, `test_main_smoke`, `test_menubar`; the app: `ArcanumQueue --set-playing` / `--clear-playing` do what its menu item does.

### Queue menu-bar app (ARC-DEV-1344)

A small macOS menu-bar item shows the queue and pauses it. It is `tools/menubar/ArcanumQueue.swift`: one AppKit file, no
dependencies, compiled on this Mac by `swiftc` (Xcode command line tools, the way the focus guard needs `clang`) into
`~/Library/Application Support/Arcanum Steamwoven/menubar/ArcanumQueue-<hash of the source>`; the binary is never in git and a
changed source is built again by the next start (about 30 s the first time, in the background). A Swift app was chosen over a
Python helper because it needs nothing installed (system Python has no `rumps`/PyObjC), has no interpreter running for the
display and reads the queue's own files, so it works from whichever checkout started it and when that checkout is gone.

- **Task code.** Every run row (the menu's and `./arcanum queue`'s) shows the task code `ARC-<TYPE>-<issue>` it belongs to: the one in its
  label, else the one in the branch its checkout has now, read from the checkout's `HEAD` file (a worktree's `.git` file names its git
  folder), so a run of any wrapper version shows it and nothing is added to the ticket; a branch with no code (`claude/project-thread-...`)
  shows none.
- **Layout.** What stays the same is on top (Pause, `Godot runs at once`, `Load guard`, Quit); below it what changes: the counts, the
  Mac's load and RAM, then the running and the waiting runs.
- **Shows.** The icon says what the queue holds (`tray`, `tray.full` with `running·waiting`, `pause.circle` while paused). The menu lists the
  running runs, then the waiting ones in queue order: number, kind and lane, label, how long it has run or waited, the checkout
  (the tooltip has the full command and pid). It reads the tickets the way the queue does (the flock the run holds plus a live
  process), every second, and never writes a ticket (it only probes their locks for an instant).
- **Cost.** While the menu is open (every 2 s) the app takes one `ps` snapshot and adds to each running run the CPU (percent of
  one core, from the change of the tree's accumulated CPU time, so it shows from the second sample on) and RAM (resident set)
  of its command's process tree: the process group the queue started it in plus descendants that left it. The header line shows
  the Mac's load average, cores and RAM in use (active, wired and compressed pages). Nothing is sampled while the menu is closed.
- **Pause.** The menu's `Pause` item and `./arcanum queue --pause` / `--resume` set and clear one thing: the file `t-pause.json` in the
  queue folder, an *unreadable ticket* held by a small `/usr/bin/lockf` process. The queue has always counted a locked ticket it
  cannot read (another version's format) as a running export, which blocks everything, so **every wrapper of every checkout, old
  ones too, waits behind the pause** (checked with the code from before this change); no merge of main is needed for it to hold. Runs
  already running finish and a nested run still runs inside its parent's place; every kind waits, the owner's viewer launches and
  package builds too. A waiter says `waiting-for=queue PAUSED (./arcanum queue --resume)` (old wrappers: `waiting-for=#0 export ...
  "unreadable ticket"`), `./arcanum queue` prints `PAUSED` and `waiting ... (paused)`, and the first run waiting starts within the poll
  interval after the resume, in its place in the order. Resume removes the file and the holder ends within a second; the holder is
  independent of the app and the shell that started it, but it dies with the machine's processes (a reboot, a kill of the holder),
  which ends the pause, so a pause never outlives them. It has no limit: a forgotten pause holds every waiting run (they say so on
  stderr; the icon shows the pause).
- **Limits.** The menu's `Godot runs at once` and `Load guard` submenus set the owner's caps of
  [ARC-DEV-1353](#godot-lanes-arc-dev-400) (`./arcanum queue --set-lanes N|default`, `--set-max-load X|off`): they write the same
  `settings.json` of the queue folder (`shortLanes`, `maxLoad`), under the queue lock and atomically, so the CLI, the app and every
  wrapper agree and the next run sees it. A check on the menu is the stored value; "default" is no stored value (the app's
  default of 2 short lanes copies `DEFAULT_SHORT_LANES`). `ARCANUM_QUEUE_LANES` in a wrapper's environment still wins there.
- **Start.** `run_queue.run` calls `menubar.ensure_running()` after it takes a ticket: when the app does not hold `menubar/app.lock` (an
  flock it holds for its whole life, so a crash frees it) a detached helper builds the app if needed and starts it; a second helper
  or a second app ends at once. Nothing here can fail or delay a run: a missing compiler or a failed build is written to
  `menubar/menubar.log` only. The app leaves by itself after `--idle-minutes` (15) with no run and no pause, and `Quit` does the
  same; the next run starts it again. `ARCANUM_QUEUE_MENUBAR=0` never starts it; a run under `ARCANUM_LOCAL_HOME` (the tests'
  own home) does not, unless `ARCANUM_QUEUE_MENUBAR=1`; other systems than macOS do not.

Tests: `python3 -B -m unittest tools.local_dev.test_menubar tools.local_dev.test_run_queue` (the pause tests are in the latter); the app itself is checked
by running it (`./arcanum queue --app`, then a queued run and a screenshot of the menu); `ArcanumQueue --set-pause` / `--clear-pause` / `--set-playing` / `--clear-playing` / `--set-lanes` / `--set-max-load` do what its menu items do and exit, to check that the flag it writes is the one the queue reads.

### What each task still needs (ARC-DEV-7088)

Owner request 2027-01-01: the queue shows not only the runs already asked for, but all a task must pass before it is accepted.
`./arcanum queue` and the menu end with the part `Tasks` (`tools/local_dev/task_runs.py`): the time the Mac still needs for all of them,
one run after another (runs side by side need less), then a line a task:

    ARC-GPAD-7025  Gamepad: the hero goes ...  ·  final checks  ·  20 of 29 passed, 1 running, 1 waiting, 7 to repeat  ·  9m left  ·  GitHub 5 of 6

- **A task** is a worktree on a branch `ARC-TYPE-N-...` with changes against `main`, asked for a run or not. Left out are review worktrees, closed
  issues, cards set to `completed` and issues with `status:blocked` (parked). A branch still called `Simarglok/arc-...`
  joins the list when it is renamed, which the first push needs anyway. Of two worktrees of one code the one at work counts.
- **Its runs** come from its own checkout's code: `task_runs_probe.py` runs there and asks the functions of `smoke verify-pr` for the units and
  `smoke.map_runs` for the steps `smoke pr --auto` makes of them, then adds `mac-tests`, and `data-checks` when the diff changes one of those
  checks (that a changed *rule* is covered by one, no code can tell). The build and the import are not counted.
- **Words.** `passed`: it counts for the files as they are now. `to repeat`: it passed, but on files that have changed since, a merge of `main`
  included, so `mac-tests` goes back to it with every merge. `failed`: the last run on these files. `to come`: nobody has asked for it. The tooltip names each run.
- **Time**: the last passing run of the same step with nearly the same stages, in any checkout; without one the step's estimate.
- **Stage**: `final checks` holds the [merge turn](tasks.md#merge-turn), `waiting for the merge turn, place N`; `review`: the card says `in-review` or a
  review worktree stands on this head; else `writing`.
- **Groups and trains.** The joining worker runs the full set, so its line holds the runs, and the sum on top counts each train once. Directly below it, indented,
  stand the tasks it joins, each with `ready, merges with it` (`writing` while it has files that are not committed). A member is a task whose head another
  task in review or in the merge line, or a branch `-train`, `-group` or `-stack`, has merged. Before that a checkout says so itself with
  `./arcanum queue --with-group` ([`arc-group-finish`](../../.claude/skills/arc-group-finish/SKILL.md)): its line ends in `writing` or `review`, `merges with its group`.
  One that stands in the merge line itself is never taken for such a one.
- **GitHub's checks** stand apart, since they cost the Mac nothing. One without a pass is asked again after 2 minutes; while GitHub has no answer a
  pass on the Mac stands in, as in `verify-pr`.
- **Cost.** No Godot or `dotnet` run. The answers are kept in `tasks.json` of the queue folder until the worktree's files, `main` or its journal entries
  change; a refresh with nothing new took 1.3 s for 11 tasks. The Mac's runs are written before GitHub is asked, whose job logs take up to 50 s the first time. The menu only reads the file (3 ms) and
  starts a refresh in the background, every 10 s while open and every minute while closed; `./arcanum queue` starts one when the list is older than a minute.
  A worktree that cannot be read says `cannot be read` in its line, with the reason in the tooltip.

An app that runs already keeps its old menu until it ends (`Quit`, or a quiet quarter of an hour); then the next run of a checkout with this
change starts the new one. Tests: `tools.local_dev.test_task_runs`.

### Log watchdog (ARC-DEV-4150)

`tools/local_dev/log_watchdog.py` reads a run log for script and world patterns that point to a defect and were found only
by hand before (#4146: a destroyed NPC's heartbeat ran 1,034 times; #4145: 13 refused talks). Each rule has a threshold and a
severity in its docstring; `fail` fails, `warn` is named only:

| Rule | Severity | Threshold | Pattern |
| --- | --- | --- | --- |
| `heartbeat-after-destroy` | fail | 2 | heartbeat lines of an object after its `object-destroyed` line |
| `repeated-destroy` | fail | 3 | the same object in `object-destroyed` lines, or one NPC's heartbeat asking the same Destroy/Kill of one object |
| `repeated-refused-talk` | warn | 3 | the same `dialog start refused` reason for one script |
| `dialog-without-node` | fail | 1 | a dialog window opened with phase Ended or Failed |
| `swallowed-host-error` | warn | 1 | an error of a host (a script, a sink, a notice) the session caught and went on from: one hit per hook, place in the session, kind of error and method that threw |
| `engine-fence-timeout` | fail | 1 | the engine error `timeout waiting for fence`: Godot's Metal driver went on without the GPU, so pictures and textures after it cannot be trusted (#6722) |

The lines of `swallowed-host-error` come from `SessionHostErrors` in `src/Arcanum.Session`, the one helper of the session's catches around a
host's call: the answer of the call is the same as without it, only the log line `ARC-DEV-5903 host-error hook=... in=... error=... at=...
message=...` is added. A host may refuse by throwing, so a hit is read before it is called a defect. `SessionHostErrorTests` fails
for a new catch in the session that can take a host's plain bug and does not use the helper. The tests print the same lines into
their output, and `./arcanum smoke data-checks` lists them ([the regular run](completability-checks.md#the-regular-run-arc-dev-5365)).

    ./arcanum watchdog [LOG|REPORT_DIR ...]    # a log, a report's log.txt or report.md, or a report folder; default: the newest Ctrl+B report of the player package; exit 1 on a fail hit
    ./arcanum watchdog --rules      # the rules, thresholds and severities

The smoke runner applies the rules to the log of every step: each hit is printed as `watchdog: STEP: ...` after the step and
again in the summary, and a fail hit turns a passed step into a failure (exit 4, reason `log watchdog: RULE xN`). A rule that
hits on clean main is lowered to `warn` in `WARN_ONLY` with its issue until the defect is fixed. The playtest triage runs it
on every owner log ([triage](owner-checks.md#triage-both-channels-together)). A step whose only fail hits are
`engine-fence-timeout` runs once more (a loaded GPU may cause one): the summary names both runs, and a second hit fails the step. A single
stage that `--retry` runs by itself is not repeated for it. When a stage of the step fails too, the step fails, no stage of that
process counts as passed for `verify-pr`, and the failure is never called order-dependent. Tests: `python3 -B -m unittest tools.local_dev.test_log_watchdog`.

**Whole-session counters in a report (ARC-DEV-4315).** A Ctrl+B report's `log.txt` holds only the last 120 s, and the full
`godot.log` rotates away, so a pattern from earlier in the session was invisible to the watchdog. The viewer therefore runs the
same rules as counters over every log line since the game started (`SessionWatchdog`, fed by `BugReportLog.Add`: a few substring
tests per line, bounded tables, no lines kept) and writes the hits into `report.md` as the section `## Log watchdog (whole
session)`: rule, severity, count, subject (object id), first and last UTC time (or `No hit.`; an older report has no section).
`./arcanum watchdog` on a `log.txt`, `report.md` or report folder reads that section and the log slice, and does not count a rule
twice. One source of truth: `tools/local_dev/log_watchdog_rules.json` holds the line patterns, thresholds and severities; the
Python rules read it and the viewer embeds it. Drift is prevented by `log_watchdog_vectors.json` (synthetic sessions with the
expected rule, severity and count), which `test_log_watchdog.py` and the viewer's `SessionWatchdogTests` both judge, and by a
test that the section row the viewer writes is the row the Python parser reads. A new rule needs its JSON entry, its Python check
and its `SessionWatchdog` counter (a test fails for a rule without one) and a vector. A rule over the engine's own errors, which the
game's counters do not see, goes into `LOG_RULES` of `log_watchdog.py` instead and not into the JSON (ARC-DEV-6725). The counters reset like the Python rules
(a process start or a built AI host); a save load does not reset them (the limit above). The vectors compare the set of rule, severity
and count; the game counts `dialog-without-node` as one row (the first line's detail), the Python rule lists one hit per line.

### Owner QA page (ARC-DEV-2187)

`./arcanum qa` is the owner's local check page (slice 2a of epic #2185; `tools/local_dev/qa.py` and `qa_page.html`, Python standard
library only). It lists the steps of [the owner re-check list](owner-checks.md) and records the owner's result per step.

- **Start.** `./arcanum qa` fetches `origin main`, reads the list and the task files of `docs/project/owner-rechecks/` from `origin/main`
  through the parser of ARC-DEV-2186 (no checkout is written: run from any checkout, also a worktree), binds `127.0.0.1` only on a
  free port (`--port N`), answers one ping through its own socket, prints `qa: started: URL` and opens the page (`--no-open`
  prints the URL only). `--check` does the start and the ping and stops (the start check: it must print `qa: started` and
  `check passed` within a minute); `--dry-run` reads the list and shows the paths, the counts and the unsent issues, starts no
  server, writes nothing and calls no `gh`; `--no-fetch` and `--ref REF` read the list as it is; `--data-dir` and `--reports-dir`
  replace the two folders below. A page and every `/api` call need the random token in the printed URL, the `X-QA-Token` header on a
  POST, and a `127.0.0.1` or `localhost` Host header, so another web page or a rebound DNS name cannot post a result.
- **Page.** Sections with the step, its expected result, progress per section, filters (all, open, new since the last visit, one
  section) and per step `same` / `differs` / `cannot test` / `open`, a note and the report dropdown. A step the list already marks
  (`same (...)`) shows that until the owner records a result. Keys: `j`/`k` step, `s` `d` `c` `o` status, `n` note, `r` reload the
  list. "New since the last visit" is the step ids that were not in `local/qa/state.json` when the page started.
- **Reports.** The dropdown lists `artifacts/packages/macos/reports/` of the main checkout (name, local time, the first line of the
  player's text from `report.md`; nothing else of a report is read); the newest report taken after the step was opened on the page
  is preselected. A result stores the folder name only. A report whose `report.md` head has the line `Check: ARC-TYPE-NNN#k`
  (ARC-DEV-2189, below) is listed under that step first, marked `★`, and the newest one is preselected for the step, whatever
  its time; a report tagged for another step is never preselected by time.
- **Active check (ARC-DEV-2189).** A step the owner picks on the page (click, `j`/`k`, a Tab focus, the `s` `d` `c` `n` keys on the
  highlighted step, Reopen) has its id written as one line into
  `local/qa/active-check.txt` of the main checkout (git-ignored; the viewer's Ctrl+B reads it and tags its report, see the
  [bug report](../rendering/terrain-viewer.md)). The file is removed when the page starts and when it stops (Ctrl-C), and the viewer
  ignores one older than 12 hours. `POST /api/active {"step": ID or null}` writes or clears it (only a step of the list).
  ARC-DEV-3841: the step the page selects itself after a mark moved the marked one to the answered group is highlighted only and the
  file is cleared, so a report is not tagged with it until it is picked; the focus the page sets itself and the focus a window
  coming back restores do not pick (`PageActiveTests` in `test_qa.py` runs the page's script under macOS JavaScriptCore or node).
- **Results.** `local/qa/results.jsonl` of the main checkout (git-ignored with the rest of `local/`): one JSON event per line,
  appended under a file lock, the latest event of a step wins, an unreadable line is skipped and counted. A result can be changed
  later; the page and `qa sync` read the same file, so a restart loses nothing.
- **Differs.** Marking `differs` runs `gh issue create` at once on the owner's Mac: the title starts with the step id, the body has
  the section, step, expected result, the owner's note and the report folder's *name*; labels are `bug`, `type:*` from the section's
  task code and the `area:*` label of issue `NNN` when that issue's title starts with the code. Screenshots, saves, logs and the
  player's report text are never put into an issue. The issue number is stored for the step: a repeat, a later change to
  `same` and back, or a second click never creates another issue. A failure (no `gh`, no network) keeps the result, shows the error
  with a Retry button, and `./arcanum qa sync` (`--dry-run` first) creates the issues of the `differs` steps that have none.
- **List snapshot and overlay (ARC-DEV-2190).** The page writes `local/qa/checks.json` (text only: id, section title, step, expected,
  list status, the list's commit) whenever the serving page reads the list (start, Reload; ARC-DEV-2236: `qa sync`, `--check` and `overlay off` never replace it, `overlay on` writes one only when none exists; `qa sync` names a differs step that left the list), so the
  in-game overlay lists the steps without Python. `./arcanum qa overlay on|off` writes or removes the marker `local/qa/owner-qa.on`
  (the environment variable `ARC_OWNER_QA=1` also turns the overlay on); a build without the marker or the variable, such as a
  player's, is unchanged. The game appends its results to the same `results.jsonl` in the same format plus `build` (the build's
  commit) and `src: game`; the running page creates the issue of a new `differs` every 20 s (a failed attempt waits for `qa sync`),
  and `qa sync` does it on demand, once per step either way. See the [viewer](../rendering/terrain-viewer.md#owner-checks-overlay-arc-dev-2190).
- **Picked checks only (ARC-DEV-3245).** The viewer writes `active-check.txt` only for a step the owner picked (a row of the
  overlay, Next open, Reopen, a mark; the page's opened step is followed). The step the overlay chooses itself at its start or after a
  report is shown, not written; see the [viewer](../rendering/terrain-viewer.md#owner-checks-overlay-arc-dev-2190).
- **Answered checks (ARC-DEV-2768).** A step is answered when its status is not `open` (a mark, or the list's own), or a report folder is
  recorded in its result (the overlay's Send, or a Ctrl+B report tagged with the step, which the game records in `results.jsonl` with the
  status the step shows), or a report whose `Check:` line names it is in the reports folder (a report sent while no QA folder was found).
  The page lists the answered steps in a collapsed "Answered (n)" group at the end, each with the day of the mark or report; the
  progress bars and the open count count them as checked. **Reopen** (button or `o`) appends an `open` result with `"reopen":true`,
  no report and the note kept: the step is listed again, and reports older than that event no longer answer it. `POST /api/reopen`.
- **Stale list and stale check (ARC-DEV-3130).** A `checks.json` older than 72 hours (its `ts`, else the file time) is the list of an earlier
  build: the overlay shows no steps and says so, clears `active-check.txt` and picks no current step (the game used to rewrite the file at
  every start with the first unanswered step of that old list, so a check of 2026-11-15 was stamped on every later report). ARC-DEV-3246:
  a list that passes the limit while the game runs is dropped the same way at the overlay's next reading of it (opening it, a mark,
  Reopen, a sent report) or, with the overlay closed, at the game's two-second poll (ARC-DEV-3859; the same poll takes a list written since while the game holds no steps, ARC-DEV-3885), and a list dated more than 1 hour ahead of the clock is refused like an old one. A Ctrl+B
  report is tagged with the active step only when the folder's list is fresh and has the step and the step was not answered more than 12 hours ago (a mark or report of the last 12 hours still tags, so marking then describing with Ctrl+B works); a bare
  active file with no `checks.json` beside it (an automated run) is taken as it is. `./arcanum qa refresh` (`--dry-run` first)
  rebuilds `checks.json` from the ref without starting the page and removes an `active-check.txt` that names a step the list does not
  have; `overlay on` rebuilds a missing or stale snapshot too. The page rewrites it as before at start and Reload.
- **Later.** The write-back of statuses to the list works from the same results file.

Tests: `python3 -B -m unittest tools.local_dev.test_qa` (synthetic list, fake `gh`, a real localhost socket); the page itself is
checked by opening it (`./arcanum qa`) and ticking a step.

### Queue order (ARC-DEV-390)

Smoke speed diagnosis measured 3/4 of a smoke call's time as waiting
for the single Godot slot behind a few runs of 5 to 11 minutes (`walk`, `container-click`); a first-come first-served
queue is the worst order for such a mix, and a project import waited for a window run to start 2.5 s of work.

- **Declared length.** Every run carries an estimate in seconds: `--estimate SEC` on `./arcanum run`, or the kind's default
  (`window` 60, `headless` 60, `export` 300, `dotnet` 60, `quick` 15, `solo` 180) when none is given. `./arcanum smoke` declares its
  own per step (`smoke.estimate`: a viewer run is about 15 s plus 1.5 s per stage and the named `SLOW_STAGES`, the whole map battery 60 s, the Crash
  Site smoke 110 s, `walk` 540 s, `container-click` 700 s, `census` the three-map sample about 12 s, measured, no slow stage since ARC-DEV-4416). The estimate only orders
  the queue; it is not a limit (`--timeout` is) and a wrong one costs its run a different place, nothing else.
- **Order.** The key of a waiting run is its arrival time plus 3 times its estimate (`ORDER_WEIGHT`); the lowest key goes
  first, equal keys by number, and the owner's own viewer launches stay first of all; `./arcanum main-smoke` queues its steps after every other run (`LOW`, [rolling smoke](#rolling-smoke-on-main-arc-dev-2226)). A 20 s run that arrives within
  about 30 minutes of a 10 minute run therefore starts before it, runs with equal estimates keep the arrival order, and
  no run is passed by a run that arrives more than 3 of its estimates after it, so none starves (the merge turn's holder goes
  first, below). The key is written in the ticket, so every waiter computes the same order. `./arcanum queue` lists the waiters in this order.
- **The merge turn first (ARC-DEV-6113).** <a id="the-merge-turn-first-arc-dev-6113"></a>While a checkout holds the
  [merge turn](tasks.md#merge-turn), its waiting runs go before those of every other checkout, in every kind and lane; they
  keep the order among themselves. The owner's launches and `./arcanum package` still go first, running runs are not stopped, and
  lanes, places, the pause and the playing mode are unchanged. A [second smoke step](#two-steps-at-once-arc-dev-5512) of the holder goes
  only before other second steps, and a `LOW` run stays behind. Runs queued before the turn move forward within a poll
  (0.25 s), and after `return` or a lost turn they are ordinary again.
  - **Solo and export runs.** Nothing starts beside a running one. A waiting one of another checkout is passed only by the
    holder's Godot runs queued within 3 of its estimates after it (9 minutes for a default `solo`); a later one keeps its ordinary
    place behind it. So no row of merges pushes it back without end.
    A short run held back so does not take the place of a longer one of the holder queued before it. A run of the
    single-slot rollback or of a wrapper without lanes also runs alone and counts the same.
  - **Mechanics.** The run's own wrapper reads the holder from `merge-turn.json` and writes a priority half a step lower
    (`TURN_STEP`) into its ticket (`run_queue.turn_priority`); all others order by the ticket. A wrapper from before this
    change therefore sees the same order, and its own runs just do not move forward: merge `main` before queueing. `./arcanum queue`
    marks the holder's runs `merge-turn`; `history.jsonl` (`mergeTurn`) and `--history` mark those that ended with the place.
- **Quick runs.** The project import of a new checkout and `./arcanum smoke self-test --headless` are `quick`: Godot
  without a window that ends in seconds, on its own checkout's project folder, so it runs beside the Godot slot (up to
  two at once) instead of waiting for it; a `window` or `headless` run of another checkout does not wait for a quick one,
  and an export does. Two sessions in one checkout still never open its project folder at once (the checkout is the folder
  holding `.git` above the one the run was queued from): a quick run waits for a running or earlier queued Godot or quick
  run of the same checkout and, held back so, takes no quick place from another checkout's run; a Godot run waits for a
  running or earlier queued quick run of its checkout. `quick` is for a command that is itself one Godot run: a
  `./arcanum run` inside a quick run is refused (it would wait for its own parent).
- **Old wrappers.** Another checkout that has not merged ARC-DEV-390 yet queues tickets without an estimate and waits by
  number only; while any such ticket waits, every wrapper orders by number too (the old rule), so an old and a new waiter
  can never wait for each other, and the order by length returns when none is queued. An old wrapper ignores `quick` runs
  (an old export may start while a 3 to 12 s quick run of another checkout ends); merge main before queueing.
- **Replay.** The 4,971 runs of 2026-11-07 to 11 replayed on one slot: first come first served 142 s mean wait (62
  person-hours in all); this order with the declared lengths about 83 s (about 38 hours), open-loop, so a
  projection; the long runs wait longer (a 10 minute run about 100 s more on average). `history.jsonl` now records each
  run's `estimateSeconds`.

### Godot lanes (ARC-DEV-400)

The measurement of ARC-DEV-397 (2026-11-11, in its thread; not kept in git) showed the single Godot slot is not a
resource limit: up to four smoke windows ran side by side on the owner's Mac (about 650 to 800 % CPU, 3 GB, 10 of 10
four-window repeats green at load 12 to 40), while a replay of the 94 hours of history on one slot gave 76 hours of
waiting against about 3 hours with a heavy lane and two short lanes. The owner approved the lanes (2026-11-11).

- **Three lanes.** A `window` or `headless` run declaring more than `HEAVY_SECONDS` (90 s: `walk`, `container-click`, the
  Crash Site smoke) takes the one **heavy** lane; any other takes one of the `DEFAULT_SHORT_LANES` (2) **short** lanes.
  The lane is fixed when the run is queued (from `--estimate` or the kind's default) and written into its ticket; the
  [queue order](#queue-order-arc-dev-390) still decides who is next within a lane. A run waits for the runs of its own lane, for
  an exclusive run (below) that is running or ahead of it, and for runs of its own checkout, but no longer for the other
  lane: a long run does not block a short one and the reverse. After about a day of the history the short lanes are
  to be raised to 3 (`DEFAULT_SHORT_LANES`, or at once with the variable below); the history shows the red-run counts.
- **A package build goes first.** `./arcanum package` (so `daily` too) queues its export with the owner's front priority, like
  `./arcanum area|world|map`: it waits for the runs already holding a place and for nothing that arrives later. Before
  this, an export was ordered by its arrival plus 3 of its 300 s estimates, so smokes arriving within 15 minutes kept
  passing it (ticket 12945 waited with 4 to 9 runs ahead of it, 2026-11-11).
- **An export runs alone.** It waits for every running Godot run of every lane (and those ahead of it in the order),
  and Godot runs that are later in the order wait for it, as before; it still waits for running `dotnet` and `quick`
  runs. Exports are one at a time.
- **One checkout, one run** (except the [two steps of one `smoke pr`](#two-steps-at-once-arc-dev-5512)). Two Godot runs of one checkout (the folder holding `.git` above the folder the run was queued
  from) never run at once, in any lane, and neither do a Godot run and a `quick` run of it: they share the checkout's
  project folder. A run held back by its own checkout's run takes no place of another checkout's run in its lane.
  So the lanes run the threads of different checkouts side by side; they do not speed up one thread's own chain.
- **Rollback.** `ARCANUM_QUEUE_LANES=0` (or `off`) makes the wrapper queue its Godot runs as the old single slot: such a run
  is recorded with lane `single` and runs alone, and every other wrapper waits for it and it waits for them. Any other
  value that is not a whole number from 0 to 8 does the same and prints a note. `ARCANUM_QUEUE_LANES=3` makes 3 short
  lanes. The variable is read by each wrapper, and every wrapper counts the short places from its own value, so keep it the same
  in every lane's shell: set it in the shell profile to roll back for all of them
  (a single wrapper that sets it only serialises its own runs); a ticket from a wrapper from before the lanes is also read as `single`.
- **Owner's caps (ARC-DEV-1353).** The variable above is per wrapper; one setting for every thread lives in the queue folder
  (`settings.json`, read by every wrapper at every poll, never created by a read). `./arcanum queue --set-lanes N` stores
  the number of short lanes (0 to 8; `0` is one Godot run at a time, `1` is one short plus the one heavy lane, so two at
  once, `default` removes the setting); a wrapper's own `ARCANUM_QUEUE_LANES` still wins in that wrapper. `./arcanum queue
  --set-max-load X` (`off` removes it) is a load guard: a Godot or `quick` run whose turn has come does not start while another
  Godot run is running and the one-minute load average is above X, and prints `waiting-for=load below X`; a lone run always
  starts, so nothing waits for ever. `./arcanum queue` prints the caps in force on its last line. The caps hold for every
  checkout that has this code; a checkout from before ARC-DEV-1353 ignores the file until it merges `origin/main`. The caps
  count Godot lanes only: `dotnet` runs (2 places) and `quick` runs (2 places) come on top, so a machine under strain
  takes `--set-lanes 0` or `1` and a guard around 12 to 16.
- **Same environment.** The lanes need no change to a command: every lane's smoke still has its own settings and saves
  per process (the system pointer is gated, ARC-DEV-060).
- **Red runs per lane.** The history of every Godot run (`history.jsonl`, and `./arcanum queue --history N`) records its
  `lane`, the other Godot runs running at its start and end (`peersStart`, `peersEnd`) and the load average at its start
  and end (`loadStart`, `loadEnd`). `./arcanum queue --lanes [--history N]` counts per lane the runs and the red ones
  (a non-zero exit that is not the wrapper being stopped with SIGHUP, SIGINT or SIGTERM), split into runs that ran alone
  and runs that ran beside others, and lists the latest red runs with those conditions, so a red run at a high load
  (the measurement had one self-test red at load 37 that was never explained) is compared with the same lane's
  red rate alone. Runs from before the lanes are put in the lane their length would take, without a peer count, as the baseline.
  Stages and timings are not recorded here (ARC-DEV-399).

### Steps of a full set (ARC-DEV-5513)

A full set (`--zones core`) is 127 stages in 27 viewer processes; it was 40. (The `complete` run lists its stages without `map` and
`resources` and with the heavy zones: there `dead-window`, `teleport-follow` and `stick-walk` are the step `stages-main-alone` and the other
stages of the rows `main` and `main-alone` share `stages-main`.) `STAGE_NEEDS` decides the grouping. The start is the
median time outside the stages (`outsideStagesSeconds`) of the passing runs of 2027-01-01, other lanes working.

| Step (`stages-...`) | Start, s | Stages | Why it is a process of its own |
| --- | --- | --- | --- |
| `main-menu-launcher-menu` | 9.1 | `launcher`, `menu` | starts without inputs; Play ends in the main menu, where `menu` runs, so `menu` alone was a second run of the same check |
| `main` | 8.0 | the 15 stages the viewer runs beside `map`: `map`, `resources`, `transfer`, `stream`, `cast` and others | the viewer runs these beside `map`; ends in a moved window |
| `main-pad` | 9.9 | `pad`, `pad-turn` | no reason of their own: they divide the step below by its time (`StageNeeds.part`, ARC-DEV-7091) |
| `main-alone` | 8.8 | the other 47 stages of that place, which the viewer runs only without `map`, with `critter-fall`, `fidget`, `dead-window`, `teleport-follow` | the viewer skips most of them beside `map` |
| `main-debug` | 5.9 | `debug-travel`, `fallen-place`, `follower-far`, `inv-carry`, `outside-light`, `take-return`, `waiting-inventory` | debug mode |
| `town` | 7.5 | `door-close`, `stick-door`, `indoor-fade`, `roof-walls`, `sheet-cycle`, `npc-shot`, `item-aim`, `npc-throw`, `fire-order`, `talk-teleport`, `follow-town`, `wading`, `object-shadows`, `press-key`, `pad-target`, `pad-target-menu`, `pad-choice`, `pad-slots`, `pad-town` | start sector |
| `wild` | 5.9 | `plants`, `sleep`, `encounters`, `pad-map` | start sector |
| `shrine` | 6.2 | `altar`, `npc-tile`, `npc-wander` | start sector |
| `s1450x1323-npc-roof` | 5.2 | `npc-roof` | start sector |
| `s969x1025-scenery-use` | 7.1 | `scenery-use` | start sector |
| `s972x1025-door-talk` | 6.6 | `door-talk` | start sector (its doors are outside the window of `scenery-use`) |
| `crash-site-cave` | 4.8 | `tile-ghost`, `surround`, `bed`, `bed-blow`, `pad-covered`, `relight`, `tech-craft`, `tech-products` | map |
| `bmc` | 6.6 | `raised-body` | map (bodies the map data holds dead that can be raised) |
| `roseborough-inn2` | 4.6 | `stick-door-inside` | map (shut doors that are not locked) |
| `tarant-sewers-02` | 7.2 | `junk`, `press-ladder` | map |
| `tarant-city-hall-downstairs-guard-witness` | 4.3 | `guard-witness` | map |
| `tulla-interior-battle-conveyance` | 4.4 | `critter-light`, `worldmap-interior` | map |
| `crematorium-lev-1` | 4.1 | `walked-offset` | map, with a hero |
| `crematorium-lev-1-menu-scene` | 4.3 | `scene` | map, main menu; ends on another map |
| `main-menu-options` | 5.6 | `options` | needs the menu of a fresh start and settings nobody saved; closes the menu |
| `main-menu-death` | 5.5 | `death` | needs the menu of a fresh start; ends in play |
| `main-menu-slides` | 5.4 | `slides` | the same, and 90 s long |
| `main-menu-bar` | 5.6 | `bar` | the same |
| `main-menu-pad-start` | 5.6 | `pad-start` | starts and ends a game of its own |
| `main-menu-start-screen` | 21.6 | `start-screen` (its time is in the number) | watches the start itself |
| `main-menu-perf-menu` | 5.4 | `perf-menu` | measures the process start itself |
| `town-perf` | 5.9 | `perf` | measures the start and the first opening of each window |

- **The longest step divided (ARC-DEV-7091).** `stages-main-alone` was 49 stages and 482 s beside other lanes (338 to 600 s in the day's runs),
  so no set was shorter than it. `pad` and `pad-turn` went to `stages-main-pad`, and three waits for something that never came went away: each ran to its
  bound of 60 s in every set and the stage passed. All three waited, after a stage that had set the world's test time, for what only
  the world's own frame does; they now ask for it themselves and check it afterwards.

  | What | Before, s | After, s |
  | --- | --- | --- |
  | `map`: the hover rings wait for the AI host | 95 (median of the day) | 29 |
  | `created-critter`: the decoy's blast waits for its eye candy's callback | 66 | 7 |
  | `companion-click`: the hero who stands up again | 66 | 8 |
  | `pad` | 122 to 242 | 64 |
  | `stages-main-alone` / `stages-main-pad` | 482 | 99 / 103 |
  | `stages-main` | 177 | 93 |

  `pad` waits by frames, about 12,050 of them, and a process that presents its window spends at least 9 ms on each: in a sample of 5 s
  at least 36 % of the main thread's time was the wait for the window's next picture (`CAMetalLayer nextDrawable`), with vsync on or off. It now draws
  without presenting, as the self-test does, and the release of a button takes one frame instead of two (about 9,600 frames).
- **The declared seconds decide what runs side by side**: the queue runs one step declared over 90 s at a time, so `SLOW_STAGES` names the
  long stages by the journal, and `stages-main-pad`, `stages-town` and `stages-main-menu-slides` take turns while the others run beside them.
- **What the reasons that did not hold were.** "Moves the clock", "replaces the session", "leaves state behind", "fails in a longer
  list" are older than the baseline load at each stage boundary (ARC-DEV-1187, ARC-DEV-5001), which puts the session and its clock
  back. "Moves the window" holds, so the viewer now undoes it: before `dead-window`, `debug-travel`, `follower-far`,
  `teleport-follow`, `talk-teleport`, `follow-town`, `inv-carry`, `take-return`, `fallen-place`, `outside-light` and `waiting-inventory` it loads the baseline save if the first window is no longer
  shown (`ReturnToSmokeBaselineWindowAsync`, line `ARC-DEV-5513 stage-return before NAME`, about 1.2 s; a return that fails fails
  the run). `fire-order` finds the same fireplaces in the town window, one sector away.
- **The return does not cover every stage.** `transfer`, `stream`, `movies`, `npc-shot`, `worldmap` and the others of `LATE_STAGES` move
  the window themselves or need the living hero, and call no return; `dead-window` and `teleport-follow` (`AWAY_STAGES`) are
  dispatched among them and never share a process with them, whatever the request names.
- **A new stage** shares a process unless a reason above holds. A stage that starts on the first window and is dispatched after one
  that leaves it calls the return first; one that leaves it and is dispatched before a stage without the return goes into `AWAY_STAGES`. A stage that fails only in its group goes back to
  `own=True` with that reason written beside it.
- **What a start consists of** (main map at the Crash Site, one stage, a busy Mac, seconds): engine and .NET 0.8, the map load on
  its worker about 5 (the strict read of the records about 1.7 to 2, the art frames about 1, the window plan about 0.8), the
  publication and first frame about 0.8, the exit 0.2. The JIT is part of all of it, so a smoke runs with `DOTNET_TieredPGO=0`
  (`JIT_SETTING`): the profiling tier compiles hot code an extra time, which a process of seconds does not earn back. On the main map
  the load took 4.6 and 4.1 s without it and 5.3 and 4.9 s with it; in the cave the difference was lost in the noise. A larger
  first GC generation and an optimized build were tried and gave nothing. The timings `perf` and `perf-menu` print are therefore
  not comparable with those from before 2026-12-24.
- **Measured** (2026-12-24, three full sets each way in turn, two steps at once, other lanes working; every set passed):

  | | Viewer seconds | Outside the stages, s | Wall, s | Load average at the start |
  | --- | --- | --- | --- | --- |
  | 40 steps | 723, 757, 753 | 300, 308, 300 | 412, 493, 672 | 29, 67, 18 |
  | 22 steps | 608, 515, 520 | 195, 135, 133 | 417, 483, 395 | 34, 22, 22 |

  Medians: 753 to 520 viewer seconds (-31 %), 493 to 417 s of wall time (-15 %). The wall time follows the free places of the Mac more than
  the steps, and three runs are a small sample. The longest step is still `stages-main` (about 115 s).
- **A failure inside a group** ends the process. The step says `stopped in stage NAME; not run: A, B`, the history keeps that line
  and the stages that passed, and `verify-pr` counts only those as run. `--retry` still runs the unfinished ones one to a process.

### Two steps at once (ARC-DEV-5512)

`./arcanum smoke pr` runs its viewer steps up to two at once, the longest first (the build and the import stay one after the
other before them). Every step is the same queued run with the same checks, records and summary; its lines carry the step's
name in front (`[stages-main] FAIL ...`), and the summary keeps the plan's order.

- **What two viewers of one checkout share.** Nothing they write, so no copy of the project folder is made (disk: 0). Read from
  the code and a trial of 2026-12-24 (`stages-main` beside five other steps, open files by `lsof`, changed files by `find -newer`):

  | Shared | During a run |
  | --- | --- |
  | project folder, `.godot`, built assemblies | read only: no file or folder of the checkout changed; the build and the import, which write them, end before the first viewer starts |
  | settings, saves, evidence, bug reports | a folder per step (`*_TEST_PATH`) or per process (`ViewerAutomatedStorage`) |
  | `user://` (`logs/godot.log`), Metal shader cache, movie cache in the temp folder | shared by every checkout's viewers since the lanes (ARC-DEV-400); no smoke reads `godot.log`, each run's log is its own `run-logs` file |
  | focus guard library | built before the first step, then read only |
  | captures | only where `--env` names a file, so a run with `--env` goes one step at a time |

- **The Mac's limit is the same.** The second step takes a place that is free, never one more: at most the short lanes plus one
  heavy run ([Godot lanes](#godot-lanes-arc-dev-400)). `solo`, `export` and the playing mode hold it like any window run: it
  waits for a running one, and for a waiting one that would hold back the checkout's next ordinary step.
- **Other checkouts first.** A waiting second step stands behind every other run. It starts only when no other Godot run could
  start instead, no second step runs anywhere on the Mac, and one more place stays free after it (3 short lanes: at most two
  runs go on when it starts). So the next run that arrives starts at once. A run declared over `HEAVY_SECONDS` never
  starts as a second step; while another checkout uses the heavy lane, the smoke runs short steps first and its long ones after. With three short lanes, two full sets and a single step therefore start as they would without second
  steps; only when all four places are wanted does the last run wait, for the rest of one short step.
- **Mechanics.** The two tickets carry the same `pair`; the later one is `second` with priority `LAST`. When the first step ends
  before the second has started, the waiting one becomes the first and counts as queued at that moment (its `waited` starts there).
  `lane` is the place a run holds; when that is not the lane of its length, `nature` names the latter. A checkout from before
  this change counts the places right and may let a long run wait for a second step. `history.jsonl` marks a second step (`second`).
- **Stop.** Each step runs in a worker process of the smoke (`tools/local_dev/smoke_pair.py`). A stop is passed to those workers by
  process id, and each stops its own run; a worker whose smoke was killed stops while it waits for its turn.
- **Measured** (2026-12-24, 41 steps without the build, one way and the other in turn, other lanes working). First three pairs:
  13.7, 13.9, 20.9 min one at a time and 9.2, 8.4, 15.8 two at once (medians 13.9 and 9.2, -34 %). After the second step stopped
  yielding to exports far down the queue and the first hand stopped waiting for a used heavy lane: 11.8, 13.3, 13.0 and 14.9, 6.0,
  7.7 (medians 13.0 and 7.7, -41 %). Three runs each way
  are a small sample: in one pair two at once was slower (14.9 against 11.8), with about two other viewers running all the
  time against one. The gain is there when places are free.
- **Back to one step at a time.** `./arcanum smoke pr --one-at-a-time ...` for one run; `./arcanum queue --set-smoke-steps 1` for
  every checkout at once, also for a smoke that is running (`2` turns it on again). `--low-priority` (the rolling smoke), `--env`
  and `--take-focus` runs, and `complete`, `full` and `map`, go one step at a time.

### dotnet memory limits (ARC-DEV-300)

On 2026-11-08 the owner's Mac (24 GB) froze and rebooted while the packaged game was running: a snapshot taken 4 s
before the WindowServer watchdog showed 153 `dotnet` processes (about 17 GB; 147 orphaned MSBuild worker nodes and
compiler servers of many worktrees), the game itself 1.3 GB. The game's own crash (`SIGABRT` in `flushBuffer`) came
after the freeze. The rules that follow keep a lane's builds from leaving processes behind:

- **Two dotnet places.** At most `DOTNET_SLOTS` (2) `dotnet` runs of all lanes run at once; the next waits in arrival
  order (`ARCANUM_QUEUE queued ... waiting-for=#N`). Godot runs do not count against them. A nested run
  (`./arcanum run --kind dotnet` inside a window run) uses its parent's place. Run every `dotnet restore/build/test`
  through `./arcanum run --kind dotnet`; a `dotnet` started by hand is outside the limit.
- **No build server outlives its run.** The environment of every queued command sets `MSBUILDDISABLENODEREUSE=1`
  (no reused MSBuild worker nodes), `DOTNET_CLI_USE_MSBUILD_SERVER=0` and `UseSharedCompilation=false` (no shared
  Roslyn `VBCSCompiler`, about 1 GB and shared by every worktree); a Godot run's own C# build inherits them.
  [`Directory.Build.rsp`](../../Directory.Build.rsp) adds `-nodeReuse:false` to every MSBuild-based `dotnet` command (build,
  test, restore, publish) in this repository, queued or not.
- **Nothing left of the run's group** (ARC-DEV-3774). A command that ends by itself, also one that dies by a signal
  (a `SIGBUS` of the runtime, [#3134](https://github.com/Simarglok/arcanum-steamwoven/issues/3134)), can leave its MSBuild
  worker nodes running; they are in the process group of the run. Before the run gives up its place, the wrapper gives
  what is left of that group 2 s to end, then stops it (SIGTERM, SIGKILL 10 s later) with a
  `note: ... stopping what the command left` line. No other group is signalled. So a process that must outlive its run
  starts in a session of its own. A wrapper killed with SIGKILL during its command does none of this.
- **Cleanup after the run.** When a `dotnet` run ends and no other `dotnet` run holds a place, the wrapper runs
  `dotnet build-server shutdown` with the pinned SDK (`DOTNET_ROOT`, from the repository's folder), which stops
  servers left by commands outside the queue. It runs after the run's PASS/FAIL line is printed, and a failure is only a note
  (`ARCANUM_QUEUE note: build servers not shut down: ...`), never a changed exit code. It skips when another `dotnet`
  run holds a place; a Godot run's own C# build is covered by the environment above. A wrapper killed with SIGKILL
  frees its place at once and runs no cleanup, so its leftovers wait for the next shutdown. Type it by hand as `$(python3 -B tools/local_dev/sdk.py)/dotnet build-server shutdown` from the
  checkout: a bare `dotnet` may be Homebrew's 8.0.131 first on `PATH`, which `global.json` rejects (`sdk-not-found`).
- **Not limited.** `-maxcpucount` cannot be capped from `Directory.Build.rsp`: the `dotnet` CLI passes a bare
  `-maxcpucount` after it (probed: 14 nodes), so one build still uses all cores while it runs. The two places bound
  how many builds run at once.
- Tests that start the wrapper set `ARCANUM_QUEUE_BUILD_SERVER_SHUTDOWN=0`, so a test never stops the real servers.

### The SDK folder of a checkout (ARC-DEV-3775)

Each major .NET version has its own folder, and `tools/local_dev/sdk.py` chooses it from the checkout's own `global.json`:

| `global.json` | Folder |
| --- | --- |
| 8.0.x (branches from before 2026-12-24) | `~/.local/share/dotnet` |
| 10.0.x | `~/.local/share/dotnet10` |

Never put a second major version into one folder: Godot starts the newest runtime it finds there, whatever the project targets, so
SDK 10 in the .NET 8 folder would move every older checkout to runtime 10. With two folders both kinds of checkout run at the same time.

- The queue, the smoke runner, `viewer-tests`, the oracle, the packager (by the packaged commit's `global.json`) and the validate
  scripts all ask `sdk.py`; a shell uses `python3 -B tools/local_dev/sdk.py`. A `DOTNET_ROOT` that names a folder of the table is
  ignored, because the pin decides; any other `DOTNET_ROOT` is used as given.
- A missing SDK is refused before the run (exit 120 from the queue) with one line that holds the install command: Microsoft's
  `dotnet-install.sh`, no password, no `PATH` or profile change.
- Which runtime runs: the client and the viewer print it at start, `ARC-DEV-047 build ... runtime=10.0.16 user=...`.
- **After merging the switch into an older branch:** run `dotnet restore` (through the queue); `bin` and `obj` need no cleaning. A
  conflict in a `packages.lock.json` is resolved by taking either side and running `dotnet restore PROJECT --force-evaluate`.
- **The way back to .NET 8:** revert the switch commit's changes to `global.json`, `Directory.Build.props`, the project files and the lock files, and
  restore. `sdk.py` then chooses the .NET 8 folder by itself, so that folder stays installed; the oracle receipts need the versions
  from before the switch too, because the compiler of SDK 10 emits other IL. The packages follow it
  ([packaging](packaging.md#the-way-back-to-net-8)).
- The nightly daily gets no `DOTNET_ROOT` from launchd (only `HOME` and `PATH`) and finds the folder the same way.

### Runtime faults of the .NET 8 toolchain (ARC-DEV-3134)

Some `dotnet` runs fail on unchanged files with a result the build cannot produce by itself. The cause is **not**
the shared compiler server or reused build nodes: queued runs turn both off
([above](#dotnet-memory-limits-arc-dev-300)) since 2026-11-08, before the first of these reports, so each compile of a
queued run is its own process.

| Seen as | Issue |
| --- | --- |
| `System.MissingMethodException` for a method of Roslyn itself, in a compile | [#3134](https://github.com/Simarglok/arcanum-steamwoven/issues/3134) |
| `error AD0001`, an SDK analyzer throwing the same exception | [#3401](https://github.com/Simarglok/arcanum-steamwoven/issues/3401) (closed as a duplicate of #3134) |
| `error MSB4242`, the workload resolver failing on an empty sequence | [#3677](https://github.com/Simarglok/arcanum-steamwoven/issues/3677) |
| a restore or build dying by a signal (exit 138, `SIGBUS`, seen once) or an abort inside `libcoreclr.dylib`, with a `dotnet-*.ips` report in `~/Library/Logs/DiagnosticReports` | #3134 |

**Established** from the macOS crash reports of 2026-12-02 (Apple M4 Pro, macOS 27.2, SDK 8.0.425, runtime 8.0.31):
`dotnet` died inside `libcoreclr.dylib` three times, 0.5 to 1.3 s after its start. One was a `SIGBUS` in
`Dictionary::PopulateEntry` (queue run 65782, exit 138); two were aborts, one after a hardware exception and one from an
unhandled exception in `PreStubWorker` (which queue runs they belong to is not known). The `PopulateEntry` stack matches
one reported in the comments of
[dotnet/runtime#119761](https://github.com/dotnet/runtime/issues/119761). The race fixed for it, a generic dictionary
layout published without a memory barrier on arm64
([dotnet/runtime#129763](https://github.com/dotnet/runtime/pull/129763)), went to .NET 11 and was backported to
.NET 10 ([dotnet/runtime#131099](https://github.com/dotnet/runtime/pull/131099)); no .NET 8 backport was found, and
.NET 8 support ended in November 2026.

**Not proven:** that this race, or one runtime fault at all, produces the three build errors of the table. They are
consistent with it (each is impossible for unchanged files in a fresh process, and the SDK's folders for the SDK
version and the workload manifests date from August 2026). 6508 evaluations of `Arcanum.World.csproj` and 404 compiles of it, four at once, reproduced
nothing, so a bounded run cannot compare a mitigation.

No retry and no runtime setting is added to the queue. The project moved to runtime 10.0.16 with ARC-DEV-3775; a branch that has
not merged that change still runs on .NET 8 and can see these faults ([what to do](pitfalls.md#runs-and-their-results)). One of
them on .NET 10 is new evidence: report it on #3134.

### Abort in the background collection (ARC-DEV-2997)

**Seen as:** a Godot run that ends with exit `-6` and, as the last log line, `Fatal error. Invalid Program: attempted to
call a UnmanagedCallersOnly method from managed code.`, without a managed stack trace. Three cases are known (tickets
51039, 58208 and 140500; 2026-11-19 to 2026-12-24); the last was the one crash-signal death in about 3,800 queued window runs of
14 hours. The text is a follow-up: Godot's crash handler calls managed code on the collector's thread, which the runtime
refuses. The cause stands above it in the macOS crash report.

**Established** for ticket 140500, the one case with a report (runtime 8.0.31, Apple M4 Pro):

- The fault is a read at address 0 in `gc_heap::background_mark_simple1`, called for an object that a GC handle holds: an
  object it refers to had no method table (type) yet or any more.
- The main thread was in the synchronous start of the map load. No .NET thread pool thread existed, so none of our loader
  tasks had run. Our code has no `unsafe` block; the native calls that write into our memory match in size.
- Runtime 8.0.31 stores an object into a GC handle without a memory barrier (`HndAssignHandle`), so on arm64 another thread
  can see the object before its contents. A console program without Godot and without our code shows this on the same Mac:
  writers publish new objects through weak
  handles while readers check them, and 5 s runs found 8,708 and 9,492 half-written objects in 1.4 billion reads each; with
  a full memory barrier before the store, two 10 s runs found none in 5.9 billion.
- That defect is fixed by [dotnet/runtime#130213](https://github.com/dotnet/runtime/pull/130213) in .NET 11 and, by
  [its backport](https://github.com/dotnet/runtime/pull/130224), in .NET 10 from 10.0.11. The last .NET 8 and 9 releases
  (8.0.34, 9.0.23) do not have it, so no .NET 8 patch helps.

**Not proven:** that this defect caused the abort. It fits (a handle, the concurrent collector, arm64), but the same
program did not crash the collector: four runs with 4,411 concurrent
collections beside 267 million new handles had no fault. Nor is it shown that the two cases without a report are the same fault.
The map load alone, headless, started again and again: 14 loads as they are, 18 with `DOTNET_gcConcurrent=0`
and 3 with the heap check (`DOTNET_HeapVerify=1`, which 8.0.31 takes: 21 s a load instead of 8 s) had no fault. All of it is far below the rate above, so these numbers
neither clear nor accuse a setting.

**What to do.** Read the `.ips` kept beside the run log ([crash report kept](#quiet-output-arc-dev-037)). With
`background_promote` or `background_mark_simple1` in its faulting thread, rerun that step once alone
(`./arcanum smoke pr --stages STAGE`); when it passes, name the ticket in the PR and on
[#2997](https://github.com/Simarglok/arcanum-steamwoven/issues/2997). Another faulting thread, or a second failure, is
not this flake. The remedy is runtime 10.0.16 (ARC-DEV-3775): this abort on it is new evidence, not a known flake.
Concurrent collection stays on: switching it off costs frame time (#3414) and is the owner's decision.

**.NET 10 trial (ARC-DEV-3854).** Godot 4.7.2 builds, runs and exports the project with SDK 10, but only `net10.0` targets put the
repaired runtime into the exported game; an SDK 10 export with `net8.0` targets carries 8.0.34. Runtime 10.0.16 holds both fixes
named above. What broke, the cost and the recommendation: [feasibility trial](../research/dotnet10-feasibility.md).

**Godot 4.8 trial (ARC-DEV-3865).** The project stays on 4.7.2. What 4.8 changes, breaks and repairs, and whether to
switch: [trial](../research/godot-48-trial.md).

### Command environment (ARC-DEV-041)

`./arcanum run` starts its command with `ARCANUM_QUEUE_TICKET` and `ARCANUM_QUEUE_KIND` (for nested runs) and:

- **The pinned SDK.** [The folder of this checkout's SDK](#the-sdk-folder-of-a-checkout-arc-dev-3775)
  is put first on `PATH` and set as `DOTNET_ROOT`, so `dotnet` in a command of any kind is the `global.json` SDK,
  never another one earlier on `PATH` (Homebrew's `dotnet@8` 8.0.131 failed `dotnet build-server shutdown`
  with `sdk-not-found`). When the pinned SDK is missing, a command that names `dotnet` or the Godot editor
  is refused (exit 120, `ARCANUM_QUEUE refused: the .NET SDK ... install it with: ...`); any other command runs with `PATH` as it is.
- **Unbuffered Python.** `PYTHONUNBUFFERED=1` (unless already set): a Python command, such as the export endpoint or
  the validate tools, writes each line when it prints it, not when it exits, so a quiet run's log fills while the run
  goes. `dotnet` writes its lines at once; Godot editor and debug runs flush each print (`flush_stdout_on_print.debug`)
  and its errors go to stderr, which is never buffered. A program that buffers its own stdout can still lag.
- **Export progress.** An export keeps each step's whole output in its evidence logs, so its own output used to be
  empty until the end. The export endpoint now prints `export-endpoint: validate TASK HEAD evidence=FOLDER`,
  `export-endpoint: finalize` and `export-endpoint: registered FOLDER` (or `... FAILED exit=E`) as each phase starts or
  ends, and the terrain export prints `validate-macos: step NAME` before each step and, when a step fails,
  `validate-macos: step NAME FAILED exit=E log=PATH` with the step log's last 20 lines, then stops. The start check of
  an export reads these lines in its run log; the lab exports (gamepad, display) print the phase lines only.

Tests: `python3 -B -m unittest tools.local_dev.test_run_log` (the log filling while the command runs, the pinned SDK
before another `dotnet` on `PATH`, a missing pinned SDK, the export's step lines) and the export endpoint test in
`tools.local_dev.test_local_dev` (phase lines).

### Self-test stage evidence (ARC-DEV-043)

A windowed WORLD validation step of an export once timed out (exit 124 after 60 s) where reruns took 10–11 s, and its
evidence log held only the validator's closed summary, so the stage it waited in was unknown.

- **Stage lines.** The viewer `--self-test` prints `ARC-DEV-043 self-test stage NAME begin t=MSms can-draw=B focused=B forced-draws=N frames=N`
  before each frame-bound stage (the area probes too), with the time since the self-test began and whether the window
  can draw and has focus, how many frames it drew itself because the window could not
  ([ARC-DEV-045](#minimized-window-draw-arc-dev-045)) or because the run does not present
  ([ARC-DEV-3803](#self-test-without-presentation-arc-dev-3803)) and the engine's process frame count, and flushes stdout at once (a release export does not flush each print). The last such line
  in a stopped run names the stage it waited in.
- **Raw Godot output.** `world_validate.py --raw-log FILE` (only `--kind synthetic` and `--kind persistence`, which read
  no original data; refused for the original kinds, whose output never leaves memory) writes each child's whole output
  to `FILE`, created owner-only and never overwritten, framed by `world-validate child LABEL start timeout=Ns` (written
  before the child starts) and `world-validate child LABEL exit|timeout code=E elapsed=Ss` (or
  `world-validate child LABEL failure stage=S elapsed=Ss`, with no output, when the child cannot be started or read).
  It is also refused when an `ARC_*_PROBE` variable is set, since a probe (the conversation probe with its game root)
  can make a synthetic child read original data. The printed summary stays closed. The terrain export passes it for its headless, graphical and persistence steps, so the git-ignored evidence
  folder holds `NAME.godot.log` beside each such step log; when such a step fails, the export prints the raw log's last
  20 lines after the step log's.

Tests: `python3 -B -m unittest tools.local_dev.test_world_runner` (framing, owner-only mode, timeout and failure
lines, the persistence children in order, refusal for original kinds, probe variables and an existing file, no file
without the flag).

### Minimized window draw (ARC-DEV-045)

On macOS (Godot 4.7.2, compatibility renderer; measured on OpenGL, not re-measured on the Metal renderer of ARC-DEV-3145) a window that cannot draw (`DisplayServer.window_can_draw()` false, seen
when the window is minimized) keeps its process frames but the engine skips every draw: `frame_post_draw` never fires,
so each `FramePostDraw` await of a self-test or smoke waits for its timeout (the cause of the export's exit 124 found in
ARC-DEV-043). Two throttles make such a run slow as well: the engine sleeps the low-processor time (6.9 ms) after every
frame while no window can draw, and App Nap cut a minimized app from about 100 to 18 frames per second after about 30 s.

The viewer process that hosts a self-test, a native smoke or the WORLD settings validation (not a headless run, not an
interactive viewer, not the self-test's bootstrap apps) adds a `HiddenWindowDrawKeeper` node and prints
`ARC-DEV-045 hidden-window draw keeper on app-nap=held` (`unavailable` without the Objective-C runtime, `not-macos`
elsewhere). While the
window cannot draw, the node draws each frame itself (`RenderingServer.force_draw(false, delta)`) where the engine would:
after the frame's process callbacks, deferred calls, timers and tweens, from a callback posted to the Godot
synchronization context (a draw from `_process` missed the frame's deferred redraws, and the HD toggle check failed
with "a frame mixed Legacy and HD"). C# continuations posted earlier in the same frame run before this draw, where the
engine would draw before them, so their changes appear one frame earlier than in a visible run. It sets the low-processor sleep to 0 (the viewer never uses low-processor mode) and
holds a user-initiated activity (no App Nap; idle system sleep stays allowed) while it is in the tree.

Evidence (the owner's Mac, queued window runs that never took focus; probes outside git):

| Run | Window | Result |
| --- | --- | --- |
| GDScript probe, no keeper | can-draw false | `frame_post_draw` stopped: 2 timeouts of 3 s in 7 frames |
| GDScript probe, keeper | can-draw false | main-viewport and SubViewport pixels equal the colour set that frame, 40/40, and 20/20 after 120 s |
| Same, 120 s | can-draw false | ~108 frames/s falling to ~18/s after 30–45 s; with App Nap disabled ~103–106/s for 75 s |
| Viewer `--self-test`, no keeper | can-draw false from the start | stuck in its first frame-bound stage (`AreaRaster`) until the queue's 3 min limit |
| Viewer `--self-test`, keeper in `_process`, engine sleep | can-draw false from the start | 192 s to the HD toggle stage (visible: 7.6 s), then the mixed-frame failure |
| Viewer `--self-test`, posted draw, engine sleep | can-draw false from the start | 194 s to the hover stage, then `GRID_OBSERVATION_NONMONOTONIC` (its synthetic route runs on the wall clock) |
| Viewer `--self-test`, final keeper | can-draw false from the start | PASS in about 9 s (visible: about 9.4 s), 5586 forced draws |

How the window was made unable to draw without taking focus: inside the run, `window_set_mode(MINIMIZED)`, then after
5 s `window_set_mode(WINDOWED)`; `window_can_draw()` turned false within about 0.6 s and stayed false. Only
`window_set_mode(MINIMIZED)` reported the minimized mode but left `window_can_draw()` true and the frames drawn; hiding the
app (`NSRunningApplication hide`, `open -j`) and a covered window also left it true and drawing. So `can-draw=False` in a
stage line is the case this node covers; a window that reads true still draws by itself.

Not covered: Windows and Linux were not run; another OS window of the process that can draw while the main one cannot
would get a second draw in that frame (the viewer opens none).

**One draw a frame (ARC-DEV-6652).** With graphics resources left to release (a texture freed in the frame) the engine
draws the frame itself, without presenting it, although no window can draw or its render loop is off. The node then
draws nothing (`Engine.get_frames_drawn()` moved since its `_process`). Before, such a frame had two `frame_post_draw`:
a wait begun in the first ended in the second, before any node was updated, and the smoke stage `wading` read the
picture before its change (the dead hero "upright"). The self-test stage `OneDrawPerFrame` holds it.

### Self-test without presentation (ARC-DEV-3803)

The full synthetic `--self-test` with a window turns the engine's render loop off after its opt-in probes and draws every
frame through the `HiddenWindowDrawKeeper` without a buffer swap (the path of a minimized window above), and prints
`ARC-DEV-3803 self-test window presentation off`. The viewports render and every pixel readback and assertion stays;
the window keeps its last picture. The probes and the player's viewer present as before, and so do the native smokes, except the stages
`pad` and `pad-turn` (`UnpresentedAsync`, ARC-DEV-7091): `pad` alone lets about 9,600 frames pass, each of which took at least 9 ms presented.
A stage that measures frame times stays presented.

What the full run therefore no longer exercises: presentation of its frames to the window (it never read the screen),
and the engine's own draw order. With the keeper drawing, C# continuations posted earlier in a frame run before that
frame's draw, so their changes show one frame earlier than in a presented run (the order described above for a
minimized window). `ARC_SELF_TEST_PRESENT=1` presents every frame again, in the engine's order
(`./arcanum smoke self-test --env ARC_SELF_TEST_PRESENT=1`); no gate sets it.

Why: the graphical self-test took about 10 s on the exports of 2026-10-27/28 and about a minute on those of
2026-12-02. Stages were added in between and are not separated here; most of the time was in frame-bound stages that
had become slow per frame. On the same build (2026-12-03) they ran a frame every 8.3-8.8 ms on the macOS Metal renderer
of ARC-DEV-3145 (`Engine.get_frames_per_second` 120 on a 180 Hz display, with vsync reported disabled and with
`--disable-vsync`; the composition stage the same with the `forward_plus` method and a separate render thread). Under
the OpenGL compatibility renderer the composition stage took about 0.7 ms per awaited frame (timed per await; only that
stage was compared), and a headless run draws nothing. The time was frames awaited times the presented frame:
`SyntheticWorldApp` awaits 2851 frames (2390 of them in its zoom matrix) and `AreaCompositionMatrix` 1592 (796 settles
of two process frames and a `frame_post_draw`, for its 255 views). The window was never focused in these runs. The
focused game is not shown to be limited so: the walk and scroll runs of #3427 on the same renderer measured
168-179 fps.

### System pointer in automated runs (ARC-DEV-060)

The viewer's smokes and self-tests drive the pointer themselves: they push mouse events into the viewport
(`Viewport.push_input`) or, in the terrain smoke, parse them (`Input.parse_input_event`). The system pointer reached the
same GUI through the window, and on macOS the key window receives the pointer's moves anywhere on the screen. Godot also
replays a motion at the system pointer on every cursor shape change (`Input.set_default_cursor_shape`), and the AREA
hover changed the shape whenever the system pointer rested inside the window over the world. Either took the GUI's hover
off the control a test had just entered, one frame later: the hotkey bar smoke's `entering slot 2 shows the spell's hint:
Plain texts=2` (15 of 43 runs in the launch queue's run logs on the owner's Mac before the fix; the logs are outside
git) and the bar smoke's button hover and release failures.
Whether a run failed depended on where the owner's pointer was and whether it moved.

The process that hosts an automated run (as for the draw keeper above) adds an `AutomatedPointerGate` node and prints
`ARC-DEV-060 automated pointer gate window=0`. It takes the main window's input callback and passes every event as the
window would (the `window_input` signal for all but internal events, then the window's input), except mouse and gesture
events, which pass only when a test parsed them with the gate's test device (48; buffered motions merge without
comparing devices, so a parsed test motion must not directly follow a system one). The AREA hover of an automated run
reads no system pointer either (headless runs and the self-test's bootstrap apps too): it is over the world only where a
test places the pointer. The hotkey bar smoke checks
the gate: a mouse move parsed as the system's while slot 2 shows its hint keeps the hint (without the gate this fails
every time; with it the cast stage passed 6 of 6 and the bar stage 4 of 4).

The gate keeps the machine's key events out in the same way ([#6778](https://github.com/Simarglok/arcanum-steamwoven/issues/6778)): a key
event passes only with the test device, so a test that parses a key through `Input.ParseInputEvent` sets `AutomatedPointerGate.TestDevice`
(events pushed into the viewport do not pass the gate). A key takes the pad out of hand, and the next press of a test's pad then only takes it back:
one key during `Carry` of the stage `pad` lost exactly one press of the D-pad. Whether a key was behind the failure of 2026-12-30 is not known, since
its log is gone; the step now names each change of the device in hand when a press moves nothing. The stage parses a key as the machine's and
checks that the next press counts. The state of the keys that Godot keeps (`Input.IsKeyPressed`: Shift, Ctrl, Alt, the arrows) is set before the gate and is
not filtered. In play this loss needs the mouse or a key, by the rule of [the device in hand](../input/controller-schemes.md).

The bar smoke's first button hover (the Character button, `ARC-UI-018 bar smoke FAIL hover: '' frame 0` once in a rolling
run, ARC-UI-3108) no longer trusts the hover state read right after the move: it waits up to 30 more frames, pushing the same
motion again (nudged by a pixel and back), and prints `ARC-UI-3108 bar smoke Character hover seen after N extra frames`.
The top bar HD check prints its own failing sentence (`ARC-UI-116 top bar HD smoke FAIL ...`) instead of the frontier
fault's `(withheld)` (ARC-DEV-3093; the kit/Steamwoven bar smoke passes with the installed `interface-redraw-4x`, which
carries the top bar frames, 2026-11-24).

The bar smoke's button feedback does not depend on the frame time (ARC-DEV-5446). `the first draw after a quick click shows
Down` with `frame=2` is reproduced by a button defect: a frame drawn between the click and the next process frame started the
80 ms minimum while the old face was still on screen, and a slow frame after it ended Down unseen. What drew that frame in the
recorded failures was not captured; their trails show frames of 112 and 157 ms. The panel now counts only from a draw after a
process frame, and the stage makes such a draw and a 120 ms frame itself. `held release ... shows Hover` with `frame=1` was
the check's: its scene timer counted the slow frame it started in; the hold is now 150 ms by the clock from the draw.

The bar smoke's Map step waits (at most 60 s) for the world-map data and the town maps before it presses the button
(ARC-DEV-5371). They load in the background from the map's start; the opener refuses until the world-map data are read, and
with the hero in a town map's sector until the town maps are too. On a loaded machine the stage got to the button first
(`Map opened the world map and the bars stayed up:` with an empty reason; the bars had stayed up, the map had not opened).
A world-map data read held back by 8 s gave that failure and now passes; one that never ends fails with `the world-map data
are read before the Map press: still loading`. A map that does not open for another reason
fails the check after the press, whose message gives the bar's notice or the opener's status when there is one.
The step after it (ARC-UI-5405, `ARC-UI-5405 native-smoke map-press PASS`) holds that read back itself: the Map button and W
pressed meanwhile open the map once when it ends, and the logbook, combat mode or a failed read opens none.

Not covered: the system pointer crossing the window's edge during a step still reaches the window as a window event
(mouse enter or exit), which drops the GUI's hover; Windows and Linux were not run.

### Rolling smoke on main (ARC-DEV-2226)

Owner decision 2026-11-15 (smoke stability measure 2, [baseline](smoke-stability.md)): a red `main` was found by other
threads' PR runs (57 of 61 cases) or by the daily 12 to 24 hours later, with a hundred commits in the suspect range. The
rolling smoke finds it within about two hours and says which merges to look at.

    ./arcanum main-smoke               # fetch; if main moved since the last green or red run: core smoke on a fresh worktree of it
    ./arcanum main-smoke --dry-run     # fetch, say whether it would run and print the command; run nothing else
    ./arcanum main-smoke --force       # run although main has not moved; --no-issue leaves GitHub alone; --zones Z changes the set
    ./arcanum main-smoke --print-launchd   # the launchd agent (every 2 hours), for the owner to load

It is `tools/local_dev/main_smoke.py` (the flag: `red_flag.py`; tests `tools.local_dev.test_main_smoke`).

- **What runs.** A fresh detached worktree of `origin/main` in an `arcanum-main-smoke-*` folder of the temporary folder
  (never the owner's checkout; leftovers of a killed run are removed under the command's lock, one run at a time per
  repository), and in it `./arcanum smoke pr --zones core,crash-site --retry --low-priority` with a limit of 180
  minutes for the whole command: the `core` zone (every cheap stage, [smoke zones](#smoke-runner-arc-dev-061)) and the
  Crash Site smoke; the heavy zones (`walk`, `container-click`) and the `census` sample and the complete run stay with the daily.
  `--retry` runs the stages of a failed process alone, so the log knows which fail alone too. The run skips (exit 0)
  when the last run of this command on that commit was green or red; an inconclusive one is tried again. A run past the
  limit, or a stopped one, ends the smoke's whole process group, its queue run and viewer with it, before the worktree
  goes ([daily steps](packaging.md#daily-package-build-arc-dev-062), ARC-DEV-2243).
- **Low priority.** `--low-priority` of `./arcanum smoke` gives every step of the run `run_queue.LOW`, behind every
  ordinary run and the owner's launches ([queue order](#queue-order-arc-dev-390)); each step is its own ticket, so a
  PR run waits for at most the step that is running. A queue busy all day delays the rolling run, nothing else.
- **Result.** Green: the commit becomes the last green one and the flag is cleared (and the open issue gets a comment).
  Red (a summary that names a failed step; a failed viewer build or import counts): the state keeps the first red commit
  of the streak, the one open issue (state, else an open one titled `Red on main (rolling smoke)`) is rewritten or
  created, with labels `bug`, `type:dev`, `status:ready` and an `area:*` by the first failing stage (`AREAS` in
  `main_smoke.py`, `area:scene` when none fits), the failing stages (a stage that failed alone too is named, not its
  process), the first red commit, the last green commit and the first-parent merge range between them (newest first,
  at most 60 lines and a compare link), and the first errors; the flag is written. A failed step whose own exit is a queue timeout (124) or a viewer that did not start (125) is not
  counted (logged as `transient`), and a run with no other failed step is inconclusive. Inconclusive (stopped, ran out of the
  180 minutes, no summary, a worktree that could not be made): recorded, flag and issue untouched. If `gh` fails the
  flag is still written, without an issue number, and the next run files it (for the same commit without running the smoke again). Exit codes: 0 green or skip, 1 red,
  2 inconclusive or a refusal.
- **The flag.** `red-on-main.json` in the `main-smoke` folder of the launcher home (`~/Library/Application Support/Arcanum
  Steamwoven/main-smoke`, beside `run-queue`; `ARCANUM_LOCAL_HOME` moves both), so every checkout and worktree of the
  Mac reads the same one. `./arcanum smoke pr` (any of its forms, `--auto` included) prints `SMOKE red on main since SHA,
  #N (...)` before it runs and again after a failed run: a failure of those stages that also fails on a clean `origin/main`
  is that issue's, so a thread cites it instead of running the smoke on main again. The next green run deletes it.
- **Flake log.** Each run appends to `flake-log.jsonl` (same folder) one line per stage that failed or passed alone after
  failing in its process: `outcome` `passes-alone`, `fails-alone` or `failed` (no alone re-run exists, as for the Crash Site
  smoke). It is the input of the later flake register (measure 4), not a decision on its own.
- **Files.** `state.json` (last run, last green, the red streak and its issue number), `red-on-main.json`,
  `flake-log.jsonl`, `logs/` (the last run's `report.txt` and `smoke.log`, replaced by the next run), all in that folder.
- **Schedule.** Not started by the repository: the daily's agent is `~/Library/LaunchAgents/com.arcanum.steamwoven.daily.plist`
  (03:00), and this one is its sibling `com.arcanum.steamwoven.main-smoke.plist`: `./arcanum main-smoke --print-launchd >
  ~/Library/LaunchAgents/com.arcanum.steamwoven.main-smoke.plist`, then `launchctl bootstrap gui/$(id -u)
  ~/Library/LaunchAgents/com.arcanum.steamwoven.main-smoke.plist` (stop it with `launchctl bootout gui/$(id -u)/com.arcanum.steamwoven.main-smoke`).
  It runs every 2 hours (`StartInterval` 7200), from a fresh worktree of `origin/main` under `caffeinate` as the daily's
  does, logs to `~/Library/Logs/arcanum-main-smoke.log`, and a run that finds the lock taken or main unchanged ends at once.
  The owner starts it (human gate of the issue).
- **Stop (ARC-DEV-3769).** A launchd stop (`bootout`) sends SIGTERM to the agent's shell alone; when that shell dies,
  launchd signals what is left in its process group, but nothing then removes the shell's own worktree. So the generated
  script (`daily.agent_script`, the daily's agent has the same one) keeps the shell: it passes the stop on to the fetch or
  to the command, waits for it to end (the command ends its running step and removes its worktree), removes the agent's
  worktree and logs `main-smoke agent: stopped, its worktree is removed`. A checkout that already runs, in the script or in
  the command, is left to finish first, so that nothing still writes into a folder being removed. The plist's `ExitTimeOut`
  (`daily.EXIT_SECONDS`, 180 s) is the time launchd gives all this before SIGKILL. A plist printed before this
  change keeps the old behaviour: print it again from an up-to-date checkout, then `bootout` (if loaded) and `bootstrap`
  it.

### An image disposed under the rendering thread (ARC-DEV-5686)

With `--render-thread separate` (the launcher's rendering-thread option) the release game aborted twice in play with
`libc++abi: terminating ... mutex lock failed: Invalid argument`. It is a race in Godot 4.7.2, set off by our code, and not
a fault of .NET 10.

- **The functions**, from the arm64 code of the official release template (the same image UUID as in the reports) against
  the public 4.7.2 source. The lock is in `Object::get_instance_binding` (image offset 0x35d1740), reached through
  `CSharpLanguage::get_existing_instance_binding` (0x1124d48). The two reports in play return into
  `godotsharp_internal_refcounted_disposed` (0x1134254): `GodotObject.Dispose(bool)` of a reference-counted wrapper. The one at
  process end returns into `godotsharp_internal_object_get_associated_gchandle` (0x1134068), the first call of the same `Dispose`.
- **The race.** `ImageTexture.Update(image)` queues the upload and the queue holds a reference to the image. `image.Dispose()`
  drops the wrapper's reference, is told that others remain and then reads the object again. When the rendering thread
  drops the last reference in between, the object is freed and its mutex destroyed.
- **Our calls.** On Metal `CreateFromImage` uploads on the calling thread, so only `Update` races there: the area's view
  state, written whenever the view moves, and the light lattices. The managed frames of the reports have no names. Both
  reports in play hold nine, as many as the engine bridge's two, `TerrainCanvas._Process`, `RebuildAreaView`,
  `UpdateAreaVisible`, `AreaViewState.Write`, the two `Dispose` methods and the runtime's stub for the native call (the
  finalizer report shows that stub too: three frames for two methods). The lattices' paths are longer. So the view state is
  the likely caller, by count only: the compiler may have inlined a method. All three calls are corrected. On the
  compatibility renderer creation is queued as well.
- **Numbers.** A scratch project that only updates a 3 x 1 texture and disposes the image, headless, debug engine:

  | Case | Runtime 10.0.16 | Runtime 8.0.31 |
  | --- | --- | --- |
  | separate thread, plain `Dispose` | 10 of 10 runs aborted within 30,000 updates or so | 5 of 6 aborted, the sixth hung in a damaged heap |
  | safe thread, plain `Dispose` | 0 aborts in 3.9 million | 0 aborts in 1.9 million |
  | separate thread, released by the rule below | 0 aborts in 2.8 million | 0 aborts in 3.1 million |

  By the rule of three the last row excludes, at 95 %, more than about one abort in a million updates per runtime.
- **The rule.** An image that goes to a texture and is let go is a `HeldImage` (`using HeldImage image = ...`), never a plain
  `using` or `Dispose()`. It is disposed when only its wrapper holds it, else in a later frame. `SoleOwnerReleaseTests` fails on a
  client member that both hands an image to a texture (or to the transition panel's `SetStill`) and releases it plainly; an
  image handed on through another method it does not see. An image left to the finalizer is safe from this race: the engine keeps its wrapper
  alive while anything else holds it.
- **Not explained:** the abort at process end, on the finalizer thread during the teardown's `WaitForPendingFinalizers`. The
  same race can damage the heap before (the hung run above), but that it did so there is not shown; the case stays with
  [#2680](https://github.com/Simarglok/arcanum-steamwoven/issues/2680).

### Failed texture updates in the log (ARC-DEV-5745)

With `--render-thread separate` the log has a few lines `Condition "p_image.is_null() || p_image->is_empty()" is true` at
`_texture_2d_update`. They are the engine's own (Godot 4.7.2) and no fault of a run; the safe thread, the default, has none.

- **Texture and image.** The page of glyphs of Godot's built-in font, `Open Sans SemiBold`, size 16, page 0 (256 x 256,
  LA8). A temporary engine logger copied the rendering thread's stack inside the failing call and matched it with the ids
  of every font page and the pointers of our updated textures: all 17 failures of eight `walk` runs held this texture and
  this image. Of our textures these runs updated the area's view state and, in the two with the relit look, its lights; no
  failure held them. The client draws its plain labels with this font.
- **Cause.** The text server queues the upload of the page's image and then draws the next new character into the same
  image. While an earlier upload of the page runs, its working copy shares the image's bytes (`_validate_texture_format`
  duplicates the image), so the write copies them first and for a moment the image has none
  (`CowData::_copy_to_new_buffer_exact`); the next upload, starting then, finds it empty and is dropped. A scratch project
  with labels only, without our code, logs 9 to 17 of them a run.
- **What the player sees.** The write that empties the image marks the page, and drawing the character uploads the whole
  page again. In the scratch project 60 pictures of new characters were byte for byte the same in three runs with the
  separate thread and two with the safe one; 450 comparisons of a font page on the graphics card with its image there, and 419 in the
  client, found no difference. From the source, not observed: a new character can be missing for one frame, or longer when
  the last new character was only measured and not drawn. The same overlap reads memory while it changes, so a
  crash from it is possible in principle; none was seen.
- **Our textures.** The relit look's lights and the movie's frames wrote into the image of their last update as well. In a
  scratch project with 20 updates a frame, one run a form, the lights' form lost 3 of 6,000 updates, the movie's none; with a
  new image for each update both lost none. No loss of either was seen in the client. Both now make a new `HeldImage`;
  `SoleOwnerReleaseTests` fails on `.Update(_field)`, and does not see an image reached through another name.
- **`This function (finalize) can only be called from the render thread`**, once at the end, is the engine's too (the
  scratch projects log it): `RenderingDevice`'s destructor runs on the main thread after the rendering thread has ended,
  so its cleanup is skipped. The process is ending, and the system frees the memory.

### Quiet output (ARC-DEV-037)

Owner decision 2026-10-27 (token audit item 4): every tool output stays in an agent session's context and is re-read
on each later step, so `./arcanum run` keeps the command's output out of it by default.

- **Log file.** The command's whole output (stdout and stderr together) goes to
  `~/Library/Application Support/Arcanum Steamwoven/run-logs/run-<ticket>-<kind>.log` (or `$ARCANUM_LOCAL_HOME/run-logs`);
  its stdin is closed. The wrapper prints `ARCANUM_QUEUE log ticket=N PATH` on stderr before it waits, so the log can
  be checked while the run goes; the log fills as the command prints (ARC-DEV-041,
  [command environment](#command-environment-arc-dev-041)). When a run is queued, the logs of queued and running
  runs are never removed (ARC-DEV-3818); of the rest the 199 written last (a run's log is stamped when it ends) are
  kept. A checkout older than that rule still prunes by ticket number alone.
- **Summary.** The `ARCANUM_QUEUE` lines stay on stderr as [above](#launch-queue-arc-dev-033). When the command ends,
  stdout gets `PASS exit=0 ran=Ss lines=L log=PATH`, or `FAIL exit=E ran=Ss lines=L log=PATH` and the first error
  line with at most 40 lines around it (3 before, each cut to 300 characters), and the last error line when it lies
  beyond them (an early harmless Godot `ERROR:` does not hide the failure at the end). A failure with no error line shows the
  log's last 40 lines instead. A pass whose log has error lines (Godot can exit 0 after a `SCRIPT ERROR`) adds one
  `note:` line with their count and the first one. Error lines are Godot `ERROR:`, `SCRIPT ERROR:` and `USER ERROR:`,
  `dotnet` `error CS…`/`MSB…`/`NU…`/`NETSDK…`, failed tests and non-zero error counts, Python tracebacks and
  `…Error:` lines, .NET exceptions, `fatal:`/`error:` lines, `command not found`, `Segmentation fault`, `FAIL`/`FAILED`
  markers, `failure mode=`/`failure stage=` and `..._FAILED` codes; counts of zero errors are not.
- **Killed by a signal (ARC-DEV-2360).** A command a signal ended has the exit code `-N` when the command itself died
  on it (`-11` is SIGSEGV) and `128+N` when a shell or wrapper passes its child's status on (139). For a crash signal
  (SIGSEGV, SIGABRT, SIGBUS, SIGILL, SIGFPE) the summary adds a `note:` line after `FAIL` with the signal's name and the
  last `PASS` line's number, and says so when only Godot's shutdown leak lines (`Leaked unsafe reference`,
  `ObjectDB instances were leaked`) follow it: this looks like a crash at engine shutdown. It never says the checks
  passed (the log may hold an earlier failed stage); an error line after the last `PASS` line, no `PASS` line or no leak
  line gets its own wording, and another signal (SIGKILL, SIGTERM, SIGINT) is "not a crash signal". The exit code stays
  as it was and the run is still red: retry once, and a repeat is a real failure. Seen once in 31 headless
  self-tests (2026-11-16, run #30494; the Mac was busy with other Godot runs); 12 reruns in a busy queue passed. The
  cause is not found: that log held two leaked `InputEventKey` objects (F8, the self-test's quick-key route) reported
  by the mono module at exit and none of the 30 other logs did, which fits a Godot shutdown crash but is a
  hypothesis, so the issue is recorded as not reproducible.
- **Crash report kept (ARC-DEV-2997).** When a crash signal ends a run of a Godot kind (`quick` too), the wrapper waits up
  to 15 s, after it gave its place up, for the report macOS writes, and copies it to `run-SEQ-KIND.ips` beside the log;
  a line after the summary names the copy, or says that none came. It is matched by process number and time, so another lane's crash
  is never taken for this run's; a Godot started deeper than one shell below the command is not matched. The copy goes
  with its log. It holds machine details: never commit or post it. Read all its threads, not only the faulting one.
- **Engine teardown (ARC-DEV-3304).** A cause of such a crash, found and fixed. A Godot wrapper that was garbage but
  not yet finalized when the viewer quit (the log's `Leaked unsafe reference` lines name them: `Image`s after a failed
  check, which ends the run in the middle of its work) is skipped by the bindings' shutdown disposal, so the .NET
  finalizer thread released it while the engine was destroying what the release needs: the process died on SIGSEGV or
  SIGABRT and the smoke's own exit code was lost. A worker thread still inside an engine call at quit does the same.
  The main app now ends its `_ExitTree` by waiting (at most 5 s) for the background tasks that call into the engine
  (`ViewerEngineTeardown.Work`: a new such task is started through its `Track`) and by running every pending finalizer;
  the log says `ARC-DEV-3304 engine teardown background=N left=0 images=0 ms=T` (`images`: [below](#an-image-disposed-under-the-rendering-thread-arc-dev-5686)). This fix does not explain a signal after that
  line: read the crash report (`~/Library/Logs/DiagnosticReports/Godot-*.ips`) and the thread beside the main one.
- **Godot finalizer-thread crash (ARC-DEV-2412).** Godot 4.7.2 .NET sometimes dies on the .NET finalizer thread inside a
  Godot type's `Finalize` (the log's C# backtrace ends `Godot.StringName.Dispose` / `Godot.StringName.Finalize`, once with
  `Godot.DisposablesTracker.UnregisterDisposable` after a fatal `System.AccessViolationException`), as `handle_crash:
  Program crashed with signal 11` and exit `-6`. It was seen once in a `pr --auto` run on the cave stage (#2405 merge,
  2026-11-16), then reproduced: the cave stage (then `./arcanum smoke map "crash site cave" --stages tile-ghost,route-barrel,
  grenade`; `route-barrel` is retired since ARC-DEV-4551, `grenade` since ARC-DEV-4754, so the stage that exists now is
  `--stages tile-ghost,bed-blow`, whose crash rate is not measured) alone passed 10 of 10, and with four such loops running at once it crashed in 5 of 16 runs, then in 3 of
  16 and 3 of 10 in later batches (at different points of the stage, from 26 s to 80 s in; the stage's checks are not at
  fault). The line `The caller thread can't call the function propagate_notification() on this node` that precedes the
  crash comes from the engine's crash handler (the crash handler line follows it in every such log, and the backtrace of the crashing
  thread is the finalizer thread's; by the engine's design the handler notifies the scene tree from the crashing thread); no viewer code calls the scene tree off the main thread (the viewer's background work is the HD frame decode,
  the chunk composes and the window art warm-up, all plain managed code or Godot `Image` objects). The viewer has no
  `unsafe` code and creates no `StringName` itself (every one is the implicit string conversion of an engine call). The
  .NET settings that did not remove it in the same stress: a one-gigabyte first-generation budget
  (`DOTNET_GCgen0size`), `DOTNET_gcConcurrent=0`, `DOTNET_TieredPGO=0`, `DOTNET_TieredCompilation=0` (each 0 to 1 crash in
  8 to 16 runs against about 3 in 10 without it, too few runs to tell a small effect). Note that .NET reads
  `DOTNET_*` names case-sensitively (`DOTNET_GCgen0size`, not `DOTNET_GCGEN0SIZE`), and `smoke --env` accepts upper-case names
  only (`parse_env` in `tools/local_dev/smoke.py`), so an upper-case form of such a name is ignored without a message. The root cause is in the engine or the .NET
  runtime, so the smoke runner works around it: a step whose log shows a crash (the crash handler's line or a fatal
  `AccessViolationException`) together with a Godot type's `Finalize` in the backtrace is run once more, says so as
  `engine crash: STEP died in Godot's finalizer thread ... and ran once more: PASS|FAIL` in the summary, and a second crash
  is a failure like any other (no per-stage retry of that step follows it). A log that printed a failure of its own before the
  crash (`FAIL`, `failure mode=`, `..._FAILED`, `frontier=`), a stopped run and a timeout are not rerun. The run summary's `note:` line also names this crash. The GC comparison (`DOTNET_GCName=libclrgc.dylib`) is the bounded batch [#5329](https://github.com/Simarglok/arcanum-steamwoven/issues/5329), waiting for the owner's go (it breaks the queue's one-Godot-run rule); no upstream report is filed yet (#2680, a draft is in its comments). Reproduce it with four parallel
  loops of the stage command above (`--no-build` after the first run), and keep the stage's own checks as the failing
  evidence: a crash without a Godot `Finalize` in its backtrace is not retried.
- **Reading the log.** Check the start in the log (`rg -n -m 20 'stage|ERROR' PATH`, `tail -n 20 PATH`), and read
  more of it only in small ranges, as [small search and read output](tasks.md#small-search-and-read-output) says.
- **`--verbose`** streams the command's output to the terminal as before, with no log file, no summary and no
  [start check](#the-launchers-start-check-arc-dev-059). Use it only
  when the whole output is the point (a human watching a run). A nested run (`./arcanum run` inside a queued command)
  ignores the setting: its output goes wherever its parent's goes. `./arcanum area`, `world` and `map` are not quiet.
- **dotnet.** Inside the queue, give `dotnet build` and `dotnet test` `-v q --nologo`, and tests
  `--logger "console;verbosity=minimal"`, so the log itself stays small, for example:
  `./arcanum run --kind dotnet -- sh -c 'dotnet restore Arcanum.Steamwoven.sln --locked-mode && dotnet build --no-restore -v q --nologo && dotnet test --no-build -v q --nologo --logger "console;verbosity=minimal" --filter "TestCategory!=RealData"'`.

Tests: `python3 -B -m unittest tools.local_dev.test_run_log` (error lines, summary, kept logs, quiet and `--verbose`
wrapper runs).

## All launcher tests in one command (ARC-DEV-1565, ARC-DEV-2225)

`python3 -B tools/local_dev/run_tests.py` from the repository root runs every `tools/local_dev/test_*.py` and
`tools/steamwoven_ui/*/test_*.py` module and `tools/research/audio_resource_probe_tests.py` (ARC-DEV-3388; a new test file in those
two folders needs no shim or list), one process per module, four at a time (`--jobs N`; module names after the options run only
those, `test_run_queue` or `tools.local_dev.test_run_queue`). The numpy, scipy and Pillow tests (`VENV_MODULES` in the runner)
run in the private venv of `tools/steamwoven_ui/schematics/schematic.py`, made from its lock on first use (needs the network then; a failed
install fails the run). ARC-DEV-4806: the batch also runs `tools/hd_pack` (with `res095`), `tools/hd_font`, `tools/font_pilot`, `tools/code_questions`, `tools/load_scenario`, `tools/pad_prototype` (needs Node 22 or later and Chrome) and
`tools/terrain-viewer/Godot/tools/test_hostfxr_validate.py`: the numpy/Pillow ones in the schematic venv, `test_hd_font` through
`hd_font.py self-test` (its locked venv, in the main checkout's `local/hd-font/venvs/<lock hash>`) and `test_font_pilot` in its own locked venv in the main checkout's `local/font-pilot/venvs/<lock hash>`
(`ARCANUM_FONT_PILOT_VENV`; ARC-DEV-4808: no worktree keeps a venv of its own, and the schematic venv shares the lock helper `tools/steamwoven_ui/shared/venv_guard.py`). A venv is immutable once complete (a changed lock is another folder) and is installed from one read of the lock into a private staging folder under a lock file `<venv>.lock`, then renamed into place (`tools/steamwoven_ui/shared/venv_guard.py`, shared by the schematic, `hd_font` and `font_pilot` venvs): concurrent runs never remove a venv in use, an interrupted install leaves only an ignored staging folder, and an existing destination that is no complete venv for the lock (a stale `ARCANUM_*_VENV` override, a relative one anchored to the repository) is refused, never replaced. An override pointed by hand at another hash's default folder is not a supported setup (about 15 s the first time, in parallel with the other modules).
`tools/hd_pack/test_world_map_upscale.py` is manual (`MANUAL_TESTS`: every test needs opencv-python-headless, held by no locked venv);
a few single tests of other modules that need packages no lock holds (`skimage` in `test_fit_guard`) skip themselves; `test_run_tests` fails for a `tools/**/test_*.py` that has neither a runner nor a
reasoned row in `MANUAL_TESTS`. It is quiet: one line per module, the whole output of a failing one, the last line
`LOCAL_DEV TESTS PASS|FAIL`, exit 1 when any module failed. The modules are independent (each makes its own temp folders and
queue home), which is why the pool is safe; the slow modules start first. The per-module commands above stay the quick way to run one.
A module that mostly waits runs as several processes side by side inside one of the four jobs (`SPLIT_MODULES`, ARC-DEV-5511:
`test_run_queue`, six parts, printed as `test_run_queue[1/6]`; about 40 s instead of 194 s). The parts are dealt from the tests unittest
finds, so a new class or test joins by itself; a part that ran fewer tests than it was given fails, and `test_run_tests` compares the parts
with the tests written in the file. A test of a split module makes all it uses in `setUp` (no `setUpClass`, `setUpModule` or `load_tests`).
`SLOW_TESTS` only balances the parts. The whole run takes about 190 s where it took 217 s (126 modules, medians of three pairs,
2026-12-24); what is left is processor work, mostly the pixel loops of the kit image tests ([#5517](https://github.com/Simarglok/arcanum-steamwoven/issues/5517)), so more parts do not help.
It keeps its `dotnet` place in the launch queue: it uses about 3.7 cores for its whole length (the last line prints its processor
seconds), and the load average was already 10 to 28 on the Mac's 14 cores in these measurements, with both places taken.
The `test_run_queue` tests that need a run to hold its place while others queue (ARC-DEV-2254, issue #2254: under load the
fixed-length runs ended before the waiters registered) holds that run with `held()` until `release()` instead of timing it, so a
loaded Mac cannot fail them; a new test of that kind does the same.
No test reads the machine's own state (ARC-DEV-5658: a package test failed while the owner played): `run_tests.py` gives every test
process a fresh `ARCANUM_LOCAL_HOME` and drops the caller's queue settings (`tools/local_dev/own_home.py`), so the playing mode, the
queue, the short lanes and the smoke history are the test's own, also for a new test. A module run by hand does the same with
`own_home.use()` after its imports, which a new test module needs when its code reaches that state without a home of its own.
A command started with `&` from a script ignores SIGINT and hands that on to every process it starts (ARC-DEV-5402), so a test that
stops its child by a signal sets that signal to `SIG_DFL` around the `Popen` and passes in the foreground and as a background job.
A caller's `GIT_DIR`, `GIT_WORK_TREE` and the other variables that name a repository win over `git -C` (ARC-DEV-3829: a test's
temporary repository became the real one), so importing `tools.local_dev` drops them from the process, in the tests and in the
launcher alike; a test module outside `tools/local_dev` that makes a repository imports `tools.local_dev` too.

**Root checks (owner decision 2026-11-15, ARC-DEV-2225, measure 3 of the [smoke-stability package](smoke-stability.md)):**
`run_tests.py` and `./arcanum smoke self-test --headless` are part of the root checks of AGENTS.md, because bugs of the
smoke runner, the queue tests and the self-test reached `main` while no PR ran them. `run_tests.py` goes into the one batched
`./arcanum run --kind dotnet -- sh -c '... && python3 -B tools/local_dev/run_tests.py'` step and passes inside it (a test that
calls `smoke.run` clears the queue ticket variable, the guard itself stays). The smoke self-test cannot be nested in
`./arcanum run` (`smoke` refuses a ticket variable; each smoke takes its own `quick` place and checks its own start), so it is a
second command beside the batch. The `dotnet` line and `docs_check.py` of the block come from [GitHub](#tests-on-github-arc-dev-5855) for a merge
(ARC-DEV-5855), and so do the self-tests and all but 12 modules of `run_tests.py` (ARC-DEV-5856: the Mac runs `./arcanum smoke mac-tests`). Before that, added time per PR: about 3 min for the tests and about 15 s for the self-test (plus the viewer
build when the checkout has none). A new `tools/local_dev` test that waits for fixed seconds must be made fast (hold and release
instead of sleeping) or the PR says why it is slow. The daily build runs its own copy of the root checks
([packaging, step 3](packaging.md#daily-package-build-arc-dev-062)), these two included (ARC-DEV-2237; `run_tests.py` as an
unqueued step of its own there, so the report names it). `tools/docs_check.py` fails (`root-checks`, ARC-DEV-3821) when that
copy and the block in AGENTS.md or the one under [root solution synthetic checks](#root-solution-synthetic-checks) differ,
so a docs-only PR cannot change a block alone; `tools.local_dev.test_daily` holds the same comparison for code changes.

## Tests on GitHub (ARC-DEV-5855)

Owner decision 2026-12-25 ([decisions](../architecture/decisions.md)): what GitHub can test, GitHub tests for a merge, after a trial with faults made on
purpose (its table is in the PR of [#5855](https://github.com/Simarglok/arcanum-steamwoven/issues/5855)). `.github/workflows/tests.yml` runs on GitHub's own
machines for every push to `main` and to a task branch (`ARC-*`, `arc-*`), `ubuntu-latest`, in four parallel jobs, 7 to 10 minutes together (16 runs of 2026-12-31):

| Job | Check of `verify-pr` | What it runs |
| --- | --- | --- |
| `dotnet` | `root-tests` | locked restore, build and `TestCategory!=RealData` tests of the root solution, with FFmpeg installed |
| `dotnet-viewer` | `viewer-tests` | the same for `tests/Arcanum.TerrainViewer.Tests`, the third project of the [viewer tests gate](#viewer-tests-gate-arc-dev-4303) |
| `dotnet-viewer`, after it | `headless-self-test` | build, import and `--self-test` of the viewer with the pinned Godot, headless |
| `tooling` | `docs`, `tooling` | `tools/docs_check.py`; the `dat_probe.py` and `oracle.py` self-tests; the `tooling` modules of `run_tests.py`, with ImageMagick installed |
| `tooling-ui` | `tooling-ui` | 36 modules of `tools/steamwoven_ui`, so that both tooling jobs take about as long |

A failure in a job makes every check of that job red, and `github-tests` names the step.

**The Mac's half** is `./arcanum smoke mac-tests` (about 48 s): the 12 modules that need macOS or this Mac. Nine of them pass on GitHub's macOS too, but on
2026-12-25 four of five pushes waited there more than 11 minutes for a machine, and on the Mac the nine add 5 s: GitHub runs them once a day (owner decision 2026-12-25). With the smoke, original data and packages it is what the Mac still does.

**Where a module runs** (ARC-DEV-5856) is written in `tools/local_dev/tooling_places.py`, for every module and with the reason for each that is not on Linux.
`run_tests.py --on PLACE` runs one place. It refuses while a module has no place or two, so a new test module turns every tooling job red until it has one.
A module that skips more tests than `SKIPS` names fails there: a test that cannot run in its place
must not pass in it (on the first trial Linux skipped 19 tests of one module for want of ImageMagick and was green). `verify-pr` reads the job's log and wants the
`ok` line of every module of its place and the last line of each self-test.

```sh
git push && ./arcanum smoke github-tests   # one blocking command: waits for the run of HEAD, prints each job and the failing tests
./arcanum smoke mac-tests                  # always: the tooling tests that need macOS or this Mac, recorded for verify-pr
./arcanum smoke root-tests                 # only when GitHub gives no answer: the root .NET tests on the Mac, recorded for verify-pr
./arcanum smoke viewer-tests               # the same for the viewer tests
./arcanum smoke tooling-tests              # the same for every tooling test, the dat probe and the oracle self-tests
./arcanum smoke self-test --headless       # the same for the headless self-test
python3 -B tools/local_dev/github_compare.py 10    # the last 10 tested commits: GitHub beside the Mac, with run and waiting times
```

`github-tests` ends as soon as one job failed, after 3 minutes without a run (not pushed, or a branch name that begins with neither `ARC-` nor `arc-`) and after 45 minutes in any case. While it waits it keeps the
[merge turn](tasks.md#merge-turn) of its checkout. Run it in the background; do not poll `gh`.

**What `./arcanum smoke verify-pr` accepts** (`tools/local_dev/github_tests.py`), for every diff that is not docs-only:

- the newest run of the workflow whose commit hash is exactly HEAD, and in it a finished, green job for the check.
  A run that is missing, running or cancelled, or of another commit, does not count. A checkout whose files differ from HEAD is refused: the commit is what merges;
- a run whose workflow file is `origin/main`'s. A PR that changes the file says so in its body with a line `Workflow-Change: <what and why>`;
- `mac-tests` (or `tooling-tests`, which holds it) passed on exactly the files as they are;
- a job whose log holds passed tests and no failed ones for **every** test project under `tests/`. The list comes from the folders, not from the solution: in the
  trial a project taken out of the solution was green on GitHub and on the Mac alike. A filter that matches no test is refused the same way.

A green attempt or run after a red one of the same commit counts; `verify-pr` prints the earlier failure and the PR names it. While the newer one is running or was
cancelled, the red one stands. A job cut off at its 20 minutes is red too.

**When GitHub gives no answer** (an outage, a run that does not start or was cancelled, a job that failed in a step that is not ours, such as the FFmpeg,
ImageMagick or Godot installation; for that last one first try `gh run rerun ID --failed`), the runs on the Mac count: `root-tests`, `tooling-tests` and `self-test --headless` on exactly the files as they are,
`viewer-tests` as before, and `verify-pr` runs `docs_check.py` itself. The Mac never outweighs a red run on GitHub: a test that fails there and passes here is a finding.

**Nothing is lost.** The players' systems are macOS and Windows, so `./arcanum daily` runs the whole root set and `smoke viewer-tests` on the Mac once a day
when `main` changed ([packaging, step 3](packaging.md#daily-package-build-arc-dev-062)). Known difference on Linux:
`ContentStackTests.Discover_refuses_names_that_differ_only_in_case` runs there and is skipped on the Mac, whose file system ignores case.

A test that hangs is stopped after 3 minutes without a finished test and named (`--blame-hang-timeout`); without that option the job was cancelled after its
20 minutes and named nothing. A newer push to a branch cancels its older run; a run on `main` is never cancelled. No cache is used, so a build never passes on
packages an earlier run left.

**Limits** ([GitHub's page](https://docs.github.com/en/actions/reference/limits), read 2026-12-25): a free account has 20 jobs at once, so five runs of four jobs (put a new part into one of the four), and 500 MB for artifacts; whether
the latter holds for a public repository the page does not say. `tests.yml` uploads no artifact: the failing tests are in the logs, which do not count against that storage
and stay 90 days. On 2026-12-25 37 runs had started by 17:34, with 3 to 23 s of waiting for a runner.

**Once a day** (ARC-DEV-5856): `.github/workflows/daily.yml` runs, by a schedule and for `main`, the .NET tests on `windows-latest`, because Windows is a
player's system and the run is too long for every push, the [window of the exported Windows game](#the-window-of-the-windows-game-arc-dev-6656), the [start of the Linux package](packaging.md#the-linux-package-arc-dev-7039), and the tooling modules of `ALSO_DAILY` (`tooling_places.py`) on `macos-latest`. It counts for no merge; `./arcanum daily` names the last
results (`windows-tests`, `windows-window`, `linux-start` and `macos-tooling-tests`, each `PASS|FAIL|NONE`, and `LATE` when it is older than 30 hours: GitHub stops the schedules of a repository without activity). A run is held to the modules and test projects of its own commit, not of the checkout that reads it (ARC-DEV-6266). A red one becomes an issue. Besides the skips the tests name themselves, a test
there meets three differences: a file we hold open cannot be rewritten, replaced or deleted (close it first; an archive under an open `ContentStack` never changes),
a checkout has CRLF line ends (`ReplaceLineEndings` on a repository text a test compares, and on a raw string of the test's own source in which it looks for a line end), and `/opt/...` is not a full path.

The logs of a public repository can be read by anyone, so a workflow has only the `push` trigger (`daily.yml` only a daily `schedule` and a start by hand without inputs), `contents: read`, no secret, GitHub's own runners and
actions pinned to a commit hash. A download has a fixed version and its SHA-256 checked in the next line (Godot), Python packages come only through the
`requirements.lock` files with their hashes, .NET packages through the lock files; FFmpeg and ImageMagick are the signed packages of the runner's Ubuntu.
`tools/local_dev/apt_install.py` installs those two (ARC-DEV-6662). In 119 runs of 2026-12-30 the FFmpeg step took 14 s in the median and 27 s at the 90th percentile,
but once 594 s, and the day before it twice used up the job: the runner's first mirror (Azure's; some runners have EC2's) then gives 20 to 130 KB/s for 66 MB. So a download has 60 s, then 90 s without
that first mirror, then 90 s from the whole list again; after that, or when `ffmpeg`, `ffprobe` or `magick` is missing, the job fails at that step within 6 minutes
and no test skips itself unseen. `github-tests` then has no answer about the commit: `gh run rerun ID --failed`.
A step runs only the commands `tools.local_dev.test_github_compare` lists; it
fails for a workflow file that breaks one of these. Never print the environment in a step.

### The window of the Windows game (ARC-DEV-6656)

The job `windows-window` of `daily.yml` exports the player's Windows game (`tools/local_dev/windows_export.py`: the package's preset, icon and text
fonts) and looks at its window from outside (`tools/local_dev/windows_window.py`) on a screen of 1920x1080, with no original data: the launcher gets a
folder with the original's file names and nothing of it inside. It fails when the window has a title bar, does not reach every edge of the screen, is not in front
or has the taskbar above it at one of these moments: a first start, the way back from a window with F11 in the launcher, Play after Escape made it
a window (once the main menu is open), and the return from another program with Alt+Tab. A state may take 45 s to come and must still be there 2 s later. A game that ends by itself fails too.

```sh
gh workflow run daily.yml --ref BRANCH                 # the whole daily workflow for a branch; `./arcanum daily` reads only the scheduled runs of main
gh run download RUN --name windows-window --dir FOLDER # report.txt (each state, the exit code) and the game's logs, kept 14 days, without full paths
```

`windows_window.py -- ARGUMENT...` gives the arguments to every start of the game, for a trial on a branch. **Not covered**: a real graphics card (the machine
draws with a software renderer), a second monitor, a scale other than 100 %, and "Fullscreen" (exclusive). The start with Play
has the separate rendering thread switched on: the game must refuse it with OpenGL and stay in its process (ARC-RENDER-6655).

## Godot script ids (ARC-DEV-3837)

Godot gives every C# script of a project an id in `NAME.cs.uid` beside it and writes a new random one when the file is missing.
It is part of the script: a new, renamed or removed script of a Godot project takes its `.uid` with it in the same commit
(a new one appears after an import of its own project; the viewer smokes import only `tools/terrain-viewer/Godot`, so a script of
`src/Arcanum.Godot` needs the queued quick import that the failing test's message prints, `--path src/Arcanum.Godot --import`, ARC-DEV-4805; `git add` it by name). `tools.local_dev.test_godot_uids`, a
root check in `run_tests.py`, fails for a tracked script without its tracked `.uid`, for a `.uid` without its script and for a
malformed or repeated id. `experiments/gamepad-lab` ignores its `.uid` files and is left out.

## Root solution synthetic checks

The tool code's tests (`tests/Arcanum.TerrainViewer.Tests`) are not in the root solution; for a diff that touches
`src/Arcanum.World`, `src/Arcanum.Session`, `src/Arcanum.Presentation`, `src/Arcanum.Godot` or `tools/terrain-viewer` they join the root check set through
[the viewer tests gate](#viewer-tests-gate-arc-dev-4303).

ARC-WORLD-001 uses the terrain endpoint with
`ARCANUM_TERRAIN_EXPORT_TASK=ARC-WORLD-001`, a separate configured ignored
`artifacts/world-builds` root and explicit WORLD selection. It retains the
seven terrain gates plus focused tests and graphical original source/export
integration gates. Source corrections precede the one exact-head export;
later ordinary evidence stays outside the sealed bundle. See the
[WORLD policy](../rendering/terrain-viewer.md#integrated-world-diagnostic-policy).
ARC-GPAD-004 uses that same closed terrain endpoint with literal task
`ARCANUM_TERRAIN_EXPORT_TASK=ARC-GPAD-004`, never the gamepad-lab endpoint.
It additionally requires source/exported WORLD persistence and dual-hostfxr
gates, with isolated input and zoom paths; the task/root/head v2 binding,
capacity/lease/frozen-observation and finalized-rerun rejection are unchanged.

ARC-INPUT-001 (diagnostic palette) uses that same endpoint/root with literal
`ARCANUM_TERRAIN_EXPORT_TASK=ARC-INPUT-001` and exactly the ARC-RENDER-007 gate set;
the synthetic source/exported gates additionally require its palette markers
([contract](../input/diagnostic-palette.md)). ARC-WORLD-007 (LMB click-to-move) uses
literal `ARCANUM_TERRAIN_EXPORT_TASK=ARC-WORLD-007` with the same gate set; its route
matrix runs in the `area-grid` probes ([contract](../world/click-route-runtime.md)).
ARC-WORLD-009 (cave and return) uses literal `ARCANUM_TERRAIN_EXPORT_TASK=ARC-WORLD-009`
with the same gate set; its area-original gates load the cave input and require the
transition smoke ([viewer](../rendering/terrain-viewer.md#crash-site-cave-and-return-arc-world-009)).
ARC-RENDER-008 (passability overlay) uses literal `ARCANUM_TERRAIN_EXPORT_TASK=ARC-RENDER-008`
with the same gate set and, like ARC-WORLD-009, the cave input; its synthetic gates require the
overlay markers and the native WORLD/AREA observations must print the original overlay check
([contract](../rendering/passability-overlay.md)).
ARC-DEV-015 (universal map-mode build) uses literal `ARCANUM_TERRAIN_EXPORT_TASK=ARC-DEV-015` with the terrain gates,
the focused tests and the exported host check only: no gate reads the pinned Crash Site inputs, so it exports on any
installation ([local workflow](local-development.md#universal-map-mode-candidate-arc-dev-015)).
The bounded grid source candidate uses literal
`ARCANUM_TERRAIN_EXPORT_TASK=ARC-WORLD-003` in that same endpoint/root. It retains
the sixteen terrain/WORLD/GPAD/Human gates and adds source/exported original
grid structured reports; all eighteen require task/head/log-bound actual-exit
receipts. Use an owned local home and the independent ignored human reference,
never package original pixels. Before the one clean final-head export, run the
standalone viewer tests, root checks below, focused original bridge/Data tests,
headless and native graphical synthetic checks, original human/grid native
readback and isolated process-restart persistence. Exact ordinary launch and
post-runtime complete manifest/payload/evidence/signature integrity are later
separate observations, not inferred from export exit zero.

Research Python self-tests require a Python supporting their syntax (3.10+;
use the available current interpreter, not macOS system Python 3.9). The local
endpoint remains standard-library-only and uses its documented interpreter.

Run from repository root:

```sh
"$DOTNET" restore Arcanum.Steamwoven.sln --locked-mode
"$DOTNET" build Arcanum.Steamwoven.sln --no-restore
"$DOTNET" test Arcanum.Steamwoven.sln --no-build --filter "TestCategory!=RealData"
python3 -B tools/research/dat_probe.py --self-test
python3 -B tools/original-oracle/oracle.py --self-test
python3 -B tools/local_dev/run_tests.py
./arcanum smoke self-test --headless
python3 -B tools/docs_check.py
```

`tools/docs_check.py` (ARC-DEV-406) needs only Python and the tracked files: it fails on a relative Markdown link whose file
or heading does not exist, on a `docs/...` path that code, tests, tables or a page name and that does not exist, and on a page
under `docs/` that no page links to or that has no text (ARC-DEV-6508), and on a row of the [owner checks](owner-checks.md) with a bad step id, a missing column or an
unknown status (ARC-DEV-2186), and on a line of a page that names the source reconstruction, by the list the root test
`NoTrackedFileNamesTheReconstruction` reads too (`tools/reconstruction_names.json`, ARC-DEV-6831); `--self-test` runs it on a synthetic tree. A change that moves, renames or deletes a
page runs it and fixes every finding in the same PR.

The `OriginalExe` tests are part of the solution run and stay inconclusive without
`ARCANUM_EXE` and the oracle's files ([function oracle](#function-oracle)).

The root solution includes Data, Presentation, Scripting, [headless Simulation movement](../world/grid-movement-runtime.md), [Session state](../world/game-session-runtime.md), the [world runtime](../world/record-resolver.md) (`Arcanum.World`), the [executable interpreter](../project/components/Arcanum.Executable.md), the [game client](../project/components/Arcanum.Godot.md) (`src/Arcanum.Godot`) with `Arcanum.Input` and the tool code library (`tools/terrain-viewer/Core`), terrain-inspect, and [il-compare](il-compare.md) with its tests. It does **not** include the viewer's tool project (`tools/terrain-viewer/Godot`, with the HD review viewer) or its tests, `tools/hd-interface-import`, research C# probes, or display/gamepad labs. Use their specific commands: [HD review viewer](../project/components/Arcanum.Godot.md), [terrain viewer](../rendering/terrain-viewer.md), [display lab](../../experiments/display-ui-lab/README.md), [gamepad lab](../../experiments/gamepad-lab/README.md). Launch Godot projects with Godot; `dotnet run` applies to executable CLIs/harnesses, not the Godot adapter projects.

What the smoke stages and the self-test read from the game client lives in the tool project
(`tools/terrain-viewer/Godot/Probes/`); the test-only members still in the client, each with its reason:
[client test members](client-test-members.md) (ARC-DEV-4720).

ARC-GPAD-005 uses the **same closed Gamepad endpoint**, not terrain:

```sh
ARCANUM_LOCAL_HOME=OWNED_HOME ARCANUM_LOCAL_ROOT_ID=gpad005 \
  ARCANUM_GAMEPAD_EXPORT_TASK=ARC-GPAD-005 TMPDIR=OWNED_TMP \
  experiments/gamepad-lab/tools/validate-macos.sh
```

Configure the separate ignored `artifacts/gamepad-builds` root in that owned home first; use a verified single-payload estimate if no accepted/current same-tool measurement exists. `ARC-GPAD-003` remains the default export task; other export choices reject, while readers retain 001/002/003. The 005 endpoint executes locked lab restores/Core `--all`, actual SDK/editor bridge, source and exported production-scene **54-tuple** GUI matrices plus native baselines, isolated fresh-process preferences/migration, shared input/WORLD headless+graphical/root regressions, lifecycle-policy tests, smoke/plist/codesign and shared fail-closed report validation. Its lease spans capacity sampling/freeze, manifest/inventories/seals and registration. Logs and all receipts must bind the actual exact clean committed candidate, build/runtime inputs and exit; an old dirty SOURCE pass cannot supply a new stable-head matrix. After registration, ordinary no-test/no-injection launch and postruntime signature/digest checks remain separate. See [presets](../input/gamepad-presets.md) and [local workflow](local-development.md#gamepad-presets-artifact-arc-gpad-005); GUI simulation is not physical Xbox Bluetooth/comfort validation.

Gamepad's existing universal macOS debug preset publishes both `osx-x64` and
`osx-arm64` with `ExportDebug`. Each of the Lab, Core and shared Input projects
has a separate committed `packages.ExportDebug.<RID>.lock.json`; the scoped
MSBuild target selects that exact project/RID path and requires locked restore.
Debug/editor locks remain separate (GodotSharpEditor is Debug-only in the pinned
SDK). The 005 receipt binds all six consumed lock paths/bytes/digests and actual
child MSBuild witnesses; SOURCE/EXPORT authority, writer and registration retain
the complete candidate-map guard. Missing, altered or cross-project pins reject.
No tracked lock is excluded or restored after a build/export.

## HD font tracing

ARC-DEV-355, [`tools/hd_font`](../../tools/hd_font/hd_font.py), page [HD font tracing](hd-font.md). Python tool, standard library plus
four locked packages (numpy, scipy, Pillow and the GPLv2+ potracer, wheel hashes in `tools/hd_font/requirements.lock`) installed into
`local/hd-font/venv` on the first real run; `--dry-run` needs none. It runs no Godot and no `dotnet`, so it does not use the launch queue.

```sh
python3 -B tools/hd_font/hd_font.py self-test    # task check: synthetic fonts drawn by the test, no game file; a failed install is a failed check
```

## Steamwoven prompt library (ARC-RES-2455)

[`tools/steamwoven_ui/codex/prompt_library.py`](../../tools/steamwoven_ui/codex/prompt_library.py), the prompts in `tools/steamwoven_ui/prompts/` (text only; design in the
[TRD](../ui/steamwoven-interface-trd.md#prompt-library-and-handoff-arc-res-2455)). Standard-library Python (ImageMagick `magick` only for `refs`); it runs no
Godot and no `dotnet`, so it does not use the launch queue. It reads and writes `local/steamwoven-ui/` of the main checkout (a worktree has no `local/`),
never git.

```sh
python3 -B tools/steamwoven_ui/codex/prompt_library.py check        # task check: library, files, kinds against the TRD
python3 -B tools/steamwoven_ui/codex/prompt_library.py self-test    # task check: synthetic inbox and provenance
python3 -B -m unittest tools.steamwoven_ui.codex.test_prompt_library
python3 -B tools/steamwoven_ui/codex/prompt_library.py refs         # 800 x 600 layout references from the census screenshots
python3 -B tools/steamwoven_ui/codex/prompt_library.py inbox style-anchors-contexts
python3 -B tools/steamwoven_ui/codex/prompt_library.py provenance style-anchors-contexts --generator NAME --generator-version V
```

## Steamwoven kit bake (ARC-DEV-2460)

[`tools/steamwoven_ui/kit/bake.py`](../../tools/steamwoven_ui/kit/bake.py) makes the four step sets (x1, x2/3, x1/2, x1/3; folder names `x1`, `x2-3`, `x1-2`, `x1-3`) from the kit masters
([TRD SWI-RUN-1](../ui/steamwoven-interface-trd.md#bake-and-runtime)); the standard-library PNG reader and writer is [`pngio.py`](../../tools/steamwoven_ui/shared/pngio.py), shared with the assembly tool (8-bit RGBA masters only; canonical output).
No numpy, Godot or `dotnet`, so it does not use the launch queue. It reads and writes `local/steamwoven-ui/` of the main
checkout, never git.

- **Where things live:** masters `local/steamwoven-ui/masters/<part id>.png` (the fit tool's output, #2459); baked sets `local/steamwoven-ui/baked/<step>/<part id>.png` with
  `<step>/manifest.json` (per part: master size and SHA-256, baked size, bytes, file SHA-256 and a SHA-256 of the raw pixels; plus a hash of the part list).
  `baked/` is derived and fully reproducible from `masters/`, so it is **not backed up**: a changed master is rebaked, a part whose
  master hash is unchanged is reused (`unchanged` in the log), and `--prune` removes only baked files this tool wrote whose master is gone.
- **Backup** (a convention set by this page; no tool does it, the owner or an agent copies by hand; same spirit as the [HD pack](hd-pack.md) rules, kit decision SWI-PRV-1): the masters (and the prompt library's provenance records beside them) are the work that nothing
  reproduces, so they are copied, never moved, to a folder **outside** `hd-packs/`, next to the HD backups: `~/Library/Application Support/Arcanum Steamwoven Game/steamwoven-ui-backups/<date>/`.
  After a copy to another device, rebake there and compare the `pixels_sha256` values of the manifests (they do not depend on the zlib build; the file hashes do).
- **Install:** `kit_install.py` bakes the accepted masters and compares the sets with `kit.json` (ARC-DEV-3475); the HD task
  runs it after its merge ([who and when](../ui/steamwoven-hd-playbook.md#running-an-hd-task-in-orca)), never a package or daily build. A rejected master is moved to
  `local/steamwoven-ui/masters-rejected/`: a file in `masters/` that is not a `kit.json` part makes a plain `bake` fail.
  The tool writes nothing outside `local/steamwoven-ui/baked/`. The runtime reads the sets in place (viewer of the owner's checkout); where a packaged game on a
  player's own device keeps them is `user://steamwoven-ui/baked` (beside `user://hd-packs`; the player bakes or copies their own, the kit is never shipped or committed, SWI-PRV-2); the viewer's lookup order and the smoke that checks it are in the [TRD](../ui/steamwoven-interface-trd.md#the-kit-runtime-arc-ui-2461) (ARC-UI-2461).
- **Exactness:** a master side must be a multiple of 6 px (so of 2 and 3); every baked length is the master length times the step, exactly; x1 is the master copied pixel for pixel; each
  other pixel is the exact area average of the master pixels it covers in integer weights, taken in linear light (16-bit table) with premultiplied alpha, so no dark fringe and no
  colour from transparent pixels; a fully transparent result has colour 0 (not at x1, which is the master unchanged). Two runs give identical bytes. Speed: pure Python, under a minute for all four sets of one 2880 x 2160 master (a full-screen plate); a
  second bake reuses what is unchanged.
- **A part's own step picture** (ARC-UI-4405): `masters/steps/<step>/<part id>.png` at exactly the baked size, with `<part id>.json` beside it (`{"master_sha256": ..., "bake_version": ...}`), replaces the area average for that step; files under `steps/` are not masters (`kit_install.py parts` installs and backs them up with the masters). A picture of another master or bake version, of another size or without its record is an error, and a changed or removed picture is rebaked and counts as not installed until it is. `lens_ring_build.py` writes them for the whole lens rings.
- **Delivering the lens rings' step pictures** (ARC-UI-4405; written by `lens_ring_build.py` since ARC-UI-5838, `hardware_kit.py rule` leaves both rings alone): the pictures are local, so merging the code changes no kit. After the merge, from the merged code: `"$SCHEM_PY" -B tools/steamwoven_ui/strips/lens_ring_build.py build --out WORK/accepted` (both rings; the masters stay the same bytes), then `kit_install.py parts` for the two rings ([playbook](../ui/steamwoven-hd-playbook.md#running-an-hd-task-in-orca)), then `python3 -B tools/steamwoven_ui/checks/ring_grain.py delivered`, which passes only when both rings' manifest entries at x2-3, x1-2 and x1-3 carry `step_picture_sha256`. Without that step the package's `kit_install.py` passes and the rings stay the plain area average. `ring_grain.py measure MASTER STEP...` gives the grain per quarter (method in the tool's doc).
- **The shared kit is not written by these tools** (ARC-DEV-6405): a build of any tool on this page that names no `--out` (or `--masters`) stops at its first write into the shared `masters/`, `baked/`, `provenance/rule/` or `provenance/fit/`. Build into `work/<TASK>/` or a copy of the kit (`--local-root`), then `kit_install.py parts` ([the rule](local-data.md#copies-of-the-shared-kit-arc-dev-6405)). `fit.py --masters DIR` puts the record into `DIR/provenance/fit/`.
- **Checks** against `kit.json`: the id must be a manifest part and a master of `units` size basis must have the manifest size (`provisional` only warns; `--no-kit` skips this for scratch masters).

```sh
python3 -B tools/steamwoven_ui/kit/bake.py bake --dry-run          # plan: what would be baked, nothing written
python3 -B tools/steamwoven_ui/kit/bake.py bake --out WORK/baked [--masters WORK/masters] [--steps x1-2,x1-3] [--only ID,...] [--prune]   # the shared kit only through kit_install.py (ARC-DEV-6405)
python3 -B tools/steamwoven_ui/kit/bake.py verify                   # files, hashes and sizes of the sets against the manifests and masters
python3 -B tools/steamwoven_ui/kit/bake.py self-test                # task check: synthetic master, no file
python3 -B -m unittest tools.steamwoven_ui.kit.test_bake            # task check (also in the batched run_tests.py set)
```

## Steamwoven kit fit (ARC-DEV-2459)

[`tools/steamwoven_ui/shared/fit.py`](../../tools/steamwoven_ui/shared/fit.py) makes the kit master of a manifest part from a generated image ([TRD SWI-GEN-4](../ui/steamwoven-interface-trd.md), SWI-KIT-2, SWI-KIT-4, SWI-VER-3):
the crop and scale to the part's master size, the alpha (real alpha, or a keyed flat background), the edge decontamination, the alpha clean-up, the low-frequency colour lock to the approved material sheet and the
provenance record. Standard library only (`pngio.py`), so no launch queue; it reads and writes `local/steamwoven-ui/` of the main checkout, never git. Same inputs, same bytes. The steps, limits and the two metrics
(edge halo, high-frequency energy) are in the module text of `fit.py`; the numbers are `HALO_MEAN_DE` 3, `HALO_P95_DE` 6 (CIE76 against the nearest opaque interior), `HF_TOLERANCE` 10 % (in L\*a\*b\*), `LOCK_MAX_DE` 15.

```sh
python3 -B tools/steamwoven_ui/shared/fit.py fit PART_ID --batch B --prompt ID --material wood,brass --dry-run   # plan and gates; writes nothing (always first)
python3 -B tools/steamwoven_ui/shared/fit.py fit PART_ID --batch B --prompt ID --material wood,brass [--key border|#RRGGBB] [--crop X,Y,W,H] [--size WxH] [--replace]
python3 -B tools/steamwoven_ui/shared/fit.py fit PART_ID --source FILE --provenance FILE      # a file from outside the outbox (or --no-provenance for a hand-made source)
python3 -B tools/steamwoven_ui/shared/fit.py fit PART_ID --source FILE --provenance FILE --halo-limits 8,20   # a recorded override of the halo gate for a textured or hair-thin cut-out (ARC-UI-2483), finite and capped at 20,45; the safety net still recolours the band
python3 -B tools/steamwoven_ui/shared/fit.py fit PART_ID --source FILE --provenance FILE --key border --despill        # a thin or textured keyed cut-out (ARC-UI-4223)
python3 -B tools/steamwoven_ui/shared/fit.py self-test                                         # task check: synthetic disc, no file
python3 -B -m unittest tools.steamwoven_ui.shared.test_fit                                     # task check (also in the batched run_tests.py set)
```

- **Inputs:** `--batch/--prompt` read `outbox/<batch>/<prompt>.png` and its generator record: the runner's `outbox/<batch>/<prompt>.provenance.json` (`codex_batch`), else `provenance/<batch>/<prompt>.json` (`prompt_library.py provenance`, for an outbox filled by hand) (the record's `image_sha256` must match the file, SWI-GEN-6); `--source` takes any PNG with `--provenance FILE`.
  The part must be a manifest row; its `size` is the master size (a part with an open size takes `--size`, a different `--size` for a sized part is refused); sides are multiples of 6 px. The source has the master's aspect within 1 % (SWI-GEN-8) or `--crop X,Y,W,H` (source pixels) says what to take.
- **Alpha:** a source with real alpha keeps it (the requested form, TRD common rule 7). `--key border` keys a flat background (colour = median of the border, refused when the border is not flat) and `--key #RRGGBB` a given colour; without either an alpha-less source stays opaque.
  The keyed edge zone takes the colour of the nearest interior pixels and an alpha from its mix with the background; edge pixels of any source take the colour of the nearest opaque pixels when they are farther than 3 dE from it, so no colour of the generator's matte stays;
  alpha of 252 or more counts as opaque art; fully transparent pixels are stored as 0 0 0 0, as the bake does. A part that touches the border cannot be keyed.
- **Despill (`--despill`, ARC-UI-4223):** for a keyed cut-out of a thin or textured object, which the dE halo gate refuses by its texture alone. As the last step every key-coloured edge pixel takes the hue of the nearest clean art (at a brightness half way to that art's), a faint key-coloured haze away from opaque art becomes transparent, and the spill gate replaces the dE gate:
  no key-coloured edge pixel in the master, at most 5 % strongly key-coloured in the ring behind the edge, and at most 2 % of all opaque pixels behind the edge (those are never cleaned: regenerate; a small patch deep inside passes). Orphans are counted on the master; the size, empty and texture gates hold (texture is read before the despill); `--halo-limits` is refused. The colour removed is the keyed one, or `--key #RRGGBB` on a source with real alpha; it needs a hue (not grey, black or white), and the art must not use it:
  a faint mix is recognised as the art beside it with the key added, so an art colour that happens to read so is taken for spill: on a magenta key, pink, copper, leather, rust and reddish wood beside brass or brown are repainted on the edge and the gate passes (give such a part a green key); and a mix with no clean opaque art connected is missed. From Python (`pngio.Image`, alpha 0 where there is no art): `fit.despill(image, colour)` changes it in place, `fit.spill_failures(fit.key_spill(image, colour))` is the gate; `fit.fit_image(..., remove_spill=True)` with `fit.gates` is the whole fit. The gate fails an image without art; the other `fit.gates` checks (size, orphans, empty share) are the caller's. After a despill its edge count only shows that the despill finished; the ring and interior counts judge the picture. Look at the result at 4x: the gate says no key colour is left, not that the edge looks right.
- **Colour lock:** `--material` names materials of the approved sheet (`wood`, `black`, `paper`, `parchment`, `cloth`, `brass`, `iron`, `glass`: the `material` of the cut-outs in `cutouts.provenance.json`). The sheet's sha256 must be the approved one (TRD SWI-GEN-11, constant `APPROVED_SHEET_SHA256` in `fit.py`;
  a new approval changes both). A part of two or more materials is locked region by region. A shift above 15 dE is a wrong generation (regenerate; `--force-lock` overrides); `--lock-strength 0..1` scales the shift. A part with a region of a colour the sheet has no material for (a plate's olive dome beside its brass rim, ARC-DEV-3074) takes `--lock-reach DE`: blocks whose mean over a few blocks is farther than DE from every named material stay unlocked (smooth blend, `lock.free_blocks` in the record, at most 60 % of the blocks, else the generation is off-tone). A full-strength lock that fails the high-frequency gate on a dark, low-chroma part is not a region problem (pilot plate, one material: the shift is constant to 0.4 in a*, dE 9.6, a* energy 1.18 to 1.70, and `--lock-reach` does not change it; the cause is the a* noise the 8-bit rounding adds on dark pixels, not measured further): lower `--lock-strength`, the gate stays.
- **Outputs and gates:** `masters/<part id>.png` (default `local/steamwoven-ui/masters`, what `bake.py` reads; an existing master needs `--replace`) and `provenance/fit/<part id>.json` (SWI-GEN-6: the generator record, source hash and crop, keying, lock with the sheet hash, metrics, master hash).
  A master is written only when the size, the halo gate (measured before the final safety net, `halo_final` is reported beside it; with `--despill` the spill gate instead), the orphan share (10 %), a non-empty master (0.1 % opaque) and the high-frequency gate hold (exit 1, nothing written, the report says which). Exit 2 = an input could not be used. The manifest's `status` and `provenance` fields of the part (`fit:<part id>`) are set by the part's batch PR, not by the tool.
- **Speed:** pure Python; a part at 1000 x 1000 takes seconds, a full 2880 x 2160 screen from a 1448 x 1086 generation with a two-material lock about 70 s; the dry run costs the same as the real run.

## Steamwoven Codex batch runner (ARC-DEV-3001)

[`tools/steamwoven_ui/codex/codex_batch.py`](../../tools/steamwoven_ui/codex/codex_batch.py) runs one inbox batch of the Steamwoven kit through the owner's subscription
Codex CLI on the Mac (`codex exec` for the first item, `codex exec resume <thread_id>` for the rest, one session per batch) and writes
`local/steamwoven-ui/outbox/<batch>/` with a provenance record per image; design, `batch.json` format and rules:
[TRD](../ui/steamwoven-interface-trd.md#codex-batch-runner-arc-dev-3001). Standard-library Python; it runs no Godot and no `dotnet`, so it does not use the launch
queue; it pins the model `gpt-6.1-sol` at reasoning effort `medium` on every call (owner decision 2026-11-20, [#3043](https://github.com/Simarglok/arcanum-steamwoven/issues/3043); `--model` overrides only with the owner's approval); it spends the owner's Codex subscription quota, so a real run needs the task's or the owner's word (the skill
[`steamwoven-codex-images`](../../.claude/skills/steamwoven-codex-images/SKILL.md) says how). Its tests use a fake `codex` and run in the batched `tools/local_dev/run_tests.py`.

```sh
python3 -B -m unittest tools.steamwoven_ui.codex.test_codex_batch                          # task check: fake codex, no quota
python3 -B tools/steamwoven_ui/codex/codex_batch.py check                                  # codex version, image_generation on, subscription login
python3 -B tools/steamwoven_ui/codex/codex_batch.py run BATCH --dry-run [--only ID,ID]     # the commands, nothing is sent
python3 -B tools/steamwoven_ui/codex/codex_batch.py run BATCH [--only ID,ID] [--timeout S] [--overwrite] [--crop-band]
python3 -B tools/steamwoven_ui/codex/codex_batch.py crop IMAGE --size WxH --out OUT.png [--aspect W:H] [--fuzz PERCENT]   # one padded strip canvas to its band (ARC-UI-3083, ImageMagick)
```

## Steamwoven surface pipeline (ARC-UI-3100)

Method A ([SWI-GEN-5](../ui/steamwoven-interface-trd.md), [study](../ui/steamwoven-surface-method-study.md)) as a pipeline step: `tools/steamwoven_ui/materials/surface_study.py` builds the zone inbox of any screen
(`zones-inbox --batch B --zones window --screen-name NAME`) and puts the zone results together (`assemble --zone top-strip=F --zone window=F --zone bottom-strip=F --out A.png`), and
`tools/steamwoven_ui/materials/surface_compose.py build --original O.png --a A.png --out OUT.png --work DIR [--spec SPEC.json] [--provenance FILE]` composes the wood of the Codex result over the
original (the original's pixels are the stand-in for the non-wood parts), lays the kit parts of the spec over it, erases the boxes the game draws text into, measures the joins and the tone, and writes the record
`local/steamwoven-ui/provenance/surface/<zone id>.json` ([fields and gates](../ui/steamwoven-surface-method-study.md#production-pipeline-step-arc-ui-3100)); exit 0 = both gates hold, 1 = a gate failed (the picture and the record are still written), 2 = an error. The zone spec (JSON) also takes `island_min`, `fill_boxes`, `dot_bands` and `halo_boxes` (ARC-UI-3164: drop small wood-weight islands, put the Codex wood between the items of a tone-mask box, keep the original's rows of dots only in given rows, ARC-UI-3101: the Codex wood everywhere in a box outside the part's own light shape, so the old shadow round a part is no halo, and `disc_boxes` (x0, y0, x1, y1, dx0, dy0, dx1, dy1: the same for a lens, an oval or a round button, outside the exact ellipse of the rim box and 0 inside it (the oval's own corners come with its kit part, ARC-UI-3205), ARC-UI-3248 `part_boxes` (x0, y0, x1, y1 and an optional closing radius: a part that is no ellipse and must stay whole, found by its gold; wood outside it, the original's pixels inside it)); [study](../ui/steamwoven-surface-method-study.md)) and `text_boxes`, `paper_boxes` and `wood_boxes` (ARC-UI-3165, owner condition 1: the text, digits and counters of a window the game draws itself are taken out of the surface, by their ground, by the page's own local light, or by the Codex wood). The specs of the five window families are committed in `tools/steamwoven_ui/zone_specs/ctx-<family>.json` (`--spec`).
A lens whose ring is a kit part (ARC-UI-3296) is a `lens_holes` entry (x0, y0, x1, y1, cx, cy, open radius, ring radius) with `lens_donor` (x, y of a clean wood square of side 400 in the donor image); such a spec needs `--donor WOOD.png` (the reading window's method A result for the five contexts).
Standard-library Python plus ImageMagick (`magick`), no Godot and no `dotnet`, so no launch queue; the tests (`python3 -B -m unittest tools.steamwoven_ui.materials.test_surface_compose tools.steamwoven_ui.materials.test_surface_study`, about 3 s) run in the batched `tools/local_dev/run_tests.py`;
a real inventory screen takes about 3 minutes. All images stay under `local/steamwoven-ui/`.


## Steamwoven strips and end caps, batch B-BOARD (ARC-UI-2927)

Production of the four strip masters (`board.inttop`, `board.intbotom`, `board.charcreatetopbar`, `board.charcreatebottombar`, 2880 x 150 and 2880 x 570 px) and the four end caps (`cap.*`, 72 x 150 and 72 x 570 px; since the owner's decision of 2026-12-22, [#5347](https://github.com/Simarglok/arcanum-steamwoven/issues/5347), the viewer draws only their soft shadow; the masters are unchanged) of the Steamwoven kit
([TRD](../ui/steamwoven-interface-trd.md), SWI-LAY-12). Steps, all local (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick, no Godot and no `dotnet`, so no launch queue:

```sh
python3 -B tools/steamwoven_ui/strips/board_build.py refs                    # the originals at the master size, the references of the prompts (board-*, cap-*)
python3 -B tools/steamwoven_ui/codex/prompt_library.py inbox B-BOARD        # the inbox: prompts, references, batch.json
python3 -B tools/steamwoven_ui/codex/codex_batch.py run B-BOARD --crop-band # the owner's Codex subscription (gpt-6.1-sol); a result the runner refuses stays in codex-work/B-BOARD/
python3 -B tools/steamwoven_ui/strips/board_build.py crop                    # the strip band of a refused padded canvas into the outbox (vertical stretch recorded, at most 12 %)
python3 -B tools/steamwoven_ui/strips/board_build.py strips [--dry-run]      # compose (surface_compose.py build per pair), gate, original alpha, fit -> masters/ and provenance/fit/
python3 -B tools/steamwoven_ui/strips/board_build.py caps --variant plain    # the cap bars keyed from the sheet, the soft shadow, mirror, fit (--soft-shadow)
```

Since ARC-UI-3189 `board.inttop` and the two iron ends come from [`top_strip_build.py`](#steamwoven-strip-seams-and-top-strip-board-arc-ui-3189) alone: the commands above pass them by and `fit.py` refuses them. The same holds since ARC-UI-5835 for the button slot, the infinity sign, the day window's frame, the hourglass and the rivet, made by [`top_strip_parts.py`](#steamwoven-top-strip-small-parts-arc-ui-5835) alone. Since ARC-UI-5836 the same holds for `board.intbotom` and [`bottom_strip_build.py`](#steamwoven-bottom-strip-board-and-columns-arc-ui-5836).

The strip heights are the grid ones, 150 and 570 px (decided by this batch, [TRD](../ui/steamwoven-interface-trd.md#open-questions)). Each strip is one Codex item at the generator's size (method A); the generator draws a 19.2:1 strip at about 20:1 inside a
padded canvas (the play screen's top strip is therefore asked at 2880 x 144 and resized back to 150 px), so the band is cropped and stretched by a recorded few percent (only the wood is taken from it). `surface_compose.py build` puts the generated wood into the original's wood, every other pixel (metal, rails, sockets, the
original's rows of dots) stayed the original's as the stand-in of the hardware batch ([#2481](https://github.com/Simarglok/arcanum-steamwoven/issues/2481); the two play-screen strips lost it to the hardware parts, see below), and the original's transparent openings (sockets, portrait holes) stay transparent (alpha of the original frame).
The strips of one pair stand beside the inventory screen's window zone in the compose step, a neighbour that is not their own, so the seam at a join is gated **not worse than the same join of the original composition** (the 1.8 / 1.5 seam of the
window batches is measured there, with the generated window zone) and the tone check must pass; all numbers are in `provenance/surface/board-<pair>.json` (`board_gate`). A cap is the brass bar of one strip end (24 px, drawn by Codex on a flat
ground and keyed by trimming) with a soft shadow laid outward by the tool (48 px, dark brown, cosine fade, alpha 0.55 at the bar), the right cap its mirror; `fit.py --soft-shadow` does not count the shadow's semi-transparent pixels away from the art as orphans.
Tests: `python3 -B -m unittest tools.steamwoven_ui.strips.test_board_build tools.steamwoven_ui.shared.test_fit` (about 3 s; the first also runs in `tools/local_dev/run_tests.py`).


## Steamwoven hardware of the play-screen strips, batch B-HARDWARE slice 1 (ARC-UI-2481)

The metal of the two play-screen strips (`board.inttop` art 185, `board.intbotom` art 184) as 18 kit parts `hardware.hud_*` (top: two plates, the slot frame, ring, clock, infinity, hourglass and rivet; bottom: the vial and its
mirror, the cylinder and its mirror, wires, ring, dial, gem, slot frame, rail), made by `tools/steamwoven_ui/strips/hardware_build.py` ([TRD](../ui/steamwoven-interface-trd.md), SWI-LAY-12, SWI-KIT). The menu strips are slice 2 (below); the rest of B-HARDWARE (the other
frames, slots and pop-up panels of the batch) is not in these slices. Steps, all local (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick, no Godot and no `dotnet`, so no launch queue; the Codex runs follow the `steamwoven-codex-images` skill (`gpt-6.1-sol` only):

```sh
python3 -B tools/steamwoven_ui/strips/hardware_build.py refs --sheet hud-bottom   # per sheet (hud-bottom, hud-top, hud-top-parts): the original's shapes cut out as the references (original, material, context)
python3 -B tools/steamwoven_ui/codex/prompt_library.py inbox B-HARDWARE-HUD      # the inbox: the three sheet prompts, references, batch.json
python3 -B tools/steamwoven_ui/codex/codex_batch.py run B-HARDWARE-HUD           # the owner's Codex subscription; a refused sheet stays in codex-work/ and is judged by hand
python3 -B tools/steamwoven_ui/strips/hardware_build.py cut                       # each detail cut from its sheet cell (shape mask, tone fit to the original, brass chroma mask), placements.json
python3 -B tools/steamwoven_ui/strips/hardware_build.py fit                       # fit.py gates (alpha, halo, orphans) -> masters/hardware.hud_*.png, provenance/fit/
python3 -B tools/steamwoven_ui/strips/hardware_build.py strips                    # the strip arts without the original's metal (the erase mask filled with the wood beside it) and the preview with the parts laid
python3 -B tools/steamwoven_ui/strips/hardware_build.py art                       # fit.py on the two strip arts -> masters/board.inttop.png, board.intbotom.png
```

Since ARC-UI-3189 `board.inttop` and the two iron ends come from [`top_strip_build.py`](#steamwoven-strip-seams-and-top-strip-board-arc-ui-3189) alone: the commands above pass them by and `fit.py` refuses them. The same holds since ARC-UI-5835 for the button slot, the infinity sign, the day window's frame, the hourglass and the rivet, made by [`top_strip_parts.py`](#steamwoven-top-strip-small-parts-arc-ui-5835) alone.
Since ARC-UI-5836 the same holds for `board.intbotom`, the slot frame, the dial, the lamps, the wires, both cylinders and both vials: they come from [`bottom_strip_build.py`, `column_kit.py` and `strip_details.py`](#steamwoven-bottom-strip-board-and-columns-arc-ui-5836) alone.

Each part is generated once, on a sheet of details on a transparent ground (the original's muted dusty tone, brass trim, no added ornament, no synthetic stains), and is cut out by the original's own shape; a part that repeats is one master laid at several places, and
the right vial and cylinder are mirrored in the build (`mirror_of`) and relit: each pixel is multiplied by the slow light (alpha-weighted luminance, box radius 10 px) of the left part over that of its mirror, limited to 0.65 to 1.5, so the light still falls from the top left while the form and the sharp detail stay the mirrored ones. Per-part flags tune a redraw to the original after the tone fit: `gain` (a luminance multiplier), `squeeze` (a nine-slice that thins a frame's border to the original's width) and `solid` with `darken_neutral` (an opaque dark body and a dark rim under a glass that the redraw made pale, as the hourglass). `placements.json` gives each place on the 6 px master grid (the part's canvas corner, up to ±3 px from the original's place); the runtime table `SteamwovenKitTable.Strips` lists the same places in the same draw order
(`test_hardware_build.py` reads the table from the C# file and fails when its part ids, their counts, their order or the 6 px grid differ; the C# tests and the kit smoke hold the part sizes, which the manifest leaves open). The strip arts the local build writes are the wood with the original's alpha openings and no metal (the erased original pixels are filled with the wood beside them, mirrored so the grain stays horizontal); the strip seam gate stays "not worse
than the original composition's (+0.05)", measured with `surface_metrics.py --join y=150 --join y=1590` on the composition with the new strips (built 4.630 / 3.286 against the original 4.611 / 3.267). A strip is drawn from the kit only with every layer in the set, so a kit without the 18
parts keeps the pack's strips. Look capture: `./arcanum smoke pr --stages bar --env ARC_AREA_BAR_STEAMWOVEN=1 --env ARC_HD_PACK=<pack> --env ARC_STEAMWOVEN_VARIANTS=kit --env ARC_STEAMWOVEN_SIZES=3840x2160,1920x1080 --env ARC_AREA_BAR_CAPTURE=<prefix> --env ARC_STEAMWOVEN_KIT_LOOK=<folder with the masters to look at, here the two strips, their four caps (for the shadow) and the hardware parts>`
puts the real masters in place of the flat colours. Under a look capture no check asks a pixel for a synthetic kit colour (ARC-DEV-3300), so the folder may hold any parts, window surfaces, the bar button's glyph and plate and fixtures included. A picture must have the size of its part's row in `SyntheticKitParts` (`TerrainViewerSteamwovenKitSmoke.cs`), as a master or as baked for the step of the captured size; one of another size fails the capture with the part's name and both sizes and is not scaled (ARC-DEV-6111). A picture named like a kit part that has no row there is not read; the log names all of them in one line, `ARC-DEV-6159 look capture: N pictures without a row` (ARC-DEV-6159). Tests: `python3 -B -m unittest tools.steamwoven_ui.strips.test_hardware_build` (also in `tools/local_dev/run_tests.py`).

### Slice 2: the metal of the menu screens' two strips (ARC-UI-3260)

The strips of the two-strip menu screens (`board.charcreatetopbar` art 336, `board.charcreatebottombar` art 335: the save and load windows, the pre-made browser, the new character screen, the creation editor and the opening shop) get the
same treatment by the same tool: four new parts and one shared. Top strip: `hardware.menu_plate_left` (the iron end section, no openings; the HUD top plate's silhouette) and `hardware.menu_plate_right` (its mirror, relit to the top left,
`mirror_of`; its place mirrors the left one's about the strip's middle, `footprint` is the original's right section that the strip art loses), and the HUD's four rivets (`TopRivets`: `hardware.hud_top_rivet` and its `_left`, `_right` and `_shade`) at the same four places (`layers_of` follows the parts' `instances`, so one part
can stand on two strips). Bottom strip: `hardware.menu_window` (the frame of the message window; `message_frame_build.py` makes it since ARC-UI-6003) and `hardware.menu_ring` (the brass setting of a round button socket, one master at two places, `keep_hole`).
`brass_match` (L*, chroma, hue) brings a part's brass to the HUD strips' brass (owner check of 2026-11-25: one material; the window frame's tone fit alone had left it more golden, chroma 41 against 30 to 36, hue 82 against 76 to 78). `keep_hole` keeps a ring's or a frame's inside out of the erase (the socket and the window's dark field are the strip's own, not the original's metal) and the part's inside is transparent, so what the screen draws there (the button, the message
box) shows through. Sheets `menu-top` and `menu-bottom` (batch `B-HARDWARE-MENU`: `prompt_library.py inbox B-HARDWARE-MENU`, `codex_batch.py run B-HARDWARE-MENU`), the other steps as above (`cut` without `--sheet`, because the rivet's new places are written by the cut of its own sheet `hud-top-parts`, and `strips` refuses a strip whose parts have no places; then `fit`, `strips`, `art`). The runtime lays them
through `SteamwovenKitScreenSpec.TopLayers` and `BottomLayers` (`SteamwovenKitTable.MenuTopLayers`, `MenuBottomLayers`): a layer's master position and size scale by the strip's own ratio on each axis (the screen's strips are drawn stretched into their 41 and
159 units), and a screen is drawn from the kit only when every layer is in the set, so a kit without the four parts keeps the screen's own arts whole.


### Slice 4: the pop-up panel bases and frames (ARC-UI-3278)

The 16 pop-up panel arts of [#3278](https://github.com/Simarglok/arcanum-steamwoven/issues/3278) (the 410 x 107 "Rot" family 7, 200, 274, 288, 290, 291, 354, 564, 642, 842 and the framed panels 822, 298, 826, 292, 565, 328) are kit parts `hardware.*` (the manifest rows of the arts, status master), each the art's whole rectangle at the kit's 3.6 scale. Seven have a tool of their own: art 354 comes from [`message_frame_build.py`](#steamwoven-message-window-frame-arc-ui-5834) alone since ARC-UI-5834, arts 298 and 642 from [`iron_panes.py`](#steamwoven-private-message-window-and-quantity-pane-arc-ui-5980) since ARC-UI-5980, arts 200, 274, 291 and 564 from [`strip_panes.py`](#steamwoven-panes-and-counter-pictures-of-the-bottom-strip-arc-ui-5803-arc-ui-5928) since ARC-UI-5803. The other 9 are made by `tools/steamwoven_ui/controls/popup_kit.py` (no Codex) by the owner's rule "pack-first" ([TRD](../ui/steamwoven-interface-trd.md)). Art 128 (`skill_ro`, an olive noise art, no code or window draws it) is no part (#3307).

* **A pack frame of the art itself** (9 arts): the frame of the art in the player's old HD pack (`interface-redraw-4x/interface/<folder>/<name>-f000.png`, 4 times the original; `--pack` overrides the default install path) resampled to the master (premultiplied, linear light; what the original leaves open is open in the frame before the resample, so no colour bleeds), the ALPHA analytic (the original's transparent places blurred once, enlarged with a cubic filter, cut with a steep threshold; the pack's own alpha is not used), the edge band decontaminated (`fit.py`). A pack frame is refused when its biggest brass frame is not where the original's is (`FIT_TOLERANCE` 3 original px: the screens draw text and slots in the original's rectangles).
* **A frame composed from the pack's other frames** (291, and the three list panels below, `Spec.compose`, a list of `Piece`s: a rectangle of a pack frame enlarged to a rectangle of the new art, optionally turned (`transpose`), mirrored (`flip_x`), faded at an edge or cut as a disc): 291 (mess_rot's left part, bars and the left part mirrored to the right), 826 (sleep_base's right end 1:1, as the original's 826 repeats the right end of its 565 down to about 110 px, with sleep_base's left rim and bottom rim laid at its own edges and the left rim turned for the light top edge; ARC-UI-5802, `menu_frame`). The composed frame goes through the same steps and the same fit gate as a pack frame.
* **The list panels' rows** (ARC-UI-5806: 292, 565, ARC-UI-5802: 826 with the moves of 565; `row_ends`): the pack drew the recessed rows' left ends 1.25 (292) and 3.0 units (565) too far right, 292's right ends 0.75 too far left and four rows 0.25 to 0.5 too high. Those places are laid again from the same frame, moved by whole pixels of it, so the iron and the rims are the pack's own; the openings of 292 come from the analytic alpha and do not move.
* **The list panels' tone** (ARC-UI-5802: 826, ARC-UI-5962: 292 and 565; `Spec.tone`, `original_tone`): `pack` keeps the pack's warm iron, `original` shifts the darker and the lighter half of the iron and of the recesses to the original's mean colours (gate: 3 levels a channel) and gives the right and bottom edge the original's hard dark band; no line, spot or grain moves. `build --tone pack|original` overrides it for the list panels; the recess gate reads the frame before the tone.
* **What follows for both:** the pack's flat black fields take the original's tone back (the windows by the original's dark class, `fills` boxes: art 328's grey box), its black slots the original's stone (`stone_wells`: 274 and 564), and the pack's brass is lifted to the approved brass of the kit (HUD ring and clock frame #3259, menu window #3260; per channel at most 1.3, only when the mean is more than 6 % under the approved tone in luminance; the gain is in the provenance record). Art 564's baked sign in the picture field is kept (the original has it too). No shadow is baked in (it is cast where the part is laid, #3249).
* **The option plates** (ARC-UI-3279: 671, 688, `optionminibackground`; `option_plate`): composed from the pack's frame of the plate and, where the pack painted rings under the arrows, the pack's `optionminibackground` (`Piece.disc` and `Piece.clip`, the rectangle a piece is kept in; `Piece.gain`, its brightness); `keep_tone` leaves the pack's colours as they are (no window tone, no brass lift); on 671 and 688 `label_tone` (ARC-UI-5701) then darkens the band behind the label to the original's tone.
* **Rule build** (`render`, no part of the kit any more): every pixel of the original is classified, the iron is new, the brass is shaded by a height field; `--alt-dir DIR` writes it there for the composite's alternative column.

Gates: size = the manifest's on the 6 px grid, at most 2 % of the pixels where the transparent places differ from the original's, at most 1.2 % translucent pixels, no magenta, the edge halo gate of `fit.py`; every edge of the recessed rows of 292, 565 and 826 within 0.5 unit of the original's (`recess_edges`); in the original's tone also the halves' means (3 levels), the dark edges (6 levels) and the end of the left rim, which `original_tone` lays again from above where the pack fades it out (565, 826); a rule build also has no black border pixel.

```sh
python3 -B tools/steamwoven_ui/controls/popup_kit.py plan                                 # the 16 parts (13 of these arts and 3 of the option controls) and their manifest rows
python3 -B tools/steamwoven_ui/controls/popup_kit.py build [--only ID,...] [--dry-run] [--pack DIR] [--alt-dir DIR] [--tone pack|original]   # masters/hardware.<id>.png and provenance/rule/<id>.json (about 35 s)
python3 -B tools/steamwoven_ui/controls/popup_kit.py sheet --out FILE [--only ...] [--zoom 2] [--alt-dir DIR] [--alt-label TEXT]   # composite original | kit master | alternative, English labels (ImageMagick)
```

The build needs the pinned HUD ring, clock frame and menu window (the brass tone; `python3 -B tools/steamwoven_ui/shared/pinned_source.py` checks every pinned picture, [SWI-PRV-7](../ui/steamwoven-interface-trd.md#provenance-and-storage)) and the census frames. Tests: `python3 -B -m unittest tools.steamwoven_ui.controls.test_popup_kit` (also in `tools/local_dev/run_tests.py`). The runtime lays 292, 565, 822 (ARC-UI-3335, `AreaKitPanels`) and 826 (ARC-UI-5951), the bottom strip's 200, 274, 291, 298, 354 and 564 for [#5803](https://github.com/Simarglok/arcanum-steamwoven/issues/5803); no window of the viewer draws 7, 288, 290, 328, 642 and 842.

## Steamwoven hardware: rings, slots and small frames, batch B-HARDWARE slice 3 (ARC-UI-3261)

33 small hardware parts made BY RULE from the original's own frames by `tools/steamwoven_ui/controls/hardware_kit.py` (since ARC-UI-3189 the slots' wood and the plugs come from `top_strip_build.py` and this tool leaves them alone; no Codex; [TRD](../ui/steamwoven-interface-trd.md), SWI-KIT): the eight lens rings (arts 198, 222, 231, 232, 233, 367, 670, 746), the ten hotkey slot insets (172 to 181), the five maintain slot woods (188 to 192) and plugs (628 to 632), the portrait highlight (646), the portrait select (332) and the roller template (314). Local only (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick for the composite, no Godot and no `dotnet`, so no launch queue:

```sh
python3 -B tools/steamwoven_ui/controls/hardware_kit.py plan                                  # the parts and their manifest sizes
python3 -B tools/steamwoven_ui/controls/hardware_kit.py rule [--only PART,...] [--dry-run]     # masters/hardware.*.png and provenance/rule/*.json (the gates run first)
python3 -B tools/steamwoven_ui/controls/hardware_kit.py sheet --out FILE [--zoom N]            # before / after composite, English labels
python3 -B tools/steamwoven_ui/controls/hardware_kit.py self-test
```

The rules: the lens ring's shape is analytic (ARC-UI-4408: a dark line `RING_LINE` of 1.2 original px and a gold band `RING_WIDTH` of 3.05 outside the art's transparent circle; the inner edge stays on the circle, both edges filtered by a 2 px tent over 8x8 sub-samples so no stair shows, drawn whole) its colour is the original's by angle (`RING_LIGHT`, measured on the original's ring) under one cross-section (`RING_PROFILE`), and its grain comes from the kit's approved brass, the HUD ring (`hardware.hud_ring`, #3259) and the socket ring (`hardware.menu_ring`, #3260) unrolled along their circumference and high-passed (the two end to end are longer than the lens ring's circle, so nothing repeats). Both sources are pinned by sha256 (`BRASS_SOURCES`, ARC-UI-4400): the socket ring is the one of before ARC-UI-5992, the HUD ring the one of before ARC-UI-4226 (recentred and retoned there), both read from the kept copies `pinned_source.py` names, never from `masters/`; so `rule` rebuilds the accepted whole rings bit for bit, and a missing or changed source is refused (a trial `--local-root` needs both files). `hardware.lens_ring` and `hardware.lens_ring_filled` are 378 x 378 px (the art's square plus 30 px each side, an open size in the manifest) and hold the ring's own shadow under the brass (ARC-UI-4388: `with_shadow`, the ring's outer disc shifted by 0.55 px right and 2.35 px down, a Gaussian edge of 0.3 px sigma, black at 0.78 alpha, none in the circle; measured on the original's four ring windows, see the TRD); the eight lens arts' rows are the same ring, without the shadow, cut to the art's own 318 x 318 square. The corners and the circle are transparent (the filled look keeps art 367's opaque dark fill). A hotkey slot is one inset (the mean of the ten arts, each normalised by its own wood: the shadow as black with the original's depth as alpha, the edge lines opaque, the middle open). The wood of a maintain slot and its plug is a crop of the strip master's plain wood (`board.inttop`, the stretch left of the slot openings; the tool refuses it if it is no longer opaque) in the original art's tone and under its smooth light. The two selection frames are blocks (every original pixel a block of the master), the roller is smooth along its height and blocks across. Gates before a master is written: the manifest size on the 6 px grid, not empty, no translucent pixel inside a solid detail, a wood tile opaque. Records: `provenance/rule/<part>.json` (`rule:hardware_kit:<part>` in the manifest). Tests: `python3 -B -m unittest tools.steamwoven_ui.controls.test_hardware_kit` (also in `tools/local_dev/run_tests.py`).


## Steamwoven schematic wide button as a kit part, pack first (ARC-UI-3271)

The schematic window's wide round button (a brass bar, a ring round the olive dome and two arrow wells, baked into art 365 Schematic_Base) is the kit part `plate.schematic_wide_button`, made by `tools/steamwoven_ui/schematics/wide_button_kit.py` PACK FIRST (owner rule 2026-11-25): the old HD pack has a good frame of the art (`local/hd-packs/interface-redraw-4x/interface/schematics/panels/schematic_base-f000.png`), so the part is that frame's brass under an analytic alpha (a stadium united with the ring's disc, minus the dome's and the two wells' holes, edges filtered by the lens ring's tent) with the surfaces' soft shadow baked outside it; nothing is generated. The holes are open; the dome and the two wells are parts of their own (ARC-UI-3269, next section), laid under the brass by `zone_specs/ctx-schematic.json`; the #3248 `part_boxes` entry for the button is gone.

```sh
python3 -B tools/steamwoven_ui/schematics/wide_button_kit.py rule [--pack FILE] [--dry-run] [--out FILE]   # masters/plate.schematic_wide_button.png and provenance/rule/*.json (the gates run first)
python3 -B tools/steamwoven_ui/schematics/wide_button_kit.py outline --out FILE                            # the analytic outlines over the pack frame at 3x (a check picture)
python3 -B tools/steamwoven_ui/schematics/wide_button_kit.py self-test
```

## Steamwoven large and special round buttons as kit parts, pack first (ARC-UI-3271)

The six round buttons NextBut 321, BackBut 323, MapTravelBut 813, TakeAllButt 808, navbutton 139 and MagickWeapon_Butt 563 (batch B-BUTTONS) are kit parts (`plate.*`, empty `glyph.*`, `*_hover`, `*_pressed`) made by `tools/steamwoven_ui/menus/big_button_kit.py` PACK FIRST: the old HD pack's frames of each art, an analytic round alpha fitted to the original's face circle, the pack's symbol moved whole (no redraw) onto the original's place where the button keeps a sign move (139 and 808 keep the pack's own sign, and 813 is not fitted to the circle: ARC-UI-5204). NextBut and BackBut are not pack frames since ARC-UI-4481: `menu_dome.py` builds one dome for both from the original's frames in `local/steamwoven-ui/census/frames` (`build --only nextbut,backbut`). No Codex plate is used. The kit rows come from `build_kit.py`; `plate.nextbut` and `plate.backbut` are wired into the menu screens M05 to M10 (ARC-UI-5203); 813, 139, 563 and 808 are wired into the world map, the bottom strip and the loot window (ARC-UI-5204). Masters live in `local/steamwoven-ui/` and are never in git. Since ARC-UI-5974 their lit arrows (hover, pressed) have a stronger step between the light and dark cells (`menu_dome.CELL_STEP`), because the bake and the screen flatten the fine check; `build` also writes the lit parts' own `x1-3` pictures (`masters/steps/`), where the original's step stays.

```sh
python3 -B tools/steamwoven_ui/menus/big_button_kit.py build [--only ART] [--dry-run] [--out DIR]   # masters and provenance
python3 -B tools/steamwoven_ui/menus/big_button_kit.py check|measure [--only ART]                  # gates, centre table
python3 -B tools/steamwoven_ui/menus/big_button_kit.py sheet --out FILE                           # review sheet
python3 -B tools/steamwoven_ui/menus/big_button_kit.py self-test
```

## Steamwoven Fate, End Turn and choose-scroll parts (ARC-UI-3311)

The Fate button 293, the End Turn button 297 and the choose scrolls 320, 324 and 325 (batch B-BUTTONS) are kit parts (`plate.*`, empty `glyph.*` on the two buttons, `*_hover`, `*_pressed`) made by `tools/steamwoven_ui/controls/flat_button_kit.py` pack first, see the [TRD](../ui/steamwoven-interface-trd.md). ARC-UI-5230 wires Fate (Fate and Sleep windows) and End Turn (combat lamp panel) from the kit (`SteamwovenKitTable.FlatFaces`, `AreaKitFlatFaces`); the three choose scrolls are drawn by no window of the game and stay unwired (the TRD's entry of the slice).

```sh
python3 -B tools/steamwoven_ui/controls/flat_button_kit.py build [--only NAME] [--tone matched|pack] [--dry-run] [--out DIR]   # masters and provenance
python3 -B tools/steamwoven_ui/controls/flat_button_kit.py check|measure [--only NAME]                                         # inputs, mean colours, outline fit
python3 -B tools/steamwoven_ui/controls/flat_button_kit.py centres [--masters DIR]                                             # per-state centre offsets, units
python3 -B tools/steamwoven_ui/controls/flat_button_kit.py sheet --out FILE                                                    # review sheet
python3 -B tools/steamwoven_ui/controls/flat_button_kit.py self-test
```

## Steamwoven schematic discipline tabs as kit parts, pack first (ARC-UI-4331)

The schematic window's eight discipline tabs (arts 355, 356, 361 to 364, 368, 369; 27 x 40 units, frames 0 idle and 1 pressed or selected) are the kit parts `plate.<name>_tab` and `plate.<name>_tab_pressed`, made by `tools/steamwoven_ui/schematics/tab_kit.py` from the old HD pack's 4x frames: the paper cut by an analytic outline (top, right and slanted bottom edge, fitted to the original's frames) with a tent-filtered alpha, the last 8 pack px inside each cut edge mirrored from inside (no saw teeth, dark outline or baked wood pixel remains), the wood under the slanted edge transparent with a soft shadow. The face is drawn 0.6 unit wider on the left than the art's rectangle (the kit page's right edge is a dark half-pixel column); `SteamwovenKitTable.WindowFaces` lists the arts and the schematic window view draws the faces over the kit background (the art's own frame otherwise). Output stays under the ignored `local/steamwoven-ui/`.

```sh
python3 -B tools/steamwoven_ui/schematics/tab_kit.py rule [--pack-root DIR] [--dry-run] [--out DIR]   # masters/plate.<name>_tab[_pressed].png and provenance/rule/*.json (the gates run first)
python3 -B tools/steamwoven_ui/schematics/tab_kit.py self-test
```

## Steamwoven logbook note tabs as kit parts, pack first (ARC-UI-3309)

The logbook's seven note tabs (arts 265 to 271; 46 x 41 units, frames 0 idle and 1 lit or selected) are the kit parts `plate.tab_<name>` and `plate.tab_<name>_pressed` (168 x 150 master px), made by `tools/steamwoven_ui/books/note_tab_kit.py`. Both frames of an art hold the same cover strip and shadow, so a part is the paper flag alone (the background carries the rest): the old HD pack's 4x idle frame (holes the original leaves in a symbol filled) cut by an analytic outline (right edge, slanted bottom edge, in the idle frame also a left edge, at the slide itself: the flag's first 3 units lie in the page's full shade, ARC-UI-5209; the flag of tab index `i` stands out `3 (i + 1)` units) with a tent-filtered alpha and the last 8 pack px inside each cut edge mirrored from inside. The pack's own lit frame carries a ghost symbol, so the lit part is the idle flag slid to the selected place with its rim undone, the left side filled with paper (open to the page) and lifted by the measured gain (paper 1.10, ink 1.31 where it is darkest). The pack's symbols already stand on the original's place, so the faces take only a small sub-pixel nudge (`NUDGE_U`, at most 0.05); ARC-UI-5209 replaced the values of ARC-UI-3309, which moved the symbols by up to 0.14 unit. Measured by a least-squares fit of the cell means against the original's frame, checked with a known shift: at most 0.05 unit at every baked step. The viewer draws the parts since ARC-UI-5209 ([TRD](../ui/steamwoven-interface-trd.md#window-backgrounds-and-plates)). Output stays under the ignored `local/steamwoven-ui/`.

```sh
python3 -B tools/steamwoven_ui/books/note_tab_kit.py rule [--pack-root DIR] [--local-root DIR] [--dry-run] [--out DIR]   # masters/plate.tab_<name>[_pressed].png and provenance/rule/*.json (the gates run first; needs the pack and the original's frames under <local-root>/census/frames)
python3 -B tools/steamwoven_ui/books/note_tab_kit.py self-test
```



## Steamwoven brass-ringed round buttons, wide-button dome and wells (ARC-UI-3269)

`tools/steamwoven_ui/controls/ring_button_kit.py` makes the thick brass-ringed round buttons (arts 6 `bgrn_but`, 9 `m_dnbut`, 10 `m_upbut`; no window draws 9 and 10) and the dome (357) and the two arrow wells (358 to 360) of the schematic window's wide button: `plate.*` per state with an empty `glyph.*`, and `picture.combineindicator1..3`. Parts under about 40 units (owner rule 2026-11-26, [#3272](https://github.com/Simarglok/arcanum-steamwoven/issues/3272)) are generated large by Codex and reduced once; each goes out on a square canvas of flat grey (the generator did not keep a 37 x 36 aspect), is registered onto the original's circle, and a ringed button's brass takes the tone (mean and spread of CIE L\*a\*b\*) of the accepted strip metal (the kept rings of #2481 and #3260, `pinned_source.py`). A burning sign (the yellow and green arrows of 359 and 360, the arrows of 9 and 10 on hover and press) keeps only Codex's outline: inside lie the original's cells as even squares (rule E, owner 2026-11-26), a well's outline brought onto the original arrow's smaller share of the well, its cells laid at the master size on the well's floor, so no cell is resampled (these two parts are to be drawn point-sampled, #3352); the red lamp 358 takes the original's fine lattice and uses no Codex pixel; idle signs stay solid. All three wells are countersunk by rule (owner 2026-11-26): a flat floor in the original's colours without gloss, and a wall from 9.2 units out, dark at the top left and lit at the lower right; of Codex's well drawings only the arrow's outline is used. The dome (51 units) is pack-first, the old HD pack's two frames, with the fine grain of the pack's upscale smoothed off its face (`--dome smooth`, the default; owner decision 2026-11-26, [#3365](https://github.com/Simarglok/arcanum-steamwoven/issues/3365)): within 20.8 units of the centre, fading out by 22, a median of radius 0.75 units and a Gaussian of sigma 0.5 units over the face's pixels take out the dot grid, the thin scratches and a thin yellowish ring the original has not; the large soft spots stay and every pixel from 22 units out is the pack's. `--dome pack` keeps the frames as they are; `--dome olive` builds the variant from the #3202 plate. `--source pack` builds the small parts from the pack for comparison. Every part is cut by an analytic round alpha; shadows are not baked. Records: `provenance/rule/<part>.json` (`codex:` or `rule:ring_button_kit:<part>` in the manifest).

```sh
python3 -B tools/steamwoven_ui/controls/ring_button_kit.py codex-inbox --stage idle      # inbox/B-BUTTONS-3269, then: codex_batch.py run B-BUTTONS-3269
python3 -B tools/steamwoven_ui/controls/ring_button_kit.py codex-place                    # registered frames; then --stage states, the batch and codex-place again
python3 -B tools/steamwoven_ui/controls/ring_button_kit.py build [--dry-run]              # masters/ and provenance/rule/
python3 -B tools/steamwoven_ui/controls/ring_button_kit.py sheet --out FILE [--only NAME,...] [--across]
python3 -B tools/steamwoven_ui/controls/ring_button_kit.py self-test
```

## Steamwoven round brass of the schematic window (ARC-UI-5743, ARC-UI-5742)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/schematics/schem_rounds.py build --local-root local/steamwoven-ui --out DIR        # five masters, about 5 s
"$SCHEM_PY" -B tools/steamwoven_ui/schematics/schem_rounds.py check --local-root local/steamwoven-ui --masters DIR    # circles, middles, light against the original
```

`tools/steamwoven_ui/schematics/schem_rounds.py` (private venv of `schematic.py`) makes the list tab (art 6, at rest and pressed), the rim of the assemble dome (357) and the bar under it (`fixture.schem_channel`) from the original's window.
Their brass is unrolled along its own line and smoothed only that way, with analytic outlines and the common wear of `brass.py`. The faces of the domes stay those of `ring_button_kit.py`; that tool and `window_parts.py` leave these five parts out of the shared `masters/`. The tab's two masters are 138 x 138 px for 39 x 38 units: art 6 and a unit more on every side (ARC-UI-5956).

## Steamwoven square HUD buttons, batch B-BUTTONS slice 1 (ARC-UI-2482)

Production of the kit parts of the five square buttons of the top strip (Character 169, Inventory 186, Logbook 187, Map of the town 193, World map 194; lit arts 561, 559, 560, 558, 195), the first slice of batch B-BUTTONS
(the other slices are issues of their own). Local (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick, no Godot and no `dotnet`, so no launch queue:

```sh
python3 -B tools/steamwoven_ui/controls/button_kit.py refs                      # the references of the plate prompt: the original plate without its symbol (30 x), the brass-edge swatch, the HUD context's buttons
python3 -B tools/steamwoven_ui/codex/prompt_library.py inbox B-BUTTONS       # the inbox
python3 -B tools/steamwoven_ui/codex/codex_batch.py run B-BUTTONS            # the owner's Codex subscription (gpt-6.1-sol): one item, about 90 s
python3 -B tools/steamwoven_ui/controls/button_kit.py flatten                   # the plate as an opaque square (the generator's notched corners take the frame's shadow colour) + its provenance record
for n in char_but invn_but log_but tmap_but wmap_but; do python3 -B tools/steamwoven_ui/shared/fit.py fit plate.$n --source local/steamwoven-ui/work/B-BUTTONS/plate-square-hud-opaque.png --provenance local/steamwoven-ui/work/B-BUTTONS/plate-square-hud-opaque.provenance.json; done
python3 -B tools/steamwoven_ui/controls/button_kit.py build [--look crisp|sharp|cells|smooth] [--dry-run]   # crisp (default) = the pilot's symbol rule   # glyphs, lit glyphs, hover / pressed overlays, lit faces -> masters/ and provenance/rule/
python3 -B tools/steamwoven_ui/controls/button_kit.py sheet --out FILE          # the before / after composite (English labels)
```

Since ARC-UI-5835 the five buttons in the kit come from [`top_strip_parts.py`](#steamwoven-top-strip-small-parts-arc-ui-5835): the `fit.py` loop above is refused, and `button_kit.py build` only draws the older looks into an `--out` outside `masters/`, for a comparison.

`build_kit.py` writes the manifest rows (the five plates and the lit faces from the census, the glyphs, lit glyphs and overlays as new rows of batch B-BUTTONS, all `master`). A glyph or an overlay is an original frame over its base frame: the symbol's cells in their own colours with a smooth sharp outline, the glow or darkening a separate soft layer under it; laid over the plate
it gives the original's frame back (the symbol's cells exactly; the tests check it); the plate is the only generated picture. A glyph layer of high contrast (the lit symbols, the globe) keeps the symbol as the core and lets its soft edge fall off outward as a halo (alpha = distance over the core threshold, no plateau, no rim; constants `CORE_DE`, `CORE_SHARE`, `HALO_*` in `button_kit.py`). Rule E is the glyph rule of the whole #2482 batch, slices included. Tests: `python3 -B -m unittest tools.steamwoven_ui.controls.test_button_kit` (about 7 s, in the batched `tools/local_dev/run_tests.py`).

## Steamwoven small stone and dark buttons, batch B-BUTTONS slice 6 (ARC-UI-3206, ARC-UI-3323)

The kit parts of the small buttons (23 arts: slice 6 plus the five parchment and dark controls of ARC-UI-3272) in six families ([TRD](../ui/steamwoven-interface-trd.md#asset-kit), owner decisions 2026-11-25): `rect` from the old HD pack (the owner kept only the stone Add / Remove 647, 648 and the follower arrows 501, 502), `paper` (the schematics skill button 568 of ARC-UI-3272: a Codex mottled stone, on it a Codex parchment cut from magenta along its torn edge into the original's place and the Codex symbol; the pressed look by rule), `ink` (its page arrows 372, 373: Codex draws the ink alone on white; cut out, put where the original has it, states by rule), `wedge` (the follower cycle arrows 827, 828: the olive Codex plate of #3323 without its symbol, cut to the button's shape, and a straight-edged triangle with the span and area of the original's red cells), `dome` by rule (the round skill and slider buttons 624, 625, 667, 668: the accepted round face of #3202 under the brass ring of the sockets, the symbol by rule E) and `codex` (the olive plus and minus 804, 805, the scroll arrows 317, 318, the follow scrolls 506 to 509 and the skill-point plus and minus 257, 258: one generated sheet of cells per family, cut and reduced). Local (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick for the sheet, no Godot and no `dotnet`, so no launch queue:

```sh
python3 -B tools/steamwoven_ui/controls/small_kit.py plan                           # the 35 buttons, lamps and picture plates, their family, states and the manifest size check
python3 -B tools/steamwoven_ui/controls/small_kit.py build [--only NAME,...] [--dry-run] [--pack DIR] [--sheets DIR] [--sp-variant sp-a|sp-b]   # plate / _hover / _pressed / glyph -> masters/ and provenance/rule/ (a record names its pack file or sheet with the hash; a rule-built one its source frames or parts)
python3 -B tools/steamwoven_ui/controls/small_kit.py sheet --out FILE [--zoom N] [--only NAME,...]      # the composite original, every state | new, every state (English labels)
python3 -B tools/steamwoven_ui/controls/small_kit.py self-test
```

Since ARC-UI-5981 the plates of 804, 805, 827 and 828 come from `olive_plate.py` (plain raised plates without pins, lit as the original's); `small_kit.py build` still makes their empty glyph layers, and their older look only with an `--out` outside `masters/`:

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/inventory/olive_plate.py build --out DIR [--scale pack]     # twelve plates; --scale pack: 4 px a unit, for a preview through a copy of the HD pack
"$SCHEM_PY" -B tools/steamwoven_ui/inventory/olive_plate.py compare DIR                        # face, edges, sign and the sign's centre against the original's
```

Since ARC-UI-3356 the plates of 501, 502, 506 to 509, 647 and 648 come from `stone_sign.py` (rule E, the [lit-sign audit](../ui/lit-sign-audit.md)); `small_kit.py build` still makes their empty glyph layers, and their older look only with an `--out` outside `masters/`, for a comparison:

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/controls/stone_sign.py build --out DIR [--scale pack]     # fourteen plates; --scale pack: 4 px a unit, for a preview through a copy of the HD pack
"$SCHEM_PY" -B tools/steamwoven_ui/controls/stone_sign.py compare DIR                        # the light cells, dark cells and stone against the original's
```

The pack is `~/Library/Application Support/Arcanum Steamwoven Game/hd-packs/interface-redraw-4x` (`--pack` names another); it is read, never written. The Codex sheets are `local/steamwoven-ui/small-sheets/<id>.png` (`ol`, `sc`, `fs`, `sp-a`, `sp-b`; the prompt-library batch `B-BUTTONS-PARCHMENT` of ARC-UI-3272 gives `plate-schem-slab`, `plate-schem-paper`, `plate-schem-skills` (only its symbol is used) and `glyph-schem-arrows`, whose arrow-head trim is fixed to that 1605 x 980 sheet) with the runner's provenance record next to each (`--sheets` names another folder); they are made through `codex_batch.py` (items with the original frames enlarged and the neighbouring pack frames as the style sample; a layout of at most about 2:1 per sheet, because the generator returns a wrong aspect for a wide one) and the raw outputs are archived under `ARC-UI-3323`. The scroll arrows are a triangle on a flat magenta ground, cut from it (the ground and 3 px round it are transparent). `sp-a` (grey symbol) and `sp-b` (red checkered symbol) are two looks of the skill-point plus and minus; `--sp-variant` picks one (default `sp-b`, until the owner chooses). Tests: `python3 -B -m unittest tools.steamwoven_ui.controls.test_small_kit` (about 1 s; also in `tools/local_dev/run_tests.py`).

## Steamwoven gauges and readouts, batch B-GAUGES (ARC-UI-2483)

Production of the 56 gauge parts (vials, bars, the clock, experience pips, scroll thumbs, ammunition counters, the load watch, pointers; TRD SWI-KIT-6). Local (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick, no Godot and no `dotnet`, so no launch queue:

```sh
python3 -B tools/steamwoven_ui/strips/gauge_kit.py plan                         # every part of the batch and how it is made (codex collage / composite / copy / rule); fails when a part is missing
python3 -B tools/steamwoven_ui/strips/gauge_kit.py refs [--only GROUP,...]      # the eight collages (refs/<id>-original.png) and their layouts (refs/<id>-layout.json)
python3 -B tools/steamwoven_ui/codex/prompt_library.py inbox B-GAUGES          # the inbox: prompts, collages
python3 -B tools/steamwoven_ui/codex/codex_batch.py run B-GAUGES               # the owner's Codex subscription (gpt-6.1-sol): eight items, about 1 min each
python3 -B tools/steamwoven_ui/strips/gauge_kit.py cut [--only GROUP,...] [--dry-run]   # the results -> cells -> fit.py masters (+ the moon and counter composites, the joined chain)
python3 -B tools/steamwoven_ui/strips/gauge_kit.py rule [--only PART,...]       # the 26 rule parts -> masters/ and provenance/rule/
python3 -B tools/steamwoven_ui/strips/gauge_kit.py sheet --out FILE             # the before / after composite (English labels)
```

A collage puts every part of a family on a flat magenta ground (`FF00FF`), each cell the original's frame enlarged to the cell size, as the layout truth. The generator often returns another canvas than asked (another aspect, the art centred and scaled, or a "refused" run that still saved a
picture): `cut` maps the layout onto the result by the bounding box of what is not ground (against the collage's own), finds each cell by its content, keys the ground with the fit tool's keying (a magenta-leaning pixel is ground; an opaque cell has its outer lines that show the ground peeled off, and one more), brings the cell to its master aspect (an opaque cell is stretched within 10 %,
a cut-out is centred on a transparent canvas within 15 %) and fits it; a result the generator refused for its aspect is read from its run folder and the record says so (`accepted`). A moon disc and a counter's picture are layers: scaled and placed by their content box on the original's (the moons by
one scale, the left edge and the bottom of the whole disc, because the frame cuts the disc's top) and laid over the base master with `over`. A keyed cut-out that the standard halo gate refuses (a bumpy brass rim, a needle a few pixels wide, measured before the safety net) is fitted with the least of the recorded
overrides `--halo-limits 8,20` or `16,40` (each is under the cap 20,45; the safety net recolours the band as always; the override is in the part's fit record under `limits.halo_override`). The rule parts: the rows (or columns) of one band are replaced by their per-column median and the profile is resampled by the fit tool's
premultiplied Catmull-Rom; the four small detailed parts the owner wanted free of generated tone shift (`scrllslidem1`, `timepnts`, `mt_apt`, `amo_rol`, axis `smooth`) are the original's frame resampled and nothing else (their cells stay in the collages' layouts but are not used); the ten lit sections of the experience strip (axis `lit`, ARC-UI-5805) are clear layers over the strip's unlit tubes (`strip_details.py`, in the canvas of `hardware.hud_dial`; `hardware.hud_rail` is empty since ARC-UI-5889): its burning tube and red light by the original's own fall-off, nothing at the edges; `gauge.item_dam` is the last of its nine linear-ramp frames.
The halo override has a ceiling: `fit.py --halo-limits` takes finite values up to 20,45 and refuses more (the ceiling and the used pair are in `limits.halo_override` of every fit record that used it, 6 parts of this batch); the gate's final edge check is a safety net that recolours the band and always passes, so the ceiling is the real limit (#3073 tracks the gate itself). `kit_check.py` looks at the masters on disk and fails a master that has a visible pixel of the generation ground's colour (magenta): transparency is the alpha channel alone (`--no-masters` skips it); it also fails a socketed part that is off centre or has a fringe ([TRD SWI-VER-8 and 9](../ui/steamwoven-interface-trd.md#verification)). The two chain strips are the same picture. Tests: `python3 -B -m unittest tools.steamwoven_ui.strips.test_gauge_kit` (about 1 s; also in `tools/local_dev/run_tests.py`).


## Steamwoven round HUD buttons and the ball, batch B-BUTTONS slice 2 (ARC-UI-3202)

The kit parts of the four round buttons of the bottom strip (Combat 470, Schematics 471, Skills 472, Spells 473; since ARC-UI-5889 made by `strip_details.py` alone, so `fit.py` refuses them and `round_kit.py gloss` and `build` pass them by) and the Fate Points / Sleep ball (art 137), the second slice of B-BUTTONS (same rules as [slice 1](#steamwoven-square-hud-buttons-batch-b-buttons-slice-1-arc-ui-2482)).
Local (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick, no Godot and no `dotnet`, so no launch queue:

```sh
python3 -B tools/steamwoven_ui/controls/round_kit.py refs                       # references of the two plate prompts: the original face without its symbol (26 x), the ball (44 x), the brass-edge swatch, a round-button cut-out
python3 -B tools/steamwoven_ui/codex/prompt_library.py inbox B-BUTTONS       # the inbox (three items; the square one is skipped by the runner while its outbox file exists)
python3 -B tools/steamwoven_ui/codex/codex_batch.py run B-BUTTONS            # two items: plate-round-hud, plate-ball-hud (gpt-6.1-sol)
python3 -B tools/steamwoven_ui/shared/fit.py fit plate.lilgrnbut --masters local/steamwoven-ui/work/B-BUTTONS/fitted --source local/steamwoven-ui/outbox/B-BUTTONS/plate-ball-hud.png --provenance local/steamwoven-ui/outbox/B-BUTTONS/plate-ball-hud.provenance.json
python3 -B tools/steamwoven_ui/controls/round_kit.py gloss [--dry-run]                                        # the round plates centred (#4220), the original's gloss arc over the fitted plates -> masters/, noted in each fit record
python3 -B tools/steamwoven_ui/controls/round_kit.py build [--dry-run] [--only NAME,...]   # glyphs, overlays, the empty ball glyphs -> masters/ and provenance/rule/; the strip's round buttons (strip_details.py) and the sheet tabs' signs (sheet_tab_signs.py) are passed by there
python3 -B tools/steamwoven_ui/controls/round_kit.py sheet --out FILE [--zoom N] [--plate-dir DIR]          # the before / after composite (English labels)
```

The fit tool's halo gate ([#3073](https://github.com/Simarglok/arcanum-steamwoven/issues/3073), open) fails the plates' real rim shading, so the fit above is run through a wrapper that relaxes the limits (the repository's constants stay); the safety net leaves p95 under 3.
The glyph's outline is the pilot's glyph mask of the lit frames; the gloss arc of the dome is read from the template as a smooth curve of the original's shape and peak brightness. The plate template of a glyph is the flat dome colour inside radius 16 cells and the voted ring outside it; a pressed overlay is a soft black shade layer (alpha = the brightness the original loses outside the symbol's footprint) plus the lit symbol, clipped to the plate's alpha; art 137 has no symbol, so `glyph.fate_but` and `glyph.sleep_but` are empty layers.
Tests: `python3 -B -m unittest tools.steamwoven_ui.controls.test_round_kit` (about 7 s, in the batched `tools/local_dev/run_tests.py`).

## Steamwoven dark-dome buttons, batch B-BUTTONS slice 3 (ARC-UI-3203)

All these buttons have since moved to [`menu_backdrop.py`](#steamwoven-two-strip-menu-backgrounds-arc-ui-2934) (`buttons`; ARC-UI-2934, ARC-UI-5932): `gloss` and `build` of `disc_kit.py` write nothing for them; the module keeps the families and the vote of the empty plate.

Part one of the third slice of B-BUTTONS (the rest of #3203 is split into issues by plate family): the character sheet's three skill-group buttons (arts 34, 35, 36), which stand on the round plate of [slice 2](#steamwoven-round-hud-buttons-and-the-ball-batch-b-buttons-slice-2-arc-ui-3202), and the crescent family, dark domes with a brass crescent at the lower right in frames that are not square (Cancel / Done 32 and 33 with their twins 202 and 203, Clear 201: 38 x 37 units, 138 x 132 px; Big Green Left / Right 283 and 284: 34 x 33 units, 120 x 120 px).
Local (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick, no Godot and no `dotnet`, so no launch queue:

```sh
for n in char_common_skills char_tech_skills char_spells_skills; do python3 -B tools/steamwoven_ui/shared/fit.py fit plate.$n --masters local/steamwoven-ui/work/B-BUTTONS/fitted --source local/steamwoven-ui/outbox/B-BUTTONS/plate-round-hud.png --provenance local/steamwoven-ui/outbox/B-BUTTONS/plate-round-hud.provenance.json; done   # the slice-2 item again, through the relaxed-limit wrapper
python3 -B tools/steamwoven_ui/controls/disc_kit.py refs                                # references of the two dome prompts: the original's dome alone (its brass cleared), shown stretched to a square
python3 -B tools/steamwoven_ui/codex/prompt_library.py inbox B-BUTTONS               # the inbox (five items; the three of earlier slices are skipped by the runner while their outbox files exist)
python3 -B tools/steamwoven_ui/codex/codex_batch.py run B-BUTTONS                    # plate-dome-hud, plate-dome-small-hud (gpt-6.1-sol)
python3 -B tools/steamwoven_ui/controls/disc_kit.py place                               # the generated dome -> the master's canvas where the original's disc stands, with the derived provenance record
fit.py fit plate.cncl_big|done_big|cler_big  --source work/B-BUTTONS/plate-dome-hud-placed.png --provenance ...-placed.provenance.json     # as slice 2, through the relaxed-limit wrapper
fit.py fit plate.big_grn_l|big_grn_r         --source work/B-BUTTONS/plate-dome-small-hud-placed.png --provenance ...-placed.provenance.json
python3 -B tools/steamwoven_ui/controls/round_kit.py gloss && python3 -B tools/steamwoven_ui/controls/round_kit.py build --only char_common_skills,char_tech_skills,char_spells_skills
python3 -B tools/steamwoven_ui/controls/disc_kit.py sheet --out FILE [--zoom N] [--family KEY] [--only NAME,...]                 # the before / after composite (English labels)
```

The frame functions (`button_kit.render_crisp`, `resample_plane`, `outside_cells`, `round_kit.gloss_layer`) take a frame of any width and height (a `(width, height)` pair for the master); the square results are byte for byte the slice-1 and slice-2 masters. The plate template of a family is voted per cell from the idle and hover frames of all its buttons (two buttons must agree, a colour that is no dome colour is not voted in the middle of the dome, a cell fewer than two buttons show plain is filled from its neighbours, a trace of a symbol's edge in the middle of the dome takes the local median; all symbols of these families lie in that middle, `SPECK_SHARE` of the radius); the dome's middle and radius of a family are constants fitted once to the outline of its frames (`FAMILIES`). The brass crescent is made by rule, not generated: its inner and outer radius per 5 degrees of angle are read from the original's brass cells (smooth, tapering to points), its surface is cut from the strip's brass ring master at its lit side (owner 2026-11-25: thin as the original, warm ring brass), and a dark gap of one cell lies between it and the dome; no overlay takes the original's brass cells. A twin art is refused unless its frames are byte for byte the same. The halo gate of the fit tool ([#3073](https://github.com/Simarglok/arcanum-steamwoven/issues/3073)) is relaxed as in slice 2 (mean 15 / p95 30; after the safety net p95 under 3); the limits are in each plate's fit record.
Tests: `python3 -B -m unittest tools.steamwoven_ui.controls.test_disc_kit` (about 4 s, in the batched `tools/local_dev/run_tests.py`).

## Steamwoven sheet tabs and their ring (ARC-UI-4488)

The character sheet's three tabs (arts 34, 35, 36) are ringless domes and one separate ring part, `hardware.sheet_tab_ring` (owner decision 2026-12-11, option C of #2929; [TRD, Sheet tab rings](../ui/steamwoven-interface-trd.md#verification)). Local (`local/steamwoven-ui/`, never in git), standard library plus ImageMagick; `tab_render_check.py` needs the private venv of `schematic.py` (numpy, scipy, Pillow).

```sh
python3 -B tools/steamwoven_ui/sheet/sheet_tab_kit.py target --out TARGET.json [--polar-out POLAR.json]  # the original's socket ring of the three tabs in art 22: mean luma by radius (Lanczos, 3.6 px a unit); the polar table by radius and angle (nearest pixel, as the game draws it)
python3 -B tools/steamwoven_ui/sheet/sheet_tab_kit.py ring --pre RING.png --target TARGET.json --polar POLAR.json --out OUT.png   # the strips' ring before its retone (work/ARC-UI-4226/before-promotion), retoned to it, brass edge and opening made concentric, then its light brought to the polar table (the bright arc at the upper left, the even dark gap)
python3 -B tools/steamwoven_ui/sheet/sheet_tab_kit.py plates --masters DIR --out DIR --report  # the three plates and their overlays: concentric dome, the original's rim, one smooth circle
python3 -B tools/steamwoven_ui/sheet/sheet_tab_kit.py measure --masters DIR                    # dome and alpha circle of each plate, inner brass edge of the ring, and whether SheetTabRingOpeningX/Y of the composer is that fit (a new ring master needs the pair again)
python3 -B tools/steamwoven_ui/kit/build_kit.py && python3 -B tools/steamwoven_ui/kit/kit_check.py --masters DIR
SCHEM_PY="$(python3 -B -c 'import sys; from tools.steamwoven_ui.schematics import schematic; print(schematic.venv_python())')"  # the install banner goes to stderr
"$SCHEM_PY" -B tools/steamwoven_ui/checks/tab_render_check.py CAPTURE.png --masters DIR --size 2560x1440 --state hover   # where the dome and the ring really stand in a kit smoke picture
"$SCHEM_PY" -B tools/steamwoven_ui/checks/tab_render_check.py CAPTURE.png --masters DIR --kit BAKED --size 2560x1440 [--original <local>/census/frames/22-char_maint/f0.png]   # the same to 0.02 unit an axis (ARC-UI-4559)
"$SCHEM_PY" -B tools/steamwoven_ui/checks/tab_fit.py --captures DIR --prefix c-hud-steamwoven-kit-2560x1440 --masters DIR --size 2560x1440 [--json OUT]   # every tab and state: ring and dome against the socket, glyph against dome, pressed and hover shift against the original's
```

The signs on the three tabs, at rest, hovered and pressed, are made by `sheet_tab_signs.py` (ARC-UI-5961, [#5961](https://github.com/Simarglok/arcanum-steamwoven/issues/5961)) after the domes, with the same venv; it reads the domes and the old pressed shade from `--masters` and changes no dome. `build` takes only the set from before ARC-UI-5961 (`backup-pre-ARC-UI-5961`, checked by hash), because the shade beside the sign is read from the old pressed overlay, and refuses to write into the shared `masters/` or `baked/`.

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/sheet/sheet_tab_signs.py build --masters DIR --out DIR    # the glyph, hover and pressed layer of each tab
"$SCHEM_PY" -B tools/steamwoven_ui/sheet/sheet_tab_signs.py measure DIR                      # the share of the original's light and dark contrast each lit sign keeps, beside the bottom strip's
"$SCHEM_PY" -B -m unittest tools.steamwoven_ui.sheet.test_sheet_tab_signs
```

Which of the two to use (ARC-UI-4559, [#4559](https://github.com/Simarglok/arcanum-steamwoven/issues/4559)): without `--kit` the master is searched over the picture and the result is good to about 0.1 px (0.04 to 0.14 unit), so it cannot certify the 0.05 unit limit. With `--kit` (the folder the smoke's `ARC_STEAMWOVEN_KIT` named) the plate with its symbol and the ring are each fitted by least squares with the engine's own bilinear model on the textures of the size's step, and the ring's opening is read on its master between the pixels. Stated bound **0.02 unit an axis** at 2560x1440, 1920x1080 and 1024x768: on 40 random synthetic frames a size with known shifts, a light from one side and noise the worst error was 0.010. The figure against the original's own painted ring (`--original`) is read at one pixel a unit and is good to 0.03 (worst 0.020). The printed figures are the opening minus the dome, the opening and the dome minus the socket of record, the placement (what the drawing adds on its own) and, with `--original`, the opening minus the ring the original paints in art 22. The bound is that of the measuring under one rule for the brass edge; another rule moves the circle of a real ring by up to 0.2 unit, so numbers of two rules are not compared. The two `error` figures are the mean difference from the model (0 to 255; 0.2 to 0.5 on a real frame): above 1.5, or when a fit does not settle, the tool gives no figure and exits 2, because the picture shows another state, kit or size. The opening is read on the master; on the baked textures of the installed ring it stands within 0.011 unit of that (a part of it is the reading at the lower resolution), which the bound does not count. `ARC_BOUND_TRIALS=40` (and `ARC_BOUND_SIZE=2560`, `1920` or `1024` for one size) before the unit test repeats the sweep, about 15 s a size.

A candidate set is baked from a copy of the accepted `masters/` plus the candidates (`kit_install.py --masters ... --out local/steamwoven-ui/work/ARC-UI-4488/baked`) and shown with `ARC_STEAMWOVEN_KIT` and `ARC_STEAMWOVEN_KIT_LOOK` (the baked set and its step); nothing goes into the shared `masters/` and `baked/` before the owner's OK. The kit smoke (`bar` stage) captures the three tabs idle, hovered, pressed and the page's own tab (`...-faces-tabs-idle-kit.png`, `...-faces-tab34-hover-kit.png`, `...-faces-tab34-pressed-kit.png`, `...-faces-tabs-selected-tech-kit.png`). Tests: `python3 -B -m unittest tools.steamwoven_ui.sheet.test_sheet_tab_kit tools.steamwoven_ui.checks.test_centring_check` (a few seconds, also in the batched `tools/local_dev/run_tests.py`) and `"$SCHEM_PY" -B -m unittest tools.steamwoven_ui.checks.test_tab_render_check`.

## Steamwoven parchment boxes, batch B-BUTTONS slice 5 (ARC-UI-3205)

Part one of the fifth slice of B-BUTTONS (the rest of #3205 is split into #3309, #3310 and #3311 by plate family), by the owner's pack-first rule ([TRD SWI-KIT-5](../ui/steamwoven-interface-trd.md)): the three oval boxes of the inventory, loot and barter windows (Drop 224, Use 342, Gamble 345 and their lit 225, 343, 344 and refused 348, 347, 346 frames; 80 x 43 units, 288 x 156 px) are the old generated HD pack's frames (`local/hd-packs/interface-redraw-4x`, 320 x 172) resampled to the master with an analytic alpha: the ring's ellipse united with the four corner lamps (outside the corner ellipse and, since ARC-UI-5368, inside `LAMP_BOX`, one unit in from the frame's edge), everything else (the old wood between the ring and the corners and in the frame's outermost unit) clear. No Codex. Local (`local/`, never in git), standard-library Python plus ImageMagick, no Godot and no `dotnet`, so no launch queue:

```sh
python3 -B tools/steamwoven_ui/inventory/parchment_kit.py build [--dry-run] [--only drop_off,...]   # the nine parts -> masters/ and provenance/rule/ (a missing or odd-sized pack frame is an error)
python3 -B tools/steamwoven_ui/inventory/parchment_kit.py sheet --out FILE [--zoom N]                # original | the new part on a wood stand-in (English labels)
python3 -B tools/steamwoven_ui/kit/build_kit.py && python3 -B tools/steamwoven_ui/kit/kit_check.py
python3 -B tools/steamwoven_ui/materials/surface_compose.py build --original refs/ctx-inventory-master-2880x2160.png --a compare/surface-study/method-a.png --out OUT.png --work DIR --spec tools/steamwoven_ui/zone_specs/ctx-inventory.json --kit-base masters   # the inventory surface with the two ovals laid (`kit_parts`)
```

The inventory surface lays `plate.use_box_off` (the hand oval) and `plate.drop_off` (the arrow oval) with `kit_parts` at master pixels (x 2530, y 1191 and 1385); the interim analytic corner triangles of ARC-UI-3290 (`plate_boxes`) are gone from `surface_compose.py` (a spec with `plate_boxes` is refused). The oval's soft shadow stays the surface's (`disc_boxes`, #3249). Tests: `python3 -B -m unittest tools.steamwoven_ui.inventory.test_parchment_kit` (about 1 s, in the batched `tools/local_dev/run_tests.py`).
ARC-UI-5368 wires the boxes into the viewer: the nine arts are `SteamwovenKitTable.FlatFaces`, each state its own art and part, drawn by the inventory, loot and barter windows' frame through `AreaKitFaceLayer`; before it the windows showed the pack's opaque frames, whose old wood and lamp rims drew a rectangle on the kit's wood.
ARC-UI-5216 wires the page arrows of #3310: the logbook's 272 and 273 are `SteamwovenKitTable.WindowFaces` (window `Logbook`, drawn over the kit's logbook background through `AreaKitFaceLayer`, like the schematic window's arrows), the reading window's book arrows 495 and 496 are `SteamwovenKitTable.FlatFaces` (no kit reading background yet, #2931: they stand over the pack's frame, like the Fate toggles). In both views the text moved into `AreaTextOverlay`, a layer after the faces, because the original draws the arrows first and a letter that reaches into an arrow's rectangle stays over it. The bookmark buttons 751 and 752 are not wired: they belong to the multiplayer server list window (rows of its button table at 0x5CCBB8 and 0x5CCBE8, callback 0x588F10, window set up at 0x585D50), which is network play and not built; the census rows name window M14, network play, out of work until multiplayer, #3868.

## Steamwoven college tabs and skill-school buttons, batch B-BUTTONS slice 4 (ARC-UI-3204)

The kit parts of the 16 college tabs of the spell window (arts 11, 38 to 122 step 6, 24 x 24 units) and the 12 skill-school buttons of the character sheet (arts 302 to 313). Since ARC-UI-4224 (owner decision 2026-12-26, [#4224](https://github.com/Simarglok/arcanum-steamwoven/issues/4224)) the 84 plates are drawn from the original's own frames ([TRD](../ui/steamwoven-interface-trd.md), the 4224 paragraph); private venv of `schematic.py` (numpy, scipy, Pillow), about 20 seconds, four processes:

```sh
python -B tools/steamwoven_ui/sheet/school_draw.py build --out DIR [--only NAME,...]                         # plate.<name>, _hover, _pressed; refuses the shared kit's folder
python -B tools/steamwoven_ui/sheet/school_draw.py check [--masters DIR] [--only NAME,...]                   # the masters (default: the kit's) are what the tool draws
python3 -B tools/steamwoven_ui/sheet/school_align.py measure --masters DIR --limit 0.05                      # centre, radius and roundness of each ring (per state) and dome in original units; a ring above the limit fails. Without --masters: the old pack's frames
```

The symbols are shapes in original units in `school_symbols.py` (one unit is one pixel of the original). The dome's edge is drawn on the ring's own circle; where the glass is black there or a symbol comes near (Conveyance, Therapeutics, White Necromancy) `measure` reads it up to 0.11 units off, so the limit judges the rings alone. `build` also writes `records/plate.<name>.json` (rule, version, hash of the original's frame and of the master); an installation copies them to `provenance/rule/`.

The older tool, `school_kit.py`, holds the buttons' table, circles, cut and shadow, makes the empty glyph layers, and still cuts the old HD pack's frames for comparison (the kit's plates from 2026-11-25 to 2026-12-26):
Local (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick for `sheet`, no Godot and no `dotnet`, so no launch queue. The pack is `local/hd-packs/interface-redraw-4x` (read only, found through its `index.tsv`).

```sh
python3 -B tools/steamwoven_ui/sheet/school_kit.py check [--only NAME,...]                                   # every button has its three pack frames; the circles lie inside the arts
python3 -B tools/steamwoven_ui/sheet/school_kit.py build --out DIR [--only NAME,...] [--dry-run]             # the pack's 112 parts, for comparison; refuses the shared kit's folder
python3 -B tools/steamwoven_ui/sheet/school_kit.py codex-inbox --stage idle|states [--only NAME,...]        # Codex batch B-BUTTONS-FIX (Nature, Water, Forc): prompts, refs (pack frame, original x32, idle sample) -> inbox/
python3 -B tools/steamwoven_ui/codex/codex_batch.py run B-BUTTONS-FIX                                        # idle first; then `codex-inbox --stage states` and run again (hover, pressed)
python3 -B tools/steamwoven_ui/sheet/school_kit.py codex-place [--only NAME,...]                             # the generated images registered onto the pack frames' geometry -> work/B-BUTTONS-FIX/placed (`build` uses them)
python3 -B tools/steamwoven_ui/sheet/school_kit.py sheet --out FILE [--only NAME,...] [--zoom N] [--columns N]   # original | idle | hover | pressed over a wood ground with the run-time shadow (English labels)
```

`plate.<name>` is the pack's idle frame, `plate.<name>_hover` and `_pressed` the hover and pressed frames in full, `glyph.<name>` an empty layer (for the three Codex-redrawn buttons the frames are the generated images registered onto the pack frames' geometry, all three states or none). The circle of every art (the ring's gold circle and the cut's half unit) and the shadow's numbers are read from the viewer's `src/Arcanum.Presentation/AreaKitRoundParts.cs`, one source for the part's edge and the run-time shadow; the alpha is analytic (one pixel wide), the colour outside the circle is carried inward before the stretch to the master's size, so no old background reaches the edge. Each part's provenance record (`provenance/rule/<id>.json`) names the pack frame's sha256 and the index's sha12; the three symbols the pack reads wrongly (art 74, 86, 56: `CODEX_SYMBOLS`) are redrawn by Codex on the pack frame (source `codex` in the record, with the generation record and the placed frame's hash).
Tests: `python3 -B -m unittest tools.steamwoven_ui.sheet.test_school_kit tools.steamwoven_ui.sheet.test_school_align` and, with the venv's Python, `tools.steamwoven_ui.sheet.test_school_draw` (all in the batched `tools/local_dev/run_tests.py`).

Viewer (ARC-UI-3320): the kit smoke (`./arcanum smoke pr --stages bar --env ARC_AREA_BAR_STEAMWOVEN=1 --env ARC_HD_PACK=<pack> --env ARC_STEAMWOVEN_VARIANTS=kit --env ARC_STEAMWOVEN_SIZES=2560x1440`) writes the 28 plates, their two overlays and the empty glyphs flat into its synthetic kit, reads back the idle and pressed face on the three pages' round buttons and the circle cut, and repeats the pages with a set that has no round plate (the art's own frames through the layer). A look capture adds `--env ARC_AREA_BAR_CAPTURE=<prefix> --env ARC_STEAMWOVEN_KIT_LOOK=<folder with plate.<name>[_hover|_pressed].png masters>` (the colour reads are skipped); the pages' captures are `<prefix>-hud-steamwoven-kit-2560x1440-sheet-<page>.png` (kit parts), `...-roundless.png` (kit sheet, the art's own buttons) and `...-own.png` (no kit sheet). ARC-UI-3368: the same smoke hovers and presses a + and a − sheet button and reads back that its hover or pressed overlay is laid over its face and the other overlay is not; the root test pins all 16 layers of the four sheet buttons in `kit.json`.

Viewer (ARC-UI-3341): the same smoke writes the idle, pressed and hover faces of the schematics tab and the schematic window's two page arrows flat into the synthetic kit, rests, hovers and presses each control (the window is given a middle page of three so both arrows show), reads the face and its colour back, and repeats with a set without those parts (the arts' own frames). The window's GUI routes a motion, a press and a release to each control with no frame between them; the hover and the held press that outlive frames are the view's own input, with the engine's pointer parked off the view and a focus-out and hover drop probed during each (ARC-DEV-3749, see `BarSmokePointer`). With the capture arguments it writes `<prefix>-hud-steamwoven-kit-2560x1440-faces-<tab|previous|next>-<idle|hover|pressed>-<kit|own>.png`. Real fixtures come from the look folder or from `ARC_STEAMWOVEN_KIT_FIXTURES=<baked root>` (which wins for a part both hold).

## Steamwoven map markers and empty-slot covers, batch B-BUTTONS slice 7 (ARC-UI-3207)

The kit parts of the eight map markers (arts 141 to 144, 204 to 206, 814) and the nine covers of the empty worn slots (241 to 249): one `glyph.<name>` per art and `glyph.<name>_lit` for the second frame of arts 204, 205, 206 and 814; which part comes from the pack, from Codex or from a rule is in the [TRD](../ui/steamwoven-interface-trd.md#asset-kit). Local (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick for the sheet, no Godot and no `dotnet`, so no launch queue:

```sh
python3 -B tools/steamwoven_ui/maps/marker_kit.py plan                                     # the 21 parts, their master sizes, sources and the manifest check
python3 -B tools/steamwoven_ui/maps/marker_kit.py codex-inbox                              # the inboxes of batches B-BUTTONS-3207-markers and -covers (prompts, references)
python3 -B tools/steamwoven_ui/codex/codex_batch.py run B-BUTTONS-3207-markers              # then B-BUTTONS-3207-covers (--dry-run first); the item skull-neutral joins the markers batch once the sheet exists: codex-inbox again, run --only skull-neutral
python3 -B tools/steamwoven_ui/maps/marker_kit.py build [--only NAME,...] [--dry-run] [--pack DIR]   # -> masters/ and provenance/rule/ (pack frame or generated picture with its record, original frame hash)
python3 -B tools/steamwoven_ui/maps/marker_kit.py sheet --out FILE [--parts DIR] [--zoom N] [--only NAME,...]   # the composite original | new; covers over the original's grid lines
python3 -B tools/steamwoven_ui/maps/marker_kit.py self-test
```

The originals are `local/steamwoven-ui/census/frames/` (`--frames` names another folder), the pack is the installed `interface-redraw-4x` (`--pack`), both read and never written; the generated pictures are `local/steamwoven-ui/outbox/<batch>/`. `build` prints, per generated part, how well it sits on the original (the outline overlap of a cover, the stretch of a marker). Tests: `python3 -B -m unittest tools.steamwoven_ui.maps.test_marker_kit` (under half a minute; also in `tools/local_dev/run_tests.py`).

## Steamwoven small brass-ringed buttons, batch B-BUTTONS slice 3c (ARC-UI-3270)

The kit parts of the 16 small round buttons (in a thin brass ring, but for 757, 758 and 145 to 148: socket domes without a ring of their own, the ring is the socket's, ARC-UI-3347): arts 23, 24 (19 x 19 units), 770, 771 (21 x 21), 145 to 148, 299, 757, 758 (23 x 23), 338 to 340 (28 x 27), 823 and 824 (28 x 29); how each family is made: [TRD](../ui/steamwoven-interface-trd.md), the 3270 paragraph.
Local (`local/steamwoven-ui/`, never in git), standard-library Python plus ImageMagick for `sheet`, no Godot and no `dotnet`, so no launch queue. Inputs, all read only: the generated sheet `outbox/B-BUTTONS-RING/pm.png`, the marker drawings `outbox/B-BUTTONS-3207-markers/marker-sheet.png` and `skull-neutral.png` (#3207), the original frames `census/frames` and the pack `local/hd-packs/interface-redraw-4x`.

```sh
python3 -B tools/steamwoven_ui/controls/ring_kit.py codex-inbox                                       # the inbox of batch B-BUTTONS-RING (one sheet: prompt, original and pack references)
python3 -B tools/steamwoven_ui/codex/codex_batch.py run B-BUTTONS-RING                             # the owner's Codex subscription, one item
python3 -B tools/steamwoven_ui/controls/ring_kit.py check [--only NAME,...]                           # a face for every state from its inputs, circles inside the arts
python3 -B tools/steamwoven_ui/controls/ring_kit.py build [--only NAME,...] [--out DIR] [--dry-run]   # 48 parts (the three arrow faces come from pane_faces.py, six marker faces from marker_faces.py) -> masters/ and provenance/rule/
python3 -B tools/steamwoven_ui/controls/ring_kit.py sheet --out FILE [--real FILE] [--only NAME,...]  # original | new, with the shadow except under a part in a socket (the domes, the sheet's plus and minus); --real: every button at its size on a 2560 x 1440 screen (English labels)
```

`plate.<name>` is the idle face, `plate.<name>_pressed` and `_hover` the other states in full (two-frame arts have no hover look), `glyph.<name>` an empty layer. The generated disc is registered onto each art's circle (`RINGS`) by its own centre and radius; the plus and minus are drawn over it by rule (`SIGN_LENGTH`, `SIGN_THICKNESS`). Every ring but the thin one of the plus and minus (`THIN_BRASS`, the original's own) is brought to the accepted brass (`BRASS`). A socket dome (757, 758, 145 to 148) is the same disc drawn so large that its ring falls outside the cut (`DOME_SHARE`, `SOCKET_DOME_CUT` 11.1 units), its symbol kept in the original's place on the dome (`ORIGINAL_DOME`). The viewer draws all the arts from these plates: the character sheet's + and − (23, 24, 770, 771, without the round-part shadow, [#3321](https://github.com/Simarglok/arcanum-steamwoven/issues/3321)) and the other twelve (ARC-UI-3347, [TRD](../ui/steamwoven-interface-trd.md)); the viewer's shadow and the sheets' grow with the part from one source, [#3348](https://github.com/Simarglok/arcanum-steamwoven/issues/3348).
Tests: `python3 -B -m unittest tools.steamwoven_ui.controls.test_ring_kit` (in the batched `tools/local_dev/run_tests.py`).

## Controller test evidence summariser (ARC-GPAD-1376)

[`tools/input/evidence_summary.py`](../../tools/input/evidence_summary.py): standard-library Python that reads the opt-in evidence files the
viewer writes (format and recording: [controller schemes, evidence log](../input/controller-schemes.md#evidence-log-arc-gpad-1376-merged)).
It runs no Godot and no `dotnet`, so it does not use the launch queue; it reads only the files named on the command line.

```sh
python3 -B tools/input/evidence_summary.py --self-test    # task check: a synthetic session, no game file
python3 -B tools/input/evidence_summary.py evidence-*.jsonl [--json]
```

## Function census

ARC-RES-106, [`tools/research/exe_census.py`](../../tools/research/exe_census.py): lists the function starts of the pinned
`Arcanum.exe` into [`docs/verification/census.csv`](../verification/README.md#function-census) with `llvm-objdump` (Xcode's
copy, or `LLVM_OBJDUMP`); no Ghidra, no extra install, about two seconds, the disassembly is not stored.

```sh
python3 -B tools/research/exe_census.py --self-test
python3 -B tools/research/exe_census.py --exe "$DAT_ROOT/Arcanum.exe"
```

## Ghidra text export (ARC-DEV-377)

Checks against the original executable start with a plain text search instead of reading the file again: a headless Ghidra
export of the decompiled C of every function (6,711 of the pinned 1.0.7.4 `Arcanum.exe`, about 26 MB, under two minutes to
generate) lives in `research-private/ghidra-export/c/` on the owner's Mac. It is derived from the original executable, so it is never
committed, quoted or copied into git or a PR; a check still records only behaviour in prose (see the
[original executable check](../research/original-executable-check.md)). The decompiler's variables and types are a guess: confirm
anything that matters in the disassembly (`listing/text.asm`, [below](#exe-exports-beyond-the-decompiled-c-arc-dev-379)) or with the
[function oracle](#function-oracle). The first pass (ARC-DEV-377, 4,365 functions) was extended by ARC-DEV-379: the census starts
missing from the project, a wrongly non-returning function and the code Ghidra never disassembled were added, so `c/` covers every
[census](#function-census) start.

- `index.tsv`: address, name, size in bytes, status, file, signature, one row per function; names are Ghidra's (`FUN_<address>`, or
  library names such as `_malloc`), the project's own names are not applied. `extra/function-origins.tsv` says where each
  function came from (below).
- `funcs/<address>.c`: one file per function (eight lowercase hex digits); line 1 is the address, name and size, line 2 the callee
  names, then the C.
- Search with `rg`: callers of a function `rg -l "FUN_0040da50" research-private/ghidra-export/c/funcs`; a constant or string
  `rg -n "0x3ec" research-private/ghidra-export/c/funcs`; the function at an address `cat .../funcs/004a6900.c` or
  `awk -F'\t' '$1=="004a6900"' .../index.tsv`.
- Limits: 6 rows have status `fail` (2-3 byte fragments); functions that came from the gap scan (origin `gap-scan`) are orphan
  code that nothing in the image calls or points at, some of them pieces of a larger function, so read them as fragments; 13 bodies
  could not be extended without merging functions (the C runtime near the end of the code and a few game functions, listed in
  `extra/bodies.tsv` with `overlap`); the pre-ARC-DEV-379 export is kept as `c-first-pass/` until the owner deletes it.

## Exe exports beyond the decompiled C (ARC-DEV-379)

What a reader of the executable needs besides the C, all in `research-private/ghidra-export/` (never in git; `README.txt` there is the
index and is the first thing to read). The sources are Ghidra 12.2 (Apache-2.0) and `python3` scans of the file; nothing else was
installed (no radare2/rizin; `llvm-objdump` from Xcode only for the leftover gap ranges).

| Folder | What it holds | Use it for |
| --- | --- | --- |
| `listing/` | Ghidra listing of every block: `text.asm` (code, jump tables inline, `; FUNCTION` markers), `data.txt`, `rdata.txt`, `idata.txt`, `rsrc.txt`, `Headers.txt`, `reloc.txt`, `IIDKing.asm`; typed data and strings shown, untyped bytes as `db[N]` hex rows | the exact instructions behind a decompiled line (operand width, signedness); data tables and constants by address |
| `data/` | `sections.tsv`, `functions-all.tsv` (with its 139 thunks, which have no file in `c/`), `imports.tsv`, `strings.tsv` (strings Ghidra defined), `symbols.tsv`, `globals.tsv` (every referenced address outside the code with its readers, writers and pointer holders) | who reads or writes a global, who references a string, imported functions |
| `raw/` | `pe-info.txt`, `resources.tsv` and `resources/` (8 PE resources: icons, version info), `strings-raw.tsv` (every ASCII run of 4+ characters, with referencing dwords), `pointers.tsv` (every dword equal to a function entry), `ptr-tables.tsv` (runs of code pointers: jump and handler tables) | strings Ghidra did not define, handler/vtable-like tables, the header |
| `extra/` | `function-origins.tsv`, the logs of each creation step, `gaps.tsv` and `gaps.asm` (the 126 ranges, 711 bytes, of code that no function covers; `llvm-objdump` text of each), `noreturn.tsv` | what was added and what is still open |

The executable has no relocation table (the `.reloc` section is empty), so xrefs are Ghidra's plus the raw dword scans above; a code
address built in a register is invisible to both. `.rdata` is 16 KB, the tables live in `.data` and, for jump tables, inside `.text`.

How `c/` reaches every census start (ARC-DEV-379; the Ghidra project copy is `research-private/ghidra-proj-full`, the first-pass project
`ghidra-proj` is untouched; the scripts are in `ghidra-export/scripts/`, run with `run-full.sh [-ro] SCRIPT.java ARGS` through the headless
queue):

1. `CreateCensusFunctions.java census.csv out.tsv`: disassemble and create a function at each census start that is no function yet
   (1,474 created, 0 failed, 3 inside other functions; 1,452 are still separate functions after step 2, the rest were absorbed into larger bodies).
2. Ghidra had marked one function (`FUN_00406d40`, about 950 call sites) non-returning, which cut every caller after the call and left about
   240 KB of code undisassembled. `FixNoReturn.java 00406d40` clears the flag, `FixCallOverrides.java 00406d40` removes the "call,
   return" override of each call site, `RecomputeBodies.java` re-flows every function body (180 grew). Do not run `analyzeChanges` or
   the analysers afterwards: they infer the flag again.
3. `exe_tables.py`/`gap_ranges.py` find the remaining undisassembled code (a `db[N]` row of `text.asm` that is not padding): the gap
   starts some dword points at get a function (`CreateAtList.java`, 50), every other gap start gets one from `CreateGapFunctions.java`
   (929 created, 834 of them still separate functions at the end, 120 starts rejected as not code). What is left is in `extra/gaps.*`.

Regenerate every export from the project (about two minutes; `OUTDIR` must not exist; the `c/` files differ from a previous run only in the
order of the callee names on line 2):

```sh
./arcanum run --kind headless --expect 'ghidra full start' -- research-private/ghidra-export/export-all.sh OUTDIR
```

A Ghidra upgrade or a new analysis needs steps 1-3 again on a copy of the project, in that order.

## Exe exports: derived extras (ARC-DEV-385)

What the Ghidra export (the two sections above) still lacked, found by checking the executable's sections, the export and the install
folder, and what could be got without a paid tool. [`tools/research/exe_export_extras.py`](../../tools/research/exe_export_extras.py)
(python3 standard library only, about two seconds) reads the pinned `Arcanum.exe` (it refuses any other SHA-256), the Ghidra listing and
tables and the registry [`functions.csv`](../verification/functions.csv), and writes five folders next to `c/` in
`research-private/ghidra-export/`. They are derived from the original and never go into git, a PR or a quote; a check still records only
behaviour in prose.

```sh
python3 -B tools/research/exe_export_extras.py --self-test    # task check: synthetic image and listing, no game file
python3 -B tools/research/exe_export_extras.py --exe "$DAT_ROOT/Arcanum.exe" --export research-private/ghidra-export --dry-run
python3 -B tools/research/exe_export_extras.py --exe "$DAT_ROOT/Arcanum.exe" --export research-private/ghidra-export [--replace]
```

| Lack in the first exports | Found | Folder (`research-private/ghidra-export/`) |
| --- | --- | --- |
| The listing of one function next to its C (operand width, sign, wrap) means searching a 36 MB file | `listing/text.asm` split at the `; FUNCTION` lines | `asm/funcs/<addr>.asm`, 6,856 files, thunks included |
| Which source module and line a function comes from | the original's own `assert` calls push the file name (5 source files of the original: Anim.c, AnimPrivate.c, AnimFX.c, MagicTech.c, Intgame.c), the line, the kind text and the expression text; 332 sites | `source-map/asserts.tsv` (function, site, handler, file, line, expression), `files.tsv` (per file), `module-strings.tsv` (other strings that name a module) |
| Name tables as tables (field names, anim goals, damage types, script action names) | records that start with a text pointer: 46 tables, 1,575 rows; one of them is the 338 names `obj_f_begin`..`obj_f_max` (the object field order), others the anim-goal, script-action and effect names beside their handler functions | `tables/str-tables.tsv` (address, stride, rows), `str-table-rows.tsv` (row address, text, the other dwords resolved) |
| The decoded initial data of `.rdata`/`.data` (the listing shows untyped `db[N]` rows) | every non-zero aligned dword with its target (text, function, data, float, small number), zero runs collapsed, text bytes skipped | `tables/data-dwords.txt` |
| What the code stores into globals at start-up | `MOV [global], imm` into `.data`/`.rdata`: 1,156 stores of constants (the file's `.data` is 1.7 MB in memory but 221 KB on disk, the rest is zero-filled and set by code) | `tables/imm-stores.tsv` (function, site, width, global, value, target) |
| Calls the decompiler shows only as a variable | `CALL`/`JMP` through a register or memory: 1,634 sites (563 through a global slot, 291 through a jump table, 71 through an import, 709 through a register) | `tables/indirect-calls.tsv` (slot and import name where known) |
| The project's names next to Ghidra's | `docs/verification/functions.csv` joined by address: 3,614 rows | `names/functions-named.tsv`; `registry-not-function.tsv` lists the 21 registry addresses that are no function start in the export |
| The other binaries of the install | PE header, sections, imports and exports of the 11 DLL/ASI/EXE files beside the executable (hashes, sizes) | `other-binaries/index.tsv` and `<file>.txt` |

Limits, each checked and settled:

- **Run-time state is not in any file.** The zero-filled part of `.data` (about 1.5 MB) holds what is loaded from the DAT archives or
  computed while the game runs. `imm-stores.tsv` gets only the constants the code writes. For what code computes, run the function in the
  [oracle](#function-oracle) (single functions) or read the data files; a whole-process dump would need the game running under a
  Windows layer (CrossOver, a paid tool) and a debugger, neither of which the project uses, so it is not offered.
- **Resources:** the executable has 8 PE resources (6 icons, the group icon, the version block; no dialogs, menus, string tables or
  cursors), all already in `raw/resources/`. All game content (maps, protos, MES text, art, sound) lives in the DAT archives and
  `modules/`, which the [data probes](../research/data-census.md) read, not in the executable.
- **Types:** the project has no debug information (no PDB, no debug directory, no exports); Ghidra's struct types are only what its
  analysis guessed. Field order and names come from the `obj_f_*` table above and the project's records, field layouts from the research
  documents.
- **Code reached by a computed address** has no xref: the executable has no relocation table, so Ghidra and the scans are both blind to
  it; `indirect-calls.tsv` lists the sites, whose targets must be read from the table or registers that feed them.
- **String tables are a heuristic:** a table is a run of 3+ records at a fixed stride whose first dword points at a text, so a stride can
  be a multiple of the true one; records with a null first pointer inside a table are kept, trailing ones are cut. `data-dwords.txt` is the complete check.
- **Third-party binaries** (Miles Sound System `Mss32.dll` and the `.asi` codecs, Bink `binkw32.dll`, the DirectDraw compatibility
  `ddraw.dll`, WON `mm_won.dll`, `SierraPt.dll`, `msiexec.exe`) get the PE summary only, no decompilation: their behaviour is the
  vendors', and the game's calls into them are in `data/imports.tsv`. `RemoveProtos.exe` (a Troika tool by its name and strings, which mention the prototype folder) is the one original program besides the game; a Ghidra project of it is a task of its own if one needs it.

## Movie decoder (ARC-RENDER-1170)

The original's Bink movies play through `ffmpeg` as a separate program ([Bink movies](../research/bink-movies.md) option O1): nothing of FFmpeg is linked or committed, and no decoded frame or sound is written to disk. The packages carry the project's own build (owner decision 2026-12-25, ARC-DEV-5788). The game finds `ffmpeg` and `ffprobe` through `ARC_FFMPEG` (the path of the `ffmpeg` program, its `ffprobe` is looked for beside it; for development), then in its package (`Contents/Resources/ffmpeg` of the `.app`, the folder `ffmpeg` beside the `.exe`), then on the search path, then in `/opt/homebrew/bin`, `/usr/local/bin`, `/usr/bin`, `/snap/bin`. A source run needs an installed one: `brew install ffmpeg` on a Mac. Without it the main menu hides View Intro with the reason, a new game starts without its two movies and the viewer says so in one log line; nothing waits and nothing blacks out.

- **Where movies play:** only in the game build (`./arcanum package mac|win|linux`: an assembly stamped with its package commit) and in the smoke stage `movies`; the source viewer (`./arcanum area|map`) and every other automated run play none, and the main menu then hides View Intro with the reason "movies play in the game build only" (owner 2026-11-12, ARC-RENDER-1242). In the game build the calls are the original's: the start-up before the first menu (the Sierra and the Troika logo by path, the [loading picture](../research/startup-loading-picture.md), then movie 8), View Intro and a new game's start (movies 1 and 7). A key press ends a movie. The three start-up movies can be skipped (ARC-UI-3453, owner request 2026-11-27; the loading picture still shows, ARC-UI-3501): the launcher screen's checkbox, or the user argument `--skip-startup-movies` for one run; pass it when a tool or a measurement starts the packaged game without `--native-smoke` ([launcher screen](../rendering/terrain-viewer.md)). There is no switch that turns movies on in the source viewer; to see a movie while developing, run the `movies` stage with `ARC_AREA_MOVIE_CAPTURE` or build the package.
- **Checks:** the player's unit tests (`MoviePlaybackTests`, `FfmpegMovieSourceTests`; the ffmpeg ones generate a pattern file with ffmpeg itself and report `Inconclusive`, not a pass, without it), the opt-in real-data tests (`DAT_ROOT`, category `RealData`: `AreaMovieTableTests` finds the eight files, `FfmpegMovieSourceTests` opens them with the header numbers of the research), and the smoke stage `movies` (`./arcanum smoke pr --stages movies`, with `--hero` by default): it plays two generated test movies (with the project's own build, which reads Bink only: two installed movies, where they lie; `--env ARC_FFMPEG=PROGRAM` picks the program) on the movie screen and checks the covering, the frozen clocks, the key skip, the finish and the failures that must not hang; it prints `NONE` without ffmpeg. `--env ARC_AREA_MOVIE_CAPTURE=FOLDER` saves a `before.png` and an `after.png` of the installed movie 8 for a graphics report (never committed), and `--env ARC_AREA_STARTUP_PICTURE_CAPTURE=FOLDER` saves the installed start-up pictures as the window draws them, HD off and on (the `ARC_HD_PACK` pack), at 1920 × 1080 and 1920 × 1200. The smoke stage `slides` (ARC-RENDER-1879, ARC-RENDER-2197, ARC-DEV-3116; `./arcanum smoke pr --stages slides`, its own `--main-menu true` process, about 90 s with each movie ended by the key skip after its checks; `--all` or the complete run plays every movie to its end, about 230 s, and asserts it ended by itself) walks four endings on the installed data, each from a new game of its own: Kerghan's dying script 2863 through the dying run, its movies 2 and 5 through the real decoder (the movies are passed over without ffmpeg, said in the log), the end-game show of script 997's queue with the installed pictures, then the reset and the menu fade-in; the Vendigroth underground's use script 2862 used with the item it names (movies 3 and 5, flag 2053: slide 3); and the end game asked for with flag 2632 (slide 1) and flag 2050 (slide 4); `--env ARC_AREA_SLIDES_CAPTURE=FOLDER` saves a PNG of each movie, slide and the reopened menu (never committed); the opt-in tests `AreaEndingScriptsRealDataTests` (`DAT_ROOT`, World tests, `FullyQualifiedName~AreaEndingScriptsRealDataTests`: the dying scripts 2863 and 3061 and the use script 2862 without a window) and `AreaEndingQueuesRealDataTests` (the slides script 997 and the scripts under it queue for fifteen flag and quest-state sets) pin the queues.

### Own FFmpeg build (ARC-DEV-5787)

`tools/local_dev/ffmpeg_build.py` builds a small FFmpeg of our own for macOS (arm64, from macOS 13.0; Apple Silicon only since ARC-DEV-5808), Windows (x64) and Linux (x86_64, ARC-DEV-7039), under
LGPL-2.1-or-later, that decodes the original's movies and nothing else. It is the program [the packages carry](packaging.md#ffmpeg-in-the-packages-arc-dev-5788)
(ARC-DEV-5788). What shipping it asks for:
[Bink movies, section 9](../research/bink-movies.md#9-the-projects-own-ffmpeg-and-what-shipping-it-asks-for-arc-dev-5787).

```sh
./arcanum run --kind dotnet -- python3 -B tools/local_dev/ffmpeg_build.py build     # all three; --platform mac|win|linux for one
python3 -B tools/local_dev/ffmpeg_build.py check                                    # an existing output, no build
./arcanum run --kind dotnet -- python3 -B tools/local_dev/ffmpeg_build.py store     # this machine's copy for the packages, built when missing
python3 -B tools/local_dev/ffmpeg_build.py compare --movies FOLDER [--movies FOLDER]  # against the installed ffmpeg, on the player's own .bik files
```

- **Pins.** FFmpeg 9.0.3, `https://ffmpeg.org/releases/ffmpeg-9.0.3.tar.xz`, SHA-256 `ca9648b3add91f598ae8fecdddc18d8e58adc210efff22fd14a3ed39664aa7da`. The archive's OpenPGP signature was checked
  on 2026-12-25, when it was pinned: a good RSA/SHA-512 signature of the release key `FCF986EA15E6E293A5644F10B4322F04D67658D8`. The script checks it again only where `gpg` and
  that key are there (this Mac has no `gpg`), and `build.json` says which. The Windows compiler is llvm-mingw 20261215 from its GitHub
  release page, `llvm-mingw-20261215-ucrt-macos-universal.tar.xz`, SHA-256 `b4351e7d29b9b0a706802a29e9006b0c617e06608d8d781d521d463c783bf46c`. The Linux compiler is Zig 0.17.1 from `https://ziglang.org/download/0.17.1/`, `zig-aarch64-macos-0.17.1.tar.xz`, SHA-256 `75f1bc7a1e9852f17ec9a0c1895f767c4ec56d46bc8a834920eece1d0359dd8d`, on GitHub's Linux
  `zig-x86_64-linux-0.17.1.tar.xz`, SHA-256 `3581863e3cbcfd0fce0efc682ce7e9e93da96668a977791d356a26d2a7e9b17a` (the sums of ziglang.org's own list, 2027-01-01). Every path and link of an archive is checked before it is unpacked. A new version is a change of
  the pins in the script and here.
- **Where.** The ignored folder `local/ffmpeg` of the checkout that runs it (`--root` or `ARCANUM_FFMPEG_ROOT` name another one): `downloads/` 137 MB, `unpacked/`
  884 MB (nearly all of it the compiler), `build/` the logs, `out/` 12 MB. A folder that is not empty and not its own is refused, and
  the FFmpeg source is unpacked afresh for every build. Nothing is installed and no shared tool changes. `./arcanum tidy` removes the folder from a finished worktree (it knows it by the file `made-by-ffmpeg_build.txt`).
- **The machine's copy** (ARC-DEV-5788). The packager takes the programs from `~/.local/share/arcanum-steamwoven-ffmpeg/<version>-<digest>/mac|win|linux` (`ARCANUM_FFMPEG_STORE` names
  another folder), outside every worktree, where no `tidy` or `clean` goes. The digest covers the pins, the configure lines and the output's layout, so a change of them is a
  new folder; an old one may be deleted by hand. `verify_output` checks the copy before each use; it is built (with the download, in a work folder that is removed) only when it is missing or damaged.
- **Output.** `out/mac` and `out/win` are each complete: the two programs, the source archive, `COPYING.LGPLv2.1`, FFmpeg's `LICENSE.md`, `SOURCE.txt` (version, source
  archive, configure line), for Windows the two notices of the compiler's runtime, and `build.json` (version, licence, configure line, components, compiler, SHA-256 of
  the source archive and of every file). An unfinished or failed build never replaces an output. A second build from another folder gave the same bytes for all four programs (2026-12-25).
- **Linux** (ARC-DEV-7039). The same pinned source is built on the Mac and by the job `linux-start` on GitHub's Linux, each time with that system's archive of the same Zig; both gave the same bytes (2027-01-01). The programs are linked statically
  with Zig's C library musl, so they need no library of the system at all, of no version; the check refuses a program that names one. (With glibc 2.28 as the target FFmpeg 9 does not compile: its configure finds
  `sysctl`, whose header newer glibc headers no longer have, and the source stays unmodified.) The licence texts of Zig and musl lie beside the programs. Linux has a store folder of its own digest, so a change of its pins does not build the
  other two again.
- **Checks in every build.** The licence and the exact component list that configure chose; no path of this machine in a program; on macOS arm64 and nothing else, the minimum
  system, only system libraries, a valid ad-hoc signature and the text of `-L`; on Windows the header (x64, console) and an import table of system DLLs only (the C runtime is the
  UCRT of Windows 10 and later). The Windows programs were never started: that is part of the owner's check ([#5624](https://github.com/Simarglok/arcanum-steamwoven/issues/5624)).
- **Limits.** The Windows build uses no nasm code (`--disable-x86asm`: nasm is not installed). The build reads `.bik` only, so the unit tests,
  which make their test movies with FFmpeg itself, still need a full FFmpeg; the smoke stage `movies` plays installed movies with it instead.

The configure lines (the prefix is fixed, because FFmpeg writes it and the line into the programs):

```text
mac arm64: configure --prefix=/usr/local --disable-everything --disable-autodetect --disable-doc --disable-network --disable-debug --disable-ffplay --disable-avdevice --enable-static --disable-shared --enable-demuxer=bink --enable-decoder='bink,binkaudio_dct,binkaudio_rdft' --enable-encoder='pcm_s16le,rawvideo' --enable-muxer='pcm_s16le,rawvideo' --enable-protocol='file,pipe' --enable-filter='aresample,scale' --arch=arm64 --cc=clang --enable-pthreads --extra-cflags='-mmacosx-version-min=13.0' --extra-ldflags='-mmacosx-version-min=13.0'
win x86_64: configure --prefix=/usr/local --disable-everything --disable-autodetect --disable-doc --disable-network --disable-debug --disable-ffplay --disable-avdevice --enable-static --disable-shared --enable-demuxer=bink --enable-decoder='bink,binkaudio_dct,binkaudio_rdft' --enable-encoder='pcm_s16le,rawvideo' --enable-muxer='pcm_s16le,rawvideo' --enable-protocol='file,pipe' --enable-filter='aresample,scale' --enable-cross-compile --target-os=mingw32 --arch=x86_64 --cross-prefix=x86_64-w64-mingw32- --cc=x86_64-w64-mingw32-clang --host-cc=/usr/bin/clang --disable-x86asm --disable-pthreads --enable-w32threads --extra-ldflags='-static -Wl,--no-insert-timestamp'
linux x86_64: configure --prefix=/usr/local --disable-everything --disable-autodetect --disable-doc --disable-network --disable-debug --disable-ffplay --disable-avdevice --enable-static --disable-shared --enable-demuxer=bink --enable-decoder='bink,binkaudio_dct,binkaudio_rdft' --enable-encoder='pcm_s16le,rawvideo' --enable-muxer='pcm_s16le,rawvideo' --enable-protocol='file,pipe' --enable-filter='aresample,scale' --enable-cross-compile --target-os=linux --arch=x86_64 --cc='zig cc -target x86_64-linux-musl' --ar='zig ar' --ranlib='zig ranlib' --nm='zig nm' --disable-stripping --host-cc=/usr/bin/cc --disable-x86asm --enable-pthreads --extra-ldflags='-static -s'
```

## Compiled code of two commits (ARC-DEV-5899)

`./arcanum il-compare` builds a branch and its merge base and compares every method body, the proof of a change that only moves
code, also into another class (`--move-map`); it pins the client's order of calls, its resets and its event subscriptions: [what it tolerates and cannot see](il-compare.md).
`./arcanum port-report` counts how much a planned cut of a large class, or a class cut out of one, reaches back: [the count and today's numbers](port-report.md).

## Sessions of the tests of two commits (ARC-DEV-5901)

`./arcanum session-trace` runs the Session, World and Presentation tests of a branch and its merge base and names the tests
whose sessions ended with another revision, number of random draws or snapshot: [what it compares and cannot see](session-trace.md).

## Function oracle

ARC-DEV-007, [`tools/original-oracle`](../../tools/original-oracle/README.md), method in the
[original executable check](../research/original-executable-check.md#function-emulation-oracle).

| Tool | Version | Use |
| --- | --- | --- |
| [Unicorn](https://pypi.org/project/unicorn/) | 2.1.4, pinned with wheel hashes in `tools/original-oracle/requirements.lock` | Emulates single x86-32 functions; installed by `oracle.py` into `local/original-oracle/venv` (or `ARCANUM_ORACLE_VENV`) on first use. Bindings BSD, engine GPLv2; never vendored or referenced by a C# assembly. |
| [Ghidra](https://github.com/NationalSecurityAgency/ghidra/releases) | 12.2 (Apache-2.0, brew formula `ghidra`), with `openjdk@25` | Optional headless reading and function discovery; its project stays in `research-private/`. Not needed by the oracle. Text export of every function: [Ghidra text export](#ghidra-text-export-arc-dev-377). |

```sh
python3 -B tools/original-oracle/oracle.py --self-test   # root check: synthetic code, no game file
ARCANUM_EXE=/path/to/Arcanum.exe ./arcanum oracle         # every function: generate, then the OriginalExe tests
./arcanum oracle --function 0x4A6900                      # one function
```

`ARCANUM_EXE` is the installed retail executable (SHA-256 `9bd80511…3678d52`, the
[pinned 1.0.7.4 file](../research/original-executable-check.md#inputs)); `./arcanum oracle` also takes `--exe` or
finds `Arcanum.exe` in the configured game folder. Generated files go to `research-private/oracle/` of the
checkout (`oracle.py generate` also takes `--out` or `ARCANUM_ORACLE_DIR`; the tests read `ARCANUM_ORACLE_DIR`) and
never into git. `./arcanum oracle` sets `ARCANUM_ORACLE_REQUIRED=1`, so a missing file fails
the tests instead of leaving them inconclusive, and `ARCANUM_ORACLE_RECEIPTS=docs/verification/receipts`, where each
test writes its [receipt](../verification/README.md#oracle-receipts) to commit.

## Opt-in original data

Original inputs remain read-only and local. Set only the inputs needed for the selected check; never commit actual paths or content. Missing required inputs fail or make an invocation inconclusive, not verified. Use `--no-build` only after building the corresponding project/configuration.

| Check | Required local configuration | Narrow filter / source contract |
| --- | --- | --- |
| Executable interpreter | `ARCANUM_EXE`; the replays also the oracle files of 0x4A6980 and 0x4A68B0 (`ARCANUM_ORACLE_DIR`, default `research-private/oracle`) | Executable project, `TestCategory=OriginalExe`; [contract](../project/components/Arcanum.Executable.md#verification) |
| Prototype builder | `ARCANUM_EXE` and `ARCANUM_GAME_ROOT` (the installed game folder; inconclusive without it); the comparison also `ARCANUM_ORIGINAL_PROTO` (a folder of the 1,423 files the original wrote); `ARCANUM_PROTO_OUT` writes the built files for a look (refused inside a git repository) | Executable project, `FullyQualifiedName~PrototypeBuilderRealData`, `TestCategory=OriginalExe`; about one minute in Release (`-c Release`: Debug is several times slower), the builds run in parallel; [contract](../project/components/Arcanum.Executable.md#the-prototype-builder) |
| Rest of a walk at a tile's centre (ARC-WORLD-5747) | `DAT_ROOT` = the installed game folder | World project, `FullyQualifiedName~WalkRestAtCentreRealDataTests&TestCategory=RealData` (seconds); the pixel offsets the installed walk and run ARTs of the hero's bodies leave at the first seven centres of a path; numbers only; a failure means the ARTs changed: update [ledger R5747-1](../research/ledger/ARC-WORLD-5747.md) |
| Attack ART census (ARC-COMBAT-1932) | `DAT_ROOT` = the installed game folder | World project, `FullyQualifiedName~AttackArtCensusRealDataTests&TestCategory=RealData` (seconds); the installed critter, monster and unique NPC body ARTs by the attack animations (20, 21, throw 14) their files name, per weapon slot; names only; a failure means the counts changed: update [ledger VCG11](../research/ledger/combat.md) |
| Mirrored body census (ARC-RENDER-6807) | `DAT_ROOT` = the installed game folder | World project, `FullyQualifiedName~AreaMirroredBodyCensusRealDataTests&TestCategory=RealData` (seconds); how far the mirrored hot spot lies from the one the file names, over the installed stand ARTs and over the NPCs the maps draw in a facing of 1 to 3 (ledger R6807-2, R6807-3) |
| NPC art armour part census (ARC-SCRIPT-2351) | `DAT_ROOT` = the installed game folder | World tests, `FullyQualifiedName~AreaBodyArmorArtCensusTests&TestCategory=RealData` (about 3 min); the installed NPC rows by the armour part of their stored art against the body armour their map data lists; a failure prints the changed counts to paste into the test; [ledger AR8](../research/ledger/scripts.md#get-armor-and-the-group-in-list-conditions-arc-script-2326) |
| Script trigger refusal baseline (ARC-DEV-2816, epic [#2814](https://github.com/Simarglok/arcanum-steamwoven/issues/2814); ARC-SCRIPT-3524, epic [#3523](https://github.com/Simarglok/arcanum-steamwoven/issues/3523)) | `DAT_ROOT` = the installed game folder; `ARC_SCRIPT_REFUSAL_BASELINE_WRITE` = a file the current rows are written to (to refresh the baseline) | World tests, `FullyQualifiedName~Installed_script_contexts_with_a_line_outside_the_set&TestCategory=RealData` (a few seconds once built); the census of [every run context](../research/script-trigger-conditions.md#7-the-run-context-census-arc-script-3524) of the whole installed data (prototypes, every map's sectors and mobiles, templates, dialog return lines, slides, and the targets of call script, call in, call at and change script), each read from its line against the set of the host that runs it; the contexts refused are pinned in `tests/Arcanum.World.Tests/ScriptTriggerRefusalBaseline.txt` (kind, script, line, first refusal) with their count in `MaxFailingLineContexts` (0 since ARC-SCRIPT-2835 admitted the weapons' thrown runs) ([#2835](https://github.com/Simarglok/arcanum-steamwoven/issues/2835) and the slices of [#3523](https://github.com/Simarglok/arcanum-steamwoven/issues/3523) lower it); `ARC_SCRIPT_CONTEXT_CENSUS` = a file the numbers are written to; a context refused that the file does not name, or admitted now while the file names it, fails the test: fix the host or add the row with its gap issue, remove rows a fix frees. Its run half is `QuestScenarioScriptTriggersRealDataTests` (headless, `DAT_ROOT`, ARC-DEV-4734, in place of the smoke stage `script-triggers`; Virgil's opening heartbeat and talk are `QuestScenarioOpeningTalkRealDataTests`): the start window's tile scripts the placed set admits (up to twelve scripts for the hero, four of them for one NPC) and the written items' use scripts must run, none Refused, EffectsRejected or ContentUnavailable; [conditions TQ1–TQ28](../research/script-trigger-conditions.md) |
| Headless quest scenario, Shrouded Hills (ARC-SCRIPT-4149, epic [#4147](https://github.com/Simarglok/arcanum-steamwoven/issues/4147)) | `DAT_ROOT` = the installed game folder | Presentation tests, `FullyQualifiedName~QuestScenarioShroudedHillsRealDataTests&TestCategory=RealData` (about 150 s, up to 5 min on a busy Mac: the chain runs with 16 seeds; one of them `Name~seed 04`); [quest scenarios](quest-scenarios.md): ids only, one step per defect of the play check |
| Item BUST point census (ARC-SCRIPT-4206) | `DAT_ROOT` = the installed game folder; `ARC_ITEM_BUST_REPORT` = a text file the rows are written to (optional) | World tests, `FullyQualifiedName~ItemBustCensusRealData&TestCategory=RealData` (about 10 s); every installed BUST point of prototypes and map objects; a failure means which items carry it changed (update [ledger IBS1](../research/ledger/scripts.md#held-item-break-script-arc-script-4206)) |
| Broken wearable take-off census (ARC-SCRIPT-4264) | `DAT_ROOT` = the installed game folder; `ARC_BREAK_TAKEOFF_REPORT` = a text file the rows are written to (optional) | World tests, `FullyQualifiedName~BreakTakeOffCensusRealData&TestCategory=RealData` (about 10 s); the take-off points, unwear spells and no-drop flags of installed weapons and armour; a failure means they changed (update [ledger BTO1](../research/ledger/scripts.md#take-off-of-a-broken-worn-item-arc-script-4264)) |
| Call script at census (ARC-SCRIPT-2824) | `DAT_ROOT` = the installed game folder; `ARC_CALL_AT_REPORT` = a file the rows are written to | World tests, `FullyQualifiedName~CallScriptAtCensusRealDataTests&TestCategory=RealData` (about 20 s); the installed lines of call script at (55; one, script 1405 line 4) and call script in (54; 304); a failure means the counts changed: update [ledger TQ17](../research/ledger/scripts.md) |
| Transform then dialog census (ARC-SCRIPT-2507) | `DAT_ROOT` = the installed game folder; `ARC_TRANSFORM_DIALOG_REPORT` = a text file the rows are written to (optional) | World tests, `FullyQualifiedName~TransformThenDialogCensusRealData&TestCategory=RealData` (about 10 s); the control flow of every installed script: the 21 scripts with a transform (40), and whether any reaches a dialog action (4) after it in its own lines, through a call script (7) or in a caller after a callee's transform (none); a failure means the counts changed: a script now does it, model the conversation with the made critter (issue #2507) and update [ledger TI5e](../research/ledger/technology.md) |
| Toggle state census (ARC-SCRIPT-2324) | `DAT_ROOT` = the installed game folder; `ARC_TOGGLE_STATE_REPORT` = a text file the rows are written to (optional) | World tests, `FullyQualifiedName~ToggleStateCensusRealData&TestCategory=RealData` (about 4 min); every installed script that runs toggle state by the focus kind of its object operand, the placed attachments of the 79 maps' windows that run one, and the static rows the map data stores off; [ledger OT8–OT9](../research/ledger/scripts.md#toggle-state-in-the-use-set-arc-script-2248-the-ground-rune-tile-script-2221) |
| Toggled scenery lights survey (ARC-SCRIPT-2585) | `DAT_ROOT` = the installed game folder; `ARC_SCENERY_LIGHT_REPORT` = a text file the rows are written to (optional) | World tests, `FullyQualifiedName~SceneryToggleLightCensusRealData&TestCategory=RealData` (about 2 min); the sceneries of the 79 maps that carry a light, and the ones the scripts 1179 and 2407 toggle (named 1609 and 1668); [ledger OT10](../research/ledger/scripts.md#toggle-state-in-the-use-set-arc-script-2248-the-ground-rune-tile-script-2221) |
| Armour critical points census (ARC-SCRIPT-2828) | `DAT_ROOT` = the installed game folder | World tests, `FullyQualifiedName~The_installed_critical_points_are_counted&TestCategory=RealData` (about 2 min); the installed critical-hit (34) and critical-miss (35) attachments by object type over the placed rows of the 81 maps and over every item prototype (2 weapon and 2 armour rows at 34, 2 weapon rows at 35, no prototype), and the armour scripts read against the combat-point set; script numbers only; `ARC_ARMOUR_CRITICAL_CENSUS` = a text file the report is written to (optional); a failure means the counts changed: update [trigger conditions TQ23](../research/script-trigger-conditions.md) |
| Self-hit scripts census (ARC-SCRIPT-2841) | `DAT_ROOT` = the installed game folder; `ARC_SELF_HIT_CENSUS` = a text file the rows are written to (optional) | World tests, `FullyQualifiedName~The_installed_weapons_with_hit_and_critical_hit_scripts&TestCategory=RealData` (about 4 min); the installed hit (7), critical-hit (34) and critter-hits (26) attachments by object type over the placed rows of the 81 maps and every item prototype (26 placed weapon rows at 7, 2 at 34, 4 weapon prototypes at 7, 18 placed critter rows and 9 critter prototypes at 26); [ledger TQ31](../research/ledger/scripts.md) |
| Waiting restock events (ARC-WORLD-6231) | `DAT_ROOT` = the installed game folder | World project, `FullyQualifiedName~AreaRestockWaitCostTests&TestCategory=RealData` (about 1 s); the holders of the main map a trade or loot window can schedule (210) and what all of them waiting cost in ten days of travel and a minute of play |
| Generator held items census (ARC-WORLD-1707) | `DAT_ROOT` = the installed game folder | World project, `FullyQualifiedName~GeneratorItemCensusRealDataTests&TestCategory=RealData` (seconds); the 83 items of the 27 installed monster generators against their prototypes (instance overrides, the item and object flags the session reads); counts only; a failure means the counts changed: update [ledger GS5](../research/ledger/npc-ai.md) |
| Art number census (ARC-SCRIPT-1780) | `DAT_ROOT` = the installed game folder | World project, `FullyQualifiedName~ObjectArtCensusRealData&TestCategory=RealData` (about 1 min); the art classes of the NPC prototypes and placed rows (787 placed unique NPCs) and the object each use of change art number names (none an NPC); [ledger AN16–AN17](../research/ledger/scripts.md#change-art-number-arc-script-1735-e5-a-tail) |
| Hero sight and dialog scripts (ARC-SCRIPT-1863) | `DAT_ROOT` = the installed game folder | Scripting project, `FullyQualifiedName~ScrHeroSightCensusRealData&TestCategory=RealData` (the installed clauses of conditions 26, 28, 29); World tests, `FullyQualifiedName~AreaHeroSightScriptRealData&TestCategory=RealData` (scripts 2602 and 1130 run under the use host; under a second each); [ledger CS17](../research/ledger/scripts.md) |
| Undrawn rows census (ARC-INPUT-6271) | `DAT_ROOT` = the installed game folder | World project, `FullyQualifiedName~AreaUndrawnRowsCensusRealData&TestCategory=RealData` (seconds); the placed objects of all maps stored don't-draw that the screen pick reaches: 2063 traps, nothing else |
| Bed census (ARC-WORLD-1162) | `DAT_ROOT` = the installed game folder | World project, `FullyQualifiedName~BedCensusRealData&TestCategory=RealData` (about 1 min); the placed beds of the 80 whole maps with their use scripts, pinned (191, 19 scripted), and the main map's, read sector by sector (ARC-WORLD-1262: 275 beds, 32 scripted, 1556 NPC rows with a route, 150 on a bed); [sleep window](../world/sleep-window-runtime.md#the-bed-arc-world-1162-ledger-swb1-swb3-swb5-swb14swb16) |
| Whole-map plans (ARC-DATA-1435) | `DAT_ROOT` = the installed game folder; `ARC_PINS_WRITE=1` rewrites the pins file | Data project, `FullyQualifiedName~AreaMapPlansRealDataTests&TestCategory=RealData` (under a minute); every interior publishes a complete snapshot with the [pinned counts](#real-data-pins-arc-data-1435) |
| DAT R1 | `DAT_ROOT`, eight documented candidates | Data project, `FullyQualifiedName~DatArchiveTests&TestCategory=RealData`; [DAT API/evidence](../project/components/Arcanum.Data.md) |
| Resource precedence | `DAT_ROOT` = the installed game folder (with `modules/` and `data/`) | Data project, `FullyQualifiedName~ContentStackRealData&TestCategory=RealData`; the probe `Arcanum.ContentProbe` is in git at commit `e68cd81c8` ([removed probes](../research/method.md#removed-probes)); [research/API](../research/content-precedence.md) |
| GOG installer unpack (ARC-DEV-074) | `ARC_GOG_INSTALLER` = the GOG offline installer; `innoextract` installed (`PATH` or a Homebrew folder); unpacks into a temporary folder, about 1.2 GB | Session project, `FullyQualifiedName~GogInstallerUnpackerTests&TestCategory=RealData`; [research](packaging.md) |
| Steam depot import (ARC-DEV-3515) | `ARC_STEAM_SOURCE` = a downloaded depot or an installed game folder; copies about 1.2 GB into a temporary folder | Session project, `FullyQualifiedName~SteamDepotImporterTests&TestCategory=RealData` |
| Map aggregate builder (ARC-DEV-082) | `ARCANUM_EXE` and `ARCANUM_GAME_ROOT` (an installation with the module and the prototype files); the comparison also `ARCANUM_ORIGINAL_MAPS` (the aggregates the original wrote, such as `modules/Arcanum/maps`); `ARCANUM_AGGREGATE_OUT` writes the built files for a look | Executable project, `FullyQualifiedName~MapAggregateBuilderRealData`, `TestCategory=OriginalExe`, `-c Release` (about 10 s); [contract](../project/components/Arcanum.Executable.md#the-map-aggregate-builder) |
| Prototype provision (ARC-DEV-069) | `ARCANUM_GAME_ROOT` = an installation the original ran (its `Arcanum.exe` is read; a copy made of links without `data/proto` and `modules/Arcanum/maps` is built from, in a temporary settings folder (prototypes and the map aggregates); `ARCANUM_ORIGINAL_PROTO` is not needed: the installation's own `data/proto` is compared by name and length) | Session project, `FullyQualifiedName~A_fresh_copy&TestCategory=OriginalExe`, `-c Release` (about 30 s); [research](../research/prototype-extraction.md#e4-results-arc-dev-069) |
| Technology census (ARC-DEV-363) | `DAT_ROOT` = the installed game folder | Session project, `FullyQualifiedName~TechCensusRealDataTests&TestCategory=RealData` (a few seconds); one state per technology record 140..222 (RUNS, HERO, PART, INERT) and the not-ready components on the hero and an NPC; a failure prints the changed rows to paste into the test; [technology audit](../research/technology-audit-res-104.md#7-smoke-and-test-coverage) |
| Spell census (ARC-DEV-356) | `DAT_ROOT` = the installed game folder | Session project, `FullyQualifiedName~SpellCensusRealDataTests&TestCategory=RealData` (a few seconds); a failure prints the changed rows to paste into the test; [census](../research/magic-audit-res-103.md#spell-census-ma-0) |
| `wa` census (ARC-SCRIPT-1136) | `DAT_ROOT` | Scripting project, `FullyQualifiedName~DialogWaCensusRealDataTests&TestCategory=RealData` (a few seconds); the 47 installed `wa` replies, the 20 a static walk reaches and the 5 a free NPC can be offered from its script's talk; [ledger CF10](../research/ledger/scripts.md#dialog-companion-state-and-actions-arc-dev-195) |
| DLG reader | `DAT_ROOT` | Data project, `TestCategory=DlgRealData`; [DLG reader](../formats/dlg-reader.md) |
| Virgil's talk entry (#3384) | `DAT_ROOT` = the installed game folder | Scripting project, `FullyQualifiedName~ScrVirgilEntryRealData&TestCategory=RealData` (a few seconds); the installed script 1324 picks the DLG node 1, 527, 235, 385 or 538 from the follower, local flag and jilted state, each an NPC line; [dispatcher](../scripting/scr-dispatcher-runtime.md#dialogue-arc-script-009-slice-s3) |
| Terrain | `ARCANUM_TERRAIN_MODULE`, `ARCANUM_TERRAIN_RESOURCE` (each defaults to the pinned installed file under `DAT_ROOT` when unset, ARC-DATA-4367; so do the Static objects inputs and, in `ObjectDisplayNameRealDataTests` only, the `ARC_AREA_*` ones; a missing input still fails) | Data project, `FullyQualifiedName~TerrainLoaderTests&TestCategory=RealData`; [loader](../world/terrain-loader.md) |
| Static objects | `ARCANUM_STATIC_MODULE`, `ARCANUM_STATIC_RESOURCE`, `ARCANUM_STATIC_PROTOTYPES` | Data project, `FullyQualifiedName~StaticObjectLoaderTests&TestCategory=RealData`; [loader](../world/static-object-loader.md) |
| All tests of the `ARC_AREA_*` and `ARC_CAVE_*` inputs below (ARC-DEV-5620) | none: the command finds the installed game and sets them | `python3 -B -m tools.local_dev.data_checks --area`; [what it runs](completability-checks.md#the-regular-run-arc-dev-5365) |
| Complete exterior area | `ARC_AREA_MODULE`, `ARC_AREA_RESOURCE1`, `ARC_AREA_RESOURCE2`, `ARC_AREA_MOBILE`, `ARC_AREA_PROTOTYPES`, `ARC_AREA_ORACLE` | Data project, `FullyQualifiedName~AreaOriginalTests&TestCategory=RealData`; [profile, independent oracle and measurements](../world/area-loader.md) |
| Crash Site cave | `ARC_AREA_MODULE`, `ARC_AREA_RESOURCE1`, `ARC_AREA_RESOURCE2`, `ARC_AREA_PROTOTYPES`, `ARC_CAVE_MOBILE` (the cave's game-generated object file next to `areaMobile`) | Data project, `FullyQualifiedName~AreaCaveOriginalTests&TestCategory=RealData`; [cave profile](../world/area-loader.md#crash-site-cave-profile) |
| Whole-core step assessment | The Area variables except the oracle, plus `ARC_AREA_EFFECTS`, `ARC_AREA_PATCH` | Data project, `FullyQualifiedName~AreaStepOriginalDataTests&TestCategory=RealData`; [API and observations](../world/area-step-assessment.md) |
| Function oracle | `ARCANUM_EXE` (the installed `Arcanum.exe`) and the oracle's files from `./arcanum oracle` (`ARCANUM_ORACLE_DIR`, default `research-private/oracle/`) | Simulation project, `TestCategory=OriginalExe`; [function oracle](#function-oracle) |
| Click route on the whole core | `ARC_AREA_ORIGINAL=1` and the area coordinator roles (module, resource1/2, mobile, prototypes, effects, patch) | World tests, `FullyQualifiedName~AreaRouteOriginalTests&TestCategory=RealData`; [route core](../world/click-route-runtime.md) |

### World and Presentation tests with original data (ARC-DEV-2404)

With `DAT_ROOT` set the World and Presentation test projects also run their real-data tests, many of which load every interior of the installation. Both commands run from the repository root, with `DAT_ROOT` = the installed game folder, after the project is built:

```sh
for p in tests/Arcanum.World.Tests tests/Arcanum.Presentation.Tests; do
  # Without the tests that walk the whole installation.
  ./arcanum run --kind dotnet -- "$DOTNET" test "$p" --no-build \
    --filter "TestCategory!=WholeInstall" --logger "console;verbosity=minimal"
  # Everything (the queue's default timeout for this kind is 45 minutes).
  ./arcanum run --kind dotnet -- "$DOTNET" test "$p" --no-build --logger "console;verbosity=minimal"
done
```

Measured 2026-12-03 (then one terrain viewer test project) on the M4 Pro, Debug build, retail installation, other sessions' runs sharing the machine: 2 min 8 s and 11 min 16 s (3,386 tests; peak resident memory of the whole run about 5 GB). Before ARC-DEV-2404 the full run took 30 min 49 s.

Only the tests of the World project that walk the whole installation (105 on 2026-12-31), in one process:

```sh
"$DOTNET" build tests/Arcanum.World.Tests -c DataChecks -v q --nologo
./arcanum run --kind dotnet -- "$DOTNET" test tests/Arcanum.World.Tests -c DataChecks --no-build \
  --filter "TestCategory=RealData&TestCategory=WholeInstall" --logger "console;verbosity=minimal"
```

Measured 2026-12-31 (ARC-DEV-6752) on the M4 Pro with 24 GB, macOS memory footprint read every 3 s: 6 min 55 s, at most 6.6 GB, all 105 passed. The day before,
beside other lanes' runs, the same tests took 25.7 min and the process held 26 GB. What held it, by a count of the objects by type and by dropping the shared loads at the end of a run:

- The shared loads were the only large holder: about 3.6 GB alive for all interiors, more than half of it 7.5 million tile records that no census needs. Without those they hold 1.4 GB; everything else alive
  at the end is 0.4 GB.
- The rest was not alive: the server GC kept more than twice the live size reserved (8.8 GB for 4 GB alive after nine of the tests).

| Slowest tests of the full run | Before | After |
| --- | --- | --- |
| `Every_interior_the_strict_plan_reads_completely_loads_in_the_viewer` | 162 s | 84 s |
| `Every_interior_door_has_its_frames_and_a_closed_unlocked_door_opens_by_a_step` | 100 s | 88 s |
| `Original_buy_lists_and_the_merchants_of_the_maps` (the first census here: it pays for the shared loads) | 121 s | 72 s |
| `Junk_piles_the_interiors_place_are_counted` | 34 s | 47 s |
| `Every_installed_item_whose_wield_on_script_asks_the_identified_test_is_wielded` | 61 s | 42 s |
| The seven other censuses on the shared loads (script triggers (3), toggle state, scenery lights, destroy points, restock), each | 100-109 s | under 7 s |
| Body armour census and `Every_guarded_use_site_and_every_tile_and_sector_script_runs_or_is_refused_by_its_set` (shared loads) | 94 s, 109 s | under 7 s |

What keeps it bounded:

- A test that reads every interior's objects, step evidence or transitions takes the load from [`InteriorLoads`](../../tests/Arcanum.World.Tests/InteriorLoads.cs), which loads each map once per test run. A test that needs the plan or the frames, or other load arguments, loads for itself.
- Both test projects run under the server GC (`ServerGarbageCollection`): with the shared loads in memory (then about 2 GB) the workstation GC made the other heavy tests 1.7 times slower or more.
- The World project's heap has a hard limit of 6 GB (`System.GC.HeapHardLimit` in its project file). A run that keeps more alive fails with an `OutOfMemoryException`: look for a new holder before raising it. Measured under it: the 105 tests above; the command for everything was not run again.
- The snapshots of `InteriorLoads` have no tile records (`Terrain` is empty); a test that needs them, also through a reader in `src/`, takes `InteriorLoads.Whole`.
- A test that walks the whole installation (over about 20 seconds alone) carries `TestCategory("WholeInstall")` besides `RealData`.

To see where the time goes, add `--logger "trx;LogFileName=viewer.trx" --results-directory artifacts/viewer-times` and read each result's `duration`.

### Real-data pins (ARC-DATA-1435)

Epic [#3540](https://github.com/Simarglok/arcanum-steamwoven/issues/3540): a real-data pin is not typed by hand. A test that pins counts builds one `key|counts` line per key and hands them to `RealDataPins.Verify` ([`tests/Shared/RealDataPins.cs`](../../tests/Shared/RealDataPins.cs), linked into the test project) with the repository path of its pins file and the comment lines that say what is counted, how and from which build. A run reports every differing line at once. With `ARC_PINS_WRITE=1` the run writes the file from the installation and ends inconclusive (skipped, not a pass): find why each changed line changed, fix or file a regression, review the diff, then run again without the variable. Set it only together with a filter that selects the tests meant to be rewritten. A pins file holds counts only, never game content. A count of how many installed scripts each admission set runs whole goes through [`ScriptAdmissionPins`](../../tests/Arcanum.World.Tests/ScriptAdmissionPins.cs) in the World tests (ARC-DEV-3808): the test gives the predicate that selects its scripts and the named sets.

**After a merge conflict in a `*.pins.txt` file** leave its markers, solve the other files, run the one test that writes it, `DAT_ROOT=<game folder> ARC_PINS_WRITE=1 ./arcanum run --kind dotnet -- dotnet test tests/<project> --filter "FullyQualifiedName=<namespace.class.method>" -v q --nologo` (it reads nothing of the old file and writes all of it from the merged code; skipped is its good end), explain every number that `git diff origin/main -- <file>` shows by your task's change (it moved by as much as on your branch before the merge, or you know why not), then run the test again without `ARC_PINS_WRITE`.

Example, with `DAT_ROOT` already set locally:

```sh
"$DOTNET" test tests/Arcanum.Data.Tests/Arcanum.Data.Tests.csproj --no-build \
  --filter "FullyQualifiedName~DatArchiveTests&TestCategory=RealData"
```

A solution-wide `TestCategory=RealData` run selects all these input families; `DAT_ROOT` alone is insufficient. Viewers also require their documented explicit arguments and original-data fingerprint gates. Synthetic tests, original-data structural checks, graphical readback, human visual observations and physical device evidence are separate results. Headless dummy rendering cannot establish graphical pixel readback. Documentation refreshes validate links/configuration, not runtime behavior.

## Steamwoven in-game centring of kit parts (ARC-DEV-4216)

Where the viewer draws each socketed kit part against the original art's socket ([TRD SWI-VER-10](../ui/steamwoven-interface-trd.md#verification)). Two smoke runs write one JSON file per window and size into an **empty** local folder (rectangles only, no image); the measure reads it. `<kit>` is the main checkout's `local/steamwoven-ui/baked`, `<pack>` the installed HD pack:

```sh
./arcanum smoke pr --stages bar --env ARC_AREA_BAR_STEAMWOVEN=1 --env ARC_STEAMWOVEN_VARIANTS=kit --env ARC_STEAMWOVEN_SIZES=2560x1440,1920x1080,1024x768 --env ARC_HD_PACK=<pack> --env ARC_STEAMWOVEN_KIT=<kit> --env ARC_STEAMWOVEN_CENTRING=<dir>
./arcanum smoke pr --stages menu --env ARC_AREA_MENU_COLUMN=1 --env ARC_STEAMWOVEN_SIZES=2560x1440,1920x1080,1024x768 --env ARC_HD_PACK=<pack> --env ARC_STEAMWOVEN_KIT=<kit> --env ARC_STEAMWOVEN_CENTRING=<dir>
python3 -B tools/steamwoven_ui/checks/centring_check.py <dir> --kit <kit> --out <table.md>
"$SCHEM_PY" -B tools/steamwoven_ui/checks/centring_check.py <dir> --kit <kit> --symbols <local>/steamwoven-ui/census/frames --out <table.md>   # the symbol layers too (ARC-UI-4263, about 25 s; SCHEM_PY: the private venv of schematic.py)
```

The captures hold the top strip's five light buttons idle and lit (`bar-idle-*`, `bar-lit-*`) and the follower's barter window (`barter-follower`), so the cycle buttons' place in the window and their rings are in the table (ARC-UI-4263). Without `--symbols` the
last line says that the symbols were not measured. Tests: `tools.steamwoven_ui.checks.test_symbol_centre` (private venv).

Held buttons (ARC-UI-4453): the first run also holds each of the play screen's six ringed buttons (Fate Points and Sleep, art 137; arts 470 to 473) down with a left press over the real kit and writes `<dir>/pressed/play-WxH.json` and a crop of the rendered frame a
button; the second run does the same for the new character screen's Back and Next (arts 323 and 321, ARC-UI-5553) into `<dir>/pressed/new-character-*`. `"$SCHEM_PY" -B tools/steamwoven_ui/checks/centring_check.py <dir> --kit <kit> --pressed --out <table.md>` measures the pressed dome against its ring's opening in those pictures (a few seconds); without the option the last line says that they were not measured. The
crops hold original-derived art: they stay in the local folder. Tests: `tools.steamwoven_ui.checks.test_pressed_centre` (private venv).

The dome of the follower's barter cycle arrows inside its ring (`plate.mpcycle*`, arts 757/758, ARC-UI-4953) and its reflection are read from the frames of the `bar` stage with `ARC_STEAMWOVEN_CYCLE_STATES=1` and `ARC_STEAMWOVEN_VARIANTS=legacy,kit` (`ARC_AREA_BAR_CAPTURE=<dir>/c`, one run per size, kit folder step of that size in `ARC_STEAMWOVEN_KIT_LOOK`; the frames of all sizes go into one folder, their names carry the size):

```sh
python3 -B tools/steamwoven_ui/checks/centring_check.py <dir> --kit <kit> --cycle-frames <frames dir>     # adds the arrows' rows to the centring check
python3 -B tools/steamwoven_ui/checks/reflection_meter.py --frames <frames dir>                           # the dome's reflection, kit against original, limit 8 luma
```

The metric (brightest n x n pixel square of the arc, Rec. 601 luma) and its limits are in the header of `tools/steamwoven_ui/checks/reflection_meter.py`. Both tools first find the brass ring in each idle frame by its shape and colour, so a frame without a ring is refused and wood is never taken for one, and then match the ring's outer part of the two frames (ARC-DEV-5595). The dome's body ends at the brass by its colour; a body that runs out of the ring is not read and fails. The arrows' centring reads each dome against its own ring, so it judges the dome inside the ring and the two arrows' agreement, not the plates' place in the window.

Big round buttons (ARC-UI-5204): with `ARC_STEAMWOVEN_BIGBUTTONS=1` and `ARC_AREA_BAR_CAPTURE=<prefix>` the `bar` stage of the kit variant also writes, per size, `<prefix>-big-<tag>-<window>-<button>-<look>-<state>.png` (a crop of the button's art box with an 8 unit margin; looks `original` = HD off in the centred composition, `now` = the HD pack's frame, `after` = the kit face; states idle, hover, pressed) and a `.json` with each crop's art box and pixels per unit, for the world map's Travel 813 and compass 139, the loot window's Take all 808 and the weapon button 563 (the weapon bar's own view put over the real strip, as the smoke's hero wields no weapon that shows it). ARC-UI-5253 adds the inventory's stat buttons 676 and 677 (three states) and the hexed icons 791 to 797 (ARC-UI-5389: and 440) in a hotkey slot and in the message window (idle only; a hotkey view of the check's own over the real strip, as the smoke's hero holds no hexed item); ARC-UI-5389 adds the curse's message (`curse-art440`) and the variant `ARC_STEAMWOVEN_VARIANTS=hexed` with `ARC_STEAMWOVEN_KIT=<kit>` and no `ARC_STEAMWOVEN_KIT_LOOK`, which runs only these icons at every size in one short run. ARC-UI-5368 adds the parchment boxes Use, Drop and Gamble of the inventory, loot and barter windows (`use-lit`, `use-refused`, ...: `idle` at rest, `hover` with a taken or refused item held over the box); ARC-UI-5392 adds the picture on the pointer while a hotkey entry is dragged (`hotkeydrag-large`, `-small`, `-skill`, `-spell`, `-itemspell`, `idle` only, the cursor art drawn into the view and two armours made for the hero); it has its own variant, `ARC_STEAMWOVEN_VARIANTS=hotkeydrag` with `ARC_STEAMWOVEN_KIT=<kit>` and no `ARC_STEAMWOVEN_KIT_LOOK`, which runs every size in one short run and nothing else of the kit smoke; ARC-UI-3364's `ARC_STEAMWOVEN_VARIANTS=sheetcycle` does the same for the NPC sheet's follower arrows (`sheetcycle-left`, `-right`, three states, `now` = the sheet without arrows, the whole window in the left arrow's idle state; up to two speakers of the map join for it; the start map has one, so the arrows are forced on there), and for its skills page's eight plain domes (ARC-UI-5500: `sheetdome-row0-minus` to `sheetdome-row3-plus`, `idle` only, `now` = the kit sheet's black sockets, the whole window with the first); `ARC_STEAMWOVEN_BIGBUTTONS_ONLY=<regex>` captures only the buttons whose `<window>-<button>` matches. The map's Travel button is forced on for it (`_travelShownForSelfTest`). One run per size with `ARC_STEAMWOVEN_KIT_LOOK=<kit>/<step>`.

Strip places (ARC-UI-5885, ARC-UI-6148, ARC-UI-5339, ARC-UI-5880): the variant `ARC_STEAMWOVEN_VARIANTS=strips` of the `bar` stage, with `ARC_AREA_BAR_STEAMWOVEN=1`, `ARC_STEAMWOVEN_BIGBUTTONS=1`, `ARC_AREA_BAR_CAPTURE=<prefix>` and `ARC_STEAMWOVEN_KIT=<kit>` (no `ARC_STEAMWOVEN_KIT_LOOK`), writes at every size the whole top strip and its four rivets, the message window with each icon 438 to 444, the sheet's three tabs in three states, the magick weapon button 563 in the real strip (the game's own weapon bar; the wielded weapon is lent the facts of a magick weapon's prototype) and the clock at six hours, at the first size also under all eight moons; the looks are `original` (HD off) and `after`. The `menu` stage with `ARC_AREA_MENU_COLUMN=1` and the same two capture switches writes the menu strips and Back and Next.

What every window draws from (ARC-UI-6762): the variant `ARC_STEAMWOVEN_VARIANTS=sources` of the `bar` stage, alone, with `ARC_AREA_BAR_STEAMWOVEN=1`, `ARC_AREA_BAR_CAPTURE=<prefix>`, `ARC_HD_PACK=<pack>`, `ARC_STEAMWOVEN_KIT=<kit>`, one `ARC_STEAMWOVEN_SIZES` and `ARC_AREA_SOURCES=<file>.json` (absolute paths), opens the windows, pages and pop-ups of the [interface census](../ui/steamwoven-interface-census.md) one after another, writes a picture of each and
the readings of the source overlay (Ctrl+U) at each: kit, stand-in, HD pack or Legacy, with the art. It fails when a window of the walk does not open, has no kit background or draws a stand-in, and only records what comes from the HD pack. It ends the stage after the walk, so it is not the `bar` stage.

Kit gauges (ARC-UI-6768): the variant `ARC_STEAMWOVEN_VARIANTS=gauges` of the `bar` stage, with `ARC_AREA_BAR_STEAMWOVEN=1`, `ARC_HD_PACK=<pack>` and `ARC_STEAMWOVEN_KIT=<kit>`, shows the needle, the aptitude pointer, the list thumb and arrows, the skill gauges, the options sliders and the hover bars, the vials and the load watch from the kit, from the pack and with HD off, checks which art each view drew, its place and its cut, and with `ARC_AREA_BAR_CAPTURE=<prefix>` writes `<prefix>-hud-gauges-<size>-<look>-<window>.png`. The `kit` variant does the same check over its synthetic set and, in that set without the gauges, that the pack's pictures stay.

Small parts drawn as clean shapes (ARC-UI-6768), with the private venv of `schematic.py`, `<dir>` below `local/steamwoven-ui`:

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/pointer_build.py build --out <dir>               # gauge.timepnts, gauge.mt_apt, gauge.scrllslidet, gauge.scrllslideb; the only writer of the four
"$SCHEM_PY" -B tools/steamwoven_ui/strips/pointer_build.py compare <dir>                   # light and colour distance against the original
"$SCHEM_PY" -B tools/steamwoven_ui/strips/slider_end.py build --out <dir>                  # gauge.skilgauge and hardware.optionslider without the dark band at the level's left end
"$SCHEM_PY" -B tools/steamwoven_ui/strips/watch_build.py build --pack <frames> --out <dir>  # hardware.loadwatch, the 30 frames of art 601 in one picture: the pack's dial and hands in one even case; <frames>: the pack's loadindicator folder; the metal is read off census/frames/601-loadindicator
"$SCHEM_PY" -B tools/steamwoven_ui/strips/watch_build.py check <dir>                       # dial and case still in all frames, hands at the original's angles
```

A few windows alone (ARC-DEV-5929): `./arcanum smoke pr --stages bar --windows inventory,loot,barter --env ARC_AREA_BAR_CAPTURE=<prefix> --env ARC_STEAMWOVEN_VARIANTS=kit --env ARC_STEAMWOVEN_SIZES=2560x1440 --env ARC_STEAMWOVEN_KIT=<kit> --env ARC_STEAMWOVEN_KIT_LOOK=<kit>/x2-3` opens only the named windows and writes the pictures the full stage writes of them open, under the same names (in the variant `kit` not the sheet's single pages, nor the pictures of single buttons, layers and backgrounds). Known windows: `inventory`, `loot`, `barter`, `sheet`, `logbook`, `map`, `schematics`, `reading`, `items`, `identify`, `repair`; an unknown one is refused with this list before the queue. The option sets `ARC_AREA_BAR_STEAMWOVEN=1` and takes the installed HD pack unless `ARC_HD_PACK` is given. `ARC_STEAMWOVEN_KIT_LOOK` is the baked step of the size (`x2-3` at 2560x1440, `x1-2` at 1920x1080 and 1024x768), so one run takes sizes of one step; without it the parts are flat colours. The variants are `kit` (`-kit-<size>-inventory-kit.png`, `-loot-open.png`, `-barter-window.png`), `column` (the pack without a kit) and `legacy` (the original, at `ARC_STEAMWOVEN_LEGACY_SIZES`). The run ends with `ARC-DEV-5929 bar windows captured:` and is never the `bar` stage: `smoke verify-pr` does not count it. One window at 2560x1440 took 34 s with the start of the viewer (23 s in the stage), the full stage of the same variant and size 680 s (673 s) (2026-12-27).

Plus and minus of the sheet (ARC-UI-7121): `--windows sheet` with `--env ARC_STEAMWOVEN_SHEET_STATES=1` also writes `<prefix>-hud-steamwoven-<tag>-sheet-state-<state>.png`, states `minus-pressed`, `plus-pressed`, `large-minus-pressed`, `large-plus-pressed` and `none` (the sheet that only shows, without the buttons), in the variants `kit` and `legacy`.

Item pictures in the windows (ARC-UI-6180): the same command with `--windows items` and `--env ARC_AREA_ITEM_PICTURES=<prototype>,...` gives the hero, the map's trader and its first container those items, breaks the last weapon or armour, and writes `<prefix>-hud-items-<tag>-inventory|hand|hand-slot|loot|barter|slots.png` (the variant `legacy` with HD off); `-inventory-worn`, `-barter-worn` and `-body-worn` (a looted NPC) show those of the hero's given items that fit a slot on the dolls of the window, in the picture only, never one item on both dolls (name a prototype twice to see it on both; the broken item is left off, so end the list with a spare weapon or armour; ARC-UI-6179); a line `ARC-UI-6180 item windows` gives the time of each opening and how long an original picture stood in for its HD one. The variant `kit` ends with the inventory open while the window goes twice through 2560x1440, 1920x1080, 1600x1200 and 1024x768 and then through one size a frame: it fails when an original picture is drawn while its HD one is made (a picture the pack lacks is the original's for good and does not count) or when a size keeps more bytes the second time (ARC-UI-6513).

Logbook looks (ARC-UI-2930): the variant `ARC_STEAMWOVEN_VARIANTS=logbook` of the `bar` stage, with `ARC_STEAMWOVEN_BIGBUTTONS=1`, `ARC_AREA_BAR_CAPTURE=<prefix>` and `ARC_STEAMWOVEN_KIT=<kit>` (no `ARC_STEAMWOVEN_KIT_LOOK`), writes the whole window (`-whole.png`) with each of the logbook's seven tabs at every size of `ARC_STEAMWOVEN_SIZES`; look `original` is HD off, `after` is the kit the run was given (run it once for each kit to compare two). The background and page frame masters: `tools/steamwoven_ui/books/logbook_backdrop.py build`.

World map looks (ARC-UI-2932): the variant `ARC_STEAMWOVEN_VARIANTS=worldmap` of the `bar` stage, with `ARC_AREA_BAR_STEAMWOVEN=1`, `ARC_AREA_BAR_CAPTURE=<prefix>` and `ARC_STEAMWOVEN_KIT=<kit>`, writes the map, continent and town views (`-worldmap-<size>-<look>-<view>.png`, look `kit` or `original`) at every size of `ARC_STEAMWOVEN_SIZES` and checks the readout wells, the gilt line, the compass letters' places, the lens's place and its click and that the bottom cover is the kit's and meets the frame's lower half (unit row 376) without a line that stands out more than the rows beside it. The masters: `tools/steamwoven_ui/maps/map_backdrop.py build` and, for the bottom cover, `map_cover.py build` (ARC-UI-5674).

Options window looks (ARC-UI-2935): `./arcanum smoke pr --stages menu --main-menu` with `ARC_AREA_MENU_COLUMN=1`, `ARC_AREA_MENU_CAPTURE=PATH.png`, `ARC_STEAMWOVEN_SIZES`, `ARC_HD_PACK=<pack>` and `ARC_STEAMWOVEN_KIT=<kit>` writes `PATH-column-options-WxH.png` (the Game page), `PATH-column-options-video-WxH.png` and `PATH-column-options-sound-WxH.png`, and the same three with HD off as `PATH-legacy-options-...` (ARC-DEV-5971). The master: `"$SCHEM_PY" -B tools/steamwoven_ui/menus/options_backdrop.py build`.

The message window in a fight (ARC-DEV-5972): `./arcanum smoke pr --stages life --hero human-male --env ARC_AREA_SMOKE_HD=1 --env ARC_AREA_SMOKE_WINDOW=2560x1440 --env ARC_HD_PACK=<pack> --env ARC_STEAMWOVEN_KIT=<kit> --env ARC_AREA_LIFE_CAPTURE=<prefix>` writes `<prefix>-bars-other-combat.png` with the hit chance. The stages `life` and `turn-based` (its pictures: `ARC_AREA_HUD_CAPTURE=<prefix>` with `ARC_AREA_HUD_BARS=1`) pass with HD on and off: they expect the lamp panel and the vials at the scale of the strips.

Reading window looks (ARC-UI-3034): the variant `ARC_STEAMWOVEN_VARIANTS=reading` of the `bar` stage, with the same switches, writes the whole window (`-whole.png`) with each of the six papers and the nine script-given pictures at every size, looks `original` and `after`. The synthetic kit of the `kit` variant checks every paper, the picture 626, that the picture 627, which has no sheet, keeps the window's own art, and that a set without the side bar, the desk or the book's sheet leaves the window its own art whole.

Round-part shadow (ARC-UI-3348): the variant `ARC_STEAMWOVEN_VARIANTS=roundshadow` of the `bar` stage, with the two switches above, writes the same pictures and the whole window (`-whole.png`) for one button of every size that casts the shared shadow (`spells-college`, `skills-tab`, `tech-tab`, `inventory-arrange`, `dialog-accept`) and for three that cast none at run time (`map-travel`, `map-compass`, `quantity-all`); its look `now` is the kit with the one shadow of before the rule. The `menu` stage with `ARC_AREA_MENU_COLUMN=1` and the same switches adds the new character screen's Back (`newcharacter-back`).

Experience strip (ARC-UI-5805, arts 772 to 782): the variant `ARC_STEAMWOVEN_VARIANTS=experience` of the `bar` stage shows the strip with 0, 1, 2, 5 and 10 lit sections and a remainder at every size of `ARC_STEAMWOVEN_SIZES`, in the looks `kit` (`ARC_STEAMWOVEN_KIT=<kit>`; left out without one), `own` (no kit) and `original` (HD off, not judged). It fails when a line of pixels along an edge of a lit section turns lighter in green than the unlit track by more than 8 of 255 on average (the red light raises red alone, a grey outline raises green too), or, in the look `own`, when the red light falls by more than 15 at the joint of two lit sections (a dark notch); art 779's frame has a second grey line 0.75 to 1.5 units from its right edge, which is left out too since ARC-UI-6541 (it was 10.1 at 1280x800, a remaining outline and not the resampling); it prints the lightest edge and the deepest notch of each picture and, with `ARC_AREA_BAR_CAPTURE=<prefix>`, writes `<prefix>-hud-steamwoven-experience-WxH-LOOK-STATE.png`. The lit masters: `gauge_kit.py rule --only gauge.xp_pip1,...`.

Glow of the bottom strip (ARC-UI-5807): the ordinary `bar` stage checks the switch, the smooth levels and their final values. The variant `ARC_STEAMWOVEN_VARIANTS=glow` with `ARC_STEAMWOVEN_KIT=<kit>` checks the light by pixel at every size of `ARC_STEAMWOVEN_SIZES`: the strip is the same with the switch off and with empty columns, the light falls beside both columns, and the numbers, the round buttons and the message window keep their pixels; with two sizes or more also that the light follows a resize. With `ARC_AREA_BAR_CAPTURE=<prefix>` it writes `<prefix>-hud-steamwoven-glow-WxH-LOOK-STATE.png` for the looks `original`, `off`, `weak`, `medium` and `strong`, and with `ARC_STRIP_GLOW_FRAMES=<dir>` the frames of level changes at 60 a second and their lists for `ffmpeg -f concat`. The variant also checks the living strip (ARC-UI-6780) at a clock of its own: the same time is the same picture, the parts move, what must not be touched keeps its pixels, an empty column stands still, and a gain runs the line once. With `ARC_STRIP_LIFE_FRAMES=<dir>` it saves, in a folder for each size, clips of it, 20 frames a second (`full`, `quarter`, `tenth`, `gain`, `poisoned`, and one frame each of `poisoned-full` and `poisoned-tenth`) and `still-` pictures without the movement; `ARC_STRIP_LIFE_ONLY=1` leaves out the checks of the still light. In the stage `launcher`, `ARC_LAUNCHER_STRIP_FRAMES=<dir>` with `ARC_LAUNCHER_EFFECTS_SHOTS=<dir>` saves one round of the launcher's sample. Every other stage has the glow off. With `ARC_STRIP_GLOW_TIMES=1` the variant only measures frame times and light writes (run it `--kind solo`) and makes **none** of the pixel checks, so its PASS says nothing about the picture.

HD with the original's 4:3 screen (ARC-UI-6535): the ordinary `bar` stage checks the choice at two sizes. The variant `ARC_STEAMWOVEN_VARIANTS=screen` of the `bar` stage, with `ARC_AREA_BAR_STEAMWOVEN=1`, `ARC_HD_PACK=<pack>`, `ARC_STEAMWOVEN_KIT=<kit>` and `ARC_AREA_BAR_CAPTURE=<prefix>`, only writes pictures: `<prefix>-hud-screen-WxH-LOOK-PLACE.png` for the looks `original`, `full` and `43` at every size of `ARC_STEAMWOVEN_SIZES` (world, inventory, map, reading, menus, loading picture, movie, talk), each as the whole window shows it. It ends without the stage's PASS line, so the runner calls it a failure. With `ARC_HD_SCREEN_TIMES=1` it only prints the render times of both choices at the first size. With `ARC_HD_SCREEN_BUBBLES=1` (ARC-UI-6562) it only writes `bubble-WxH-LOOK-PLACE` pictures and prints, for a speaker on each side of the hero and at the view's edges, each text bubble's slot, its place in the original's pixels and how many reply rows it covers.

Pop-up panels (ARC-UI-3335, arts 292, 565, 822): the variant `ARC_STEAMWOVEN_VARIANTS=panels` of the `bar` stage, with `ARC_STEAMWOVEN_KIT=<kit>`, checks the Fate window, the Sleep window and the quit question's box over the world (the part over the art's rectangle, the shadow's share of black measured in the frame, the art's own frame without a shadow when the part is missing) and, with the two switches above, writes `panel-fate`, `-sleep` and `-quit` in the three looks with the whole window; it also opens the Fate and Sleep windows together, checks that they hang at the original's place at the strips' scale and lie on the screen, prints their rectangles (`ARC-UI-6067 ...`) and saves the screen as `<prefix>-hud-popups-<tag>.png` (the `legacy` variant does this with the HD option off); the `kit` variant runs the same panel checks on the synthetic kit.

Round buttons of layers (ARC-UI-5666, arts 624, 625): the variant `ARC_STEAMWOVEN_VARIANTS=skillsigns` of the `bar` stage, with the two switches above, writes the same pictures and the whole window for `skills-plus` and `skills-minus`, with a fourth look `shadow`: the kit's layers over the round-part shadow of the rule, which the game does not draw (owner 2026-12-24, [#3324](https://github.com/Simarglok/arcanum-steamwoven/issues/3324)). The synthetic kit of the `kit` variant checks the layers of each look by pixel and the sockets of the skills page. The options controls (ARC-UI-5671: plates 671, 688, arrows 667, 668) are captured by the `menu` stage with `ARC_AREA_MENU_COLUMN=1` and the same switches: `optionsgame-less`, `-more` (a list's plate), `optionsvideo-less`, `-more` (a slider's) in the three states and `optionssound-less` at rest, `now` = the old plates with the old arrows, each page whole; with `ARC_STEAMWOVEN_KIT_SYNTHETIC=1` it checks the three pages, the looks of both arrows and, at the first size, that a set without any one of five parts draws none of them.

Schematic window controls (ARC-UI-3352, arts 6, 357, 358 to 360): the variant `ARC_STEAMWOVEN_VARIANTS=schematic` of the `bar` stage, with the two switches above, `ARC_STEAMWOVEN_KIT=<kit>` and no `ARC_STEAMWOVEN_KIT_LOOK`, writes `schematic-learned`, `-found` and `-assemble` in the three states and `schematic-wells358` to `-wells360` with the whole window; `shadow` = the dome with the rule's shadow, `smooth` = the wells 359 and 360 with the linear filter (neither is drawn by the game). `schematic-boxes-missing` and `-boxes-found` are the whole window on the catalogue's first record with both components missing or both in the pack (`now` = the kit without the two sheets). The synthetic kit of the `kit` variant checks the faces of each look by pixel, the layer and filter of the wells and that a set without any one of five parts draws none of them.

The first run captures the play screen, the top strip's light buttons, the inventory, loot, barter and follower's barter windows, the sheet's four pages, the logbook, the schematics, and the quantity pane, map note entry and dialog box (those three as views bound with the original's arts and stood at the bars' scale); the second the new character screen and, as `creation-skills`, `creation-tech`, `creation-spells` and `creation-schemes`, the four sheet pages of the creation editor (their tabs and rings, ARC-UI-4995). The bar run needs `ARC_STEAMWOVEN_KIT_LOOK=<kit>/<step of the size>` at 1920x1080 and 1024x768 (one run per size, #4575), else its colour checks stop it before the capture. The world map has a kit background but draws no socketed part and is not captured. Each window is read twice through the source overlay's walk: over the kit (`<kit>`'s parts, flat stand-ins for the parts it lacks, in a temporary folder the smoke removes) and with no kit. The table has a second section for the rings laid over buttons (`hardware.hud_ring`, `hud_top_ring`, `menu_ring`, ARC-DEV-4295: opening centre against the button and its socket, `grid` = the half-pixel exception). A screen can be named as drawing no ring (`NO_RING_SCREENS`, result `named`, ARC-UI-5018): the new character screen's cycle buttons (arts 757 and 758) stand in the sockets of the original's backdrop (art 765), the kit has no `backdrop.createcharacterbase` master yet, so no `hardware.cycle_ring` is drawn there; the entry goes when that backdrop is in the kit and its sockets are painted out (#3373). Exit 0 = pass, 1 = a part or a ring failed, a socketed art had no kit part over it or a window or size is missing, 2 = an input could not be used. Tests: `python3 -B -m unittest tools.steamwoven_ui.checks.test_centring_check tools.steamwoven_ui.checks.test_reflection_meter`. The character sheet's three tab plates (arts 34 to 36, ARC-UI-4853) stand on the socket of the ring in art 22, half a unit right of their art's middle, and are measured against that socket by the dome the eye sees (the idle face's visible dome, the dark disc rule; the hover and pressed layers only add a glow). Three sizes are read: 2560x1440, 1920x1080 and 1024x768.

## Steamwoven drawn centres of the round parts (ARC-UI-4287)

Where the round parts of the kit are drawn against their sockets, read from rendered frames ([TRD SWI-VER-13](../ui/steamwoven-interface-trd.md#verification)). Two smoke runs write one JSON file per window and size (numbers only, no picture; `ARC_STEAMWOVEN_ROUND_CENTRES_FRAMES=1` also saves the frames it read, which stay local); the tool judges them. `<kit>` and `<pack>` as in the section above:

```sh
./arcanum smoke pr --stages bar --env ARC_AREA_BAR_STEAMWOVEN=1 --env ARC_STEAMWOVEN_VARIANTS=roundcentres --env ARC_STEAMWOVEN_SIZES=2560x1440,1920x1080,1024x768 --env ARC_HD_PACK=<pack> --env ARC_STEAMWOVEN_KIT=<kit> --env ARC_STEAMWOVEN_ROUND_CENTRES=<dir>
./arcanum smoke pr --stages menu --env ARC_AREA_MENU_COLUMN=1 --env ARC_STEAMWOVEN_KIT_SYNTHETIC=1 --env ARC_STEAMWOVEN_SIZES=2560x1440,1920x1080,1024x768 --env ARC_HD_PACK=<pack> --env ARC_STEAMWOVEN_ROUND_CENTRES=<dir>
python3 -B tools/steamwoven_ui/checks/round_centres.py <dir> --out <table.md>     # --before <dir>: a column with an earlier reading
```

The second run uses the synthetic kit, because the installed one has no body for the new character, pre-made and save screens yet. With `ARC_STEAMWOVEN_BIGBUTTONS=1`, `ARC_AREA_BAR_CAPTURE=<prefix>`, `ARC_STEAMWOVEN_KIT=<kit>` and no synthetic kit the `menu` stage also saves the creation editor's Back and Next (`strip-back`, `strip-next`) in the three looks; `now` is the button at the layout's place.

## Steamwoven two-strip menu backgrounds (ARC-UI-2934)

```sh
python3 -B tools/steamwoven_ui/menus/menu_backdrop.py inputs --out <dir>                    # the cleaned arts, one pixel a unit
python3 -B tools/steamwoven_ui/menus/menu_backdrop.py build --out <dir> [--shown <dir>]     # the masters, and the same windows with the socket rings and the kit's lens ring laid on
python3 -B tools/steamwoven_ui/menus/menu_backdrop.py buttons --out <dir>                   # only the faces, signs and states of Cancel, Done, Clear and the two green arrows, and hardware.delete_ring
python3 -B tools/steamwoven_ui/menus/menu_backdrop.py self-test
```

Run with the private venv of `schematic.py`; the folders must lie below `local/steamwoven-ui`. `build` reads the enlarged pictures in `outbox/ARC-UI-2934-menus/` (`<name>-photo.png`, `<name>-line.png`), pinned by hash in `ENLARGED`. To make them again, run `realesrgan-ncnn-vulkan -s 4` over the folder of `inputs` with the models `realesrgan-x4plus` (photo) and `realesrgan-x4plus-anime` (line), and pin the new hashes. `build` prints the seam ratios of the joins with the menu strips (numbers without a bound; `strip_seams.py` is the gate, TRD SWI-VER-5) and the likeness to the original. The masters the owner's look was judged on (archive `ARC-UI-5988/master/`) are the accepted ones of ARC-UI-2934 with new edge rows: made by the recipe as of commit `2fa208d40` without its lean. A build of today also differs a little inside the picture (up to 105 levels in single pixels), because ARC-UI-5847 mended the shared plank later.
`--shown` is for captures only: its backgrounds have the socket rings, and the save window the kit's lens ring over a black lens, painted in; they are never masters.

## Steamwoven menu strip plates (ARC-UI-5988)

```sh
python3 -B tools/steamwoven_ui/menus/menu_plate_edge.py build --out <dir>     # hardware.menu_plate_left and _right with the edges of art 336
python3 -B tools/steamwoven_ui/menus/menu_plate_edge.py self-test
```

Run with the private venv of `schematic.py`; the folder must lie below `local/steamwoven-ui`. The input is the pair of ARC-UI-3260, pinned by hash, from the kit or from `backup-pre-ARC-UI-5988`. `hardware_build.py` still makes that pair, so run this after a new fit (and pin the new hashes).

## Steamwoven menu strip wood (ARC-UI-6007)

```sh
python3 -B tools/steamwoven_ui/menus/menu_board_clean.py build --out <dir> --plates <dir of the ARC-UI-5988 plates>     # board.charcreatetopbar
python3 -B tools/steamwoven_ui/menus/menu_board_clean.py self-test
```

Run with the private venv of `schematic.py`; the output must lie below `local/steamwoven-ui`. It takes the leftovers off the wood of the menu top strip (art 336): the flat bands and the doubled scratch where the old iron plates were cut out, the old right plate's dark, and the dots the compose step pasted in. The inputs are the board of ARC-UI-3260 (from the kit or from `backup-pre-ARC-UI-6007`) and the wood of batch B-BOARD, pinned by hash. It prints how many pixels changed in the zones at the plates and in dots, and how many elsewhere (0), and the worst light difference from art 336 over the 4 x 4 unit fields of wood at the right plate's tip (4.67 levels, limit 8; the grey units of the iron tip are no wood and do not count). `hardware_build.py strips` still makes the board with the leftovers, so run this after it (and pin the new hash). It belongs to the plates of `menu_plate_edge.py`: install both together.

## Steamwoven info button of the save and load windows (ARC-UI-5675)
PY -B tools/steamwoven_ui/menus/toggle_kit.py build --out <dir>            # hardware.texttoggle and hardware.texttoggle_down, below local/steamwoven-ui
PY -B tools/steamwoven_ui/menus/toggle_kit.py compare --masters <dir>      # mean light by sector and radius, original -> part
PY -B tools/steamwoven_ui/menus/toggle_kit.py self-test
`PY` is the private venv of `schematic.py`. It reads the two census frames of art 747 only; no Codex and no old HD pack.
## Steamwoven Zoom and Whole map buttons (ARC-UI-6769)

```sh
PY -B tools/steamwoven_ui/maps/map_buttons.py build --out <dir>            # plate.mapzoombut, plate.mapwholebut and their _pressed, below local/steamwoven-ui
PY -B tools/steamwoven_ui/maps/map_buttons.py measure --masters <dir>      # the ring's circle, the places of lamp, map, rim and handle, mean colours: original -> part
PY -B tools/steamwoven_ui/maps/map_buttons.py self-test
```

`PY` is the private venv of `schematic.py`. It reads the census frames of arts 811 and 812 and the HD continent picture of ARC-RENDER-3065 (`local/hd-maps`). The pictures in the game: the variant `kit` with `--windows map`, `ARC_STEAMWOVEN_BIGBUTTONS=1` and `ARC_STEAMWOVEN_BIGBUTTONS_ONLY='map-(zoom|whole)'`.

## Steamwoven common brass (ARC-UI-2934)

`tools/steamwoven_ui/materials/brass.py` (private venv of `schematic.py`) holds the wear that every brass part of the kit shares (SWI-KIT-9): `worn(picture, cover, at=(x, y))` lays it over a part's own form and light, `cover` says where the brass is, `at` is the picture's corner on the window in px, so parts that meet share one surface. It keeps the mean colour of every place of about 22 px. Check: `python3 -B tools/steamwoven_ui/materials/brass.py self-test`.

## Steamwoven stat ovals and discs of the character sheet (ARC-UI-5989)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/sheet/sheet_sockets.py build --out <dir>                      # the three parts from the original's art 22, about two seconds
"$SCHEM_PY" -B tools/steamwoven_ui/sheet/sheet_sockets.py compare <picture> <x> <y> <scale>        # mean colour of the light and dark brass and of the inside against the original; the sheet's corner in px, px a unit
```

Run with the private venv of `schematic.py`; `<dir>` must lie below `local/steamwoven-ui`. At 2560 x 1440 the sheet's corner is 320, 98 and the scale 2.4. Tests: `tools.steamwoven_ui.sheet.test_sheet_sockets`. `sheet_parts.py build` no longer writes these parts.

## Steamwoven ring of the menu strip's Back and Next (ARC-UI-5992)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/menus/menu_ring_build.py build --out <dir>       # hardware.menu_ring from the original's art 335, about two seconds
"$SCHEM_PY" -B tools/steamwoven_ui/menus/menu_ring_build.py compare <picture>       # mean colour of the band, whole and by quarters, against the original
```

Run with the private venv of `schematic.py`; `<dir>` must lie below `local/steamwoven-ui`. Tests: `tools.steamwoven_ui.menus.test_menu_ring_build`.

## Steamwoven wood of the menu strip (ARC-UI-5997)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/menus/menu_socket_build.py build --out <dir>   # board.charcreatebottombar, about 40 seconds
"$SCHEM_PY" -B tools/steamwoven_ui/menus/menu_socket_build.py compare <picture>                   # the wood's mean colour by fields and round the rings against art 335
```

Run with the private venv of `schematic.py`; `<dir>` must lie below `local/steamwoven-ui`. It makes the whole board. Under the message window it is
plain black (ARC-UI-6003): the frame is a layer of its own, [`hardware.menu_window`](#steamwoven-message-window-frame-arc-ui-5834). It is that board's only writer: `board_build.py` and `hardware_build.py` pass it by. Tests: `tools.steamwoven_ui.menus.test_menu_socket_build`.

## Steamwoven ring of the bottom strip's round buttons (ARC-UI-5881)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/hud_ring_build.py build --out <dir>                  # hardware.hud_ring from the original's art 184, about two seconds
"$SCHEM_PY" -B tools/steamwoven_ui/strips/hud_ring_build.py compare <picture> <x> <y> <scale>     # mean luma by sector and radius against the original; the ring's middle in px, px a unit
```

Run with the private venv of `schematic.py`; `<dir>` must lie below `local/steamwoven-ui`. Captures: the variant `toprounds` of the section below. Tests: `tools.steamwoven_ui.strips.test_hud_ring_build`.

## Steamwoven ring of the hero's round view (ARC-UI-5838)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/lens_ring_build.py build --out <dir>      # hardware.lens_ring, hardware.lens_ring_filled and their pictures of the reduced steps, about ten seconds
"$SCHEM_PY" -B tools/steamwoven_ui/strips/lens_ring_build.py compare <picture>      # luma by angle and radius against the original
```

Run with the private venv of `schematic.py`; `<dir>` must lie below `local/steamwoven-ui`. The step pictures (`<dir>/steps/`) go to `masters/steps/` with the masters. Tests: `tools.steamwoven_ui.strips.test_lens_ring_build`.

## Steamwoven ring of the follower barter's cycle buttons (ARC-UI-5976)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/inventory/cycle_ring_build.py build --out <dir>      # hardware.cycle_ring and its pictures of the reduced steps, about two seconds
"$SCHEM_PY" -B tools/steamwoven_ui/inventory/cycle_ring_build.py compare <picture>      # luma by angle and radius against the original, both at the original's pixels
```

Run with the private venv of `schematic.py`; `<dir>` must lie below `local/steamwoven-ui`. The step pictures (`<dir>/steps/`) go to `masters/steps/` with the master. Tests: `tools.steamwoven_ui.inventory.test_cycle_ring_build`.

## Steamwoven arrows of the scroll bar (ARC-UI-5977)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/schematics/scroll_arrow_build.py build --out <dir>   # plate.scrllup, plate.scrlldwn, each idle, hover and pressed, about two seconds
"$SCHEM_PY" -B tools/steamwoven_ui/schematics/scroll_arrow_build.py compare <dir>       # luma of each side's two facets and of the glass against the original
```

Run with the private venv of `schematic.py`; `<dir>` must lie below `local/steamwoven-ui`. The tool is the only writer of the six parts: `small_kit.py build` passes them by. The game draws them after [#5984](https://github.com/Simarglok/arcanum-steamwoven/issues/5984). Tests: `tools.steamwoven_ui.schematics.test_scroll_arrow_build`.

## Steamwoven one light for the kit (ARC-UI-5838)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/checks/light_check.py check [--masters <dir> ...] [--out <table.tsv>] [--all]      # every idle part against its original, about three seconds
"$SCHEM_PY" -B tools/steamwoven_ui/checks/light_check.py shadows <original.png> <kit.png> --at X,Y,RADIUS ...          # the shadow the game draws round a button, in two captures of one window
```

Run with the private venv of `schematic.py`. The rule and the bounds are SWI-VER-14. A later `--masters` folder goes over an earlier one, so the candidates of a task are measured over the installed kit (name `masters/` first). A part the viewer shades with the button in it (`SHADED`: `hardware.menu_ring`) is read under that shade. `X,Y,RADIUS` are the button's middle and radius in the window's 800 x 600 units; a capture may have any size. Tests: `tools.steamwoven_ui.checks.test_light_check`.

## Steamwoven looks of the inventory windows (ARC-UI-5922)

```sh
./arcanum smoke pr --stages bar --env ARC_AREA_BAR_STEAMWOVEN=1 --env ARC_STEAMWOVEN_VARIANTS=inventorykit --env ARC_STEAMWOVEN_BIGBUTTONS=1 --env ARC_STEAMWOVEN_SIZES=2560x1440,1920x1080,1024x768 --env ARC_HD_PACK=<pack> --env ARC_STEAMWOVEN_KIT=<kit> --env ARC_AREA_BAR_CAPTURE=<dir>/t
```

The variant `inventorykit` saves, in the looks `original` (HD off) and `after` (the run's kit), whole frames and crops of: every window with the hero's round view (the loot window on the bag and on the doll; loot and barter also as `originalplace`, the view at the original's (16, 17)), the schemes page's scroll arrows and the quantity box's plus and minus idle, hovered and held, and a column of six follower portraits of different health. `ARC_STEAMWOVEN_BIGBUTTONS_ONLY=<regex>` takes only some (`lens-loot`, `schemes-`, `quantity-`, `followers-`). The pictures hold original-derived art: they stay local.

## Steamwoven round bar buttons on their rings (ARC-UI-5869)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/top_round_build.py --out DIR          # the ring, the dome and the pressed part of art 137 from the original's picture, under a second
./arcanum smoke pr --stages bar --env ARC_AREA_BAR_STEAMWOVEN=1 --env ARC_STEAMWOVEN_VARIANTS=toprounds --env ARC_STEAMWOVEN_BIGBUTTONS=1 --env ARC_STEAMWOVEN_SIZES=2560x1440,1920x1080,1024x768 --env ARC_HD_PACK=<pack> --env ARC_STEAMWOVEN_KIT=<kit> --env ARC_AREA_BAR_CAPTURE=<dir>/t
"$SCHEM_PY" -B tools/steamwoven_ui/checks/top_round_measure.py <dir> --kit <kit>     # ring and dome of the top strip's two, each fitted by itself in every picture, about 15 s; exit 1 over 0.05 unit
```

The variant `toprounds` (about 30 s) saves the six round bar buttons idle, hovered and held in the looks `kit` (the run's own kit) and `original`, and the whole frame at rest. The pictures hold original-derived art: they stay local. Tests: `tools.steamwoven_ui.strips.test_top_round_build` (private venv).
[What was wrong and how it is built](../ui/steamwoven-interface-trd.md#verification).

## Steamwoven strip seams and top strip board (ARC-UI-3189)

```sh
python3 -B tools/steamwoven_ui/checks/strip_seams.py [--masters DIR] [--originals DIR] [--bare] [--json OUT]     # SWI-VER-5: the wood at both strip joins of every kit window and two-strip screen against the original's, about 6 s; exit 1 while a join fails
"$SCHEM_PY" -B tools/steamwoven_ui/strips/top_strip_build.py --out DIR [--masters DIR]         # the top strip's board, iron ends, slots and plugs from the original's strip, about 6 s (SCHEM_PY: the private venv of schematic.py)
```

Run the first for a new or changed strip or window background, before its composite. It reads the windows, strips and hardware layers from `SteamwovenKitComposer.cs`, so a newly wired window is measured by itself, and names each window that has no master. It needs the census frames (the original's window arts). The seam ratio is a number without a bound. The second needs the census frames, the drawn wood of batch BD-F and the kept copy of the former right iron plate in the image archive (`archive/ARC-UI-3189/master/iron-grain-source.png`, its grain; both pinned by hash, so a run over its own installed output gives the same bytes), and the board and plates there are, whose openings it keeps; it writes 13 masters into DIR and never into the kit. The iron's grain is drawn by `even_grain` (ARC-UI-5994): the strength of the kept grain without its mirrored tiles, which showed as rosettes; the message window's frame, the follower portrait's frame and the two iron panes use the same grain. Tests: `python3 -B -m unittest tools.steamwoven_ui.checks.test_strip_seams` and, in the venv, `tools.steamwoven_ui.strips.test_top_strip_build`. The rust at the strip's right end (the original's columns 798 and 799) is drawn by `rusty_end` (ARC-UI-6005): one straight edge and rust patches in the original's own colours, without its pixel rows; it changes only master px 2867 and up.

## Steamwoven top strip small parts (ARC-UI-5835)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/top_strip_parts.py --out DIR [--masters DIR] [--only NAME,...]     # 43 masters: window buttons and their frames, counter, hourglass, four rivets, day window; about 10 s
```

It needs the census frames, the kept drawing of the old HD pack's hourglass `archive/ARC-UI-5835/master/hourglass-pack-source.png`, pinned by hash, and the `hardware.hud_plate_left` there is, whose pixels outside the four frames it keeps. Run it after `top_strip_build.py`, which writes that plate without the frames. The tool refuses the kit's `masters/` as `--out`. `fit.py` refuses these parts and `button_kit.py build` needs `--out`. A new run of `popup_kit.py` would take its brass tone from the new `hardware.hud_top_clock`: compare its result before installing it. Tests, in the venv: `python3 -B -m unittest tools.steamwoven_ui.strips.test_top_strip_parts`.

## Steamwoven message icon rims (ARC-UI-6148, ARC-UI-6255)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/icons/icon_rim.py --out FILE.png [--pack DIR]     # the HD pack's frame of arts 438 and 444 with the original's rim on all four sides, about 1 s
"$SCHEM_PY" -B tools/steamwoven_ui/icons/icon_rim.py --art 442 --out FILE.png     # the exclamation mark; 443: the question mark
```

The frames of 442 and 443 have a rim of the pack's own with notched corners: the stone inside it is laid over it first (moved outwards on the sides, mirrored in the corners), then the same rim is drawn, with a weaker shadow under the top, where that stone is dark already. A frame made from an already repaired one is not the same picture: take the pack's frames from before the repair (the backup of its `apply`).

It reads the census frame of art 444 and two frames of the installed HD pack (`levelupicon-f000.png`, `question_icon-f000.png`) and refuses to write into the pack: the frame goes in with [`hd_pack.py`](hd-pack.md), after the owner's OK. A run that shows it before that takes `ARC_HD_PACK=<a copy of the pack>` with the frame in its place and `hd_pack.py refresh --installed <the copy>`. Tests, in the venv: `python3 -B -m unittest tools.steamwoven_ui.icons.test_icon_rim`.

## Steamwoven spell icon edges (ARC-UI-6416)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/icons/spell_icon_edge.py measure [--pack DIR]           # the light of the four edges of the 160 frames, the original's and the HD pack's, about 5 s
"$SCHEM_PY" -B tools/steamwoven_ui/icons/spell_icon_edge.py build --out DIR [--pack DIR]   # the frames s_*-f000.png and s_*-f001.png with the original's button edge
```

The original's spell icon (32 units) is a button with an edge one unit wide: raised, light at the left and the top and dark at the right and the bottom; pressed, dark on all four sides. The tool draws that edge into the frames of the installed HD pack
(`character-sheet/spells/s_*`, 80 icons with two frames each): place, tone and corners from the original's edge pixels, the fine surface from the common wear of `brass.py`. The pack's old chipped rim between the edge and the clean stone becomes stone again;
the sign and the rank bars stay the pack's pixel by pixel. `measure` before: 158 of 160 frames are more than 12 levels off on a side; after: none. Build once from the pack as it was: a second run over its own frames changes nothing that matters, but the first set is the source.
It refuses to write into the pack: the frames go in with [`hd_pack.py`](hd-pack.md), after the owner's OK; a run that shows them before takes `ARC_HD_PACK=<a copy of the pack>` with the frames in their place and `hd_pack.py refresh --installed <the copy>`.
Tests, in the venv: `python3 -B -m unittest tools.steamwoven_ui.icons.test_spell_icon_edge`.

## Steamwoven ring of the magick weapon button (ARC-UI-6256)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/weapon_ring.py build --out DIR       # the three faces of art 563, about 5 s
"$SCHEM_PY" -B tools/steamwoven_ui/strips/weapon_ring.py compare DIR           # the ring's mean luma by sector, original and DIR
```

The only writer of `plate.magickweapon_butt`, `_hover` and `_pressed`: the dome, the sign and the cut are `big_button_kit.py`'s, the ring is drawn from the original's frame of the same state. `DIR` lies below `local/steamwoven-ui`; `kit_install.py` installs. Tests, in the venv: `tools.steamwoven_ui.strips.test_weapon_ring`.

## Steamwoven looks of the stone buttons (ARC-UI-5960)

```sh
./arcanum smoke pr --stages bar --env ARC_AREA_BAR_STEAMWOVEN=1 --env ARC_STEAMWOVEN_VARIANTS=stones --env ARC_STEAMWOVEN_BIGBUTTONS=1 --env ARC_STEAMWOVEN_SIZES=2560x1440 --env ARC_HD_PACK=<pack> --env ARC_STEAMWOVEN_KIT=<kit> --env ARC_AREA_BAR_CAPTURE=<dir>/t
```

The variant `stones` saves, in the looks `original` (HD off) and `after` (the run's kit), Add and Remove of the technology and spells pages idle, hovered and held, and the buttons under the portraits of eight followers: in the middle, at the top and at the end of the list, hidden, and with both arrows held. The pictures hold original-derived art: they stay local.

## Steamwoven clock window sky (ARC-UI-5921)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/clock_fresco.py --out DIR [--check]     # the day strip and the eight night pieces, about 5 s; --check measures both joins for all eight moons at three window sizes, exit 1 on a step
```

It needs the census frames of arts 207 to 215, the owner's day picture in the image archive (`archive/ARC-UI-5835/master/fresco-full.png`, `day-strip-b2.png`) and the Codex pictures of the batches `ARC-UI-5921-night` and `ARC-UI-5921-crescents`; the five pictures are pinned by hash, the census frames are not. The check fails on one shift of light or colour over 1 level at a join, or on a change over 1.3 times the usual one beside it. The nine parts have this one writer: `fit.py` refuses them and `gauge_kit.py cut` passes them by.

## Steamwoven bottom strip board and columns (ARC-UI-5836)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/bottom_strip_build.py --out DIR     # the bottom strip's board and slot frame, about 25 s
"$SCHEM_PY" -B tools/steamwoven_ui/strips/column_kit.py --out DIR             # the health and the fatigue column, about 5 s; reads the new board in DIR, so it runs second
"$SCHEM_PY" -B tools/steamwoven_ui/strips/strip_details.py build --out DIR   # ARC-UI-5889: the four round buttons with their signs, both brackets, the dial with the row of lamps, the lamp, the wires: 23 parts, about 20 s
```

They write 27 masters into DIR and never into the kit; `fit.py` refuses these parts and `board_build.py` and `hardware_build.py` pass them by. Inputs, all below `local/steamwoven-ui/`, all but the census frames pinned by hash: the census frames, the drawn wood of batch BD-F and the Codex pictures `outbox/ARC-UI-5836-columns/columns.png` and `outbox/ARC-UI-5889-details/details.png` (`strip_details.py batch` writes that batch). The lit sections of the experience strip stand on the lamps' new places: `gauge_kit.py rule --only gauge.xp_pip1,...` (`RAIL_TUBES`). Look capture: the `bar` stage with `ARC_STEAMWOVEN_VARIANTS=experience`, `ARC_STEAMWOVEN_BIGBUTTONS=1`, `ARC_AREA_BAR_CAPTURE=<prefix>` and `ARC_STEAMWOVEN_KIT=<kit>` saves the whole play screen in the kit's and in the original's look at every size in one run (`ARC_STEAMWOVEN_KIT_LOOK` serves one size a run, with that size's step folder). Tests, in the venv: `python3 -B -m unittest tools.steamwoven_ui.strips.test_bottom_strip_build tools.steamwoven_ui.strips.test_column_kit tools.steamwoven_ui.strips.test_strip_details`.

## Steamwoven follower portrait frame (ARC-UI-5677)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/follower_frame.py --out DIR [--size W H]     # hardware.followerframe from art 503, a few seconds
```

Reads the census frame of art 503 and the kept iron plate of ARC-UI-3189 (pinned by hash). It prints the part brought down to the original's size against the original (dark tenth, middle and light tenth, mean difference) and where the
opening and the two bar slots end, in units (limit 0.05). `--size 160 196` renders it at the old HD pack's frame size, for a capture through a private copy of the pack until the viewer draws the part from the kit. Tests:
`tools.steamwoven_ui.strips.test_follower_frame` (private venv). [How it is built](../ui/steamwoven-interface-trd.md#asset-kit).

## Steamwoven message window frame (ARC-UI-5834)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/message_frame_build.py --out DIR     # about 10 s
```

It writes the frame of the bottom strip's message window (art 354) twice from the same rule: the kit master `hardware.dialoguewindow.png` (1476 x 384 px) and `dialoguewindow-f000.png` (1640 x 428 px), a frame of the HD pack's size. The game does not lay the kit master yet (`AreaKitPanels.Table` has no row for art 354, #5803); it draws the HD pack's frame `interface/dialogue/panels/dialoguewindow-f000.png`, and the pack's own picture there holds two frames, one inside a blurred copy of the other. Inputs, below `local/steamwoven-ui/`: the census frame of art 354 and the iron grain `archive/ARC-UI-3189/master/iron-grain-source.png`, pinned by hash; since ARC-UI-5994 also the relief source of [`iron_panes.py`](#steamwoven-private-message-window-and-quantity-pane-arc-ui-5980), whose forged iron it takes. `fit.py` and `popup_kit.py` do not make this part. Tests, in the venv: `python3 -B -m unittest tools.steamwoven_ui.strips.test_message_frame_build`.

The third file, `hardware.menu_window.png` (1476 x 384 px, ARC-UI-6003), is the same frame for the menu screens' strip: art 335 has it painted in at (196, 51), a little different in colour. The game lays the part about one unit left of and above that place, so the frame stands
4 px right and 3 px down inside its picture. What the player sees of it: with the kit on, whole with an empty field on New Character and Pick Character, as the original shows it there ([#6008](https://github.com/Simarglok/arcanum-steamwoven/issues/6008); HD off still leaves the middle black, [#6132](https://github.com/Simarglok/arcanum-steamwoven/issues/6132)); on the creation editor, the shop and the save and load screens the message view covers it with art 354 (today the HD pack's
`dialoguewindow-f000`). One frame on all of them therefore needs both files. Both have the same forged iron ([#6091](https://github.com/Simarglok/arcanum-steamwoven/issues/6091)).

## Steamwoven private message window and quantity pane (ARC-UI-5980)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/iron_panes.py --out DIR     # about 10 s
```

It writes the kit masters `hardware.privmes_window.png` (art 642, 1476 x 384 px) and `hardware.multimove_base.png` (art 298, 1500 x 402 px), and `multimove_base-f000.png` (1664 x 448 px), the quantity pane as a frame of the HD pack (`interface/hud-bar/panels/multimove_base-f000.png`), drawn where the kit is not. The kit's part has black wells for OK and Cancel, whose ring the game lays since ARC-UI-5803; the pack's frame has them painted in. Art 642 is drawn nowhere. The frame of 642 is the rule of [`message_frame_build.py`](#steamwoven-message-window-frame-arc-ui-5834) with this window's measures. Inputs, below `local/steamwoven-ui/`: the census frames of both arts, the pinned iron grain, the HD pack's frame of art 298 of before (`archive/ARC-UI-5980/master/multimove_base-f000-pack-before.png`, pinned by hash: the light of its fine relief alone), and `archive/ARC-UI-3278/master/hardware.multimove_base-4bbc6ea5.png` for the plus and the minus, which the game covers with arts 804 and 805 ([#5981](https://github.com/Simarglok/arcanum-steamwoven/issues/5981)). `fit.py` and `popup_kit.py` do not make these parts. Tests, in the venv: `python3 -B -m unittest tools.steamwoven_ui.strips.test_iron_panes`.

## Steamwoven panes and counter pictures of the bottom strip (ARC-UI-5803, ARC-UI-5928)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/strips/strip_panes.py --out DIR          # arts 200, 274, 8, 291, 564 and hardware.pane_ring: five panels and the round buttons' ring, about 20 s
"$SCHEM_PY" -B tools/steamwoven_ui/strips/bar_icons.py build --out DIR      # arts 474, 250 to 253: five counter pictures, a few seconds
"$SCHEM_PY" -B tools/steamwoven_ui/strips/bar_icons.py fit                  # prints the places of the objects (PLACES) again
```

They write kit masters into DIR and never into the kit. Inputs, below `local/steamwoven-ui/`: the census frames, the pinned iron and relief of `iron_panes.py`, the sign of art 564 from
`archive/ARC-UI-5803/reference/hardware.magickweapon_rot.png` (pinned by hash), and the two pinned sheets of `count_icons.py`. Tests: `tools.steamwoven_ui.strips.test_strip_panes`, `test_bar_icons` (private venv).
[How they are built](../ui/steamwoven-interface-trd.md#asset-kit).

Look capture: the `bar` stage with `ARC_STEAMWOVEN_VARIANTS=panels`, `ARC_STEAMWOVEN_BIGBUTTONS=1`, `ARC_AREA_BAR_CAPTURE=<prefix>`, `ARC_STEAMWOVEN_KIT=<kit>` and one size in `ARC_STEAMWOVEN_SIZES` writes
`<prefix>-big-<tag>-strip-<name>-<look>-<state>.png`: the whole strip with each pane open, the panes' and the four big round buttons in three states, the slots, the lamp unlit and lit, and the counter with each picture; looks `original` (HD off) and `after`.

## Steamwoven button faces of the quantity pane (ARC-UI-5993)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/inventory/pane_faces.py --out DIR                     # about 1 s
python3 -B tools/hd_pack/hd_pack.py stage --plan DIR/plan.json --staging local/.../pack-out/interface-redraw-4x --fresh
"$SCHEM_PY" -B tools/steamwoven_ui/inventory/pane_faces.py --out DIR --staging local/.../pack-out/interface-redraw-4x
python3 -B tools/hd_pack/hd_pack.py refresh --installed local/.../pack-out/interface-redraw-4x --backup-root local/.../refresh-backups --task ARC-UI-5993
```

It writes nine frames for the HD pack (`done_big`, `cncl_big`, `sm_rightarrow`, three states each) with the importer's `plan.json` and masks, and the kit masters `plate.sm_rightarrow`, `_pressed` and `_hover` (84 x 84 px).
The third command lays the frames as they are over the importer's, which cuts a face to the original's outline cell by cell; the reader's `masked` rule allows one original pixel more, and a test holds the frames to it. The staging pack
then goes through `hd_pack.py plan` and `apply` ([HD pack](hd-pack.md)). Inputs: the census frames of arts 32, 33, 201 and 299. `ring_kit.py` passes the arrow by. Tests, in the venv: `python3 -B -m unittest tools.steamwoven_ui.inventory.test_pane_faces`.
[How it is built](../ui/steamwoven-interface-trd.md#asset-kit).

## Steamwoven marker faces of the map note (ARC-UI-6170)

```sh
"$SCHEM_PY" -B tools/steamwoven_ui/maps/marker_faces.py --local-root local/steamwoven-ui --out DIR     # six masters and marker_faces.json, about 20 s
```

It writes `plate.mmb_chest`, `plate.mmb_note` and `plate.mmb_skull`, at rest and `_pressed` (84 x 84 px), and prints how far each sign stands from the original's. Inputs: the census frames of arts 145, 146, 148 and 200, and what `ring_kit.py` draws the dome and the signs from;
that tool passes these six by. Tests, in the venv: `python3 -B -m unittest tools.steamwoven_ui.maps.test_marker_faces`. [How it is built](../ui/steamwoven-interface-trd.md#asset-kit).

## Steamwoven controls painted into a background (ARC-DEV-5356)

No window background of the kit may have a button, an arrow, a tab, a lens or socket ring or another brass fitting painted in ([TRD SWI-VER-12](../ui/steamwoven-interface-trd.md#verification)). The check lays every face of a window's controls (the kit's parts and the original's
frames of the local census) over the background at and up to 60 units round the control's place and names each one it finds. A ring is found by its shape (a band brighter than the ground on both sides of it, or all round its opening when it stands inside a bright rim, ARC-DEV-5891), a fitting by the kit's own part (ARC-UI-4407). It reads only the local kit, writes nothing, and takes 10 to 20 seconds;
`kit_check.py` runs it over the masters folder it checks, so a painted-in part fails the kit check too:

```sh
python3 -B tools/steamwoven_ui/checks/painted_controls.py                                                          # the installed kit's masters
python3 -B tools/steamwoven_ui/checks/painted_controls.py --masters <candidate masters> --backdrop backdrop.NAME   # a new background before its composite
```

It runs in the schematic tools' private venv. A new background or window needs a row in `BACKGROUNDS` and `WINDOWS` of the tool (a background with none fails, and so does one of whose controls no face is on disk; `backdrop.logbooks_side` has only the lens ring within reach); a finding with an open issue, or one the owner chose to keep, has a row in `KNOWN` and does not fail.
Result of 2026-12-24 (rings): the schematic background of #4338, rebuilt with the lens ring that had been pasted into it for a capture, fails with `hardware.lens_ring`; the installed one passes.
Result of 2026-12-23: the logbook's master from before #5350 fails with the right page arrow and all seven tabs, 40 to 41 units low; the installed 13 backgrounds pass, with one known finding, the world map's Travel button
([#5491](https://github.com/Simarglok/arcanum-steamwoven/issues/5491)), which the owner chose to keep on 2026-12-24 (ARC-UI-5491): the original's art 138 has it too.

## Opt-in capture, probe and report switches (ARC-DEV-3383)

Environment variables that tools, smoke parts and tests read and that no other page names (the dead-code audit
[#3381](../research/dead-code-audit-2026-11-26.md) found them). All are opt-in: unset, nothing changes. They are
debug and evidence aids for a run you start by hand (`./arcanum run -- ...`), not part of the normal checks. A name is a
checked list as of 2026-12-22: each is read by the code named, so none is dead; grep `GetEnvironmentVariable("NAME")` for
the exact semantics.

| Switch | Value | Read in | Effect |
| --- | --- | --- | --- |
| `ARC_AREA_*_CAPTURE` and `ARC_*_CAPTURE` (the smoke captures listed below) | a path (file, prefix or folder as the smoke part says) | the smoke part named in its comment | the smoke part saves its screenshot there; ignored paths only, the pictures are never committed |
| `ARC_AREA_*_PROBE` | `1` | `TerrainViewerSelfTest.cs` | an extra self-test probe: `ADMISSION`, `COMPOSITION`, `GRID` (the stage `AreaGrid` alone; every self-test runs it), `INDEX`, `NEAREST`, `OWNER`, `STABILITY`; `ARC_WORLD_MAIN_SETTINGS_PROBE` the same for the main settings |
| `ARC_AREA_REPORT`, `ARC_DEFERRED_CALL_REPORT`, `ARC_DESTROY_PATH_REPORT`, `ARC_DESTROY_POINT_REPORT`, `ARC_FOLLOWER_TELEPORT_REPORT`, `ARC_GROUP_FOCUS_REPORT`, `ARC_HELD_STATE_REPORT` | a file path | the area index/admission tests and the real-data census tests (`tests/Arcanum.World.Tests`) | the test writes its census or report there |
| `ARC_BUG_REPORT_CAPTURE` | a folder | `TerrainViewerBugReportSmokeParts.cs` | the bug-report smoke saves pictures of the report window there (open and after Send) and recursively copies the whole written report into it, overwriting files (the run's own folder is deleted at exit) |
| `ARC_SAVE_HD_VERIFY` | `1` (with `ARC_HD_PACK`) | save list and main menu smoke parts | the save window's part runs with the HD interface on, never persisted; `tools/local_dev/smoke.py` sets it itself in the complete HD checks (`HD_SWITCHES`) |
| `ARC_SMOKE_THROW_SEED` | an unsigned integer | `TerrainViewerAttackSmoke.cs` | the throw smoke's random seed instead of its fixed one |
| `ARC_STEAMWOVEN_FIT_WINDOW` | `0` | `TerrainViewerSteamwovenSmoke.cs` | skips the smoke's fit-the-window step |
| `ARC_WORLD_INPUT_TRACE` | `1` | `TerrainViewerWorldLifecycleTest.cs` | traces the input of the world lifecycle test |
| `ARC_DEV_206_LOG_ALL` | `1` | `src/Arcanum.Godot/Ai/TerrainViewerAi.cs` | the NPC tile-script log (ARC-DEV-206) prints every tile-script result, not only those where a script ran |
| `ARC_DEV203_CAPTURE` | a path prefix | `TerrainViewerFireOrderSmoke.cs` | saves the fire-order smoke's frames as `PREFIX-si<source>-f<frame>.png` (ARC-DEV-203, still read) |
| `RENDER006_CANDIDATE`, `RENDER006_HOST`, `RENDER006_TASK`, `RENDER006_HUMAN_ORACLE` | set by `tools/terrain-viewer/Godot/tools/world_validate.py`; the oracle is a private reference file you pass | the human-validation smoke parts | the candidate commit, host (`source` or `exported`) and task written into the validation record (ARC-RENDER-006, still used by `world_validate.py --kind human`) |
| `WORLD003_GRID_VALIDATE` | `1`, set by `world_validate.py --kind grid-original` for task `ARC-WORLD-003` | the world original-grid validation smoke parts | the original-grid validation run (ARC-WORLD-003, still used) |
| `ARC_IMAGE_ARCHIVE_QUIET` | `1` | `tools/steamwoven_ui/image_archive.py` | silences the temp-folder warning of the image archive (tests that compare stderr) |

The capture switches named `ARC_AI_5088_CAPTURE` (in `TerrainViewerInventoryItemsSmoke.cs`), `ARC_AREA_FOLLOW_CAPTURE_WORN`, `ARC_AREA_{BARTER_BET,BARTER_REFUSED,BARTER_TRADE,BODY_STYLES,DEADVISITOR,DIALOG,FIDGET,HD_TEXT,HERO_DOLL,HOVER,LOGBOOK_HD,LOOT,MAP_TRANSFER,OBJECT_ART,OPENABLE_ART,READING,SCHEMATIC,SCRIPT_EYE_CANDY,SLEEP,TRAIT,WEAPON,WEAPON_PANE,WORN_ART}_CAPTURE`,
`ARC_CRITTER_FALL_BLOOD_CAPTURE`, `ARC_EYE_LIGHT_CAPTURE`, `ARC_HD_GATE_CAPTURE` (read with `OS.GetEnvironment`), `ARC_SAVE_QUESTION_CAPTURE`,
`ARC_SUMMON_UNDEAD_CAPTURE`, `ARC_UI_MSGLOG_CAPTURE` and `ARC_WEAPON_HIT_CAPTURE` are each read by one smoke or test file (usually
named after them; grep the name) (`tools/terrain-viewer/Godot/TerrainViewer*Smoke*.cs`, `*Test.cs`); a new one is added to this table in the
PR that adds it.
