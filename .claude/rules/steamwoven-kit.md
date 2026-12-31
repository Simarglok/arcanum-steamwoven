---
paths:
  - "tools/steamwoven_ui/**"
  - "tools/hd_pack/**"
  - "docs/ui/**"
---

# Steamwoven interface kit work

The rules of the kit are in the
[interface TRD](../../docs/ui/steamwoven-interface-trd.md); how the HD epics are
worked (order of work, look approval, review checklist) is the
[HD playbook](../../docs/ui/steamwoven-hd-playbook.md); which tool lies where is in
[folders of the interface tools](../../docs/ui/steamwoven-tool-folders.md). Lessons
that apply on top of them:

- HD tasks go into `main` in
  [groups](../../docs/ui/steamwoven-hd-playbook.md#groups-one-full-check-run-for-several-tasks)
  with one full check run and one PR; every picture follows the
  [look rules](../../docs/ui/steamwoven-hd-playbook.md#look-rules-of-2026-12-25).
- Judge a part only on a real-size row (2560x1440) beside the original, in every
  state and at its real place; measure the original's per-state pixel shift,
  dimmed rows and visible mean colour before designing. Add no ornament and do
  not "improve" the original.
- A preview is scaled the way the viewer draws (linear or nearest, not Lanczos);
  prove "unchanged" by a pixel diff against the accepted picture; label stand-in
  parts on a capture; never disable a smoke check to get a capture.
- An accepted master is not in the game until it is baked into the installed set
  (`kit_install.py parts`, the only way to install into the shared kit,
  [playbook](../../docs/ui/steamwoven-hd-playbook.md#running-an-hd-task-in-orca)); the runtime falls back to the HD pack, so check the viewer's start-up
  `ARC-DEV-3475 kit:` line (part counts) and its per-part skip lines.
- Every smoke run and run from the workspace's source of an HD task passes
  `ARC_STEAMWOVEN_KIT`
  ([which runs find the kit](../../docs/ui/steamwoven-interface-trd.md#the-kit-runtime-arc-ui-2461)).
  Use the main checkout's baked folder, or, in any run that shows unaccepted
  masters, the task's own `local/steamwoven-ui/work/<TASK>/baked`
  ([playbook](../../docs/ui/steamwoven-hd-playbook.md#running-an-hd-task-in-orca)).
- Captures go only to `local/steamwoven-ui/work/<TASK>/cap*` of the main checkout.
  After the owner's OK and before the PR, the accepted masters go to `masters/` and
  the accepted image to `archive/<TASK>/final/` (`image_archive.py mark ... final`)
  ([where files go](../../docs/ui/steamwoven-hd-playbook.md#running-an-hd-task-in-orca)).
- Before `worker_done` run the dry runs `./arcanum local-sweep` and
  `./arcanum tidy --task <TASK>`, and report the sweep's last line, its lines that
  name the task and the size left in `work/<TASK>`. `local-sweep --apply` needs the
  owner's OK.
- End of task: after the PR merged and the images are in the archive, run
  `./arcanum tidy --task <TASK> --apply --strict`; it refuses when `work/<TASK>`
  holds `backup*`, images without `archive/<TASK>/`, or a candidate `masters*` or
  `baked*` picture that is neither in the shared `masters/` nor kept by the archive; what to do with a named one:
  [playbook, the candidate set after the merge](../../docs/ui/steamwoven-hd-playbook.md#running-an-hd-task-in-orca)
  ([T1-T5](../../docs/workflow/local-data.md#temporary-files-of-a-worker-rules-t1-t5-arc-dev-5128)).
  Temporary files go only to the scratchpad or `work/<TASK>/`; a kit backup to
  `backup-pre-<TASK>/`.
- Every new folder in `inbox/`, `outbox/`, `codex-work/`, `work/` and
  `res095/pack-out/` carries the task code (`ARC-UI-NNNN-name`); the tools refuse
  another name, and one made by hand follows the same rule
  ([names](../../docs/workflow/local-data.md#names-of-working-folders-arc-dev-6951)).
  Before writing a batch check that
  `local/steamwoven-ui/inbox/<name>/` does not exist before writing it, since
  all tasks share that folder.
