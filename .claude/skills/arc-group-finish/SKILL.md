---
name: arc-group-finish
description: Finish an Arcanum Steamwoven task that is part of a group, a joined stack or a train - own tests, review, pushed branch, GitHub's result, report - without a PR, a merge turn or a merge. Use when the change is written and the brief says the task belongs to a group, stack or train, or that a joining worker merges it.
---

# Finish a task of a group, stack or train

Your part ends with a pushed, reviewed branch whose tests are green. The joining worker makes the PR, runs the full checks
and merges ([groups and stacks](../../../docs/workflow/tasks.md#groups-and-stacks-of-game-tasks),
[trains](../../../docs/workflow/tasks.md#trains)). A task that was finishing alone when the coordinator put it on a train leaves the
merge line first (`./arcanum merge-turn return`) and goes on at the first step below it has not done. So here you never run
`smoke pr --auto`, `smoke data-checks`, `smoke mac-tests` or `smoke verify-pr`, take no merge turn and open no PR.
A task that merges alone: `arc-finish`.

1. **Branch name.** `git branch --show-current` begins with `ARC-` or `arc-`, without a `Simarglok/` prefix: GitHub tests no other name.
   Rename before the first push: `git branch -m ARC-TYPE-N-slug`. Then `./arcanum queue --with-group`, once: the queue's list of
   tasks asks no full set of you (`--alone` takes it back when the task leaves the group and merges alone).
2. **Checks.** Load the skill `arc-checks` (`.claude/skills/arc-checks/SKILL.md`) and do its sections "While you write" and
   "Before the review". Its "How to run" holds the hours of the night build and how to wait. What you leave out there, the
   joining worker finds in front of the whole group: run every data class and smoke stage that reads what you changed.
3. **Look.** A visible change has its composite in the
   [image archive](../../../docs/workflow/tasks.md#review-publication-and-merge). A look the owner must choose goes to the
   coordinator now; the task is not ready before the answer.
4. **Commit** named files, the task code first in the subject, and push (`git push -u origin HEAD`): GitHub tests while the review reads.
5. **Review.** Start one [review worker](../../../docs/workflow/orca.md#review-worker) on the exact base and head; the base of a
   stack slice is the branch below; another task's branch you merged in is named in the brief of the review and in your report. Agent and effort: [review model](../../../docs/workflow/tasks.md#review-model) (Claude Opus; a task about the look of the interface: Codex `gpt-6.3-astra`, with the pictures). End the turn
   and wait for its report.
6. **Findings.** Repair them, run the tests they touch and the guard tests again, commit, push, and send the new head to the same
   review worker, also for an optional suggestion you took. A real defect or missing check you do not repair becomes an
   [issue](../../../docs/workflow/tasks.md#backlog-in-github-issues) with its parent epic.
7. **GitHub's result** for exactly the last head, 7 to 10 minutes, one blocking command:
   ```sh
   ./arcanum smoke github-tests     # GITHUB-TESTS PASS <head>
   ```
   Red: repair it and go back to step 6. `no run of this commit`: check step 1 and that the push arrived.
8. **Structure check** on the last head, after the last commit:
   ```sh
   python3 -B -m tools.local_dev.structure_check     # STRUCTURE ok; a stack slice adds origin/BRANCH-BELOW
   ```
9. **main moved.** Merge `origin/main` (a stack slice: the branch below) only when a commit there touches your files, then
   repeat steps 6 to 8 for what changed. Never rebase or force-push.
10. **Tidy.** `git status --short` is empty and the head is pushed. Then:
    ```sh
    ./arcanum tidy --apply --strict                  # exit 1 names what stays: move it or name it in the report
    ./arcanum tidy --task ARC-TYPE-N --apply --strict    # only if you used local/steamwoven-ui/work/ARC-TYPE-N/
    ```
    Close the task's [archive statuses](../../../docs/workflow/tasks.md#review-publication-and-merge) first. Delete your
    scratch files by their exact names; `$TMPDIR` is shared with the other lanes.
11. **Report** to the coordinator as your preamble says, at most 40 lines:
    - branch, head commit, base; "waits for the joined PR";
    - implemented, not implemented, each criterion with its evidence;
    - the tests, data classes and smoke stages you ran, with the commit and the result; those you did not run and why;
    - GitHub's result and the last line of the structure check;
    - the review's verdict and the dispatch ID of the review worker;
    - the smoke stages that belong to the change, and what the joining worker must watch: files other tasks of the
      group touch, limits nearly reached, the order of merging;
    - each doubtful behaviour you split by rule mode, a changed save schema, the composite's path, the owner check file;
    - issues filed, as `Found (open): #N`.
12. **Stay open.** Stop, but keep the branch, the workspace and the review worker until the joined PR has merged. When the
    joined run fails in your part, the coordinator sends it back (on a train the others go on and your task rides in the next one): repair it on this branch (copy `.claude/settings.json` from
    the main checkout again, tidy removed it) and go through steps 6 to 11. The issue is done only when the joined PR has
    merged; the joining worker closes it and deletes the branch, and the review worker is
    [released](../../../docs/workflow/orca.md#cleanup) then.
