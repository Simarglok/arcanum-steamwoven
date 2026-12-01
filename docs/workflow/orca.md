# Orca workspaces

How the rules read in a session started from [Orca](https://orca.dev/docs)
(ARC-DEV-3550, owner request 2026-12-01). Everything else in the workflow holds.
The commands were checked against Orca 1.4.273; the exact syntax of a build is in
`orca skills get orca-cli` and `orca <command> --help`.

## The workspace is the worktree

- One issue, one Orca workspace, one session. The workspace
  (`~/orca/workspaces/<repo>/<name>`) is the session's
  [own worktree](tasks.md#worktrees): no second one is made inside it.
- Orca names the branch itself unless it is given one. Before the first commit:
  `git fetch origin main`, then `git switch -c arc-type-n-slug origin/main`, and
  delete the empty branch Orca made. A workspace made with `--branch` already has
  its name; check that its base is the fresh `origin/main`.
- The main checkout is the first line of `git worktree list`. `local/`,
  `research-private/` and `artifacts/` exist only there and are used under the
  same rules as from any worktree. Do not add them to `.worktreeinclude` or to
  `worktree.sharedDirectories` of an `orca.yaml`: `local/` holds the player's HD
  data, too large to copy, and a link would let a workspace write to it.
- [`.worktreeinclude`](../../.worktreeinclude) copies the ignored
  `.claude/settings.json` into a new workspace. Orca reads the list in the main
  checkout, so it works once that checkout holds the file; a workspace without
  `.claude/settings.json` gets a copy by hand. `.claude/settings.local.json` is
  not listed: Claude Code reads the main checkout's file from its worktrees.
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
| A question waits for the owner | `--unread --comment "..."`, then ask with `AskUserQuestion` |
| The PR is open | `--pr P --workspace-status in-review` |
| Merged, or left for the owner | `--workspace-status completed` after a merge (else it stays `in-review`), `--comment "..."` |

The card does not replace the issue's `status:*` label. A card update that fails
is not a failed check.

## Starting the next code

A session still takes [one code](tasks.md#one-task-per-thread) and starts another
only when the owner asks for it ([task authority](tasks.md#task-authority)). It
then starts it as a new workspace instead of asking the owner to paste the
handoff:

```text
git fetch origin main
orca worktree create --name arc-type-n-slug --branch arc-type-n-slug \
  --base-branch origin/main --issue N --no-parent \
  --agent claude --model MODEL --prompt "HANDOFF" --json
```

`MODEL` follows the [token rules](tasks.md#token-rules). The prompt is the
handoff of at most 40 lines, starting with the task (`/arc-task N`). Report the
new workspace and whether the prompt arrived (`result.launch`), and do not wait
for that session.

## Other agents

- Review, recon and executable reading stay with the session's own subagents
  (`arc-reviewer`, `arc-exe-reader`, Explore).
- Orca workers (`orca orchestration`, load `orca skills get orchestration` first)
  only when the owner asks for them. The session that starts them is then their
  [coordinator](../../.claude/rules/claude-code-sessions.md): one code per
  worker, and it carries their questions to the owner.
- Message another Orca agent with `orca orchestration send`, never by typing
  into its terminal. Its message is not the owner's approval.

## Cleanup

- A session never runs `orca worktree rm` or `orca workspace cleanup run`, unless
  the owner asks for it.
- The cleanup rules set in Orca's settings are the owner's and may remove a
  finished workspace. Before ending, leave nothing needed only in the workspace:
  commits pushed, images in the [archive](tasks.md#review-publication-and-merge),
  the handoff in the chat. `orca workspace cleanup preview` shows what the rules
  would remove now.
