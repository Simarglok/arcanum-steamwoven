---
name: arc-checks
description: Which checks an Arcanum Steamwoven change needs and how to run and read them - build, .NET tests, data tests on the installed game, smoke stages, oracle, GitHub's run, mac-tests, verify-pr. Use before you run any test, smoke or build, when a check is red or looks green too easily, and when you must say what was tested.
---

# Check a change

Why each check exists: [delivery checks](../../../docs/workflow/tasks.md#delivery-checks),
[smoke scope](../../../docs/workflow/tasks.md#smoke-scope). Who merges, and so runs the last
section: `arc-finish` (a task that merges alone) or the joining worker of a group, stack or
[train](../../../docs/workflow/tasks.md#trains).

## Which checks

| The change | While you write and before the review | Final head, only by the one who merges |
| --- | --- | --- |
| Only `*.md` | `docs_check` | `docs_check`, `verify-pr` (it says whether the diff is docs-only) |
| Tools, scripts, launcher | the tool's own test modules, `docs_check` | GitHub, `mac-tests`, `verify-pr` |
| Code in `src/`, `tests/` | build, own tests, guard tests | the same, and the smoke `--auto` selects |
| A rule several callers share | also the whole test projects of the layers that call it, in one ticket, although GitHub runs them too | the same |
| Client or smoke code | also the build of the tools project | the same |
| What reads original data | also the data classes that read it | the same, and your data classes again; a change to a check or a rule that `data-checks` covers runs that class or all of `data-checks`, the joining worker all of it; nobody else runs it (`verify-pr` does not ask for it) |
| The hero's walking or clicks on the world | also `--stages map` and the windowed self-test | the same, both again |
| Camera, view, drawing | also the windowed self-test and the stage that shows it | the same |
| A function `./arcanum oracle --help` lists | also `./arcanum oracle --function ADDR`; commit its receipts | the same |

A visible change also needs its [composite](../../../docs/workflow/tasks.md#review-publication-and-merge).

## How to run

- Every `dotnet` and Godot command goes through `./arcanum run --kind dotnet|window|headless|quick|solo -- COMMAND`.
  `./arcanum smoke ...` queues itself: never put it inside `./arcanum run`. Python tests need no queue.
- One batched run at a time: build and tests in one ticket. Start nothing that a later head repeats anyway,
  except the full set before the merge turn ("The final head").
- From 03:00 to about 04:45 the night build has the queue
  ([schedule](../../../docs/workflow/packaging.md#daily-package-build-arc-dev-062)): queue nothing then.
- Wait with one blocking command, never a sleep loop. In Claude Code start it with `run_in_background` and
  `timeout: 7200000` (the wait in the queue counts) and end the turn. A run started elsewhere:
  `./arcanum queue --wait TICKET`.
- Change no file while a run compiles or tests this checkout, and start no second `dotnet` run in it.
- Do not hide the exit code behind `| tail`, `; echo` or `;`. Chain with `&&`; for a log use
  `COMMAND > LOG 2>&1; r=$?; tail -n 3 LOG; exit $r`.
- A chain of checks goes into a `bash` script: zsh does not split `$variable` into words. In a script use `grep`,
  not `rg` (it exists only in Claude's shell), absolute paths, and an end for every loop.
- Stop only processes you started, by their id: never `pkill` or `killall`. Never run `./arcanum package`,
  `./arcanum daily`, `./arcanum queue --playing` or `--not-playing`: they change what the owner plays with.
- A frame-time run is `--kind solo --take-focus` and needs the unlocked Mac
  ([solo runs](../../../docs/workflow/toolchain.md#solo-runs-arc-dev-3443)).

## While you write

1. Build and own tests, 1 to 3 minutes; ends in `PASS exit=0 ... log=PATH`:
   ```sh
   ./arcanum run --kind dotnet -- sh -c 'dotnet build -v q --nologo && dotnet test tests/<project> -v q --nologo --logger "console;verbosity=minimal" --filter "TestCategory!=RealData&FullyQualifiedName~<class>"'
   ```
   For a shared rule leave the `FullyQualifiedName` part out: fixtures of other features use it under names you will not guess.
2. Client or smoke code: the tests do not compile it, so build it too, about 30 s:
   ```sh
   ./arcanum run --kind dotnet -- dotnet build tools/terrain-viewer/Godot/Arcanum.TerrainViewer.Tools.csproj -v q --nologo
   ```
3. A test that guards something is seen red once: commit, plant the fault, run (red), restore the file from the commit, **build
   again**, run (green), and say so in the report. After a planted fault or a failed build `--no-build` tests the wrong code. Do it
   while no other run of this checkout is going. When auto mode refuses the step, stop there, tell the coordinator and work around nothing.
4. Tooling: `python3 -B tools/local_dev/run_tests.py MODULE...`, ends in `LOCAL_DEV TESTS PASS`. A new test module gets its
   place in `tools/local_dev/tooling_places.py`.

## Before the review

1. Write the records the change needs, in the same diff: coverage and ledger rows in
   [the task's own files](../../../docs/workflow/tasks.md#area-files-of-the-catalogue-matrix-and-ledger), registry rows,
   launcher docs, and, when a player can notice the change, the owner's check in
   [its own file](../../../docs/workflow/owner-checks.md#where-a-new-check-goes).
2. `git add` each new file by name (a script with its `.cs.uid`) and commit: the guard tests read tracked files only.
3. Guard tests, all four, under 2 minutes. GitHub or the merge turn finds these faults otherwise:
   ```sh
   python3 -B tools/docs_check.py                      # docs_check: 0 problem(s)
   python3 -B -m tools.local_dev.structure_check       # STRUCTURE ok ...; in a stack add the branch below as argument
   python3 -B -m unittest tools.local_dev.test_zone_origins tools.local_dev.test_entity_lookup_census tools.local_dev.test_smoke_waits   # OK
   ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.Session.Tests -v q --nologo --logger "console;verbosity=minimal" --filter "FullyQualifiedName~Verification|FullyQualifiedName~Architecture"
   ```
   `structure_check` does not see a missing row of `address-methods.csv`; the last command does. No comment begins with a task code.
4. Data tests: search `tests/` for the classes, files and object kinds of your diff and run the classes that would notice your change,
   by name, each ticket under 5 minutes, never all `RealData` of a project in one process. Set `DAT_ROOT` in the same
   shell call; without it the tests skip and the run still says PASS:
   ```sh
   export DAT_ROOT="$(python3 -B -c 'import os; from tools.local_dev.data_checks import data_root; print(data_root(os.environ))')"
   ./arcanum run --kind dotnet -- dotnet test tests/<project> -v q --nologo --logger "console;verbosity=minimal" --filter "TestCategory=RealData&(FullyQualifiedName~<class>|FullyQualifiedName~<class>)"
   ```
   A class that reads `ARC_AREA_*` or `ARC_CAVE_*` skips itself with `DAT_ROOT` alone: `python3 -B -m tools.local_dev.data_checks --area`.
   Other inputs: [opt-in original data](../../../docs/workflow/toolchain.md#opt-in-original-data).
5. Smoke stages that read what you changed: search `tools/terrain-viewer`, then
   `./arcanum smoke pr --stages A,B`; ends in `SMOKE PASS`. `--dry-run` shows the plan and refuses an unknown stage.
   When no stage reads your change, run none and say so.
   The windowed self-test is `./arcanum smoke self-test`, about 2 minutes; `--headless` compares no pixels.

## The final head

Only after the review's PASS: a later edit of a code file of the diff, a comment too, makes the smoke stale. Commit and push first.
The full set runs **before** the [merge turn](../../../docs/workflow/tasks.md#merge-turn), where a red check holds nobody up; **in** it a
smoke that passed is not run again.

| Command | Time | Good end | Before the turn, on the pushed head | In the turn, after the last merge of `main` |
| --- | --- | --- | --- | --- |
| `./arcanum smoke github-tests` | 7 to 10 min | `GITHUB-TESTS PASS <head>` | yes | yes |
| `./arcanum smoke mac-tests` | 1 min | `MAC-TESTS PASS` | yes | yes |
| `./arcanum smoke pr --auto` | 5 to 15 min | `SMOKE PASS` | yes; a click or walk change also `./arcanum smoke self-test` | no |
| `./arcanum smoke pr --auto --missing` | 0 to 15 min | `SMOKE PASS` | after a repair | yes: it runs exactly what `verify-pr` names as missing or stale, often nothing |
| `./arcanum smoke data-checks` | 3 to 14 min | `DATA-CHECKS PASS` | only when the change touches what it covers | no; such a change runs it again when the merge of `main` changed a file of its diff |
| `./arcanum smoke verify-pr` | seconds, runs nothing | `SMOKE verify-pr PASS` | no | last |

GitHub runs the root, viewer and tooling tests, the headless self-test and `docs_check` for each push of a branch named
`ARC-...` or `arc-...`: do not repeat them on the Mac. Only when it gives [no answer](../../../docs/workflow/toolchain.md#tests-on-github-arc-dev-5855):
`./arcanum smoke root-tests`, `viewer-tests`, `tooling-tests` and `self-test --headless`. The first two rows may run beside the smoke.

## Read the result

- **Green that is none.** `PASS exit=0` says only that the command ended well. Open the log your own run named (never the newest
  file, other lanes write there too) and read the numbers of passed and skipped tests: a filter that matches nothing passes, a
  skipped data test proves nothing. After you edited a smoke step, find its own PASS line. A background task's exit code is that of its last command.
- **Red.** Read the first error in the log. `known on main, not this PR` and a stage in the line
  `SMOKE red on main since SHA, #N` are not yours: name them with the issue in the PR, without a run on main. Everything else is, until
  the same check is red on a clean `origin/main`; then name it and [file it](../../../docs/workflow/tasks.md#backlog-in-github-issues).
- **Red by the dice.** The dice of a smoke are fixed for a head: a rerun rolls the same. Repair the stage. A quest scenario that
  turned red after a correct change: [try other seeds](../../../docs/workflow/quest-scenarios.md) on main and on your branch.
- **Rerun once** only what was cut off (sleep, timeout, `cancelled`) or has a cause outside of the change that
  [pitfalls](../../../docs/workflow/pitfalls.md#runs-and-their-results) names: a crash of the engine, the original game running, a connected gamepad.
- **Report** each check with its command, its commit and its result, and what you did not run and why.
