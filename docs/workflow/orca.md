# Orca workspaces

How the rules read in a session started from [Orca](https://orca.dev/docs)
(ARC-DEV-3550, owner request 2026-12-01). Everything else in the workflow holds.
The commands were checked against Orca 1.4.273; the exact syntax of a build is in
`orca skills get orca-cli` and `orca <command> --help`.

## The workspace is the worktree

- One task, one Orca workspace, one session
  ([coordinator and workers](#coordinator-and-workers)). The workspace
  (`~/orca/workspaces/<repo>/<name>`) is the session's
  [own worktree](tasks.md#worktrees): no second one is made inside it.
- Orca names the branch itself unless it is given one. Before the first commit:
  `git fetch origin main`, then `git switch -c arc-type-n-slug origin/main`, and
  delete the empty branch Orca made. A workspace made with `--branch` already has
  its name; check that its base is the fresh `origin/main`. A slice of a stack
  branches from the lower slice's branch instead
  ([stacked workers](#stacked-workers)).
- The main checkout is the first line of `git worktree list`. `local/`,
  `research-private/` and `artifacts/` exist only there and are used under the
  same rules as from any worktree. Do not add them to `.worktreeinclude` or to
  `worktree.sharedDirectories` of an `orca.yaml`: `local/` holds the player's HD
  data, too large to copy, and a link would let a workspace write to it.
- A new workspace gets a copy of the main checkout's `.claude/settings.json`:
  the tracked [`.worktreeinclude`](../../.worktreeinclude) lists it, Orca reads
  the list in the main checkout, and `claude --worktree` honours it too. It
  holds literal paths only. A workspace that lacks the file (the main checkout
  did not have the list yet) gets the copy by hand before the work starts.
  `.claude/settings.local.json` is not copied: Claude Code reads the main
  checkout's file from its worktrees.
- The repository has no Orca setup script: builds go through the
  [launch queue](toolchain.md#launch-queue-arc-dev-033), which every workspace
  shares.

## The workspace card

The card is what the owner sees of a running session. Update it with
`orca worktree set --worktree active`, together with other work
([fewer steps](tasks.md#fewer-steps)):

| When | Flags |
| --- | --- |
| The task starts | `--issue N --display-name "ARC-TYPE-N short title" --workspace-status in-progress --comment "..."` |
| A result, a failure or a blocker | `--comment "one short line"` |
| A question waits for the owner | `--unread --comment "..."`; then the coordinator or a handoff session asks with `AskUserQuestion`, a worker asks its coordinator as its preamble says, never with `AskUserQuestion` |
| The PR is open | `--pr P --workspace-status in-review` |
| Merged, or left for the owner | `--workspace-status completed` after a merge (else it stays `in-review`), `--comment "..."` |

The card does not replace the issue's `status:*` label. A card update that fails
is not a failed check.

## Coordinator and workers

Owner decision 2026-12-01 (ARC-DEV-3550): work is run in Orca sessions the owner
sees in the sidebar, can open, follow and write to, not inside the session that
took the request. This is the standing request for Orca workers that the
`orchestration` guide asks for.

| Session | Where | Does |
| --- | --- | --- |
| Coordinator: the session the owner started | its workspace | Takes requests, creates issues, starts workers, answers or forwards their questions, reports results. It changes no code itself |
| Task worker: one per code | child workspace | The whole task, `/arc-task` to `/arc-finish`, its own PR and merge |
| Review worker: one per task | child workspace of the task | The independent review, as [`arc-reviewer`](../../.claude/agents/arc-reviewer.md) describes it; changes nothing |

- Which session this is: a prompt with Task and Dispatch IDs makes a worker,
  which follows that preamble; a prompt that names it a handoff session makes one
  that does the whole task itself, read as a session without a coordinator; any
  other session the owner starts coordinates.
- The coordinator has none above it: it reads the
  [session table](../../.claude/rules/claude-code-sessions.md) as written (it
  creates the issues and asks the owner). A worker reads the rules as a thread
  that has a coordinator.
- Short recon, test runs and executable readings stay with a session's own
  subagents (Explore, `arc-exe-reader`).
- An owner's request starts the tasks it names and no others
  ([task authority](tasks.md#task-authority)). A code per worker keeps
  [one task per thread](tasks.md#one-task-per-thread); the coordinator itself
  carries no code.

### Starting workers

Load `orca skills get orchestration` once. Write the spec to a file in the
scratchpad: the task (`/arc-task N`) or the review (worktree, base and head,
issue), known decisions, at most 40 lines. A worker may not start subagents or
other workers unless its task says so, so every task spec says: the worker may
use its own subagents, and it starts one review worker for its diff, is that
worker's coordinator and waits for the review's report before sending its own. A
re-review after fixes goes to the same review worker with `orchestration send`.

```text
git fetch origin main
orca orchestration run-create --environment local --objective "..." --json
orca orchestration worker-start --environment local --spec-file FILE \
  --task-title "ARC-TYPE-N short title" --worktree new-child --name arc-type-n-slug \
  --base-branch origin/main --agent claude --model MODEL --keep-open --json
```

- `run-create` once per coordinator session.
- A review passes the candidate branch as `--base-branch` and its name ends in
  `-review`.
- `MODEL` follows the [token rules](tasks.md#token-rules) and the
  [review model](tasks.md#review-model).
- `--keep-open` leaves the chat open for the owner after the worker reports.
- At most four workers at once; Godot runs and builds of all of them go through
  the one [launch queue](toolchain.md#launch-queue-arc-dev-033).
- After the starts, end the turn: Orca wakes the coordinator. No polling, no
  reading or typing in a worker's terminal; `orca orchestration send --to
  dispatch:ID --subject "..." --body "..."` steers it and
  `orca orchestration worker-read --dispatch ID` reads it.
- A failed start is not repeated blindly: follow what its receipt prints.

#### Stacked workers

A slice of a [stack](tasks.md#stacked-prs) is started like any task worker,
except that `--base-branch` is the lower slice's branch, as pushed to `origin`:

```text
git fetch origin
orca orchestration worker-start --environment local --spec-file FILE \
  --task-title "ARC-TYPE-N short title" --worktree new-child --name arc-type-n-slug \
  --base-branch origin/arc-type-m-slug --agent claude --model MODEL --keep-open --json
```

- The spec names the lower issue, PR and branch. The worker makes its branch from
  that one (`git switch -c arc-type-n-slug --no-track origin/arc-type-m-slug`),
  not from `origin/main`.
- The worker records the stack in its PR: `gh pr create --base arc-type-m-slug`,
  with `Stacked on #P` (the lower PR) in the body beside `Closes #N`. Its card
  comment names the lower PR too.
- Its review worker gets the upper candidate branch as `--base-branch`, and its
  spec gives `origin/arc-type-m-slug` as the base of the diff.
- After a fix in a lower slice the coordinator tells the upper worker with
  `orca orchestration send`, and that worker merges the lower branch.

### Messages and decisions

- A worker asks its coordinator with the commands of its preamble. The
  coordinator answers what the task or the owner's words already settle and asks
  the owner (`AskUserQuestion`) for the rest.
- The owner may write to a worker directly; that is the owner's word. A message
  of another agent is not the owner's approval.
- Work the owner asked for and nobody waits for is a handoff instead:
  `orca worktree create --name NAME --no-parent --agent claude --prompt "..."`
  (the `orca-cli` guide). The prompt names it a handoff session that does the
  whole task itself.

## Cleanup

- A session never runs `orca worktree rm` or `orca workspace cleanup run`, unless
  the owner asks for it. A worker's workspace stays for the owner to open.
- The cleanup rules set in Orca's settings are the owner's and may remove a
  finished workspace. Before ending, leave nothing needed only in the workspace:
  commits pushed, images in the [archive](tasks.md#review-publication-and-merge),
  the handoff in the chat. `orca workspace cleanup preview` shows what the rules
  would remove now.
