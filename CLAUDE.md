# CLAUDE.md — project guide for Claude sessions

This file is for Claude. The shared agent rules are [`AGENTS.md`](AGENTS.md),
imported below, and their detail is in `docs/workflow/`; a linked section holds
the detail and wins on wording. This file adds only what the rules do not say:
how Claude works here and what the project is.

@AGENTS.md

## 1. Claude here

- **Default role: developer.** Work only on the task the owner gives you. In
  Orca the session the owner starts is the coordinator instead
  ([coordinator and workers](docs/workflow/orca.md#coordinator-and-workers)).
- **Language.** Talk to the owner in Russian; repository text (docs, code,
  commits, PR titles and bodies) stays in English.
- **Models** ([token rules](docs/workflow/tasks.md#token-rules)): Opus with
  effort `low` by default; Opus with effort `medium` only for executable reading,
  executable audits and big or risky reviews, passed explicitly; the wide-search
  Explore subagent on Sonnet, called with `model: sonnet`
  ([lean orientation](docs/workflow/tasks.md#lean-orientation)); the Orca review
  worker runs on Codex ([review model](docs/workflow/tasks.md#review-model)).
- **Lessons.** After a caught or repeated mistake or a misleading instruction or
  tool, write it to memory ([lessons](docs/workflow/tasks.md#lessons)).
- **Claude Code configuration** (tracked): rules in `.claude/rules/`
  ([sessions without a coordinator](.claude/rules/claude-code-sessions.md), such
  as the CLI; [interface kit work](.claude/rules/steamwoven-kit.md)), skills in
  `.claude/skills/` (`/arc-task`, `/arc-finish`, `/arc-playtest-triage`,
  `/steamwoven-codex-images`) and subagents in `.claude/agents/`
  (`arc-reviewer`, `arc-exe-reader`, and for the HD epics `steamwoven-hd` and
  `steamwoven-look-reviewer`). `.claude/settings.json`,
  `.claude/settings.local.json` and `CLAUDE.local.md` are local and ignored;
  machine paths and personal notes go there or into local memory, never into git
  (a `CLAUDE.local.md` exists only in the checkout where it was made; local memory
  is shared by all worktrees).

## 2. The project

Arcanum Steamwoven: independent MIT C#/Godot 4 reimplementation of *Arcanum: Of
Steamworks and Magick Obscura* that reads the player's original data.
Research-first, every component deliberately **bounded**; not a playable game
yet. Current state: the component catalogue
[`docs/project/status.md`](docs/project/status.md).

- Toolchain: .NET SDK 10.0.405 (`global.json`, no roll-forward; own folder, [which one](docs/workflow/toolchain.md#the-sdk-folder-of-a-checkout-arc-dev-3775)), net10.0,
  `TreatWarningsAsErrors`, central package versions + lock files
  (`restore --locked-mode`), MSTest; Godot **4.7.2 .NET** through the
  `godot_canonical` wrapper ([toolchain](docs/workflow/toolchain.md)).
- Root checks: the block in
  [AGENTS.md, Implementation and evidence](AGENTS.md#implementation-and-evidence)
  ([root check set](docs/workflow/toolchain.md#all-launcher-tests-in-one-command-arc-dev-1565-arc-dev-2225)).
  The root solution builds the game client, `Arcanum.Input` and the tool code library, and
  leaves out the viewer's tool project and tests, research probes and labs (own
  commands in the toolchain doc). Real-data tests are opt-in by env vars (`DAT_ROOT`, `ARCANUM_*`,
  `ARC_AREA_*`, `ARC_CAVE_*`) and categories (`RealData`,
  `DlgRealData`)
  ([opt-in original data](docs/workflow/toolchain.md#opt-in-original-data)).
- Code: `src/` holds `Arcanum.Data`, `Arcanum.Simulation`,
  `Arcanum.Scripting`, `Arcanum.Presentation` (the client's Godot-free window
  models, art and layout data and the headless quest kit, above World), `Arcanum.Input`,
  `Arcanum.Session` (the one game-session owner), `Arcanum.World` (the Godot-free world runtime, GQ6; the record resolver first), `Arcanum.Executable` (the
  x86 interpreter of the player's `Arcanum.exe`) and `Arcanum.Godot` (the game
  client, assembly `Arcanum.TerrainViewer`);
  Data/Simulation/Scripting/Session/World/Executable stay Godot-independent. `tools/` holds the
  terrain viewer's tool project (smoke, probes, self-test, HD review) and tool code, `terrain-inspect`, research probes and
  the local export/lease/retention authority (`arcanum-local`, `local_dev`);
  labs live in `experiments/`.
- Launcher: `./arcanum` wraps `tools/arcanum-local`; `./arcanum package mac|win` builds the player's
  alpha from a fresh `origin/main` into `artifacts/packages/macos|windows` ([packaging](docs/workflow/packaging.md)).
  What may be deleted there: [build retention](docs/workflow/build-retention.md).
- HD: a pack ([format](docs/formats/hd-pack.md)) is local, built from the
  player's own installation or imported from another of the player's devices,
  and never distributed. Build/import tooling ARC-DEV-003 is deferred by the
  owner. Storage, staging build, diff-only update, backup, rollback and the
  iCloud copy of the installed pack: [`docs/workflow/hd-pack.md`](docs/workflow/hd-pack.md)
  (`tools/hd_pack/hd_pack.py`, `--dry-run` first); never replace the installed
  pack folder or run `local/res095/tools/rebuild_hd.sh`.
- Hard rules: the content rules of
  [AGENTS.md](AGENTS.md#implementation-and-evidence) (no original or derived game
  content, secrets or personal paths in git; one app-icon exception). `toolkit/`,
  `artifacts/`, `local/` and `research-private/` are ignored.
- Style: dense, defensive, immutable records; explicit limits/options objects;
  typed failure results instead of exceptions at runtime boundaries; docs state
  scope and "NOT READY" boundaries precisely.

## 3. Truth hierarchy

1. **Code and git history** (prefer `origin/main`, §4).
2. Repo docs: the component catalogue `docs/project/status.md` and the coverage
   matrix `docs/requirements/coverage.md` (indexes; rows in their area folders),
   contracts under `docs/world`, `docs/scripting`, `docs/rendering`,
   `docs/formats`, research under `docs/research`, owner decisions in
   `docs/architecture/decisions.md`.
3. For how the **original game** behaves, the retail 1.0.7.4 `Arcanum.exe` is
   the only reference, read from the exports in `research-private/` first
   ([AGENTS.md](AGENTS.md#implementation-and-evidence),
   [original executable check](docs/research/original-executable-check.md),
   [plan](docs/research/original-oracle-research.md)). What each export holds:
   `research-private/ghidra-export/README.txt`,
   [text export](docs/workflow/toolchain.md#ghidra-text-export-arc-dev-377),
   [beyond the decompiled C](docs/workflow/toolchain.md#exe-exports-beyond-the-decompiled-c-arc-dev-379),
   [derived extras](docs/workflow/toolchain.md#exe-exports-derived-extras-arc-dev-385).
4. Obsidian vault "Arcanum Steamwoven" — Russian research/decision notes from
   2026-09-19..21. **Stale**: it predates all code. Use for intent/decisions
   (DEC-001..020, provenance policy), never for implementation status.

## 4. Repositories and git state

- Remote `https://github.com/Simarglok/arcanum-steamwoven`. The owner's local
  checkout often lags `origin/main`: fetch first and branch from `origin/main`,
  or read `git show origin/main:<path>`.
- `.worktrees/` and the `arcanum-steamwoven/t_<id>-arc-*` branches are evidence
  left from the retired task board: don't modify or delete them, except the one
  worktree your task explicitly names.

## 5. Where the rules live

- `AGENTS.md` — agent rules: task authority and readiness, implementation and
  evidence, GitHub identity, delivery.
- `docs/workflow/tasks.md` — task authority, worktrees, Definition of Ready,
  token rules, functional requirements, evidence levels and storage, review,
  merge and delivery checks.
- `docs/workflow/task-naming.md` — codes, type registry, names.
- `docs/workflow/orca.md` — sessions run from Orca: workspace and branch, status
  card, coordinator and workers, cleanup.
- `docs/workflow/pitfalls.md` — lessons about merges, runs, measurements and
  the shell.
- `docs/workflow/owner-checks.md` — the owner's checks and feedback triage.
- `docs/workflow/hd-pack.md` — the player's HD pack: where it lives, staging,
  diff-only update, backup, rollback, iCloud copy.
- `docs/workflow/toolchain.md` — versions, `godot_canonical`, launch check and
  queue, lab, export and oracle commands, opt-in real data.
- `docs/project/status.md` (catalogue) and `docs/requirements/coverage.md`
  (status of every functional requirement, checked when creating a task and
  updated in the PR that changes it); both, and the verification ledger, keep
  their full rows in area files
  ([area files](docs/workflow/tasks.md#area-files-of-the-catalogue-matrix-and-ledger)).
- `docs/architecture/decisions.md` (owner decisions), `docs/research/method.md`
  (research method and provenance),
  `docs/research/original-executable-check.md` (original behaviour).
