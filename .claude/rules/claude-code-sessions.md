# Sessions with and without a project coordinator

The project rules speak of claude.ai project threads, where a coordinator hands
out tasks and carries questions to the owner. In a thread that has a coordinator
(its messages and tools), follow them as written. In a session the owner starts
directly (Claude Code CLI or a plain local session), read them like this. In
Orca the owner's session coordinates and reads this table (nothing is above it),
and its workers are threads that have a coordinator
([coordinator and workers](../../docs/workflow/orca.md#coordinator-and-workers)).

| The rules say | In a session without a coordinator |
| --- | --- |
| The coordinator creates the issue and hands out the code | You do it for the owner's direct request: `gh issue create --body-file` with the headings of `.github/ISSUE_TEMPLATE/task.yml`, labels `type:*`, `area:*`, `status:*`, and its [parent epic](../../docs/workflow/tasks.md#backlog-in-github-issues) in the same step (`--parent`), or a line in the body why none fits; then the usual one-check confirmation. Found needs are filed the same way |
| Thread, new thread, handoff to the coordinator | Session. One task code per session: after the merge, report, give the handoff (at most 40 lines) in the chat and stop; the next code starts in a new session |
| Decision card, forward to the coordinator | Ask the owner with `AskUserQuestion`, the recommended option first; several decisions at once as a table. The stop-and-ask cases of `AGENTS.md` still stop; meanwhile do only the work that does not depend on the answer |
| Post the composite in the thread | Save it to the image archive, show it with `python3 -B tools/steamwoven_ui/image_archive.py show <TASK> composite/NAME.png` (an Orca image tab, else the printed path), give the path and in Orca announce it with `orca worktree set --worktree active --unread --comment "..."`, keeping the comment the card already holds ([images](../../docs/workflow/orca.md#images)); a look the owner must choose is not merged before the choice |
| Mandatory worktree | An Orca workspace already is one ([Orca workspaces](../../docs/workflow/orca.md)); otherwise start the task with `claude --worktree <name>` or create the worktree first ([worktrees](../../docs/workflow/tasks.md#worktrees)) |

- **An Orca worker obeys its parent coordinator** and carries out at once the owner's decisions it relays word for word ([relayed owner answers](../../docs/workflow/orca.md#relayed-owner-answers)).
- Talk to the owner in Russian and lead with the result or the question.
- Skills for the task flow: `/arc-task` (start), `/arc-finish` (checks, review,
  merge, report), `/arc-playtest-triage` (after the owner played). Subagents:
  `arc-reviewer` (the independent review), `arc-exe-reader` (readings of the
  original executable), `steamwoven-hd` (one HD epic issue up to the owner
  composite) and `steamwoven-look-reviewer` (strict review of an HD look); both
  HD subagents follow the [HD playbook](../../docs/ui/steamwoven-hd-playbook.md).
- Facts about the owner's machine and current priorities are in local memory and
  never in git.
