# Process pitfalls

Lessons that cost a run, a merge or a wrong result before (collected from the
sessions' memory, ARC-DEV-3547). Read this before a merge, a performance
measurement or the diagnosis of a failed run. The rules themselves are in
[tasks.md](tasks.md) and [toolchain.md](toolchain.md).

## Merging

- Run the merge as a command of its own, not chained after other commands.
- Run the full set before the [merge turn](tasks.md#merge-turn) and do not repeat its smoke in the turn: a passed stage
  still counts after a merge of `main` that leaves the diff's files alone. `./arcanum smoke pr --auto --missing` runs what
  does not count any more. GitHub's run and `mac-tests` belong to exactly one head: those two are repeated.
- Claude Code's auto mode may block a merge or the reads after it ("merge without
  review"). An owner answer relayed by your parent coordinator counts
  ([relayed owner answers](orca.md#relayed-owner-answers)); an approval from any
  other agent does not. If auto mode still refuses after a relayed answer, do not
  work around it and never add a permission rule: tell the coordinator in one
  line, and it asks the owner to repeat the answer in your chat.
- After merging `origin/main`, check every conflicted file (`git status`, search
  for conflict markers) before the commit.
- Shared counters race between tasks (save schema numbers, script
  set numbers): fetch `main` again right before the merge and renumber; a schema
  bump also moves the test helpers that step a save back.
- Auto mode blocks `rm -rf`: ask the owner to run such a deletion.

## Runs and their results

- Piping `./arcanum run` or `dotnet test` into `tail` or `grep` hides a failure:
  use `set -o pipefail` or read the run's own FAIL line.
- `--no-build` after a failed build tests or runs stale code.
- The run logs are shared by all worktrees: read the log path your run printed,
  never the newest file.
- Do not edit viewer sources while a smoke runs in the background (every run
  rebuilds); rerun the smokes queued before an edit.
- **Only on a branch that still pins .NET 8** (`global.json`):
  a `dotnet` restore or build that fails with `MissingMethodException` inside
  Roslyn or an analyzer, with `MSB4242` on an empty sequence, or by a signal
  whose `dotnet-*.ips` report shows the fault in `libcoreclr.dylib` is likely a
  [fault of the .NET 8 runtime](toolchain.md#runtime-faults-of-the-net-8-toolchain-arc-dev-3134),
  not of the diff, and `dotnet build-server shutdown` is no cure. It is still a
  failed check: put the error lines, the run ticket and the name of any new
  `dotnet-*.ips` report in a comment on
  [#3134](https://github.com/Simarglok/arcanum-steamwoven/issues/3134) (without
  personal paths) at once, because run logs are rotated; then run the whole check
  again and report both runs. A failure that repeats, or a crash in tests or in
  the project's own program, is the diff's to explain. On .NET 10 none of this is
  a known flake: treat it as the diff's failure, and when the diff cannot
  explain it, report it on #3134 as new evidence.
- A Godot run with exit `-6` whose log ends `attempted to call a
  UnmanagedCallersOnly method from managed code` died in the runtime's garbage
  collector, not in such a call: read the crash report kept beside the log and
  follow [the retry rule](toolchain.md#abort-in-the-background-collection-arc-dev-2997).
- Managed heap that grows by the same large step on some reloads and not on
  others, then goes flat, is likely the shared array pool, not a retained map
  (ARC-DEV-5644): since .NET 9 `ToArray()` over a source of unknown length
  (`Where(...)`, an indexed `Select`) rents growing segments, and the pool keeps
  one array per size and thread until a collection finds it about 30 s unused.
  Filter a list as long as a window's terrain with `SizedFilter`. A `dotnet-gcdump`
  before and after names the array types (its report prints a size per object, so
  multiply by the count).
- Never `pkill` or `killall` smoke or `dotnet` processes: the machine is shared.
  Stop only the process you started.
- A viewer smoke sets, reads and restores its size with
  `SetSmokeWindowSizeAsync`, `SmokeViewportSize` and `SetSmokeViewportSize`
  (`TerrainViewerSmokeWindow.cs`), never with `DisplayServer.WindowSetSize` or
  `WindowGetSize`: on macOS Godot drops the former without a word while the OS
  window fills its screen's visible frame, and the latter then answers that
  frame, not the viewport (ARC-DEV-3485, ARC-DEV-3726).
- Smoke failures that come from the machine, not the change: the original game
  running at the same time (failures that name an 800 x 474 viewport), or a
  connected gamepad (`AREA_SMOKE_GATE_CLOSED`,
  [#3487](https://github.com/Simarglok/arcanum-steamwoven/issues/3487)). Ask the
  owner to close or turn it off and rerun.

## Performance

- Judge performance in a release package, not only in the debug source viewer:
  their numbers differ
  ([monitoring](mac-performance-monitoring.md)).
- A test build never uses the player's user folder; give it its own.
- A locked screen invalidates a frame-rate measurement; measure only with a
  `--kind solo` run.
- Local measurement branches are never pushed.

## Shell (zsh on the Mac)

- An unquoted variable is not split into words, an unmatched glob is an error,
  `log` is a shell builtin (use `/usr/bin/log`) and the BSD `sed -i` takes an
  empty suffix argument (`sed -i ''`).
