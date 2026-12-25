# Owner checks: step format and parser

The owner's manual checks are read as one list with `./arcanum qa`. They are kept in one file per task in
[owner-rechecks](../project/owner-rechecks/README.md) and, for the tasks before 2026-12-26, in
[owner-recheck-list.md](../project/owner-recheck-list.md). This page fixes the
format of a check, so one parser reads it for every consumer: the local `./arcanum qa` page, the status write-back, the
Ctrl+B report tag and the in-game overlay (slices of epic #2185, ARC-DEV-2186 is the first). A row that the parser cannot
read is a failure of `python3 -B tools/docs_check.py`, so a malformed row never reaches a reader.

## Where a new check goes

Into a new file `<code>.md` in [docs/project/owner-rechecks](../project/owner-rechecks/), `<code>` being the task code, that starts with the task's section. No index names it: a second
file that every task edits would conflict as the one list did. The old list takes no new section (`docs_check.py` refuses
one whose heading is dated after 2026-12-27); its sections stay where they are, so links to them hold, and their statuses
and further steps are written there.

**A branch that still adds to the end of the old list** merges as before while it is the only one. If it conflicts there with
`main`, take `main`'s version of the list and put the branch's own section into its file.

A union merge of the one list (`merge=union` in `.gitattributes`) was tried instead and refused: git joins the lines both
sides share, so two sections added at the same place come out with one table header between them, and a row whose status both
sides change comes out twice (`MergeTests` in `test_owner_checks.py`). GitHub's merge does not read the attribute either.

## The format

- **Section.** A heading `## ARC-TYPE-NNN — title (PR, date)`: the task code first (the type of
  [task naming](task-naming.md), then the number), then free text. A heading without a task code may hold no step table.
- **Step table.** Inside a section the header row is `| # | Step | Expected … | Status |` (the third title may continue, for
  example `Expected (from the original executable)`), then the separator row, then one row per step. A table ends at the
  first line that is not a row; a later row of the same section needs its own header and separator. A pipe inside a cell is written `\|`.
- **Step id.** `ARC-TYPE-NNN#k`: the section's task code, `#`, and the row number `k` (a positive integer, no leading
  zero) from the `#` column. The cell holds only `k`; a full id is accepted when its code is the section's. `k` is unique
  in a section; the id is unique in the list and the folder together. Steps are only ever appended or marked, and a number is not reused, so an id
  names one check for good.
- **Step**, **Expected**: non-empty text in game terms (repository text only; no screenshots or game content).
- **Status.** One of `open` (not compared yet), `same` (the owner saw the original do the same), `differs` (the owner saw a
  difference; the note links the issue that follows it) and `cannot-test` (the owner cannot run the step; the note says why).
  A note may follow in `(…)` or `[…]`, for example `same (5 pieces, owner 2026-11-12)` or `differs ([#1234](…))`. Only the
  first word decides the status.

## Ctrl+B tag (ARC-DEV-2189)

The page writes the step the owner picked to `local/qa/active-check.txt` (not the one it selects itself after a mark, ARC-DEV-3841); the viewer's Ctrl+B report then carries the line
`Check: ARC-TYPE-NNN#k` (before its first heading), which the page reads to list a step's reports. The format of the id is the
one above; see [the toolchain](toolchain.md#owner-qa-page-arc-dev-2187) and [the viewer](../rendering/terrain-viewer.md).

The viewer's overlay writes the file only for a step the owner picked there (ARC-DEV-3245), so the step it shows by itself tags
nothing until picked. A report is tagged only with a live check (ARC-DEV-3130): the active file is no leftover of a failed clear (ARC-DEV-3913, [the viewer](../rendering/terrain-viewer.md#owner-checks-overlay-arc-dev-2190)), is younger than 12 hours, the `checks.json` beside it is
younger than 72 hours (and dated no more than 1 hour ahead of the clock) and lists the step, and the step was not answered more than 12 hours ago; otherwise the report carries no `Check:` line. See
[the toolchain](toolchain.md#owner-qa-page-arc-dev-2187) (`./arcanum qa refresh` rebuilds the list).

## In-game overlay (ARC-DEV-2190)

`./arcanum qa` also writes the list as `local/qa/checks.json` for the overlay of the viewer (Ctrl+Q, on only with
`./arcanum qa overlay on` or `ARC_OWNER_QA=1`), which records `same` / `differs` / `cannot-test` with a note into
`local/qa/results.jsonl` and sends a Ctrl+B report tagged with the step. See [the viewer](../rendering/terrain-viewer.md#owner-checks-overlay-arc-dev-2190).
For a check of the interface's look, **Ctrl+U** shows where each element comes from: judge only kit parts
([source overlay](../ui/steamwoven-interface-trd.md#source-overlay-arc-ui-4215)).

## Triage: both channels together

Owner rule 2026-11-18: after the owner plays, read the Ctrl+B reports and the QA
overlay answers in one pass and cross-match them; a report may explain a failed
check and the other way round, and one channel alone misses answers (a report
tagged with a step can leave that step `open` in the results).

- The answers are in `local/qa/results.jsonl` of the owner's main checkout (with
  `checks.json` beside it). The dated report folders are in `reports/` beside
  where the game was started (for the package built in the main checkout,
  `artifacts/packages/macos/reports/`), else in the game's user folder
  ([where a report goes](../player/alpha-build.md#9-reporting-a-bug-ctrlb)): look
  in each. A report's `Check: ARC-TYPE-NNN#k` line answers that step.
- Run the log watchdog on each unhandled report folder (and the game's `godot.log`) first:
  `./arcanum watchdog PATH...` (a report's `report.md` carries the hits over the whole session, beyond the 120 s of `log.txt`) ([log watchdog](toolchain.md#log-watchdog-arc-dev-4150)). A hit
  (a destroyed object's heartbeat, a repeated destroy, repeated refused talks, a dialog window
  without a node) is a lead to read in the log and cross-match like a report, not a verdict.
- Link every answer and report to its issue (search the issues for the report's
  folder name) and file an issue for each new need.
- Report one table: check, answer, report, issue, state.
- A handled report is moved, never deleted, to the reports' `archive/`
  ([archiving](../player/alpha-build.md#9-reporting-a-bug-ctrlb)).

## The parser

`tools/local_dev/owner_checks.py` (Python standard library only, no writes):

```sh
python3 -B -m tools.local_dev.owner_checks                     # this checkout's checks: summary and problems
python3 -B -m tools.local_dev.owner_checks --ref origin/main   # the checks as they are on a ref
python3 -B -m tools.local_dev.owner_checks --file PATH         # one file alone
python3 -B -m tools.local_dev.owner_checks --json              # steps and problems as JSON
```

From Python: `parse(text)` and `parse_file(path)` read one file, `parse_pages(pages)` and `parse_ref(ref)` the list and the folder; all return `Parsed` (`sections`, `steps`, `problems`);
a `Step` has `id`, `code`, `type`, `task`, `number`, `step`, `expected`, `status`, `note`, `line`, `section_title`,
`section_line` and `path` (its file); a `Problem` has the 1-based `line`, a `message` and the `path`. `parse_step_id(text)` splits an id. A reader in another
language (the C# overlay) takes the `--json` output, or the same format: the step id pattern is
`^(ARC-([A-Z]+)-(\d+))#([1-9]\d*)$` and the status words are fixed above. The exit code is 1 when a row cannot be read.

Reading from a ref or a file never changes a checkout; a writer of statuses (`./arcanum qa apply`) is a later slice and
works through a docs PR. The local page that lists the steps and records the owner's results is `./arcanum qa`
([owner QA page](toolchain.md#owner-qa-page-arc-dev-2187), ARC-DEV-2187).

Tests: `python3 -B -m unittest tools.local_dev.test_owner_checks` (synthetic lists only).
