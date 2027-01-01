---
name: arc-finish
description: Finish an Arcanum Steamwoven task that merges alone - review, PR, merge turn, final checks, merge, report. Use when the change is written and this session opens and merges its own PR. A task of a group, joined stack or train uses arc-group-finish instead.
---

# Finish a task that merges alone

Rules: [review, publication and merge](../../../docs/workflow/tasks.md#review-publication-and-merge). Read
[pitfalls](../../../docs/workflow/pitfalls.md) once. A task whose brief names a group, a joined stack or a joining worker:
`arc-group-finish`. So does a task the coordinator puts on a [train](../../../docs/workflow/tasks.md#trains) before it has merged;
the one that joins the train stays here and merges the other branches, with a review of the joining, before step 6.

1. **Checks and records.** Load the skill `arc-checks` (`.claude/skills/arc-checks/SKILL.md`) and do its sections "While you
   write" and "Before the review". Docs-only: `python3 -B tools/docs_check.py` is all.
2. **Commit** named files, the task code first in the subject, on a branch named `ARC-TYPE-N-slug` (GitHub tests only names
   that begin with `ARC-` or `arc-`), and push: GitHub tests while the review reads.
3. **Review** of the exact base and head, by the [review model](../../../docs/workflow/tasks.md#review-model) (Claude Opus; a task about the look of the interface: Codex `gpt-6.3-astra`, with the pictures): in Orca one
   [review worker](../../../docs/workflow/orca.md#review-worker), else the `arc-reviewer` subagent. Repair the findings and send
   the new head to the same reviewer, also for an optional suggestion you took. A real defect or missing check you do not repair
   becomes an [issue](../../../docs/workflow/tasks.md#backlog-in-github-issues) with its parent epic.
4. **PR** as `Simarglok` ([identity](../../../AGENTS.md#github-identity)): push the reviewed head, then `gh pr create --body-file FILE`, the file
   in your session's scratch folder. The body has `Closes #N`, the checks with their results and, for docs-only, "docs-only, no
   checks run except docs_check". Before any other number stands no closing word: write `Found (open): #M`. Then
   `gh pr view P --json title,closingIssuesReferences` lists only your issue. Set the [workspace card](../../../docs/workflow/orca.md#the-workspace-card) to `in-review`. A slice of a stack that merges one PR at a time
   follows [stacked PRs](../../../docs/workflow/tasks.md#stacked-prs) here and in steps 5 to 7.
5. **A look the owner must choose** and a PR the owner asked to review stop here: report the PR as open and not done.
6. **Full set, merge turn, final head.** Docs-only (`verify-pr` says it; a page that a test reads is not): no turn; merge `origin/main`, `docs_check`, push, `verify-pr`. Else
   ([merge turn](../../../docs/workflow/tasks.md#merge-turn)):
   1. Before the turn, on the reviewed and pushed head: the column "Before the turn" of "The final head" in `arc-checks`. Repair what
      is red here.
   2. `./arcanum merge-turn take` blocks until it prints `merge turn: held by this checkout`; run it in the background.
   3. `git fetch origin main && git merge origin/main`; no conflict markers are left, and `git diff origin/main...HEAD --stat`
      lists only the task's files. Push.
   4. The column "In the turn" of the same table, with `verify-pr` last. A smoke that passed is not repeated.
   5. A red check that is yours, or a change to the task's own diff: `./arcanum merge-turn return`, repair, review the changed
      diff (step 3), take it again. The rerun of a run that was cut off keeps the turn.
7. **Merge**, as a command of its own after you have read `SMOKE verify-pr PASS`; any edit since needs a new `verify-pr`:
   ```sh
   gh pr view P --json baseRefName,closingIssuesReferences      # base main, only your issue
   gh pr merge P --merge --match-head-commit SHA                # SHA: the pushed head verify-pr read
   gh pr view P --json state,mergeCommit                        # MERGED
   ./arcanum merge-turn return
   ```
   Refused or unclear: read the PR's state first, never repeat blindly or add a force option. When auto mode refuses, tell the
   coordinator and work around nothing.
8. **Close.** The issue is closed; name the issues it unblocks. Close the task's
   [archive statuses](../../../docs/workflow/tasks.md#review-publication-and-merge), set the card to
   `completed`, release the review worker
   (`orca orchestration worker-release --dispatch ID`), then:
   ```sh
   ./arcanum tidy --apply --strict                      # exit 1 names what stays: move it or name it in the report
   ./arcanum tidy --task ARC-TYPE-N --apply --strict    # only if you used local/steamwoven-ui/work/ARC-TYPE-N/
   ```
9. **Report**, at most 40 lines: the PR and its merge commit; Implemented, Not implemented, Remaining work with each planned
   item's status; checks with commit and result; doubtful behaviour split by rule mode, a changed save schema, the
   composite's path; issues filed; uncertainties; what tidy and the release answered. A worker sends it as its preamble says; a
   `claude --worktree` session names its worktree path for the owner to remove. Then stop.
