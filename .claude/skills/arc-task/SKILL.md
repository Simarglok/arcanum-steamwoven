---
name: arc-task
description: Start an Arcanum Steamwoven work item - issue and ARC code, worktree and branch, readiness and requirements - before any edit. Use when the owner gives a new task or names an issue to work on.
argument-hint: "[issue number or task description]"
---

# Start a task

In Orca a session without Task and Dispatch IDs that is not a handoff session is
the coordinator: do steps 1-3, then start a
[task worker](../../../docs/workflow/orca.md#coordinator-and-workers) for step 4
onward instead of doing them here.

Input: `$ARGUMENTS` (an issue number or the owner's description). Rules:
[AGENTS.md](../../../AGENTS.md), [tasks](../../../docs/workflow/tasks.md),
[naming](../../../docs/workflow/task-naming.md). One code per session.

1. **Issue.** With a number: `gh issue view N --json state,title,body,labels`.
   Without one: search for a duplicate, then create it
   ([backlog](../../../docs/workflow/tasks.md#backlog-in-github-issues); who
   creates it: [sessions](../../rules/claude-code-sessions.md)).
2. **Code** `ARC-<TYPE>-<N>` from the `type:*` label. Confirm once that no remote
   branch (`git ls-remote --heads origin`) or PR already works on it.
3. **Readiness** ([Definition of Ready](../../../docs/workflow/tasks.md#definition-of-ready)):
   one result, one PR, at most three components, criteria an agent can check. Find
   the `Requirements:` rows in the
   [coverage matrix](../../../docs/requirements/coverage.md) (`cut -c1-300` of the
   requirement's page, `coverage/<FR code>*.md`). A task too big is sliced; a contradiction or a missing
   input goes with options to the coordinator, or to the owner
   ([who decides](../../../docs/workflow/orca.md#who-decides)).
4. **Worktree and branch**: `git fetch origin main`, own worktree, branch
   `arc-type-n-slug` (or the assigned one) from `origin/main`
   ([worktrees](../../../docs/workflow/tasks.md#worktrees)); an Orca workspace
   is that worktree, only the branch is switched
   ([Orca](../../../docs/workflow/orca.md)). A slice of a
   [stack](../../../docs/workflow/tasks.md#stacked-prs) branches from the lower
   slice's pushed branch instead (`git fetch origin` first). Check `pwd`. A
   worktree without
   `.claude/settings.json` gets a copy of the main checkout's.
5. **Status**: set the label `status:in-progress`; in Orca also the
   [workspace card](../../../docs/workflow/orca.md#the-workspace-card).
6. **Orient narrowly**: [where is what](../../../docs/architecture/where-is-what.md),
   then the issue's entry files; a wider search: one Explore subagent called with
   `model: sonnet` (at most 40 lines back); mechanics: `arc-exe-reader`, `effort: medium`.

Finish with `/arc-finish`, a task of a group, joined stack or train with `/arc-group-finish`; both take the checks from `/arc-checks`.
