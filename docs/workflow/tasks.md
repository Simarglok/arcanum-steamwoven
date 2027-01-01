# Task workflow

Project: **Arcanum Steamwoven**, repository `Simarglok/arcanum-steamwoven`.

## Task authority

Work starts only from an explicit request by the owner: a direct instruction, a
Claude project thread, or a named `ARC-*` work item. The request, or the task
contract written from it, defines the code and title, context, goal, allowed
scope, sources and provenance, dependencies, acceptance criteria, checks,
documentation deliverables and publication authority. Record base, head,
workspace and reviewer findings at handoff. Repository documents govern implementation;
Obsidian holds research and discussions; the [missing systems plan](../project/missing-systems-plan.md) and
[vision](../project/vision.md) explain sequencing. None of them creates,
prioritizes or dispatches work; neither does an issue of the [backlog](#backlog-in-github-issues)
until it is launched in a thread on the owner's request (directly, or through
the coordinator at the owner's request). Do not queue the
whole product vision or start tasks as a side effect of project setup.

Continue from the [merged component catalogue](../project/status.md) and current
`origin/main`, not from a document's dated snapshot. Every work item has a code
under the [task naming policy](task-naming.md).

### One task per thread

Owner decision 2026-10-21: one Claude thread, and its session, works on exactly
one `ARC-*` code. When that code's PR merges, is handed to the owner for review,
or the owner cancels the code, the session posts its report, writes a handoff of
at most 40 lines for the next item and ends. The handoff holds the handoff
record above (base, head, workspace, reviewer findings) plus the next item
(its issue `#N` for work from the [backlog](#backlog-in-github-issues), else its
plan row verbatim), decisions taken, branch and open questions; it goes to the
project's coordinator thread, which keeps the queue of follow-up work. The next code starts in a new
thread with a fresh session from that handoff; a thread does not take a second
code (only the worker that joins a [group, stack](#groups-and-stacks-of-game-tasks) or [train](#trains) carries several), even a small fix found on the way, which goes back to the coordinator
thread. Inside one task, do not clear or restart the context while it is still
needed for correctness (part of the same decision).

Sessions compact their context at 500k tokens: `autoCompactWindow` is 500000
(ARC-DEV-058, owner decision 2026-10-29). `.claude/settings.json` holds it as a
local, untracked and ignored file of each checkout (ARC-DEV-1342, owner
decision 2026-11-12). A new worktree gets a copy of the main checkout's file
through `.worktreeinclude` ([Orca workspaces](orca.md#the-workspace-is-the-worktree));
a new checkout creates it by hand. Keep the
handoff record current in the thread's checklist, together with the branch,
changed files and checks run, so a compaction keeps it.

Why: a session carried across codes re-reads every earlier task's history on
each step. The token audit of 2026-10-21 found lane sessions living 3.5 to 5
days across 13 to 25 codes at a median context of about 550 thousand tokens.

### Worktrees

Owner rule (mandatory): every session that changes code works only in its own
git worktree, on its own branch from a fresh `origin/main` (or the branch the
task names).

- Never edit, build, stage or run git write commands in the owner's main
  checkout: it is the owner's and stays clean. Reading its `research-private/`
  is fine. The only writes there are the ones a workflow page prescribes into
  ignored folders (the [image archive](#review-publication-and-merge), the run
  queue and owner QA data, packages under `artifacts/`).
- Check `pwd` before every edit, build or git command. Own changes found in the
  main checkout are moved into the worktree at once and the main checkout is
  restored.
- Claude Code CLI starts one with `claude --worktree <name>` (under the ignored
  `.claude/worktrees/`, on a branch `worktree-<name>`; switch to the task branch
  before the first commit), or `git worktree add .claude/worktrees/<name> -b
  <branch> origin/main`.
- A session started from Orca works in its Orca workspace, which is such a
  worktree ([Orca workspaces](orca.md)).
- A worktree has no `local/`, `research-private/` or `artifacts/` of its own.
  Remove another worktree only on the owner's word and never while a session
  works in it.

### Backlog in GitHub Issues

Owner decision 2026-11-12 (ARC-DEV-409): everything planned and not yet started
is an issue of `Simarglok/arcanum-steamwoven`; the issue number is the task
code ([naming](task-naming.md#codes-from-2026-11-12-the-issue-number)).

- **What is where.** The open issues are the queue of unstarted work. Documents
  (`open-bugs.md`, `owner-recheck-list.md`, the audits, `missing-systems-plan`,
  `function-audit-plan`, the coverage rows) keep the research, evidence and
  status; when one lists pending work that has an issue, it links `#N` and does
  not repeat the plan. New unstarted work is an issue, not a new list row.
  An owner check is a row with the id `ARC-TYPE-NNN#k` ([format](owner-checks.md));
  a PR that changes owner-visible behaviour adds its rows in the same PR, in a new
  file of its own, `docs/project/owner-rechecks/<code>.md`
  ([where](owner-checks.md#where-a-new-check-goes)), never in the old list.
- **Mandatory: file the issue when a need is found** (owner rule 2026-11-12).
  Whenever a need for work comes up (a leftover part of the task, a gap or bug
  found on the way, a follow-up, a review finding that is not fixed in the PR),
  the thread or coordinator that found it creates a GitHub issue for it right
  away, with the usual labels and without asking the owner (the owner's standing
  permission to create and label issues), and reports the new issue numbers.
  A need only named in a report, a PR text or a document is not recorded.
- **One issue is one work item**: the form `.github/ISSUE_TEMPLATE/task.yml`
  has the headings `Goal` (one result, one PR), `Requirements` (FR ids or
  groups, [functional requirements](#functional-requirements)), `Components` (at
  most three), `Acceptance criteria` (draft `AC1`..`AC8`, a `Human gates` line),
  `Blocked by` and `Sources and docs`. An issue made with `gh issue create
  --body-file` uses the same headings. The criteria are fixed when work starts
  ([Definition of Ready](#definition-of-ready)).
- **Labels** (a personal repository has no issue types or custom fields):
  `type:*` (one, the code's type: `res`, `data`, `render`, `world`, `input`,
  `gpad`, `ui`, `script`, `dev`, `ai`, `combat`, `skills`, `magic`,
  `technology`), `area:*` (the FR group of the coverage matrix, one or more),
  `status:*` (one of `ready`: open, no open blocker, nobody working on it;
  `blocked`: waits for its blockers; `in-progress`: a thread, branch or PR works
  on it; `in-review`: the PR waits for the owner; the label is a cache, the
  coordinator rechecks blockers and `gh issue view` at launch, and a closed
  issue's `status:*` is ignored), `epic` (a parent issue of slices, never a task;
  it carries no `status:*`, ARC-DEV-3719), `bug` (the open-bugs rule keeps the original-bug
  classification in the body), `owner-decision` (a decision of the owner comes
  first; ask through the coordinator's decision card) and `recheck` (an owner
  recheck or an item with no trace in the repository; the body asks for a
  repeatable case).
- **Parent epic** (ARC-DEV-4030): whoever files an issue (task worker, review
  worker, coordinator, automation) sets its parent epic in the same step
  (`gh issue create --parent E`; with a tool that cannot, the sub-issue call right
  after), or names in the issue, under `Sources and docs`, why none fits. The
  parent is an open issue labelled `epic` that fits the new work's topic, never a
  task issue, the one the need was found in included (name that one in the body).
  `gh issue list --label epic --limit 100` lists them.
  GitHub takes at most 100 sub-issues per parent: for a full epic (#3523) take
  another open epic that fits, its sub-epic first.
  No open issue stays under a closed epic: it moves to an open epic of its topic
  or to a continuation epic, which names the closed one in its title
  (`continuation of #X`) and a body line `Continuation of #X` (owner decision
  2026-12-08; the nightly [backlog walk](orca.md#backlog-walk) does this for what
  is left over and may create that epic).
- **Dependencies** are GitHub relations, not only text:
  `gh issue edit N --add-blocked-by M` (needs a gh with `--add-blocked-by`, 2.103 is checked, on the owner's Mac). A
  cloud session (older `gh`, the GitHub MCP has no tool for it) sets the same
  relation with the REST call `gh api -X POST repos/Simarglok/arcanum-steamwoven/issues/N/dependencies/blocked_by -F issue_id=<database id of M>`
  (the `id` field of `gh api repos/.../issues/M`, not its number; checked from a
  cloud session on 2026-11-11), and also writes `Blocked by` in the body. A blocked issue has `status:blocked`; the thread that
  merges a blocker lists the issues it unblocks in its report, and the
  coordinator moves them to `status:ready` (the nightly
  [backlog walk](orca.md#backlog-walk) does the same for one it finds left over,
  and also repairs missing labels and parent epics, closes issues a merge
  resolved, returns abandoned work to `ready` and turns text blockers into
  relations; it leaves a written reason and anything in doubt alone). An epic is a parent issue
  (`--parent`, label `epic`) of its slices; the parent carries no code of its own
  and no PR.
- **Life of an issue.** The coordinator creates it (labels `type:*`, `area:*`,
  `status:*`; the form cannot set labels), hands out the code and launches a
  thread on the owner's request; a direct owner request in a thread gets its
  issue from the coordinator before work starts, and a session without `gh`
  asks the coordinator for it. A session with no project coordinator (Claude
  Code CLI, started by the owner) does these steps itself for the owner's direct
  request ([sessions](../../.claude/rules/claude-code-sessions.md)); the thread sets
  `status:in-progress`, opens one PR whose body says `Closes #N`, and merging
  closes the issue. A cancelled, stale or duplicate issue is closed as not
  planned with a comment saying why. Work already running when the backlog was
  created (a thread, branch or PR) was not imported and keeps its old code.
- **Finding work**: `gh issue list --label status:ready --label type:ui` (epics are not listed:
  they carry no `status:*`);
  `gh issue view N`. Project boards are not used (they cannot be written from
  a cloud session and labels are enough).

### Small search and read output

Owner decision 2026-10-27 (ARC-DEV-035): every tool output stays in the
session's context and is re-read on each later step, so search and reading
output is kept small.

- Search for files first, then lines: list matching files or counts
  (`rg -l` or `rg -c`; `grep -l` or `grep -c` where `rg` is missing), then show
  only the lines needed: `rg -n -m 20 PATTERN FILES | cut -c1-200`.
- Read files in ranges of at most 120 lines (`sed -n 'A,Bp'`, or the read
  tool's offset and limit); never `cat` a whole source file or document.
- Never read a saved large tool output whole; grep it for what you need.
- The component catalogue, the coverage matrix and the verification ledger
  are split by area ([area files](#area-files-of-the-catalogue-matrix-and-ledger)):
  find the row or the requirement's page in the folder, grep only what you need
  and cut it (`| cut -c1-300`); some run to thousands of characters.
- Subagents (executable readers, reviewers) get the diff or exact file ranges
  and a short brief (a reader gets the address and the export path, not the
  whole export); they never read a catalogue, matrix or ledger file whole.

Why: in the token audit of 2026-10-21, search and read output (`grep`, `find`,
`sed`, `cat`) was the largest share of re-read tokens in the three audited
lanes (about 75 to 150 million cache-read tokens each), and saved tool outputs of
32 to 48 KB were read whole and re-read about 390 times. Godot, launcher and
`dotnet` output follow [quiet run output](#quiet-run-output).

### Area files of the catalogue, matrix and ledger

Owner decision 2026-10-27 (ARC-DEV-038, token audit item 5): the three shared
records are split by area, so a lane reads and edits only its own area and
lanes in different areas do not conflict. Since ARC-DEV-6036 a task that adds to
the matrix or the ledger writes a file of its own, so two lanes in one area do not
conflict either.

| Record | Index (small, shared) | Area files (full rows) |
| --- | --- | --- |
| [Component catalogue](../project/status.md) | audit note, one line per component (name, area, first task codes), credited verification, maintenance rule | `docs/project/status/<area>.md`: the full "Implemented components" and "Merged research" rows of the area |
| [Coverage matrix](../requirements/coverage.md) | status scale, areas and the command that counts the statuses | `docs/requirements/coverage/<FR code>.md`: one page per requirement; `<FR code>.<task code>.md`: what a later task added |
| [Verification ledger](../research/original-verification-ledger.md) | inputs and method, verdicts, one line per section with its row IDs, decisions to revisit, second reading, not checked | `docs/research/ledger/<area>.md`: the sections up to ARC-DEV-6036; `docs/research/ledger/<task code>.md`: the rows of a later task |

- Find a row by name, task code, requirement code or row ID in the area folder,
  for example `cut -c1-300 docs/requirements/coverage/FR-WORLD-013*.md`,
  `grep -n "^| WT3 " docs/research/ledger/*.md | cut -c1-300` or
  `grep -n "ARC-MAGIC-004" docs/project/status/*.md | cut -c1-300`.
- Correct a row, statement or status where it stands. A new component adds its
  full row to the area file and one line to the index of the catalogue. New
  coverage statements and new ledger rows go into the task's own file, with no
  line in an index: [the form of a coverage file](../requirements/coverage.md#sections),
  [of a ledger file](../research/original-verification-ledger.md#areas).
- A new area file is made only when no area fits; it gets the same header as its
  neighbours and a link from its index.
- Links to a row's section point at the area file
  (`../research/ledger/magic.md#spell-book-arc-magic-004`); old links to the
  index's section anchors still resolve through the index.

### Fewer steps

Owner decision 2026-10-27 (ARC-DEV-036): every step re-reads the whole session
context, so a task takes as few steps as its work allows.

- Put independent tool calls in one response: reads, searches and checks that
  do not depend on each other's results go out together, not one per step.
- Update the thread's progress checklist only when a step changes state, and
  in the same response as other work, never as a step of its own.
- Coordinator: send a running lane only what needs action from it; batch
  messages that are for information only.

Why: in the token audit of 2026-10-21, lanes made about one tool call per step,
status (progress-checklist) and no-reply calls were 12 to 21 percent of all
steps (about 220 such calls per audited lane), and each lane received 16 to 23 coordinator messages,
many for information only.

### Lean orientation

Owner decision 2026-10-29 (ARC-DEV-057, token audit of 2026-10-29, item 3):
orientation does not fill the main context with search output.

- Look the behaviour up in [where is what](../architecture/where-is-what.md)
  first; then the entry files, types and docs the brief names.
- A search wider than a few files goes to one Explore subagent on
  Claude Sonnet (owner decision 2026-12-22, ARC-DEV-5354), with a narrow
  question. Pass `model: sonnet` in the call: without it the subagent takes
  another model. It returns at most 40
  lines: paths, line ranges and the answer, never file dumps. Read the ranges
  yourself only where you edit or cite them.

Why: in the token audit of 2026-10-29, re-read search and reading output was 22
percent of the week's cache-read tokens (about 62 searches and 20 reads per
session), and the [small search and read output](#small-search-and-read-output)
rule made no visible difference: per-call output was already small, the count is
the cost.

### Review model

Every independent review and re-review runs on Claude Opus, except that of a task about the look of the interface, which runs
on Codex (owner decisions 2026-12-26 and 2027-01-01, [decisions](../architecture/decisions.md)):

- Effort `low`; effort `medium` for a diff over about 800 changed lines, or one that changes original-game
  mechanics, the save schema or threading.
- In Orca it is a [review worker](orca.md#review-worker). A session without Orca uses the `arc-reviewer` subagent, whose
  definition sets Opus effort `low`; for the big or risky cases the call passes `effort: medium`, which overrides the
  definition.
- **The look of the interface**: one Codex [review worker](orca.md#review-worker) on `gpt-6.3-astra` instead of the Claude one, not
  beside it; effort `medium`, `high` for a diff over about 800 changed lines. It reads the exact diff and looks at the pictures
  (the composite, stills at 1920x1080 and 1280x800, both themes) against the prototype and the table of colour roles that the task's spec names. The check
  of a composite by `steamwoven-look-reviewer` before it goes to the owner is another thing and stays. Claude Opus
  takes it as above when the diff changes original-game mechanics, the save schema or threading (effort `medium`), when the Codex
  `status` is not `ok` or over 80 % of its weekly limit is used ([usage check](orca.md#starting-workers)), and in a session
  without Orca. Code is still written by Claude only.
- Readings of the original executable stay on Opus, effort `medium`.
  `arc-exe-reader` sets no effort and takes the caller's, so a session at `low`
  passes `effort: medium` in the call.

Why: in the token audit of 2026-10-29, reviews were 8 percent of the week's
cache-read tokens (146 review subagents), all of them on Opus.

### Token rules

Owner decision 2026-11-14 (ARC-DEV-1982): cost is the context size times the
number of steps, so a thread keeps both small. This section gathers the rules
not stated elsewhere; the others are
[small search and read output](#small-search-and-read-output),
[fewer steps](#fewer-steps), [lean orientation](#lean-orientation) and
[review model](#review-model).

- **Model.** Claude Opus effort `low` by default (owner decision 2026-12-22,
  ARC-DEV-5348; before it Claude Sonnet). Opus effort `medium`, the model's own
  default, for reading the original executable, executable audits and big or
  risky reviews (thresholds in the
  [review model](#review-model)). Any other task that needs more gets `medium` or
  `high`: the coordinator picks the level for the task when it starts the worker.
  Owner decision 2026-12-25, word for word: "Где надо смело запускай Opus 5.6 с
  высоким effort (точный уровень подбирай под задачу)" ("Where it is needed, feel
  free to run Opus 5.6 with high effort; pick the exact level for the task"). The wide-search subagent runs on Claude Sonnet:
  pass `model: sonnet` in the call ([lean orientation](#lean-orientation)). Every start or call names the effort: a
  subagent whose definition has none takes its caller's.
- **One thread, one issue.** The thread ends as
  [one task per thread](#one-task-per-thread) says (merge, owner review or
  cancel), at once and without further work. Anything found on the way is a new
  issue, filed at once ([backlog](#backlog-in-github-issues)); its work goes
  through the coordinator to a new thread, never "while I'm here".
- **Audit slices** of the original executable hold at most 15 to 20 functions
  each.
- **Recon and executable reading in a subagent.** A wide code search follows
  [lean orientation](#lean-orientation) (Claude Sonnet, called with `model: sonnet`, at most 40 lines back);
  reading the exports or the executable runs in an Opus
  subagent at effort `medium`. Either way
  only the conclusion enters the thread.
- **Waiting.** Wait for the Mac launch queue with one blocking command (a quiet
  `./arcanum run`, or for a run already started elsewhere
  `./arcanum queue --wait RUN_ID|--all [--timeout MIN]`,
  [waiting for a run](toolchain.md#launch-queue-arc-dev-033)), never a `sleep` or polling loop. Batch every check of the
  task into one queue run instead of one run per check.
- **Reports.** No interim status posts ("reading X"): post only a result, a
  question or a failure. The checklist carries progress, updated only when a
  step changes ([fewer steps](#fewer-steps)).
- **No long-lived multi-task threads** that accumulate context; a new task
  starts a new thread from a short handoff.

Why: the token audits of 2026-10-21 and 2026-10-29 (see the sections linked
above) found the cost in long sessions, re-read search and reading output, and
reviews all on Opus.

### Lessons

Owner request 2026-12-08 (ARC-DEV-4200): an agent that learns from a mistake
records it where later sessions load it. The memories are local to the owner's
Mac, never in git, and need Claude Code's auto memory on. A
[weekly walk](orca.md#lessons-walk) cleans them.

**Write a lesson** after a mistake caught by a reviewer, the owner, a failed
check or a measurement; when the same failure happens twice; when an instruction
turned out wrong against the original; when a tool or command misled. **Not** a
one-off nit, a task fact, anything a repository doc or the code already states,
anything from or derived from the original game (bytes, listings, decompiled
text, art), secrets or personal data.

**Format.** One lesson per file `lesson-<slug>.md`, frontmatter `name`,
`description`, `date`, `source` (issue or PR), `agent`, and a body "What went
wrong" / "Do instead" / "Why". One index line per lesson. First look for a lesson
that already covers it and update that one instead of adding a duplicate.

**Repeats** (ARC-DEV-4213). When a recorded mistake happens again, its lesson file
gets one more entry in the frontmatter list `repeats:`, the date and the source;
`date` and `source` stay those of the first time. A repeat is recorded there even
when a repository doc states the rule by now:

```yaml
repeats:
  - "2026-12-09 #1234"
```

The weekly walk reports these lessons first and proposes moving them into a
repository doc, an agent file or an automatic check.

**Indexes.** Other sessions write them too. Read the current index from disk right
before changing it (the copy loaded into the prompt may be old, or from before the
file existed) and change it only with Edit, one line at a time. Never Write over
an existing index; Write creates one only when that read finds none.

- **Subagents** (`arc-reviewer`, `arc-exe-reader`, `steamwoven-hd`,
  `steamwoven-look-reviewer`) have `memory: user`: the folder
  `~/.claude/agent-memory/<name>/`, shared by every worktree and workspace, whose
  `MEMORY.md` (index; the first 200 lines or 25 KB load) is in the subagent's
  prompt at each call. A caller that catches a subagent's mistake tells it, by
  `SendMessage` or in the next brief, so that it records the lesson.
- **Main sessions** (coordinator, task and review workers, CLI sessions) use the
  project's auto memory, shared by all worktrees and loaded at session start:
  the lesson file (also `metadata.type: feedback`), a line in the area file
  `index-lessons.md`, and, for the newest or most important ones, a one-line rule
  in the `## Lessons` section of `MEMORY.md`, which holds at most 25 lines (drop
  the least useful line; its lesson stays in the area file).

### Smoke scope

Owner decisions 2026-10-29 (ARC-DEV-057, token audit of 2026-10-29, item 5;
narrowed the same day in ARC-DEV-061):

- Per PR, run only the smoke stages the change touches or is directly related
  to; the Crash Site smoke only when the change is related to it (the pinned
  exterior, the cave, their inputs). A PR whose change no smoke stage covers
  runs none and says so.
- While the rolling smoke on `origin/main` is red (ARC-DEV-2226), `./arcanum smoke pr` prints
  `SMOKE red on main since SHA, #N` with the failing stages: a PR run that fails only those stages cites that issue
  instead of re-running the smoke on a clean main ([rolling smoke](toolchain.md#rolling-smoke-on-main-arc-dev-2226)).
- Mandatory (owner decision 2026-11-07, ARC-DEV-239): a PR that changes click or
  walk handling (the viewer's click-to-walk, held walk, walk requests and their
  plans, the hero walk goal, pathing the click reaches) always runs
  `./arcanum smoke pr --stages map` and `./arcanum smoke self-test`, whatever
  else it touches, and its report names both results. This overrides the
  "no smoke stage covers it" exception above. Since ARC-DEV-2223 the files of
  the `walk` and `container-click` zone rows count as such a change:
  `smoke pr --auto` adds the `map` stage itself and `smoke verify-pr` requires
  the `map` stage and the self-test.
- The complete smoke run (the Crash Site smoke, the map batteries, then every
  stage: `./arcanum smoke complete`) runs as part of the daily package build
  (`./arcanum daily`, [daily package build](packaging.md#daily-package-build-arc-dev-062)),
  and only when main changed since the last package; not per PR. For a wide
  change `./arcanum smoke pr --auto` selects `complete` itself (the shared data,
  save schema, render and shared UI code, and a file no zone table row names);
  at a PR that means **core + the Crash Site smoke** (the PR floor below), the
  rest of the complete run (the heavy zones and the map batteries) being the
  daily build's.
- **PR floor** (owner decision 2026-11-15, ARC-DEV-2223, smoke stability
  measure 1, [baseline](smoke-stability.md)): the stage set that
  `./arcanum smoke pr --auto` selects for the diff against `origin/main` is a
  lower bound, not a suggestion. A hand-picked `--stages` list may add to it,
  never replace it. Before the merge run `./arcanum smoke verify-pr` (after
  `git fetch origin main`); it reads the queue journal
  (`smoke-stages.jsonl`) and fails when a required stage, the Crash Site smoke
  or the self-test has no passing run of this checkout on the files as they
  are now (a run counts until a file of the diff changes; merging main or
  editing a document does not void it). The PR report names its `SMOKE
  verify-pr PASS` line. The check also holds the click and walk rule below
  (the `map` stage and `smoke self-test` for a change in the `walk` or
  `container-click` rows), and a path no zone row names selects `complete`
  (fail closed): the output names it, and the fix is a row in `TRIGGERS`
  (`tools/local_dev/smoke_zones.py`), not a narrower run. A diff no zone covers
  (tests, research tools) requires no smoke. A
  docs-only PR needs no smoke and no check.
- Zones (owner decision 2026-11-11, ARC-DEV-396): `./arcanum smoke pr --auto`
  reads the diff against `origin/main` and runs the zones it selects (`core`,
  the heavy `walk`, `container-click`, `crash-site`, `census`, or `complete`,
  which at a PR is core + `crash-site`, see the PR floor above);
  it prints each zone and why, and the PR report names them (`SMOKE zones: ...`).
  A diff no zone covers (documents, tests, research tools) runs no smoke and the
  run says so. `--zones` names zones by hand, `--stages` still adds stages
  ([smoke zones](toolchain.md#smoke-runner-arc-dev-061)).
- `container-click` checks a sample unless `--all` (`walk` is a stub always since ARC-DEV-4490, its whole route a headless test) (ARC-DEV-395, owner
  decision 2026-11-11); run them with `--all` when the change touches what the
  sample no longer proves ([sampled stages](toolchain.md#smoke-runner-arc-dev-061)).
  `slides` (ARC-DEV-3116, owner decision 2026-11-24) ends each installed movie by the
  key skip once its checks are done in a PR run (about 90 s instead of about 230 s); the
  complete run and the daily build play every movie to its own end (`--all` does too).
- A stage that also fails on clean main is not this PR's failure: name it in
  the PR and go on; do not investigate it in the task thread.
  The runner prints `known on main, not this PR` for the failures listed in
  `tools/local_dev/smoke_known_failures.json`
  ([known failures](toolchain.md#smoke-runner-arc-dev-061)); a failure that is
  not listed but also fails on clean main is named in the PR the same way.
- Run them with the shared runner ([smoke runner](toolchain.md#smoke-runner-arc-dev-061)):
  `./arcanum smoke pr --auto` (or `--stages S,... [--crash-site]`, on top of
  the floor) per PR before the [merge turn](#merge-turn), `./arcanum smoke pr --auto --missing` for the units `verify-pr`
  names as missing or stale, `./arcanum smoke verify-pr` before the merge and
  `./arcanum smoke complete` for the nightly run; no scratch smoke scripts.
- `SMOKE PASS` means every requested stage ran and printed its `PASS` line
  (ARC-DEV-063): a skipped stage fails the smoke, a stage that needs a hero
  gets the chain's hero of the map (else `human-male`) unless `--hero` names
  another. A whole map battery (`full`) vouches only for its `map` and
  `resources` stages; its other stages may report NONE where the map lacks
  what they need ([every requested stage runs](toolchain.md#smoke-runner-arc-dev-061)).

Why: in the token audit of 2026-10-29, a merged PR took 162 steps (94 before),
much of it the full check and smoke ritual every thread repeats; smoke runs
took long even on small fixes.

### Task code

From 2026-11-12 the code is `ARC-<TYPE>-<issue number>`, so the issue itself
is the allocation; the thread confirms it with `gh issue view N --json
state,labels,title` and the branch and PR search below
([backlog](#backlog-in-github-issues)). `gh issue view N` is meaningful only for
N of 1000 and more; an old code's number may match an unrelated old issue or
PR. The rest of this section is the rule for codes allocated before then.

Owner decision 2026-10-29 (ARC-DEV-057, token audit of 2026-10-29, item 7):

- For a code allocated before 2026-11-12, the coordinator checks the code is unused before handing it out; the thread
  confirms with one check (remote branches and a PR search for the code), not a
  full history search ([task naming](task-naming.md)).
- No checklist-only steps: a checklist update rides with other work
  ([fewer steps](#fewer-steps)).

Why: in the token audit of 2026-10-29, checklist-only steps were still 8.6 per
session (about 5 percent of the cache-read tokens), and every new thread paid
its own orientation and code check.

### Quiet run output

Owner decision 2026-10-27 (ARC-DEV-037): Godot, smoke, export and `dotnet`
output is read from a log file, not from the session.

- Run them through `./arcanum run`, which is quiet by default: the whole output
  goes to a log file, and stdout shows only PASS or FAIL with the first error
  and at most 40 lines around it; the `ARCANUM_QUEUE` lines stay on stderr
  ([quiet output](toolchain.md#quiet-output-arc-dev-037)).
- Check a run's start in its log with a narrow search or `tail -n 20`; never
  read a log whole. Use `--verbose` only when the whole output is the point.
- Give `dotnet build` and `dotnet test` `-v q --nologo`, and tests
  `--logger "console;verbosity=minimal"`.

Why: in the token audit of 2026-10-21, Godot output was the next largest share
of re-read tokens after search and reading (63 million cache-read tokens in the
map-mode lane alone).

## Definition of Ready

Owner decision 2026-10-14: work stalls when one work item carries several
results, human or device observations, or unbounded proofs. A work item is
ready only when it follows these rules.

1. **One result, one PR, at most three components.** A written task contract
   starts like this:

   ```text
   Work-Item: ARC-TYPE-NNN
   Result: <one mergeable result, one PR>
   Components: <at most 3, comma-separated>
   Human-Gates: none | ARC-TYPE-NNN[, ...]
   Requirements: FR-XXX-NNN[, ...] | none (<reason>)

   AC1. <criterion an agent can check itself>
   AC2. ...
   ```

   Three exceptions let several tasks share one PR: HD interface tasks as a
   [group](../ui/steamwoven-hd-playbook.md#groups-one-full-check-run-for-several-tasks)
   (owner decision 2026-12-25), game tasks as a
   [group or stack](#groups-and-stacks-of-game-tasks) (owner decision 2026-12-26) and ready tasks of any topic as a
   [train](#trains) (owner decision 2027-01-01).

   An issue of the [backlog](#backlog-in-github-issues) is this contract: `Goal`
   is the `Result`, `Components` and `Requirements` are the same lines, the
   `Acceptance criteria` field holds `AC1`.. and `Human gates`, and `Work-Item`
   is the code built from the issue number.

2. **Only criteria an agent can check.** Acceptance criteria are labelled `AC1`
   ... `AC8` (at most eight). A human, physical-device or native-GUI observation
   is not an acceptance criterion of an agent work item: it goes into the
   separate owner-validation work item named in `Human-Gates`, which never blocks
   merge. Saying that there is *no* such gate is fine. Independent headless, Data and
   research work may proceed while graphical validation is unavailable where its
   accepted contract permits; GUI, export and device gates stay required for scopes
   that need them. A locked Mac is not proof of failure or completion and does not
   justify substituting unrelated green checks.
3. **Every proof is finite.** "Exhaustive", "certificate", "worst-case",
   "parity", "all possible" and similar are allowed only with an explicit bound on
   the same line: a number, a list of cases, a limit or a reference.
4. **The contract is fixed when work starts.** Only an explicit owner amendment
   changes acceptance; comments that propose new criteria do not.
5. **Bounded effort.** When the work outgrows its contract, or the same failure
   repeats twice, stop and ask the owner with options: accept the practical
   contract, narrow it, stop, or continue with a larger allowance. Do not loop
   on new diagnostics.

## Functional requirements

Owner decision 2026-10-20: the [functional requirements register](../requirements/README.md)
is checked when a task is created and kept current when a change lands.

- **When creating a task or an issue**, find the requirements it serves in the
  [coverage matrix](../requirements/coverage.md) and name them in the contract's
  `Requirements:` line (`none` with a reason for tooling, research method or
  workflow work that serves no requirement). Read each named requirement in its
  domain document (behaviour, original, acceptance) and its coverage page: the
  status, what is implemented and what is missing. A task that duplicates delivered
  work or contradicts a requirement is raised with the owner before it starts. Product
  work that no requirement covers is raised with the owner too: either it belongs under
  an existing requirement, or the register needs a new one.
- **When the change lands**, the same PR updates the matrix page of every
  requirement whose coverage it changes (its page under
  `docs/requirements/coverage/`, additions in the
  [task's own file](../requirements/coverage.md#sections)): status, what is implemented, what is
  missing and the documentation links, using the matrix's status scale. A new
  requirement, or a changed one, is edited in its domain document with the owner's
  agreement, and the counts
  in the register's README follow. The PR body lists the
  requirements it touched, or says that it touched none.
- The matrix is the status of record. The per-requirement "Steamwoven" text in the
  domain documents is background as of its last edit; when it disagrees with the
  matrix, the matrix wins.

## Evidence levels

| Level | Who and when | Evidence |
| --- | --- | --- |
| L1 automatic | agent, every correction | synthetic tests, headless checks, frame readback from inside the application, programmatic input |
| L2 native automatic | agent, before review when the work item requires it | the same build in a real window on the host with a scripted observer (frames, input log, clean exit); a logged-in GUI session is a precondition checked before the run. Verified 2026-10-14 with a GDScript probe: in-application frame readback works from a launchd job in the user's GUI domain without Screen Recording permission. Launch through `godot_canonical` ([toolchain](toolchain.md), sets `DOTNET_ROOT`): without it the mono build cannot load .NET and shows a modal error dialog (a C# project launched this way from launchd is not verified yet) |
| L3 human | owner, once per work item or milestone, in batches | short owner checklist in a separate owner-validation work item; never gates agent work or merge |

If an older contract still demands L3 inside agent work, the agent records that
gate as NOT_VERIFIED and asks the owner once instead of looping.

## Evidence storage

Evidence that must survive goes into the candidate branch (when it is allowed in
git) or the PR description, never only into ignored `local/`,
`research-private/` or a workspace that can be removed. For original-data
results that cannot be committed, record paths relative to the declared input
roots and digests.

## Local references

The repository checkout may contain ignored `toolkit/`. Isolated worktrees do
not inherit ignored archives. A research task must name the permitted local
toolkit/data inputs explicitly when needed; keep machine-specific paths out of
committed files. Do not copy the game or the full vault into each worktree.

## Review, publication and merge

- Every change goes through a PR from a branch, never a push to `main`, as GitHub
  user `Simarglok` ([AGENTS.md](../../AGENTS.md#github-identity)).
- Before opening the PR, get an independent review of the exact diff from a fresh
  reviewer that did not write it (a subagent; in Orca a
  [review worker](orca.md#coordinator-and-workers)), and resolve its findings. A
  review pass is not a merge.
- Owner decision 2026-10-16: the agent working the task merges its own PR,
  unless the owner explicitly asked to review it (in the task or later); then
  the agent leaves it open, reports the link and the owner merges. The agent
  merges only after the task's acceptance criteria, its checks and the root
  checks pass (only `docs_check.py` for a docs-only change, below) and the review is
  addressed, then reports which PR it merged. A PR body, a review PASS or a
  finished status alone never authorizes a merge.
- Owner decision 2026-10-16: a **docs-only** change runs no checks but the docs link check. Docs-only
  means the diff changes only Markdown documentation (`*.md`), not code,
  scripts, tests, project, build or configuration files. Markdown that a test
  reads is not docs-only (for example the size/SHA-256 tables in
  `docs/research/area-inventory.md` and `docs/research/dat-evidence.md`
  that `tools/local_dev/test_launcher_sync.py` checks); `verify-pr` then names the file and the test
  and asks for the runs and the merge turn of a code change (`tools/local_dev/markdown_reads.py`, ARC-DEV-5861). The root checks and the
  task checks are not run, except `python3 -B tools/docs_check.py` (Python
  only, the link and path check of ARC-DEV-406, which also compares the root
  check blocks with the daily's steps, ARC-DEV-3821), which every docs-only PR runs;
  the PR says "docs-only, no checks run except docs_check". The
  independent review still applies: it confirms that the diff is docs-only
  (`./arcanum smoke verify-pr` says so). Such a PR can run in a cloud checkout
  without .NET or Godot.
- A code change merges in its [merge turn](#merge-turn): take it after the review
  passed and the full set is green, before the last merge of `origin/main`, give it back after the merge
  or when a check fails.
- Before the merge of a code change, after updating the branch from a fresh
  `origin/main`, run `./arcanum smoke verify-pr`: it must print `SMOKE verify-pr
  PASS` (the smoke the diff requires, [PR floor](#smoke-scope)); on a FAIL run the
  named smoke, never a narrower one, and run the check again. A docs-only PR is
  exempt.
- `verify-pr` takes the root .NET tests, the viewer tests, the tooling tests, the
  self-tests and `docs_check.py` from GitHub's run of exactly the pushed head:
  `./arcanum smoke github-tests` waits for it. The tooling tests that need macOS are
  `./arcanum smoke mac-tests`, on the same files. Do not run the others on the Mac for the
  merge too; the Mac's runs count when GitHub gives no answer
  ([tests on GitHub](toolchain.md#tests-on-github-arc-dev-5855), ARC-DEV-5855, ARC-DEV-5856).
- A diff that touches a project the viewer test projects reference (derived from
  their project references, transitively, ARC-DEV-4306), `src/Arcanum.Godot`,
  `tools/terrain-viewer` or one of those test projects also needs passing viewer tests, from that run or `./arcanum smoke viewer-tests`
  on the current files: `smoke verify-pr` fails without it
  ([viewer tests gate](toolchain.md#viewer-tests-gate-arc-dev-4303), ARC-DEV-4303).
- An agent merge uses a merge commit for the exact reviewed head, for example
  `gh pr merge <url> --merge --match-head-commit <reviewed-sha>`, after checking
  that `gh api user --jq .login` returns `Simarglok`. Never use `--admin`,
  `--auto`, `--delete-branch`, a force option, a merge queue or another strategy
  as a workaround, and never force-push. If the merge is refused or its result is
  unclear, read the PR state first instead of retrying. After a merge, read back
  the MERGED state and merge commit, and report the merged PR.
- GitHub deletes a PR's branch by itself after the merge (repository setting, 2026-12-27); a session does it only for the members of a [group, stack](#groups-and-stacks-of-game-tasks) or [train](#trains), HD groups included.
- Owner rule 2026-11-11: a change that alters what the player sees (a drawn
  element, an HD art, a layout, a colour) shows the result before it is merged:
  one **composite image** in the thread with every version labelled (before,
  after and each alternative that was tried), so the owner compares them at a
  glance. When the owner must choose between versions, the thread forwards the
  image to the coordinator for a decision card. The images contain original
  art, so they are posted in the thread and kept local, never committed to git
  ([HD pack rule](hd-pack.md)); the PR text says which thread holds them.
- A task of the gamepad's look starts in the [prototype](pad-prototype.md): when, and who does what (owner decision 2027-01-01).
- **Image archive** (owner rule 2026-11-25, ARC-DEV-3277): every image a task
  makes or uses as evidence (raw Codex outputs, collages, masters, composites,
  screenshots, sheets) is saved to `local/steamwoven-ui/archive/<TASK>/` **of the
  main checkout** before it is posted, never only in a worktree, a session
  scratchpad or `/tmp` (they are lost when the worktree is removed or the OS
  cleans up). Throwaway probes and working crops count too; one that is never
  posted is saved before the thread is resolved (excluded classes:
  [TRD SWI-PRV-5](../ui/steamwoven-interface-trd.md#provenance-and-storage)).
  `python3 -B tools/steamwoven_ui/image_archive.py dir <TASK>` creates
  and prints the folder (use it as `--out`); `... add <TASK> FILE... --kind
  composite|collage|screenshot|master|raw-codex` copies and registers files; the
  version the owner accepted goes into `<TASK>/final/` (`... mark <TASK>
  composite/NAME.png final`); `... scan` registers files copied there by hand.
  Every new file names its kind (`add` requires `--kind`; `scan --kind` for a
  file it cannot tell).
  A row saved under the wrong task is moved with `retask` and a duplicate of
  another task's content deleted with `remove` ([TRD SWI-PRV-5](../ui/steamwoven-interface-trd.md#provenance-and-storage)),
  never by hand.
  Every file has a row in the [image registry](local-data.md#the-image-registry-arc-dev-6952) (task, file, kind, status
  final/rejected/intermediate/unknown, source, hash, date). Tools that take
  `--out`/`--work` warn when the folder is inside a worktree or a temp folder.
  **At merge** the task also closes its statuses ([TRD SWI-PRV-6](../ui/steamwoven-interface-trd.md#provenance-and-storage)): `final` is what is accepted and current
  (kit masters and pack parts, and the composites and screenshots the owner
  accepted), rejected variants `rejected`, everything else it made
  `intermediate`, including a `final` file it replaces (`mark <TASK> FILE STATUS
  [--note TEXT]`; leaving `final` moves its copy from `final/` to `superseded/`,
  nothing is deleted); no row of the task with status `unknown` may remain, or
  the thread files an issue naming the open rows.
  The images stay local and uncommitted ([TRD SWI-PRV-5](../ui/steamwoven-interface-trd.md#provenance-and-storage)).
- Report Implemented, Not implemented, Remaining work, the checks run with their
  results, and material uncertainties.

### Delivery checks

Which check a change needs, its command and how to read its result: the skill
[`arc-checks`](../../.claude/skills/arc-checks/SKILL.md).

- Run the task's checks and all
  [root checks](../../AGENTS.md#implementation-and-evidence) (a docs-only change:
  only `docs_check.py`), those that [run on GitHub](toolchain.md#tests-on-github-arc-dev-5855) there,
  before calling the work done, and report every command
  with its result. A check that
  cannot run is a failed check, never a silent skip: for example an oracle
  self-test that cannot install Unicorn. A failure that also happens on a clean
  `origin/main` is named in the PR and has its issue (file one if none).
- The viewer tests (World, Presentation and tool test projects) are a delivery check for a diff that touches
  `src/Arcanum.World`, `src/Arcanum.Session`, `src/Arcanum.Presentation`, `src/Arcanum.Godot` or `tools/terrain-viewer`: `smoke
  verify-pr` requires their run ([viewer tests gate](toolchain.md#viewer-tests-gate-arc-dev-4303)).
- Stage files by name; never `git add -A`. A new Godot script is staged with its
  [`.cs.uid`](toolchain.md#godot-script-ids-arc-dev-3837). Never force-push; after the first push take new
  work from `main` by merging `origin/main`, not by rebasing.
- Before the merge, in the [merge turn](#merge-turn) (code changes), merge a fresh `origin/main` into the branch and check that
  `git diff origin/main...HEAD --stat` lists only the task's files. After a clean
  update (the task's diff unchanged, [conflicts](#merge-turn) included) the pushed merge commit counts
  as the reviewed head.
- Before a thread or session ends, re-read its ask and every plan it followed.
  The task is done only when each planned item is merged or cancelled by the owner
  and no question to the owner is open; the final report lists each planned item
  with its status. A session that ends earlier (a PR left for the owner's review)
  reports the task as not done, with each open item and its issue.

### Merge turn

Owner request 2026-12-25 (ARC-DEV-5841): lanes merge one after another, so that
`main` does not move under the final checks of the lane whose turn it is. One
turn is shared by every checkout of the Mac, those of the HD lanes too
(`tools/local_dev/merge_turn.py`, kept in the launch queue's folder):

```text
./arcanum merge-turn          # the holder, then who waits in order
./arcanum merge-turn take     # blocks until this checkout holds the turn, in arrival order
./arcanum merge-turn return   # gives it back, or leaves the line
```

1. **Before it**, when the review has passed and its findings are fixed and re-reviewed: run the full set on the
   pushed head: `./arcanum smoke github-tests`, `./arcanum smoke mac-tests`, `./arcanum smoke pr --auto` (with the windowed
   `./arcanum smoke self-test` for a click or walk change), and `./arcanum smoke data-checks` only when the task changes
   something it covers. A red check is repaired here, where it holds nobody up. Other tasks wait for the turn too:
   the coordinator may make a [train](#trains) of them, and the joining worker then runs this set once for all.
2. **Take it** when that set is green, before the last merge of `origin/main`. It is one blocking command:
   run it in the background with a long limit and end the turn of the chat, never
   poll. If the command is cut off, run it again within 10 minutes: the place in
   the line is kept.
3. **In the turn**: merge a fresh `origin/main`, push, then on that last head wait with `./arcanum smoke github-tests`
   while `./arcanum smoke mac-tests` and `./arcanum smoke pr --auto --missing` run, `./arcanum smoke verify-pr`, then the
   merge as a command of its own. **A smoke that passed is not run again** (owner decision 2027-01-01): a run counts until a
   file of the diff that chose a zone changes, a merge of `main` alone does not void it, and `--missing` runs exactly
   the units `verify-pr` still names as missing or stale; with none left it starts nothing. `smoke data-checks` stays out of
   the turn; only a task that changes something it covers runs it again there, when the merge of `main` changed a file
   of its diff. The holder's waiting runs go first in the
   [launch queue](toolchain.md#the-merge-turn-first-arc-dev-6113).
4. **Give it back** right after the merge is read back as MERGED, and as soon as a
   check fails or the update needs a new review: fix it, then take the
   turn again at the end of the line. A conflict solved without a change to the task's
   own files (its diff against `origin/main` is what was reviewed, for example two lanes'
   entries in one list kept side by side) needs no new review of the code and keeps
   the turn; name it in the PR. Moving the task's unchanged owner check from the old
   list into [its own file](owner-checks.md#where-a-new-check-goes) counts as no change. Any other conflict needs the review. The rerun of a
   run that was cut off or of a known flake keeps the turn too.
   `return` also moves the marked coordinator workspaces to the new `main`, in the
   background ([a workspace that follows main](orca.md#a-workspace-that-follows-main)).

**A silent holder loses it.** A holder whose checkout has no queued or running run in
the launch queue, waits with no `smoke github-tests` (a lane that waits for GitHub keeps the turn, ARC-DEV-5855) and gives no `merge-turn take` or `verify-pr` command for **10 minutes** loses the turn
to the next waiter. The 10 minutes count only while another checkout waits (they
start when the first one asks), and time the Mac slept does not count. So give the
turn back: a forgotten one costs the next lane 10 minutes. The former holder is told at its next `merge-turn` command, and its
`smoke verify-pr` fails until it takes the turn again (or gives it up with
`return`). The limit is measured: in the 63 merges the queue history of 2026-12-24
and 2026-12-25 holds, the longest silence between the last merge of `main` and the merge was 2.1
minutes (median 0.4, 95th percentile 1.2).

`./arcanum smoke verify-pr` names the holder and does not pass while another
checkout holds the turn. When the turn is free it passes as before and says that
this checkout did not take it. A checkout without the command (its branch has not
merged ARC-DEV-5841 yet) works as before, so `main` can still move because of it. A
docs-only PR needs no turn.

### Groups and stacks of game tasks

Owner decision 2026-12-26 ([decisions](../architecture/decisions.md)), in force: game tasks may enter `main` together, with
one full run of the checks, one [merge turn](#merge-turn) and one PR. HD interface tasks follow
[their own groups](../ui/steamwoven-hd-playbook.md#groups-one-full-check-run-for-several-tasks).

- **Group**: three to five game tasks of one topic; a related pair is fine.
- **Stack**: up to four tasks, each built on the pushed and reviewed branch of the one below. A stack may also merge one PR at a time
  ([stacked PRs](#stacked-prs)).
- **Always alone**, in neither: walk handling, clicks on the world, the save schema.
- **Size**: the coordinator picks it and changes it by what the first groups show (time per task, repeated
  runs), a trial group of eight included, without asking the owner again.

**Each task** keeps its issue, code, worker, branch, tests and independent review, and follows
"one result, at most three components" for itself. It runs only the build and its own tests (with the data classes and smoke stages that read what it changed), and shows a visible
change as always. It ends when its branch is pushed, reviewed and, where the owner must choose a look, accepted.
It opens no PR and takes no merge turn; it is not done until the joined PR has merged.

The steps of such a task are the skill [`arc-group-finish`](../../.claude/skills/arc-group-finish/SKILL.md), those of a task
that merges alone [`arc-finish`](../../.claude/skills/arc-finish/SKILL.md).

**Before it reports**, each task reads two results of its own last pushed head and repairs what they show: GitHub's run
(`./arcanum smoke github-tests`) and the structure check, which `verify-pr` would otherwise run first on the joined head:

```sh
python3 -B -m tools.local_dev.structure_check
```

It takes a few seconds and needs no build. It names each fault and ends in `STRUCTURE FAIL` (exit 1), also when a large
class or a file is over its limit in `code-structure.tsv`; else it ends in `STRUCTURE ok` with the lines the two large
classes have left. A slice of a stack adds the branch below as the argument (without one it is `origin/main`). The joining
worker runs it after each merge: limits that every task keeps alone can break once the tasks are together.

**Joining.** One worker makes the joined branch and its PR, under the code of the group's lowest issue
(`arc-type-n-slug-group`, or `-stack`):

1. Group: branch from a fresh `origin/main` and merge each task's branch with `git merge --no-ff`, one merge commit
   per task. After every two or three of them run a short check: the build and the joined tasks' own tests.
   Stack: branch from the pushed top branch, after each fix below has been merged upwards.
2. An independent review of the joined diff (`git diff origin/main...HEAD`) covers the joining: the conflicts and how
   they were solved, how the tasks act on each other, what changed after the single reviews, and that nothing but the tasks is in
   it. It does not repeat the single reviews.
3. Open one PR with base `main` and one `Closes #N` for each joined issue: GitHub ignores the keyword in a PR
   with another base. `gh pr view P --json closingIssuesReferences` must list exactly these issues.
4. Before the [merge turn](#merge-turn), on the joined and pushed head: its full set, the structure check above and the smoke
   stages the tasks name; `data-checks` when one of the tasks changes something it covers. On 2026-12-27 the groups H and I
   left them to the turn and repeated three full rounds; group J ran them before it and held the turn for 9 minutes.
5. Then take the merge turn once: the last merge of `main` and, on that head, only what the turn asks for; then merge as usual.
6. After the merge check that every joined issue is closed (close one that is not, with a link to the PR), and that every single
   PR, if a task had opened one, is shown as merged or is closed with a comment that names the joined PR. GitHub
   marks a PR merged only when its commits reach its own base, so the upper PRs of a stack stay open.
   Then delete the members' branches on GitHub (`git push origin --delete BRANCH`, each by its name): GitHub itself deletes only the joined PR's branch.

**Trifles** the joining worker repairs itself: what changes no behaviour (a comment, a registry row, a missing `.uid` file, a
doc line). The PR names each, and the joined review looks at it. A fault in the code goes to its author
([#6227](https://github.com/Simarglok/arcanum-steamwoven/issues/6227): on 2026-12-27 the first group and the first stack stopped three times on such trifles).

**A task that fails** is repaired by its author on its own branch; the changed diff is reviewed again and the branch
merged again into the joined one. When that is not quick, the task leaves the group and the others merge: make a new joined
branch and PR without it and close the old PR with a comment. Do not take it out with `git revert`: a later merge of
its branch would then bring nothing back. In a stack the tasks above the failed one leave with it.

### Trains

Owner decision 2027-01-01 ([decisions](../architecture/decisions.md)): a **train** joins tasks of any topic that are ready at
the same time, with one review of the joining, one full set of checks, one [merge turn](#merge-turn) and one PR. A group is
planned before its tasks start; a train is made of what stands ready. Why: on 2027-01-01 from 12:00 to 23:00 almost every task
merged alone with a full set of its own, about 28 steps and 12 to 30 minutes of the turn.

- **Who rides.** Tasks whose own review has passed and that wait for the merge turn, tooling and HD tasks included; 4 to 6 to
  begin with (two or three when no more are ready). The coordinator names the train and changes its size by what the first ones show.
- **Always alone**: the hero's walk, clicks on the world, the save schema; of the HD tasks also drawing code shared by all windows, as in
  [their groups](../ui/steamwoven-hd-playbook.md#groups-one-full-check-run-for-several-tasks).
- **Who joins.** The first task in the line, which merges the other branches into its own, or a joining worker on a branch
  `arc-type-n-slug-train` with the code of the lowest issue. The others start no full set, leave the line
  (`./arcanum merge-turn return`) and end like a [group's task](#groups-and-stacks-of-game-tasks): branch pushed and reviewed,
  GitHub's run and the structure check green. A PR one of them had opened is closed after the joined merge.
- **How.** The steps of *Joining* [above](#groups-and-stacks-of-game-tasks), with its rule on trifles: one merge commit for each
  task, a review of the joined diff that covers the joining and not the tasks again, one PR with a `Closes #N` for each issue,
  the full set once before the turn, in the turn only what it asks for.
- **A red check because of one task**: that task leaves the train at once, the others go on without waiting for its repair.
  Make a new joined branch and PR without it, **in the same checkout**: the runs there still count for the files of the
  tasks that stay, so `./arcanum smoke pr --auto --missing` repeats only the rest. Close the old PR with a comment, never use
  `git revert`. The repaired task takes the next train. When it is not clear whose fault it is, run the red check on
  the single branches.

### Save schema changes

Owner decision 2026-12-27 ([decisions](../architecture/decisions.md)): until the public release the save schema changes
whenever a good solution in the code needs it, without asking.

How it is applied: the report names the change and what happens to older
saves. One task at a time changes the schema: in Orca the worker asks the coordinator for the turn before it starts on
it. Such a task merges alone and its review runs at effort `medium` ([review model](#review-model)). Raising the oldest
schema the game still reads stays at a point the owner names ([decision of 2026-11-26](../architecture/disputed-code-adr.md)).

### Stacked PRs

Owner request 2026-12-02 (ARC-DEV-3680): the slices of one epic (S1..Sn) may run
as a stack, so that a slice does not wait for the merge of the slice below it.
Each slice keeps its own issue, code, worker, branch and PR, and every rule
above holds for it unless this section says otherwise. Up to four game tasks may
instead merge [as one](#groups-and-stacks-of-game-tasks), with one full run and one
PR to `main`; the rules on the PRs and the merge order below are for a stack that
merges one PR at a time.

**Starting a slice.** A slice may start from the branch of an unmerged lower
slice when the lower slice's PR is open and its review is addressed, or when the
owner asks for it earlier. The upper issue keeps its `blocked by` relation on
the lower one: it holds back the upper merge, not this start. The upper branch
starts from the pushed lower branch, and the upper PR's base is that branch
(`gh pr create --base <lower-branch>`), so its diff shows only its own slice;
the upper PR opens once the lower PR exists, and its body
names the lower one (`Stacked on #P`). The independent review reads
`git diff origin/<lower-branch>...HEAD`.
[How Orca starts such a worker](orca.md#stacked-workers).

**Fixes below.** A fix to a lower slice reaches the upper one by a merge of the
lower branch: `git fetch origin`, then `git merge origin/<lower-branch>`, never a
rebase or a force-push. A change to the upper slice's own
diff needs a new review of that diff; a conflict solved without one does not
([merge turn](#merge-turn), step 4).

**Merge order.** Without a joined PR, the PRs of a stack merge one at a time from the bottom, each
with its own `gh pr merge`. Never use Orca's **Merge through #N** or any other
merge of several PRs at once: each PR must pass its own
`./arcanum smoke verify-pr` (a docs-only PR: `docs_check.py`) on the files it
merges. A PR whose base is not `main` is never merged, nor is one that says
`Stacked on #P` while `gh pr view P --json state` is not `MERGED`, whatever its
base. GitHub deletes the lower branch after its merge; the merge commands stay
as above.

**Before an upper PR merges**, after the lower PR has merged:

1. The base is `main` again. GitHub retargets the PR when the lower branch is
   deleted; else run `gh pr edit <url> --base main`. Check it with
   `gh pr view <url> --json baseRefName`. Never change the base to `main` while
   the lower PR is unmerged.
2. Take the [merge turn](#merge-turn) (code changes), merge a fresh `origin/main` into the branch and check that
   `git diff origin/main...HEAD --stat` lists only the slice's files
   ([delivery checks](#delivery-checks)).
3. Rerun what the update touches, push, and run `./arcanum smoke verify-pr`
   (code changes).

A slice that is ready while the PR below it is still open stays unmerged and not
done: a worker tells its coordinator and ends its turn, and the coordinator sends
it back after the lower merge. If the lower PR is cancelled instead, ask the
owner what becomes of the slices above it.
