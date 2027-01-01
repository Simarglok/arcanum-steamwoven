# Local project data: what is used, what is legacy, how order is kept (ARC-DEV-4429)

The project keeps a lot of **untracked** data next to the checkout (`local/`, `artifacts/`, `research-private/`) and
in the player's home (`~/Library/Application Support/...`, `~/.codex`, `~/.claude`). On 2026-12-10 the disk filled
within days: `local/steamwoven-ui/work` and `archive` alone grew 31 GB in three days. This page is the inventory
taken that day, the classes, the quarantine that was applied, the retention rules the owner accepted and the
scripts that are still missing. [`./arcanum local-audit`](#current-inventory-arcanum-local-audit) prints the same tables
for today. [Which builds may be deleted](build-retention.md) stays the authority for `artifacts/`
(`./arcanum clean`); this page does not change it.

Sizes are `du` of 2026-12-10 (GB = 10^9 bytes); "30 d" is the bytes of files whose last write is within 30 days, so
it is a growth figure for young folders and a "touched recently" figure for old ones. The project is younger than
two months, so "30 d" close to the size means "all of it is new".

## Rules of this page

1. **Nothing is deleted** by hand. Legacy items are *moved* into `local/trash/<same relative path>` with `mv` on
   the same disk, and a move by hand adds its row to `MANIFEST.tsv`; the owner's words 2026-12-10: the trash is a temporary quarantine so nothing important is lost now.
   Since 2027-01-01 it [empties by age](#emptying-the-trash-by-age-arc-dev-6950), and only that command deletes in it. The quarantine of 2026-12-10 is no longer in the checkout
   ([where it is](#what-was-moved)).
2. Nothing outside the main checkout's `local/` is moved by this task. Outside items are only listed and classed.
3. Doubtful items are `keep` and were listed as [owner questions](#owner-questions) (answered 2026-12-10).
4. Before a move: no process has the path open (`lsof`), no open workspace's task or branch names it, `git grep` on
   `origin/main` finds no tracked code or doc reading it, and the HD pack coordinator confirmed the list for
   `steamwoven-ui/` and `res09*` ([evidence](#checks-before-the-moves)).

## Current inventory: `./arcanum local-audit`

`./arcanum local-audit` (ARC-DEV-4430) prints the inventory of today: one row per top-level entry of the main
checkout's `local/` and `local/steamwoven-ui/` and per place outside the checkout, with size on disk (as `du`), the
bytes of files written within 30 days, the last write and the class. It runs from any worktree, reads only names and
file metadata, and never writes, moves or deletes; APFS clones count in full in every copy, so a size can be more than
deleting the folder frees; a missing folder is a normal state. Folders it
cannot read are counted in the row that holds them, which then says that its size is incomplete. The class comes from the first matching pattern of the tracked
[`local_audit_rules.json`](../../tools/local_dev/local_audit_rules.json); an entry without a rule prints as
`unclassified`: give it a rule there; only a task folder directly in `local/` falls under R8. The tables below are the record of 2026-12-10 and are not
updated.

`./arcanum local-audit --outside` (ARC-DEV-4435) prints only the places outside the checkout: the monthly report of
[R9](#retention-rules-accepted-2026-12-10). Nothing schedules it: a session runs it once a month and gives the table to the
owner, who decides. A missing place is skipped. A place that macOS keeps closed to the terminal prints as `unreadable`,
not as 0.

`./arcanum local-audit --real` (ARC-DEV-6953) adds the column "Deleting frees": the space that comes back when that folder alone is
deleted. APFS clones share their blocks, so on 2027-01-01 three full kit copies looked like 2.5 GB and took 0.02 GB. Files with the same
physical first block are clones; such a file counts only when all its clones are in the folder. macOS also says how many
clones and hard links a file has, so a copy outside the folders of the tables is noticed too. Files are opened to ask for
the block, and their content is never read. Below the tables stand the free space, what all folders take together, the sizes of `~/.claude`
and `~/.codex` (no file there is opened), the local Time Machine snapshots, and git's merged local branches and loose objects.

- **What it cannot see:** blocks shared in part. A clone that was changed later counts as shared whole, or as not shared at all when its first block was
  changed, so a number can be too small or too large. Local snapshots
  hold deleted space until they expire, so the disk may gain it only days later.
- A row that is a link says `only a link`: deleting it frees nothing of its target.
- Off macOS and on another file system the column says `unknown`.

## Weekly report (ARC-DEV-6953)

`./arcanum local-audit --weekly` makes the report when the last one is 7 days old, else it says "not due". `./arcanum daily` runs it after
every day's work, also on a day without a build or with a failed one, but not when it was stopped; its lines go under the day's report. A report that fails is a `WARNING` there, never a
failed build, and the next day tries again; while the owner plays it waits for the next day. `--weekly --dry-run` makes it on any day and saves nothing.

- **It removes and moves nothing.** It writes only `local/data-report/<day>.json` (the numbers) and `<day>.md` (the whole report with all
  tables and folders) in the main checkout.
- **The five largest changes** since the last report. A change is the smaller one of the changes of both sizes, because a new clone
  makes its own folder look larger and the folder of the other copy look smaller, and neither is growth. A folder with rows of its own inside counts without them.
- **What the rules would let go**, as estimates without reading a picture: `local-sweep` (its own plan), `tidy --task` for the folders
  of closed tasks and `tidy --trash`. The last two are upper bounds: a file whose content is nowhere else, or that the image registry does not know,
  stays. [Protected data](#protected-working-data-arc-dev-6941) is never in them. When GitHub, git or `lsof` does not answer, the line says `unknown` with the reason.
  Before a clean-up the dry run of the command itself decides.
- **A `WARNING` below 80 GB free** (10^9 bytes), with the largest folders of each command by name.

## Protected working data (ARC-DEV-6941)

[`tools/local_dev/protected_data.json`](../../tools/local_dev/protected_data.json) is the one list of working data that no
clean-up command removes or moves, each entry with its reason. `./arcanum tidy --task`, `tidy --kit-copies`, `tidy --trash` and
`local-sweep` all read it, in the dry run too. Owner decision 2027-01-01 («да, удаляй всё из списка и заводи задачи по
улучшениям. И будь аккуратнее чтобы не зацепить что-то важное. Перепроверяй перед удалением»), on the proposal of one such list.

- **Who may change it:** only the owner's word adds, changes or removes an entry; the PR quotes it.
- **`names`** protect a file or folder of that name at any depth (`other-service`); **`paths`** protect one place below `local/`.
  Case does not count.
- **What is protected:** the entry, everything below it, and the folder that holds it from going whole. The command names what it
  found and why. A folder that cannot be read counts as protected. The check runs again right before a removal or a move.
  A listed path that is not there is told in a `WARNING` line: moved data is protected no more.
- **The list is missing, broken or empty:** the command refuses its whole run with exit 1, also `--scratch` and `--temp` given
  together with `--task`, `--kit-copies` or `--trash`.
- **Its limits:** a command reads the list of its own checkout, so a workspace older than an entry (or than this list) does not know it:
  run the clean-up from a checkout at a fresh `origin/main`. Removing by hand, `image_archive.py remove` and the other tools that
  write `local/` do not read the list. A new clean-up command calls `protected_data.load()` and `reasons()` first.

## Moving outdated data: `./arcanum local-sweep`

`./arcanum local-sweep` (ARC-DEV-4431) lists what the [retention rules](#retention-rules-accepted-2026-12-10) R4, R5,
R6 and R8 let go from the main checkout's `local/`: one line per move with size, rule and evidence. It is a dry run
unless `--apply`, which renames each path to `local/trash/<same path below local/>` and adds its row (from, to, size in
bytes, rule, evidence, date) to `local/trash/MANIFEST.tsv`. It and `tidy --task`, which uses its code, are the only ones that write `local/trash/`. A rename
works on one disk only, never copies and never replaces a path; the sweep deletes nothing. A second move of the same path gets the ending `~2`.
R1 has no part here: `./arcanum tidy --task` removes `work/<TASK>` ([T1](#temporary-files-of-a-worker-rules-t1-t5-arc-dev-5128)) and makes the R4, R5 and R8 moves of its one task,
and `./arcanum tidy --scratch` removes orphan Claude scratch folders (T3).

- **When a period starts:** when the task's GitHub issue closed, or at the newest write below the path if that is later.
  Codes from before 2026-11-12 are no issue numbers.
- **Whose batch (R6):** the task [its name](#names-of-working-folders-arc-dev-6951) says plus the tasks that hold its files in the image registry; all
  of them must be closed. The closing of the issue stands for "installed or rejected".
- **Refused, with the reason:** a path that is or holds [protected data](#protected-working-data-arc-dev-6941), one a process has open (`lsof`), one that an open issue (title, text, comments), an
  open workspace or a tracked file on `origin/main` names (this page, the audit rules and the protected list do not count; a bare task code
  is prose, `archive/<TASK>` or the quoted name is the folder), a link, a folder with unreadable files, the only copy of
  an image marked `final`, and `composites/<TASK>` without images in `archive/<TASK>/`.
- **Left for the owner:** a path whose task nobody can tell, such as a batch without a number, is listed and stays; so are the folders of `work/` and `res095/pack-out/`
  without a task, which the sweep never moves.
- `archive/<TASK>/final/` always stays. The image registry keeps the rows of moved files and `--apply` notes on each
  where its file went (ARC-DEV-5378). `image_archive.py verify` counts them as `quarantined`, also after `local/trash/`
  left the checkout; a file missing without such a note still fails. When the sweep was killed before it wrote the notes,
  run `python3 -B tools/steamwoven_ui/image_archive.py quarantine` while `local/trash/` is still there.
- When GitHub, git or `lsof` does not answer, nothing moves and the command exits 1. `--apply` asks `lsof` and reads the
  file dates again right before each move.

## Names of working folders (ARC-DEV-6951)

Owner decision 2027-01-01 («да, начинай остальные улучшения по уборке»): a new working folder says in its name whose it is. This holds for each folder
directly in `steamwoven-ui/inbox/`, `outbox/`, `codex-work/`, `work/` and in `res095/pack-out/`.

- **The name holds a task code**, anywhere in it: `ARC-UI-6951`, `ARC-UI-6951-buttons`, `interface-items-ARC-UI-6951`. A number alone is not enough for a new folder.
- **The tools refuse another name** and make nothing: every tool of `tools/steamwoven_ui` at the moment it makes the folder (`kit_guard.py`), `codex_batch.py run` before anything is sent, and
  `hd_pack.py stage`. A folder made by hand, by a shell command or by another program is not stopped: the same rule holds, and the sweep lists it.
- **An old folder goes on:** a tool reads and writes a folder that exists. An old batch also goes on in the other batch folders and in `work/`, but `codex_batch.py run` needs its `outbox/` or `codex-work/`
  folder; a dry run always works. When the folder is gone, the old name (also one written in a tool or in the prompt library) is refused: give the batch a new name, or `--out work/<TASK>/...`.
- **One standing name:** `pack-out/interface-redraw-4x`, the staging build of the HD pack, belongs to no task.
- **Whose a folder is** (`tools/local_dev/folder_names.py`, for the sweep and `tidy --task`): the task code decides, whatever other numbers follow (`ARC-UI-6216-a9095` is 6216's). Without a code, a number that
  stands alone counts when there is such an issue and it is no date, year or usual picture size. Any other number of an open issue in the name holds the folder back.
- **The old folders without a task** are listed at the end of the sweep's dry run (`no known task`), those of `work/` and `pack-out/` too. Nothing touches them without the owner's word on the list.

## The image registry (ARC-DEV-6952)

Every file of the image archive and every registered pipeline file has one row (JSON, one per line) in the registry in
`local/steamwoven-ui/archive/`. `tools/steamwoven_ui/image_archive.py` is its only writer; a tool that reads it calls
`image_archive.read_rows` (`signature` tells it of a later write), never a file by name. The registry has one of two layouts, and the tool works with both:

| Layout | Files |
| --- | --- |
| whole | `registry.jsonl` holds every row |
| split | `registry-files.jsonl`: the rows of files that exist; `registry-history.jsonl`: the rows of quarantined and closed files; `registry.jsonl`: only a text that says so |

- `image_archive.py split` counts the rows per status and task before and after and changes nothing; `split --apply`
  splits. It holds the lock for the whole step, keeps the old registry as
  `local/steamwoven-ui/registry-backups/registry.before-split.jsonl`, reads both files back and compares every row, and only
  then puts the text in the place of `registry.jsonl`. After a stop the same command finishes the split; until then the whole
  `registry.jsonl` is valid.
- A row changes the file with its note: `quarantine`, `close`, the sweep's `--apply` and an `add` of the same content move it.
  A write that changes both files goes through `registry-pending.json`, so a stopped one is read as done and the next writer
  finishes it.
- **A working copy older than the split** stops at the text with `ERROR: Expecting value: line 1 column 1 (char 0)` before it
  changes a file or a row; its `tidy` and `local-sweep` then keep everything that needs the registry. Merge a fresh
  `origin/main` into it. Do not run `split --apply` during a `local-sweep --apply` of such a copy: the sweep could then not note its
  moves, and `image_archive.py quarantine` has to be run after it.
- Never delete the text in `registry.jsonl`: an old tool would start an empty registry there. The new tool refuses a
  registry of which one of the three files is missing or broken, or whose `registry.jsonl` is empty.
- The whole layout comes back by joining the two files into `registry.jsonl`, while no `registry-pending.json` is there.
- `registry.jsonl.bak-*` are copies older tasks made by hand. No tool reads them; `split` names them, the owner decides.

## Emptying the trash by age (ARC-DEV-6950)

`./arcanum tidy --trash` removes from `local/trash/` what has lain there for 14 days (R10). It is a dry run unless `--apply`. Owner decision
2027-01-01, on the proposal «Срок для корзины: через 14 дней удаляется сама» («да, удаляй всё из списка и заводи задачи по улучшениям. И будь аккуратнее
чтобы не зацепить что-то важное. Перепроверяй перед удалением»).

**Who runs it and when:** the coordinator, by hand, once a week with the other clean-ups ([orca](orca.md)): first the dry run, then `--apply`.
`./arcanum daily` and the workers do not run it.

- **The age** is that of the file's row in `MANIFEST.tsv` (decision of the coordinator): it may go from the 14th day after the row's date. The file's own date does not count. When
  several rows cover a place, the newest counts. Rows are never changed or removed: they are the record of the moves.
  A file that came more than a day after its row stays and is named. A folder moved by hand into a place that has an old row counts as old when nobody adds a row for it.
- **What goes:** a file whose content (SHA-256) the image registry knows, also with the status `unknown`, which the dry run counts apart: nobody has judged these pictures. An accepted picture (`final` in any row) goes only when a file in `masters/`,
  `baked/`, `masters-rejected/`, `archive/` or the installed HD pack has the same content.
- **What is named and stays**, however old: a file without a row; a content the registry does not know (every text, log and script); an accepted picture without
  such a copy; [protected data](#protected-working-data-arc-dev-6941), by its name and by the place it came from; an open file; a link. The owner or the coordinator decides
  about them ([a doubtful file](#what-a-finished-task-leaves-arc-dev-6949)).
- **Right before each removal** the file is judged again: size, date, content, the registry, the protected list, open files, and that the copy is still there. Then its
  line (path, size, SHA-256, reason) is written to `local/tidy-lists/trash-<time>.tsv`, and only then the file goes. Emptied folders go too.
- **Before the first removal** the registry notes the moves that a stopped sweep left without a note, so `image_archive.py verify` goes on counting them as `quarantined`.
- **Exit code 1**, with nothing removed: the manifest is missing (with `--apply`) or has a line that is no move, the registry cannot be read, the protected list cannot be used, or another
  clean-up or sweep runs. Also 1 when a file that was to go did not; it is named.

## Classes

| Class | Meaning | What happens |
| --- | --- | --- |
| `in use` | A named consumer exists: tracked code or doc path, an open issue, a running workspace, the installed HD pack or its update/rollback path | stays; a retention rule may still apply to its sub-folders |
| `keep` | Owner record: accepted masters, `final/` images, backups the [HD pack workflow](hd-pack.md) names, or a doubtful item | stays until the owner decides |
| `legacy` | No consumer found | inside `local/`: moved to `local/trash/`; outside `local/`: listed for the owner |

## Where the space goes (2026-12-10)

| Place | Size | 30 d | Note |
| --- | --- | --- | --- |
| `local/` before the quarantine | about 127 GB | | the owner's measure that day |
| `local/steamwoven-ui/` | 65.0 GB | 61.6 GB | `work/` 31.3, `archive/` 22.3, `pilot/` 4.0, `composites/` 3.7, `codex-work/` 1.0, `inbox/` 0.7 |
| `local/archive/` | 15.1 GB | 0.1 GB | one folder: `worktree-cleanup-2026-11-21` |
| `local/hd-font/` | 3.4 GB | 2.0 GB | 68 833 files |
| `local/res095/` | 3.4 GB | 0.3 GB | after the owner moved four sub-folders to the trash |
| `local/hd-packs` | 2.9 GB | 2.1 GB | **a symlink into the iCloud copy**; never a build target ([hd-pack](hd-pack.md)) |
| other `local/` folders | about 11 GB | | table below |
| `~/Library/Application Support/Arcanum Steamwoven Game/` | 15 GB | | `hd-pack-backups` 10.5 (180 folders), `hd-cache` 2.6, `map-cache`, `steamwoven-ui-backups` 0.07 |
| `~/Library/Application Support/Arcanum Steamwoven Profiling/` | 2.6 GB | 2.6 GB | profiling `.mip` caches |
| Godot `app_userdata` | 3.7 GB | 2.9 GB | per-viewer user folders |
| `~/.codex` | 13.9 GB | 9.8 GB | `thread_history_1.sqlite` 3.4, `sessions` 3.2, `archived_sessions` 2.8, `generated_images` 1.6 |
| `~/.claude/projects` | 2.9 GB | 2.9 GB | Orca/CLI transcripts |

Growth is driven by one thing: **captures and composites of HD kit tasks** (`work/<TASK>/cap*`, 47 folders of the
five tasks closed on 2026-12-10 alone are 11.9 GB) and the image archive, none of which had a rule for when they
may go.

## Inventory: `local/` of the main checkout

Writer = who creates it; readers = tracked code or doc that reads it (git grep on `origin/main`).

| Folder | Size | 30 d | Last write | Writer | Readers | Class and evidence |
| --- | --- | --- | --- | --- | --- | --- |
| `arc-render-008-evidence` | 0.12 | 0 | 2026-10-18 | ARC-RENDER-008 | none | legacy: no consumer, task merged long ago |
| `arc-ui-115` | 0.37 | 0 | 2026-11-22 | ARC-UI-115 pilot (a pre-update package: dlls) | none | legacy: build output, no consumer |
| `arc-ui-122-pilot` | 1.47 | 0 | 2026-11-22 | ARC-UI-122 pilot | none | legacy: handoff, candidate packs, no consumer |
| `arc-ui-126`, `-132`, `-144`, `-2917` | 0.04 | 0.03 | 2026-11-11..20 | old UI tasks | none (docs name the task anchor, not the folder) | legacy |
| `arc-ui-2890-column-menus` | 1.62 | 1.62 | 2026-11-22 | #2890 (closed); the generated chrome it tested is retired (ARC-UI-3142/3143) | none | legacy |
| `archive/worktree-cleanup-2026-11-21` | 15.06 | 0.08 | 2026-11-24 | #3057 worktree cleanup: unsaved evidence of deleted worktrees | its own README | `keep`: the only copy of unsaved work of deleted worktrees; [owner question](#owner-questions) |
| `chatgpt-walk` | 0.01 | 0 | 2026-10-18 | ChatGPT walk study | none | legacy |
| `codex-inbox` | 0.02 | 0.02 | 2026-11-22 | Codex gap batch of 2026-11-19 | none (docs name the `codex-inbox` *sub-command* of the kit scripts, not this folder) | legacy |
| `graphics-handoff-2026-11-10.md` | 0 | 0 | 2026-11 | a handoff note | none | legacy |
| `hd-font` | 3.42 | 2.02 | 2026-11-28 | `tools/hd_font` (`out/`), Codex deliveries | [hd-font](hd-font.md), [hd-pack](hd-pack.md) | `in use` (`out/`, `venv`); deliveries and `generative-comparison-*` (about 2.5 GB) are `keep`, [owner question](#owner-questions) |
| `hd-archive` | 1.6 | 1.6 | 2027-01-02 | `./arcanum hd-archive` (targets, state, `small/`: the one copy of the [small form](hd-pack.md#the-small-form-arc-dev-7069)) | the same command | `in use`; it prunes `small/` itself, never by hand |
| `hd-layout` | 0 | 0 | 2026-11-11 | a layout table | none | legacy |
| `hd-maps` | 0.46 | 0.46 | 2026-11-24 | HD town/world map picture work (ARC-RENDER-3065) | [hd-pack](hd-pack.md) (`maps-plan`) | `in use` |
| `hd-packs` | 2.87 | 2.05 | 2026-11-28 | symlink to the iCloud copy of the installed pack | 33 docs, the viewer's `--hd-pack` | `in use`; never moved or deleted |
| `hd-portraits` | 1.22 | 1.22 | 2026-11-22 | Codex portrait deliveries | [hd-pack](hd-pack.md) (`portraits-plan`) | `in use` (source of the portrait entries) |
| `original-oracle` | 0.05 | 0 | 2026-10-29 | `tools/original-oracle` (venv) | 45 files | `in use` |
| `qa` | 0 | 0 | 2026-11-25 | `tools/local_dev/qa.py` | owner-checks, QA tests | `in use` |
| `res094` | 0.87 | 0 | 2026-11-22 | ChatGPT-sheet pipeline: `venv`, `tools`, frames, `out` | `tools/hd_pack/res095/*`, [hd-pack](hd-pack.md) (`res094/venv/bin/python`) | `in use` |
| `res095` | 3.35 | 0.33 | 2026-11-28 | `fit_res095.py`, `pack_res095.py`, `hd_pack.py stage` | `ready/plan.json` and `pack-out/interface-redraw-4x` are the source and staging of the diff-only update and rollback ([hd-pack](hd-pack.md)) | `in use` |
| `res100` | 0 | 0 | 2026-11-10 | font demo | none | legacy |
| `res2992` | 1.17 | 1.17 | 2026-11-22 | HD town/world map upscales (#2992, closed) | [hd-world-town-map](../rendering/hd-world-town-map.md) names it | `keep`: a doc cites it; [owner question](#owner-questions) |
| `res3063` | 1.97 | 1.97 | 2026-11-22 | HD town map render path (#3063, closed) | none | legacy: closed, no consumer (the sibling `res3107` is already in the trash by the owner's word) |
| `res3065` | 0.29 | 0.29 | 2026-11-21 | HD world map staging (#3065, closed) | none | legacy |
| `res3106` | 1.10 | 1.10 | 2026-11-24 | HD town map pack kind (#3106, closed) | none | legacy |
| `steamwoven-ui` | 64.96 | 61.55 | 2026-12-10 | kit work | see next table | `in use`, split below |
| `token-audit` | 0 | 0 | 2026-11-19 | a token audit | none | legacy |
| `trash` | 63.7 (after the moves; 37.7 before) | | 2026-12-10 | this page | | the quarantine itself |

## Inventory: `local/steamwoven-ui/`

Writers: `tools/steamwoven_ui/*` and the HD kit tasks (`steamwoven-hd` agent, [HD playbook](../ui/steamwoven-hd-playbook.md)).

| Folder | Size | 30 d | Last write | Writer | Readers | Class and evidence |
| --- | --- | --- | --- | --- | --- | --- |
| `masters` | 0.08 | 0.08 | 2026-12-10 | accepted kit masters | playbook, TRD, `kit_install.py` | `keep` (owner record, the kit's source of truth) |
| `masters-rejected` | 0 | 0 | 2026-11-25 | rejected masters | `toolchain.md` | `keep` |
| `baked` | 0.18 | 0.18 | 2026-12-10 | the kit bake | playbook, `steamwoven-hd` agent | `in use` |
| `archive` | 22.30 | 21.70 | 2026-12-10 | `image_archive.py add`: every posted image, accepted ones in `final/` | playbook, AGENTS, skill | `keep` (`final/` is the owner record); the rest has no rule yet, see [R4](#retention-rules-accepted-2026-12-10) |
| `work` | 31.25 | 31.25 | 2026-12-10 | one folder per kit task (captures, bakes, backups) | playbook, `steamwoven-kit` rule | `in use` for open tasks (#2486, #4390) and the backups; closed tasks: their `cap*` folders moved, see [moves](#what-was-moved) |
| `pilot` | 3.99 | 1.18 | 2026-11-24 | `3058` kit pilot (closed) | kit-pilot doc, toolchain | `keep`, [owner question](#owner-questions) |
| `composites` | 3.74 | 3.74 | 2026-12-02 | composite images of closed UI tasks | TRD, toolchain, `gauge_kit.py` | `keep`; they duplicate `archive/<TASK>/composite`, [owner question](#owner-questions) |
| `codex-work` | 0.98 | 0.98 | 2026-12-10 | `codex_batch.py` run folders | TRD, toolchain | `in use` (running batches) |
| `inbox` / `outbox` | 0.73 / 0.50 | | 2026-12-10 | Codex batches (65 336 files in `inbox`) | skill `steamwoven-codex-images` | `in use`; finished batches have no rule, see [R6](#retention-rules-accepted-2026-12-10) |
| `census` | 0.57 | 0.57 | 2026-11-22 | the interface census | census docs, coverage | `keep` |
| `compare` | 0.25 | 0.25 | 2026-11-24 | `tone_check.py` | tool and TRD | `keep` (small) |
| `refs`, `small-sheets`, `material-sheet`, `material-samples`, `provenance`, `registry-backups` | 0.31 together | | 2026-11-20..12-10 | the kit scripts | the kit scripts and TRD (`registry-backups`, `material-samples`: no tracked reader, tiny) | `in use` / `keep` |
| `schematic-venv` | 0.16 | 0.16 | 2026-12-08 | a Python 3.14 venv for the schematic kit | `schematic.requirements.lock`; a process held it open during the inventory | `in use` |

## Inventory: outside the checkout

| Place | Size | 30 d | Writer | Readers | Class |
| --- | --- | --- | --- | --- | --- |
| `~/Library/Application Support/Arcanum Steamwoven Game/hd-pack-backups` | 10.46 | 2.63 | `hd_pack.py apply/relayout` (one folder per change) | `hd_pack.py rollback` | `keep` ([hd-pack](hd-pack.md) names them); `hd_pack.py backups prune` lists what [R7](#retention-rules-accepted-2026-12-10) lets go |
| `.../Game/hd-cache` | 2.57 | 2.57 | the game (mip cache of the installed pack) | the game | `in use`, regenerates |
| `.../Game/steamwoven-ui-backups` | 0.07 | | kit install | rollback of the kit | `keep` |
| `~/Library/Application Support/Arcanum Steamwoven Profiling` | 2.57 | 2.57 | profiling runs | profiling tools | legacy-candidate: owner question |
| Godot `app_userdata` | 3.73 | 2.93 | the viewer and labs, one folder per project name | the viewer | `in use`; labs' folders are regenerable |
| `~/.codex` | 13.93 | 9.78 | the owner's Codex | Codex | outside the project; see [R9](#retention-rules-accepted-2026-12-10) |
| `~/.claude/projects` | 2.88 | 2.88 | Claude Code and Orca transcripts | memory and resume | outside the project; see [R9](#retention-rules-accepted-2026-12-10) |
| `artifacts/` | 5.2 | | the launcher | the launcher | governed by [build-retention](build-retention.md) |

## Checks before the moves

- `lsof`: only `steamwoven-ui/schematic-venv` was open (a kit unit-test run); no process had a quarantined path
  open or as its working directory.
- Open workspaces: `arc-ui-2486-schematic-batch-1` and `arc-ui-4390-top-ring` (HD pack coordinator); their task
  folders `work/ARC-UI-2486` and `work/ARC-UI-4390` are not touched.
- `git grep` on `origin/main` for every moved folder name finds no path reading it (hits are task anchors in prose or
  sub-command names, listed in the inventory).
- HD pack coordinator: see [the answer](#hd-pack-coordinator-answer).

## What was moved

On 2026-12-13 the owner archived the whole quarantine of 2026-12-10, with its `MANIFEST.tsv` and `README.txt`, into
one archive outside the checkout. So `local/trash/` did not exist in the main checkout after that: a missing folder is a
normal state for every tool and rule here, and the next move creates it again with a new manifest.

On 2027-01-01 (ARC-DEV-6985, by the owner's word) 61 old places without a task, 308 trash files without a registry row and the three `registry.jsonl.bak-*` copies (74 997 files, 3.04 GB) went into one archive on the owner's external disk, compared by SHA-256 before the originals were removed, and 7 places (0.25 GB) into `local/trash/`; each of the 68 places has its row in the new `MANIFEST.tsv`, the other 34 on the list of [#6951](https://github.com/Simarglok/arcanum-steamwoven/issues/6951) stay.

`MANIFEST.tsv` holds one row per move with from, to, size, class evidence and date. The moves of 2026-12-10:

| Group | What | Count | Size |
| --- | --- | --- | --- |
| A1 | `steamwoven-ui/work/<TASK>` whole, closed tasks: `ARC-UI-2485`, `ARC-UI-3101-lens-look`, `ARC-UI-3101-lens-look-inv`, `ARC-UI-3152`, `ARC-UI-4219`, `ARC-UI-4220`, `ARC-UI-4229`, `ARC-UI-4237` | 8 | 0.3 GB |
| A2 | capture folders only of `ARC-UI-2933` (`cap*`) and `ARC-UI-4226` (`cap`, `capv`, `cent-*`); their masters, bakes and rings stay | 18 | 6.7 GB |
| B | `cap*` folders of the five tasks closed 2026-12-10 (`ARC-UI-2928`, `4330`, `4331`, `4388`, `4399`); `baked*`, `masters*` and `backup-*` stay | 47 | 11.9 GB |
| C | top-level folders with no reader: `arc-ui-115`, `arc-ui-122-pilot`, `arc-ui-126`, `arc-ui-132`, `arc-ui-144`, `arc-ui-2890-column-menus`, `arc-ui-2917`, `arc-render-008-evidence`, `chatgpt-walk`, `codex-inbox`, `graphics-handoff-2026-11-10.md`, `hd-layout`, `res100`, `token-audit`, `res3063`, `res3065`, `res3106` | 17 | 7.0 GB |
| earlier | by the owner's word before this task: `res3107`, `res095/{character_repair,combat119,topbar116,topbar120}`, `claude-worktree-patches/` (rows added to the manifest) | 6 | 37.7 GB |

Total of this task: 104 moves, 27.8 GB. A second round the same day, on the owner's word relayed by the HD pack
coordinator ("move what nothing uses"): `work/ARC-RENDER-3452` (0.6 GB) and `work/B-BUTTONS-SMALL` (0.02 GB), used
by nothing open (the code hits of `ARC-RENDER-3452` are task anchors in comments). Kept, because tools in git or open
issues use them: the kit work folders `B-BOARD`, `B-HARDWARE`, `B-BUTTONS`, `B-BUTTONS-FIX`, `B-BUTTONS-3269`,
`B-GAUGES`, and the accepted drawings and sources of `ARC-UI-3296` (`masters-final`, `ring`, `surfaces`), `ARC-UI-4226` (`masters*`, `baked`, `before-promotion`), `ARC-UI-2933` (`masters-*`, parchment). The HD pack coordinator's detailed answer later the same day confirmed this and allowed the trial `baked-*` and `masters-*` folders of `ARC-UI-3296` (12 folders, 1.2 GB), which moved too. Nothing under `res094/` or `res095/` was moved by this task.

Restore one item of that quarantine: ask the owner to take it out of the archive, then put it back at the `from` path
of its manifest row. An item still in `local/trash/` goes back with `mv local/trash/<path> local/<path>` (the parent
folder may need `mkdir -p`). After a restore below `steamwoven-ui/` run `image_archive.py quarantine`: it clears the notes
of the files that are back.

## Retention rules (accepted 2026-12-10)

The owner accepted R1-R10 as proposed on 2026-12-10 (R1 was replaced by T1 on 2026-12-20). Each rule that needs a tool
is a follow-up issue ([below](#scripts-and-rules-still-missing)).

| # | Class | Rule |
| --- | --- | --- |
| R1 | `steamwoven-ui/work/<TASK>` after the task's PR merged | deleted by the task worker at its end, not quarantined ([T1](#temporary-files-of-a-worker-rules-t1-t5-arc-dev-5128), owner decision 2026-12-20; replaces the quarantine and the 7 day step) |
| R2 | `work/<TASK>` of an open task | untouched |
| R3 | `masters/`, `masters-rejected/`, `archive/*/final/` | kept forever; they are the owner record |
| R4 | `archive/<TASK>/` other than `final/` | 14 days after the task's issue closed it goes to the quarantine (30 days until 2027-01-01, ARC-DEV-6950) |
| R5 | `composites/` | the archive copy is the record; `composites/<TASK>` goes with R4 |
| R6 | finished Codex batches in `inbox/`, `outbox/`, `codex-work/` | once the task is closed, `./arcanum tidy --task` deletes what is kept elsewhere or is made again ([rules](#what-a-finished-task-leaves-arc-dev-6949)); the rest goes to the quarantine 14 days after the batch is installed or rejected |
| R7 | `hd-pack-backups` | keep the newest 20 backups and every backup of the last 30 days; older ones need the owner's OK (rollback goes newest first); the tool refuses the backup the installed manifest still names: [`hd_pack.py backups prune`](hd-pack.md#prune-old-backups-arc-dev-4432), a dry run unless `--apply` |
| R8 | `local/<task folder>` (`arc-*`, `res3xxx`) | a task folder belongs to its issue; 14 days after the issue closes it goes to the quarantine unless a tracked doc names it |
| R9 | `~/.codex`, `~/.claude/projects`, Profiling, Godot `app_userdata` | outside the project: report the sizes monthly (`./arcanum local-audit --outside`); the owner decides; never touched by a script of the project |
| R10 | `local/trash` | [`./arcanum tidy --trash`](#emptying-the-trash-by-age-arc-dev-6950) deletes known drafts 14 days after their manifest row; everything else there needs the owner's OK, which names the items (until 2027-01-01: all of it) |

## What each tool already enforces

| Tool | Enforces | Does not |
| --- | --- | --- |
| `./arcanum clean` ([build-retention](build-retention.md)) | `artifacts/`: removes only DISPOSABLE and FAILED build payloads and outdated packages | nothing in `local/`, nothing outside `artifacts/` |
| `./arcanum local-audit --weekly` ([above](#weekly-report-arc-dev-6953)) | the weekly report: growth, real sizes, a warning below 80 GB free | removes and moves nothing |
| `./arcanum local-sweep` ([above](#moving-outdated-data-arcanum-local-sweep)) | R4, R5, R6, R8: moves into `local/trash/` with a manifest row (dry run unless `--apply`) | deletes nothing; leaves `work/` to `tidy --task` |
| `./arcanum tidy --task` ([below](#what-a-finished-task-leaves-arc-dev-6949)) | T1 and all other places of one finished task, with a list of what it removed (dry run unless `--apply`) | no copies of the kit, no `final/`, no file whose content is nowhere else |
| `./arcanum tidy --trash` ([above](#emptying-the-trash-by-age-arc-dev-6950)) | R10: empties `local/trash/` by the age of the manifest rows, with a list of what it removed (dry run unless `--apply`) | no file the registry does not know, no last copy of an accepted picture, no protected data |
| `./arcanum tidy` (#4427, [orca](orca.md)) | a worktree's regenerable ignored caches (`bin/` `obj/` `.godot/` `__pycache__/` `.pytest_cache/`, the `local/original-oracle/venv` and `local/hd-font/venv` environments, the FFmpeg build `local/ffmpeg` (not the packages' copy in `~/.local/share/arcanum-steamwoven-ffmpeg`), the copies of `./arcanum pad-prototype` in `local/pad-prototype`, a `.claude/settings.json` equal to the main checkout's); reports every other ignored path as `blocks Orca cleanup`, `--strict` exits 1; refuses in the main checkout (#4541) | other `local/` data, captures |
| `hd_pack.py` ([hd-pack](hd-pack.md)) | one writer, backup before every change, `rollback`, `stage` only under `pack-out/`, `backups prune` by R7 (dry run unless `--apply`) | never prunes on its own |
| `image_archive.py` | one registry of images, `final/` marking, `remove` of one image | no age rule, no sweep of non-final images |
| Orca "Delete merged workspaces" | removes merged workspaces once `tidy` cleared every ignored path (an Archive script blocks auto-removal of worker workspaces) | does not know `local/`, transcripts or Codex |

## Scripts and rules still missing

Each is a GitHub issue (numbers in the PR).

| # | Missing | Issue |
| --- | --- | --- |
| M1 | done by #4430: [`./arcanum local-audit`](#current-inventory-arcanum-local-audit) | #4430 |
| M2 | done by #4431: [`./arcanum local-sweep`](#moving-outdated-data-arcanum-local-sweep) (R4, R5, R6, R8) | #4431 |
| M3 | done by #4432: [`hd_pack.py backups prune`](hd-pack.md#prune-old-backups-arc-dev-4432) (R7) | #4432 |
| M4 | done by #4433: the `steamwoven-hd` agent, the `steamwoven-kit` rule and the [HD playbook](../ui/steamwoven-hd-playbook.md#running-an-hd-task-in-orca): captures only in `work/<TASK>/cap*`, accepted results to `masters/` and `archive/<TASK>/final/` before the PR, the sweep dry run and the size left in `work/<TASK>` before `worker_done` | #4433 |
| M5 | done by #5128: `./arcanum tidy --task TASK` and `--scratch` ([T1-T5](#temporary-files-of-a-worker-rules-t1-t5-arc-dev-5128)) | #4434 |
| M6 | done by #4435: [`./arcanum local-audit --outside`](#current-inventory-arcanum-local-audit), the monthly report of R9: sizes only, no removal | #4435 |
| M7 | done by #6953: [`./arcanum local-audit --real` and `--weekly`](#weekly-report-arc-dev-6953), the real sizes and the weekly report | #6953 |

## Temporary files of a worker: rules T1-T5 (ARC-DEV-5128)

Owner decision 2026-12-20: a finished worker leaves no temporary data behind. The cleanup of that day removed 115 GB
(`local/steamwoven-ui/work/<TASK>` of 42 closed tasks) and 30 GB (579 Claude scratch folders of removed workspaces).
Backups are not touched by these rules: the copies of the kit have [their own](#copies-of-the-shared-kit-arc-dev-6405), `hd-pack-backups` has R7.

| # | Rule |
| --- | --- |
| T1 | A task's `local/steamwoven-ui/work/<TASK>/` (captures, renders, variants, logs) is deleted by the task worker with `./arcanum tidy --task <TASK> --apply` after its PR merged (or the task closed without a PR) and after its images are in the archive (`archive/<TASK>/`, the accepted one in `final/`). A picture outside `cap*` that is nowhere else is named and stays. A backup of the shared kit lives in `local/steamwoven-ui/backup-pre-<TASK>/`, never inside `work/`. This replaces R1's quarantine for `work/<TASK>`. |
| T2 | Temporary files go only to the session scratchpad or `work/<TASK>/`, never to `/tmp` or any other place of the main checkout. |
| T3 | A Claude scratch folder (`/private/tmp/claude-<uid>/<workspace path with every non-alphanumeric character replaced by ->`) of a workspace that no longer exists is deleted by the coordinator's sweep, `./arcanum tidy --scratch --apply`. |
| T4 | Control: after relaying a task worker's report and releasing it, the coordinator checks that `work/<TASK>` is gone (or the report says why it stays) and runs the scratch sweep; it does both again before it ends. |
| T5 | Deleting frees nothing while Time Machine local snapshots hold the data; thinning them (`tmutil thinlocalsnapshots`) is the owner's call each time. |

`./arcanum tidy --task TASK` ([all its places](#what-a-finished-task-leaves-arc-dev-6949)) refuses `work/<TASK>` whole when it holds a `backup*` folder or
file (named: move it to `backup-pre-<TASK>/`), when a candidate set in it is not safe to delete (below), or when it holds images and `archive/<TASK>/`
is no plain folder outside it holding an image file of its own.

**Candidate sets** (ARC-DEV-5388, owner decision 2026-12-23): the `masters*` and `baked*` folders a task made for
itself inside `work/<TASK>` are deleted with it, only when every accepted picture is already in the shared
`masters/` or was replaced there by a later task. The tool compares SHA-256 of the content, never the name. A master passes when a file of the shared
`masters/` has its content, or when the task's own archive holds that content with the status `rejected` (and no `final` row;
`intermediate` proves nothing, the merge step gives it to everything not final; a `backup-pre-*` copy proves nothing
either). It also passes (ARC-UI-6090) when the task's archive holds it as `final` and notes the later task that replaced it
(`image_archive.py replaced`), whose archive holds another `final` picture of the same part; and when it is a copy of
another task's picture: that task's archive holds the content as `final` or `rejected`, and the task itself has no row of
it. Each archive file named here must still have its registered hash. A baked picture passes when it is the one its step's `manifest.json` names and the master (and step picture) named there passes. One picture that is missing or different, or one file the tool does
not recognise (another file type, a baked picture no manifest names, a symlink), is named and nothing of the folder
is deleted. The dry run lists each set that goes and why, and each
picture that goes without being in the shared `masters/`. What to do with a named picture:
[playbook, the candidate set after the merge](../ui/steamwoven-hd-playbook.md#running-an-hd-task-in-orca).
`backup*` folders are never touched.

`./arcanum tidy --scratch` (dry run; `--apply` deletes) lists the folders of `/private/tmp/claude-<uid>/` whose name
is not the name of an existing worktree of this repository, of any Orca workspace beside it (this and the other
repositories under the same `workspaces/` folder) or of a subfolder of one (the name is computed from each existing
path with the same character rule, one `-` per UTF-16 unit, so non-ASCII workspace names match). A folder with a file
modified in the last 24 hours or held open is skipped and named, and the folder of the running session always matches.
Only a folder whose name is the dashed form of a path under this repository's Orca workspace root
(`~/orca/workspaces/<repo>/`), of one of its worktrees or of its main checkout is a candidate. A folder of another
project's workspace, Orca's own working folder or a nested `-private-tmp-...` name is named as skipped and left alone
(ARC-DEV-5137); the dashed form is ambiguous, so an existing sibling project folder (`workspaces/<repo>-lab/`) claims
its names first, while the scratch folders of a removed project cannot be told apart and stay a known limit. A folder
not named after a path (not starting with `-`), such as a hand-made `/private/tmp/claude-<uid>/shots`, is named as skipped and left for the owner (it breaks T2). Before each removal the 24 hour and open-file checks run
again; `lsof` failing (exit above 1) refuses the whole sweep. It prints the count and size. Either mode changes nothing else and takes neither
`artifacts/` nor the rest of `local/`.

## What a finished task leaves (ARC-DEV-6949)

Owner decision 2027-01-01 («да, удаляй всё из списка и заводи задачи по улучшениям. И будь аккуратнее чтобы не зацепить что-то важное. Перепроверяй
перед удалением»). `./arcanum tidy --task TASK` lists every place of the main checkout's `local/` that belongs to one finished task, with its size, what
would happen to it and why. It runs from any worktree and is a dry run; only `--apply` changes anything. `TASK` is a plain code with an issue number; the command takes every folder of that issue, those with an ending too.

| Place | What goes | What is named and stays |
| --- | --- | --- |
| `work/<TASK>` | deleted by [T1](#temporary-files-of-a-worker-rules-t1-t5-arc-dev-5128): the PNG captures in `cap*`, logs and measured numbers told by their names (`*.log`, `log.txt`, `metrics.json`), checked candidate sets, every file whose content stays elsewhere | any other file: a render or variant outside `cap*`, a script, a photo, notes, a prompt, a provenance record. The task's worker archives it or removes it by name |
| `outbox/` | a picture whose content stays elsewhere | every other picture; the records of how pictures were made |
| `inbox/` | a picture whose content stays elsewhere; what `item_batch.py` draws again from the game's files, with the prompts and lists when no picture stays | the rest; the whole folder when a picture of it was refused or failed |
| `codex-work/` | the logs of the runs; a picture whose content stays elsewhere, also in the task's own `outbox/` or `inbox/` | the rest |
| `res095/pack-out/` | the whole staged pack, when every picture is in the installed pack or in a pack backup that R7 keeps | otherwise all of it |
| `archive/<TASK>/` but `final/`, `composites/<TASK>`, `local/<task folder>` | moved to `local/trash/` by R4, R5 and R8, when their time has come | `final/` always |
| `backup-pre-<TASK>` | nothing | goes by [`tidy --kit-copies`](#copies-of-the-shared-kit-arc-dev-6405) |
| any other folder with the task's number, two levels deep | nothing | named |

- **"Elsewhere"** is a file with the same SHA-256 in `masters/`, `baked/`, `masters-rejected/`, `archive/` or the installed HD pack, or a copy the same run leaves.
  A copy of the kit, a pack backup (but for `pack-out/`) and what goes to the trash in the same run prove nothing; while a candidate set goes, the archive drafts wait for the next run. What stays in a batch folder goes to the trash by R6.
- **A file the image registry lists where it lies** goes only when it is not `final` and an archive file has its content; its row is dropped.
- **Whose folder** ([names](#names-of-working-folders-arc-dev-6951)): the task code in its name, also with an ending (`ARC-UI-6216-i9138b`), or a number of an issue that stands alone (`interface-items-6216`; not a date, a year or a usual picture size), or
  the registry's rows of a batch. A folder of two tasks stays until both are closed, and so does one with the number of any other open issue in its name. When
  the number is there but the owner is not clear, the folder is named and stays.
- **Refused whole, with the reason:** its issue is open or unknown; it is or holds [protected data](#protected-working-data-arc-dev-6941); a file in it is open; a link is on
  the way; an open issue, a tracked file on `origin/main` or an open workspace names it (the workspace the command runs in does not count, and for `work/` none does).
- **Right before the removal** the folder is judged again and each file is compared with what was judged: size, date, content, open files, and that its copy is
  still there. A file that changed or came since stays. `local/tidy-lists/<TASK>-<time>.tsv` lists each removed file with its size, SHA-256 and reason.
- **Exit code:** 1 when GitHub, git or `lsof` does not answer (nothing is touched), when a step of `--apply` did not go as planned, or with `--strict` when a folder of `work/` is refused.
  A stopped run is finished by the next one; only prompts and lists of a batch whose `batch.json` went already stay, for R6.

**A doubtful file goes to an external disk, by the coordinator's hand.** The command itself writes to no other disk. What it names as existing nowhere else, and what
the owner calls doubtful, the coordinator packs into one tar in the project's folder on an external disk, reads the tar back from there and compares the
SHA-256 of every file with the original, and only then deletes the originals. When one file differs or the disk is not there, nothing is deleted.

## Copies of the shared kit (ARC-DEV-6405)

Owner decision 2026-12-27, for `local/steamwoven-ui/{masters,baked,provenance}`. The [HD pack's own copies](hd-pack.md#prune-old-backups-arc-dev-4432)
(`hd-pack-backups`) keep their rule R7.

1. **Before every write only the replaced files are copied**, to `backup-pre-<TASK>/` (`-2`, `-3` for a later run; `backup-pre-bake-<date>` for the plain run
   of `kit_install.py`): the old files, `copy.json` (what is replaced, what is added) and the hashes of the whole kit before and after. Kept 14 days.
2. **Once a day, before the first write of the day, the whole kit is copied** to `backup-full-<date>/`, compared by hashes. The last three are kept. When this copy
   cannot be made (space, an error, a difference) nothing is written. On APFS the copies are clones, which take space only for what the kit has replaced since.
   `kit_install.py full-copy` makes the copy of the day alone, with no installation.
3. **`./arcanum tidy --kit-copies` removes older copies**: a dry run that prints the list; `--apply` removes, under the kit's lock. The coordinator shows the
   owner the list before the first `--apply` (the owner's word on it is recorded in #6405).

`kit_install.py` makes both copies under the kit's lock, for `parts`, the plain run and `restore`; it is the only tool that writes the shared kit. The other kit tools, whose default output is the shared kit, are refused by
[`kit_guard.py`](../../tools/steamwoven_ui/kit/kit_guard.py) when they open, replace or remove a file of `masters/`, `baked/`, `provenance/rule/` or `provenance/fit/`: give them `--out`, `--masters` or `--local-root` with a copy
of the kit (`cp -cR`). The other folders of `provenance/` are the notes of image generation about its own runs; it writes them, and the daily full copy holds them.
`python3 -B tools/steamwoven_ui/kit/kit_install.py restore backup-pre-<TASK>` puts the kit back as it was before that run: old files back, added ones removed. It stops
before writing when a later run changed one of the same files, and copies the present state first, so it can itself be undone. `restore backup-full-<date>` puts the
whole kit back, with the loss of everything installed since. `--dry-run` lists the files.

What `tidy --kit-copies` does with a folder `backup-pre-*` or `backup-full-*`:

- **A full copy is told by its content** (tasks before ARC-DEV-6405 made full copies under `backup-pre-<TASK>` too): every file its `kit.sha` lists, or without that list every baked picture
  of the four manifests and at least 90 % of the masters. The newest three stay, however old.
- **What stays whole:** a copy that is or holds [protected data](#protected-working-data-arc-dev-6941), such as `backup-pre-2026-12-25-old-masters` or a folder `other-service`; a copy of one run younger than 14 days; a copy a tracked file of `origin/main` names (a tool with a pinned input, such as `menu_plate_edge.py`); one
  with an open file; one that holds a link; one without the kit's folders or with another name; an incomplete `backup-full-*`.
- **What stays of a copy that goes:** a master or record whose content is neither in the kit, nor in the image archive (a file under `final/` that still has its registered content; the drafts beside it go to the trash by R4), nor in a copy that stays;
  a baked picture whose master is known nowhere; every file outside the kit's layout. Each is named and left in its place; one copy of a content is enough.
- `lsof` or the lock not answering refuses the whole run.

## Our entries in the temporary folder (ARC-DEV-6400)

On 2026-12-27 `$TMPDIR` held 252,000 entries, most of them ours. Who makes them, and why none stays now:

| Name | Maker | Now |
| --- | --- | --- |
| `arcanum_nofocus-<hex>` (210,000) | clang: four empty folders for each build of the focus guard, a library for two processors | clang works in a folder of the build that goes with it (`focus_guard.build`) |
| `arc-steamwoven-kit-*` (331, 7 GB), `arc-dev-408-*` (8,900) and other `arc-*` | the viewer's smokes, when the viewer quit or was killed before its `finally` | they lie in the viewer's isolated folder (`ViewerAutomatedStorage.TempFolder`), and that one in the folder of `./arcanum smoke` |
| `arcanum-smoke-*` (576) | `./arcanum smoke`: the settings folder of each failed or stopped run | removed after every run, also a failed or stopped one; `--keep-settings` keeps it as `arcanum-smoke-kept-*`, which its user removes |
| `arcanum-test-home-*` (73) | `run_tests.py` and the test modules, when stopped | the runner ends its test processes and removes their homes |

A stop is SIGHUP, SIGINT or SIGTERM. After a SIGKILL nothing can clean up: the maker's process id is in the name, and the next run of the same kind removes the folder of a dead process (an `arcanum-run-*` only after a day without a change: the command of a killed run lives on).

`./arcanum tidy --temp` (dry run; `--apply` removes) clears what older runs left, directly in `$TMPDIR`: only folders whose whole name fits one of the patterns in
[`temp_folders.py`](../../tools/local_dev/temp_folders.py), only of this user, with no change below them for 24 hours, no open file (`lsof`), no running command that names them and no
living process in the name. A name without a process id that ends in a plain word (`arcanum-smoke-captures`) may be made by hand and stays. It prints counts, not names. `lsof` or `ps` not answering refuses the run. Other entries, such as `tmp.*`, `.tmp*` and nameless ones, are not told
apart from other programs' and stay.

### The nameless empty folders (ARC-DEV-6415)

On 2026-12-28 about 30,000 empty folders without a telling name lay there. Each kind of command was run once with its own empty `TMPDIR`:

| Name | Maker | Now |
| --- | --- | --- |
| six letters and digits (22,600) | the .NET SDK 10: two for each `dotnet build` and `dotnet test`, also when Godot builds the C# project | a `dotnet` run of `./arcanum run` has its own `TMPDIR`, `arcanum-run-<pid>-*`, which goes with it; the packager's is in its work folder |
| a GUID (5,400) | the .NET SDK 8, the same way; nearly all are from before the project moved to SDK 10 on 2026-12-24 | hardly any new ones; the same folder of the run |
| `.tmp` and six letters or digits (2,000) | not ours: the Codex CLI makes by far the most of them ([how it was found](#who-makes-the-tmp-folders)) | stays; Codex's to clean |

`git`, `gh`, `node`, the Python tests, `dotnet restore`, `dotnet msbuild -getProperty` and Godot without a C# build leave no such folder.

- What a command run with `--kind dotnet` writes to `$TMPDIR` is gone after the run: a result to keep goes to a path of your own. The other kinds keep the folder they were given.
- NuGet's locks (`NuGetScratch`) stay in the shared folder (`NUGET_SCRATCH`), since they guard the package folder that all runs share.
- A `dotnet` or a Godot build started outside the queue's `dotnet` kind and the packager still leaves two folders.

#### Who makes the `.tmp` folders

Codex without an account, on a local stand-in for its server, left none, so real runs were compared instead: the creation times of the 2,007 folders against the start and end
of the 182 image batches of those days (`codex_batch.py`; the times are in the records of its outbox, 5 s added to the end).

- 1,743 folders (87 %) were made while a batch ran; the batches cover 5 % of the time. One batch made none.
- 45 batches had an equal stretch without a batch right before them: 465 folders came during these batches, 5 in the stretches before.
- 264 folders were made outside the batches: 236 within the life of some other Codex session (within 10 s of it, by the times of the session files, which were not opened; to the second it is 211), 28 have no explanation.
- The one folder that is not empty holds Codex's own runtime files.

## Owner questions

Answered by the owner on 2026-12-10 (recorded in #4432):

| # | Question | Answer |
| --- | --- | --- |
| 1 | `local/archive/worktree-cleanup-2026-11-21` (15 GB): keep or quarantine | quarantined |
| 2 | `steamwoven-ui/pilot/3058`, `composites/`, the `hd-font` deliveries, packages and `generative-comparison-*`, `res2992` | quarantined, except `composites/ARC-UI-2481` and `ARC-UI-2482` (open issues then) and `res2992`, which stay |
| 3 | `Arcanum Steamwoven Profiling` and the numbers of R7 | Profiling quarantined (as `local/trash/outside/`); R7: the newest 20 plus the last 30 days |
| 4 | The rules R1..R10 | all accepted; nothing is deleted from `local/trash` without a separate owner OK (R10; since 2027-01-01 [by age](#emptying-the-trash-by-age-arc-dev-6950)) |

## HD pack coordinator answer

The HD pack coordinator (Orca chat "HD pack coordinator") was sent the lists A, B, C and answered (quoted from its
chat):

> Lists B and C: can be moved to `local/trash`. List A: can be moved, except: the kit work folders `B-BOARD`,
> `B-HARDWARE`, `B-BUTTONS`, `B-BUTTONS-FIX`, `B-BUTTONS-3269`, `B-GAUGES` (the kit tools in git read them, #4390 is
> redrawing the dome from `B-BUTTONS` right now and queued tasks need them); the accepted drawings and sources from
> #3296 (the loupe ring), #4226 (the bottom strip) and #2933 (the schematics parchment); snapshots from these tasks
> may be moved; `ARC-RENDER-3452`: asked to be left alone, move it only if the owner's OK names it.

The moves above follow this answer: `B-BUTTONS-SMALL` was kept with its siblings, the accepted material of the
three tasks stays and only their capture folders moved, `ARC-RENDER-3452` and `B-BUTTONS-SMALL` followed in the second round. The answer is informational;
the owner's OK for the moves was given on 2026-12-10.
