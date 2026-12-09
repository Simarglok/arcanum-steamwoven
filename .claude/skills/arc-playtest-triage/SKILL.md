---
name: arc-playtest-triage
description: Triage the owner's feedback after they played Arcanum Steamwoven - Ctrl+B bug reports and QA overlay (Ctrl+Q) answers together - into GitHub issues. Use when the owner says they played, sent reports or answered checks.
---

# Playtest triage

Follow [triage: both channels together](../../../docs/workflow/owner-checks.md#triage-both-channels-together)
and [reporting a bug](../../../docs/player/alpha-build.md#9-reporting-a-bug-ctrlb).
The answers are in the owner's main checkout (first line of `git worktree list`);
the report folders may be in several places (the triage section says where).
Report contents are original game content and never go into git or issue text
beyond a description in your own words.

1. Read the answers of `local/qa/results.jsonl` (with `checks.json`) and every
   unhandled report folder: `report.md`, the screenshot, `log.txt` from its end.
   Run `./arcanum watchdog PATH ...` on those report folders (and on the game's
   `godot.log`): it reads the report's `## Log watchdog (whole session)` section
   (counted over the whole session, not only the 120 s of `log.txt`) and the log;
   each hit (rule name, count, subject, times or log lines) is a lead for step 3.
2. Match them by the `Check:` line, the step id and the time.
3. For each item: search the issues (also by report folder name), classify
   against the original (`arc-exe-reader` when behaviour is in question), file
   what is missing.
4. Move only handled reports to `archive/` with their index line.
5. Report one table: check, answer, report, issue, state. Do not fix anything in
   this session: each issue is its own task.
