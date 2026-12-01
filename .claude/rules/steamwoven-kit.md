---
paths:
  - "tools/steamwoven_ui/**"
  - "tools/hd_pack/**"
  - "docs/ui/**"
---

# Steamwoven interface kit work

The rules of the kit are in the
[interface TRD](../../docs/ui/steamwoven-interface-trd.md). Lessons that apply
on top of it:

- Judge a part only on a real-size row (2560x1440) beside the original, in every
  state and at its real place; measure the original's per-state pixel shift,
  dimmed rows and visible mean colour before designing. Add no ornament and do
  not "improve" the original.
- A preview is scaled the way the viewer draws (linear or nearest, not Lanczos);
  prove "unchanged" by a pixel diff against the accepted picture; label stand-in
  parts on a capture; never disable a smoke check to get a capture.
- An accepted master is not in the game until it is baked into the installed set
  (`bake.py bake --dry-run` first); the runtime falls back to the HD pack without
  a message ([#3475](https://github.com/Simarglok/arcanum-steamwoven/issues/3475)),
  so check the part count.
- A Codex batch name carries the task number; check that
  `local/steamwoven-ui/inbox/<name>/` does not exist before writing it, since
  all tasks share that folder.
