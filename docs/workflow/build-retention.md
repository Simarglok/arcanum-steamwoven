# Which builds may be deleted (ARC-DEV-028)

**Rule: never delete `artifacts/`, a build folder in it or a file of a build by hand** (Finder, `rm`, a disk
cleaner). Builds there are not plain caches: the launcher and every export read them. Remove builds only with
`./arcanum clean --apply`, which removes nothing protected. On 2026-10-18 `artifacts/` (29 GB) was emptied by hand
on the advice that the builds "can be rebuilt"; the launcher lost every current build, the export lost its size
measurement and the launch selection named a missing build, and ARC-DEV-026 had to add a first-export path and a
registry repair before anything could be exported again.

    ./arcanum clean            # dry run: every build, player package, worktree and build output with its class, size and reason; removes nothing
    ./arcanum clean --apply    # removes only DISPOSABLE and FAILED build payloads (the .app; manifests and evidence stay) and outdated player packages
    ./arcanum clean --json     # the same report as JSON (schema arcanum-clean-report-v1)

`./arcanum clean` is `tools/arcanum-local builds clean --checkout <main checkout>` (`tools/local_dev/clean.py`). It
reads the default local home (`~/Library/Application Support/Arcanum Steamwoven`) or `$ARCANUM_LOCAL_HOME`. It and
`./arcanum setup` write an untracked `artifacts/README-DO-NOT-DELETE.md` that points here.

## Classes

| Class | What | Why | What to do |
| --- | --- | --- | --- |
| Authority | The local home: `config-v1.json`, `build-registry-v1.json`, locks; owned homes under `local/*` (for example `local/gpad005-pr-home`); prune receipts and intents in a build folder | They record which build is current, selected, accepted, measured and pruned | Never delete. Fix records only with `tools/arcanum-local builds repair-registry` (ARC-DEV-026) |
| **Protected** build | In a configured artifact root: each task's `current.json`/`current-v2.json` and the build it names; every launch selection (even a stale one); accepted and rollback builds; the export measurement build (registry `measurements`) | The launcher picks its build by the current pointer and the selection (never by date); the export estimates its output as the largest verified current/accepted build plus 10% and its temporary space from the measurement build | Never delete. `clean` lists them as PROTECTED with the role |
| Keep | In a configured root: a build that is not registered (unless it is a proved failed export, below), partial, unreadable or unsafe; one being exported; a registered build in review (`open-review`, `unmerged`) or with lifecycle `accepted` that is no longer the accepted or rollback build; an `exported` build that no later current build of its task in the same root supersedes (for example the only build of an older task), or whose later current build does not verify; every build of a tool whose pointer, selection or registry record is unsafe or malformed | Its ownership or need is not proved | Keep. Owner decides case by case |
| **Disposable** build | A registered v2 build (lifecycle `exported`) that a current build of the same task in the same root supersedes: registered later, and its manifest, evidence and every payload file verify; a build already `retired` | Nothing reads it: the launcher and the export use the current build, which stays measurable | `./arcanum clean --apply` retires it and removes its `.app`; `manifest.json`, `evidence/` and a `payload-pruned-v1.json` receipt stay (PRUNED) |
| **Failed** export (ARC-DEV-3647) | A candidate of a known task that is not registered, not protected and has no `manifest.json` of any kind, and that proves a failed export which is over: the export endpoint's `evidence/export-preflight.json` names exactly this root, task, commit and tool, and either its `evidence/export-observation.json` names the same and says validation failed, or says it succeeded and the endpoint's [finalize failure record](#failed-in-finalize-arc-dev-3797) names the same too, or there is no observation and the machine restarted since the export started ([interrupted export](#interrupted-exports-arc-dev-3796)); where a record does not show how the failed step ended, that restart too ([end of the failed step](#end-of-the-failed-step-arc-dev-3939)); the folder holds only `.export-lease.lock`, `evidence/` and at most one `.app` of regular files and folders; no export holds the lease and no process names the folder in its command line | A failed export is never registered or launched, and its commit cannot be exported again; what it is worth is its evidence. A validated candidate without that record may be a finalized build whose manifest was removed by hand: it is KEEP | `./arcanum clean --apply` removes the `.app`; evidence and a `payload-pruned-v1.json` receipt stay (PRUNED). Without an `.app` it stays listed as FAILED. Anything not proved is KEEP with the reason |
| Not managed | Folders of `artifacts/` that are not a configured root of this home (an older layout such as `artifacts/builds`, a lab output such as `artifacts/audio-lab`), or a root of an owned home (`artifacts/gamepad-builds` of `local/gpad005-pr-home`); `artifacts/packages` when it is a link instead of a folder; unknown task folders in a configured root that is a folder of `artifacts/` | This home cannot prove what reads them; another home may treat them as current | Keep. Run `ARCANUM_LOCAL_HOME=<that home> ./arcanum clean` for an owned home; anything else only on the owner's word |
| Current package | In `artifacts/packages/<platform>/` (`macos`, `windows`, and `macos-profiling`, the [profiling package](packaging.md#profiling-package-arc-dev-3379)): the current build of `./arcanum package` (`Arcanum Steamwoven.app` with its disk image `Arcanum Steamwoven macOS Apple Silicon.dmg`, `Arcanum Steamwoven Windows x64.zip` or `Arcanum Steamwoven Profiling.app`) with its `BUILD.txt` and `README.md`; the last run's step logs `artifacts/packages/logs` (with the last `./arcanum daily` report in `logs/daily`, ARC-DEV-062) | The build a player gets now ([packaging](packaging.md)); the logs explain the last run | Never removed by `clean`. The next `./arcanum package` replaces them. The report shows the commit and date from `BUILD.txt` |
| **Disposable** package | `artifacts/packages/<platform>/previous/` (the build the current one replaced, with its disk image, `BUILD.txt` and `README.md`, and nothing else) and an `.incoming-<product>` left by an interrupted install, **only while the current package of that platform is there** (ARC-DEV-055) | Superseded: a package is rebuilt from any commit with `./arcanum package`, so no older package is kept (N = 0 previous builds) | `./arcanum clean --apply` removes them. Without a current package beside them, a `previous/` that holds anything else (an app started from it writes its bug reports there, ARC-DEV-051), links (also a linked `artifacts/`) and anything else in `artifacts/packages` are KEEP (owner decides) |
| Worktree | Every linked worktree of the repository (the main checkout is not listed): `.claude/worktrees/*` (Claude sessions), [Orca workspaces](orca.md#cleanup) and any other path, and `.worktrees/*` (the retired task board) | A session may still work in one; `.worktrees/` is empty now, the task board's branches stay as evidence ([AGENTS.md](../../AGENTS.md#task-authority)) | Report only. REMOVABLE means it is not locked, its branch is in `origin/main` (as of the last fetch; a fresh worktree with no commits of its own qualifies too) or `gh pr list --head BRANCH --state merged` shows a PR merged into `main` whose last commit is exactly HEAD (a squash merge; asked last, only for a worktree that is otherwise clean, and not again after one failed answer; without `gh`, offline, on an error or on any doubt the worktree stays KEEP), it has no uncommitted or untracked files (untracked Godot-made `*.uid` files do not count: the next import recreates them; a changed tracked one does) and no ignored files besides build outputs, `__pycache__`, the local Claude settings (`.claude/settings.json`, `.claude/settings.local.json`) and the rebuildable `local/original-oracle/venv` (any other file in the worktree's `local/`, and `research-private`, keep it); remove it with `git worktree remove PATH` once no thread works in it, and only on the owner's word. `.worktrees` stay. For an Orca workspace the [Orca cleanup](orca.md#cleanup) rules also apply |
| Regenerable | `bin/`, `obj/`, `TestResults/` next to a `.csproj` and `.godot/` next to a `project.godot` in `src`, `tests`, `tools`, `experiments` of the main checkout | The next build, test or editor import recreates them (offline restore needs the NuGet cache) | Report only. Delete only while no thread builds, exports or tests. In a task worktree (not the main checkout) `./arcanum tidy --apply` removes the ignored `bin/` and `obj/` (ARC-DEV-4427) |
| Outside the project | Time Machine local snapshots, `~/.cache/huggingface`, uv and pip caches, Godot editor caches | Not read by the launcher or the export | The owner's choice; not covered by this rule |

## Failed in finalize (ARC-DEV-3797)

A candidate whose validation succeeded and that has no `manifest.json` is not proof of a failure: a finalized build
whose manifest was removed by hand and whose registry record was dropped (`builds repair-registry`) looks the same.
So the export endpoint writes `evidence/export-finalize-failure.json` when finalize exits non-zero or cannot be run,
and `clean` classes such a candidate FAILED only with that record (and, for its processes, the
[end of the failed step](#end-of-the-failed-step-arc-dev-3939)).

Without it the candidate stays KEEP: the export started from a checkout without
ARC-DEV-3797, the endpoint was killed during finalize or could not write the record (a full disk), registration failed
after finalize without a manifest, or the manifest was removed by hand. The way out is the owner's word, never deleting
by hand: when the build is not needed and nothing from its export still runs, name it as the report does (repeatable):

```sh
./arcanum clean --finalize-failed ROOT:TASK:COMMIT           # dry run: it must now show FAILED
./arcanum clean --apply --finalize-failed ROOT:TASK:COMMIT   # and the rest of what --apply removes
```

The name replaces only the missing record: every other fact of a FAILED export (in the table above) is still
proved. A name that does not end up FAILED stops the whole run before anything is removed. The records then do not
show that finalize ended, so the name waits for a restart too (ARC-DEV-3939):

- the preflight recorded a boot session ([ARC-DEV-3796](#interrupted-exports-arc-dev-3796)): the machine must have
  restarted since the export started; until then, or when either id cannot be read, the candidate stays KEEP;
- the preflight has none (an export from a checkout without ARC-DEV-3796, or the id could not be read then): nothing
  could ever prove the end, so the owner's word alone decides, including that nothing from the export still runs.

## End of the failed step (ARC-DEV-3939)

The observation record alone does not prove that the export's processes ended: the endpoint writes it after validate
and before finalize, also when it is interrupted during validate while processes of the step live on. A record shows
the end only when the endpoint received an exit status from the step:

- validate failed: `validateExit` in the observation is an exit status from 1 to 127;
- finalize failed: `exitCode` in the finalize failure record is an exit status from 1 to 127, or `null` (finalize
  never ran, and validate had exited).

A step that exits by itself has waited for the steps it started (the export scripts run them in the foreground or
wait for them), so the records are taken to show that nothing of it writes into the candidate afterwards. They do not
show it after an interrupt (no status: `validateExit` is `null`, finalize leaves no record), for a step ended by a
signal (a negative status) or a shell reporting that for a process under it (128 and above), or in a record from a
checkout without ARC-DEV-3939 (no `validateExit`). Such a candidate stays KEEP until the machine has restarted since
the export started, proved by the boot session as for an interrupted export below; without a recorded boot session it
stays KEEP, also when named with `--finalize-failed` (a name stands only for a missing finalize record).

A gamepad export gate (`tools/local_dev/gamepad_export_gates.py`) runs its command in a process group of its own and
returns only when the whole group has ended, also after a time-out, a command killed by a signal or one that failed and
left processes running (a `dotnet publish`, a Godot run): what is left gets SIGTERM, then SIGKILL, and the gate waits
for the end without a limit. A stop signal to the gate runner ends the group first, without the grace on SIGINT
([ARC-DEV-4051](https://github.com/Simarglok/arcanum-steamwoven/issues/4051)).

Inside a queue run the runner also registers the gate's group beside the run's ticket
([ARC-DEV-4079](https://github.com/Simarglok/arcanum-steamwoven/issues/4079)). A runner killed with SIGKILL leaves
that record, and the queue stops the group (SIGTERM, SIGKILL after the grace) before the run's place is free: the
run's wrapper when its command ends, or, once the wrapper is gone, the next waiter as soon as it sees the runner gone.
The step still has no ordinary exit status when the signal reached it, and `clean` judges it as above.

Not covered:

- a process that leaves the gate's group (starts its own session or group): only the process check guards it;
- the gate's group of a runner killed between starting the command and registering it (a few milliseconds);
- a registered group that survives SIGKILL for longer than the queue waits, or whose leader has ended and that is first
  looked at long past the gate's budget, or again long after its stop began (after a restart its number may be someone
  else's): the queue gives it up;
- a wrapper or waiter from a checkout without ARC-DEV-4079: it does not read the records.

## Interrupted exports (ARC-DEV-3796)

An export that was killed, or stopped before its sampler wrote `evidence/export-observation.json`, leaves a lease file,
the preflight record and maybe an `.app`. A free lease and no process naming the folder do not prove that it is over:
only the endpoint holds the lease, its validate steps can outlive it (some in their own session) and not every one names
the candidate in its command line, so a later step could still write there. The proof is a restart of the machine, which
ends every one of them: the endpoint writes the id of the current boot (`sysctl kern.bootsessionuuid`) into its
preflight as `bootSession`, and `clean` classes the candidate FAILED (interrupted) only when the machine now reports
another id; the other facts of the class, the lease and the process check still apply.

These stay KEEP, and the owner decides case by case:

- the machine has not restarted since the export started (restart it, then run `./arcanum clean` again);
- the preflight has no `bootSession`: the export started from a checkout without ARC-DEV-3796, or the id could not be
  read then; nothing recorded can prove that it is over;
- the current boot id cannot be read;
- there is no preflight record: the export stopped before the endpoint wrote it, so it wrote no package either.

## What `--apply` does

Everything runs under one registry lock, so an export cannot register in between:

1. It reloads the configuration and registry and classifies again. If a viewer of an affected tool runs (the
   launcher's per-tool lock is held for the viewer's lifetime), it refuses before anything changes.
2. It runs `builds retire` for each superseded build (`retire` refuses any protected build) and saves the registry.
3. It plans and applies through the existing retention path (`builds plan` / `builds apply`, see
   [local workflow](local-development.md#retention-lifecycle)): before each removal apply rechecks the configuration and
   registry digests, every pointer (hash or absence), the selection, the manifest and payload identity, and refuses a
   build leased by the launcher or an export, or whose executable runs.
4. It removes only the `.app` payload and writes `payload-pruned-v1.json`; the next report lists the build as PRUNED,
   and a pruned build no longer counts as a surviving payload for the ARC-DEV-026 first export.
5. After the plan it removes the `.app` of each FAILED export (ARC-DEV-3647) the same way, proving every fact of its
   class again while it holds the candidate's export lease; the registry is not written for them. One that cannot be removed is
   named in the result and does not hold back the others; a removal that stops part-way leaves a candidate that still
   proves the same, and the next `clean --apply` finishes it.

Player packages (ARC-DEV-055) are removed first and on their own: they share no lock or lease with the builds, so a
running viewer does not hold them back. When something is disposable, `--apply` lists the processes once (`ps`): while the package builder runs
(`tools/local_dev/package.py` or `tools.local_dev.package` in a command line: an `./arcanum package` in the queue or
started directly) it removes no package, because the install step moves the current build into `previous/`; a
disposable package with a running process whose command line names a path under it (its app started from there) is
skipped and named. The check is by command line, so an app started through another spelling of the path is not seen:
close packaged apps first. Right before each removal the path is classified again (still DISPOSABLE, the current
package still there, not a link); a removal that fails stops with what was already removed. It removes nothing
outside `artifacts/packages` and never the current package.

If a recheck fails part-way, the builds already removed stay removed and the retired ones stay retired (a later
`clean --apply` finishes them); the result names both and the reason. Besides the disposable packages and the packages of FAILED exports, `--apply` never
touches unregistered builds, unmanaged folders, worktrees, regenerable outputs or anything outside the configured
artifact roots; it writes only the registry in the local home and the prune records in the builds. Close the viewers first.

## Freeing disk space

1. `./arcanum clean`, then `./arcanum clean --apply` for the DISPOSABLE total (builds and outdated player packages)
   and the FAILED export packages.
2. For owned homes under `local/`, the same with `ARCANUM_LOCAL_HOME=<home>`.
3. REMOVABLE worktrees and regenerable outputs from the report, with the owner's word, while no thread builds.
4. Outside the project (snapshots, model caches) as the owner decides.

## Worktree pile-up policy (ARC-DEV-3062)

Each worktree is a full checkout (about 370 MB with `bin/`, `obj/`, a virtual environment and generated files); in
2026-11 `.claude/worktrees` held 758 of them (261 GB). The policy is the chain below; it adds no automatic removal
(owner decision: a worktree is removed only on the owner's word and never while a thread works in it).

1. **At the end of every task** (Orca worker or Claude CLI session): after the PR merges, run
   `./arcanum tidy --apply --strict` in the worktree ([Orca cleanup](orca.md#cleanup)). It removes the regenerable
   ignored files (`bin/`, `obj/`, `.godot/`, `__pycache__/`, tool virtual environments), which is most of the size, and
   names what is left.
2. **Orca workspaces**: Orca's own rules may remove a merged, tidy workspace and a released worker's workspace (not
   guaranteed: a workspace still in use or holding ignored files stays); the coordinator releases settled workers
   ([Release](orca.md#cleanup)). A session never runs `orca worktree rm` unless the owner asks for it.
3. **Claude CLI sessions** (`claude --worktree`, `.claude/worktrees/*`): no cleanup runs by itself. The owner reads
   `./arcanum clean` (the Worktree rows: size, REMOVABLE or KEEP with the reason) and removes the REMOVABLE ones with
   `git worktree remove PATH`, with no thread working in them. Archive a session first if its transcript matters.
4. **Check size**: `du -sh .claude/worktrees` and the number of entries in it; more than about 40 Claude worktrees or
   60 GB there is the sign to run step 3 (Orca workspaces and the main checkout do not count toward it). Reference
   2026-12-22: `.claude/worktrees` empty, Orca workspaces 31 GB in 86 folders.

If builds were already deleted by hand: `tools/arcanum-local builds repair-registry` (dry run, then `--apply`) and the
ARC-DEV-026 first export ([local workflow](local-development.md#retention-lifecycle)).

Local data outside `artifacts/` (`local/`, Codex and Claude folders): [local project data](local-data.md) (ARC-DEV-4429): inventory, quarantine in `local/trash/`, retention rules.
