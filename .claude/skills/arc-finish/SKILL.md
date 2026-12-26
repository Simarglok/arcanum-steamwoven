---
name: arc-finish
description: Close an Arcanum Steamwoven work item whose change is written - checks, independent review, PR, merge, issue, handoff and report. Use when the implementation of the current ARC task is done.
---

# Finish a task

Rules: [review, publication and merge](../../../docs/workflow/tasks.md#review-publication-and-merge),
[delivery checks](../../../docs/workflow/tasks.md#delivery-checks); read
[pitfalls](../../../docs/workflow/pitfalls.md) once.

1. **Checks**: the task's checks and the root checks of
   [AGENTS.md](../../../AGENTS.md#implementation-and-evidence): all of them
   [on GitHub](../../../docs/workflow/toolchain.md#tests-on-github-arc-dev-5855) (push, then
   `./arcanum smoke github-tests` in the background) but the tooling tests of `./arcanum smoke mac-tests`; the
   smoke stages `./arcanum smoke pr --auto` selects. Docs-only: only
   `python3 -B tools/docs_check.py`. Record every command and result.
   A task of a [group or joined stack](../../../docs/workflow/tasks.md#groups-and-stacks-of-game-tasks)
   runs only the build and its own tests; the joining worker runs all of the above, `smoke pr --auto`
   included, once on the joined head in its merge turn (step 6).
2. **Records**: coverage rows, catalogue, ledger and launcher docs the
   change touches, in the same diff; coverage statements and ledger rows it adds go
   into [the task's own files](../../../docs/workflow/tasks.md#area-files-of-the-catalogue-matrix-and-ledger). The owner's checks go into a new file
   `docs/project/owner-rechecks/<code>.md`
   ([where a new check goes](../../../docs/workflow/owner-checks.md#where-a-new-check-goes)),
   not into the old list.
3. **Commit** named files with the code first in the subject.
4. **Review** on the exact base and head
   ([review model](../../../docs/workflow/tasks.md#review-model)): in Orca a
   [review worker](../../../docs/workflow/orca.md#review-worker), Codex
   `gpt-6.3-astra` effort `medium`; Claude Opus effort `medium` for the big or
   risky cases; Claude Opus effort `low` when the Codex weekly window is more than
   80 % used or unknown; never
   `run-create` or `run-use` for it (the review joins the coordinator's Run). Without
   Orca the `arc-reviewer` subagent (Opus effort `low`; pass
   `effort: medium` for the big or risky cases). Fix the findings; one not
   fixed becomes an issue.
5. **PR** from the branch as `Simarglok`, body with `Closes #N`, the checks and,
   for docs-only, "docs-only, no checks run except docs_check". A slice of a
   [stack](../../../docs/workflow/tasks.md#stacked-prs) opens against the lower
   branch (`gh pr create --base <lower-branch>`) and says `Stacked on #P`. A task of a
   group or joined stack opens no PR: after step 4 push, read GitHub's run and the structure check of that head, tidy and report; the joining worker
   does steps 4 to 8 for all.
6. **Update**: for code first take the
   [merge turn](../../../docs/workflow/tasks.md#merge-turn): `./arcanum merge-turn
   take` blocks until it is this checkout's (run it in the background; start no full
   run while it waits). A check that fails, or an update that needs a new review:
   `./arcanum merge-turn return`, fix, take it again. Then merge a fresh `origin/main`, check the diff lists only your files,
   push, run `./arcanum smoke mac-tests` and what the update touches on the Mac and wait for GitHub with
   `./arcanum smoke github-tests` (it keeps the turn); for code `./arcanum smoke verify-pr`
   must then print `SMOKE verify-pr PASS`. Only when GitHub gives no answer run
   `./arcanum smoke root-tests`, `viewer-tests`, `tooling-tests` and `self-test --headless` instead. A change to the task's own diff
   needs a new review; a conflict solved without one does not (step 4 of the merge turn). A stacked slice whose lower PR is not
   merged stops before this step: it merges only the lower branch, and `main`
   after the PR is retargeted.
7. **Merge** (unless the owner asked to review it). First read the base:
   `gh pr view <url> --json baseRefName`. Refuse to merge a PR whose base is not
   `main`, and one whose body says `Stacked on #P` while
   `gh pr view P --json state` is not `MERGED`: a
   [stacked PR](../../../docs/workflow/tasks.md#stacked-prs) waits for the PR
   below it, is retargeted and goes through step 6. Never merge several PRs at
   once. Then, as a command of its own:
   `gh pr merge <url> --merge --match-head-commit <sha>`, where `<sha>` is the
   pushed head whose task diff was reviewed (after a clean update, the update's
   merge commit). Read back the
   merged state, give the turn back at once (`./arcanum merge-turn return`), then
   check the closed issue; list issues it unblocks.
8. **Close**: image archive statuses for the task, new issues for found needs,
   handoff of at most 40 lines, then the report: Implemented, Not implemented,
   Remaining work, every planned item with its status, checks, uncertainties.
   In Orca update the
   [workspace card](../../../docs/workflow/orca.md#the-workspace-card) at the PR
   and at the end; a worker reports to its coordinator as its preamble says.
   In an Orca task worker, after the merge and before `worker_done`, run
   `./arcanum tidy --apply --strict` (removes this workspace's regenerable ignored
   caches; prints each other ignored path as `blocks Orca cleanup`, exit 1: resolve
   it or name it in the report, [cleanup](../../../docs/workflow/orca.md#cleanup)).
   In a Claude CLI session (`claude --worktree`) run the same tidy after the merge
   and name the worktree path in the report; the owner removes the worktree
   ([policy](../../../docs/workflow/build-retention.md#worktree-pile-up-policy-arc-dev-3062)).
   Put its output in the report. Before `worker_done`, after taking the review report
   (and any re-review) of a review worker you started: release it with
   `orca orchestration worker-release --dispatch <review dispatch>` (Orca keeps a
   new-child worker open; `worker-stop` also leaves it retained) and name the
   result in the report; a task worker is released by its own coordinator after
   it relays the report, which also sweeps what is left
   ([release](../../../docs/workflow/orca.md#cleanup)).
   Then stop.
