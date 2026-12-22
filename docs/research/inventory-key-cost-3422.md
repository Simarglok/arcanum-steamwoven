# What the inventory key costs on the main thread (ARC-UI-3422)

Status: **Measured, trimmed** (work item ARC-UI-3422, [#3422](https://github.com/Simarglok/arcanum-steamwoven/issues/3422), 2026-12-22).
Follow-up of ARC-UI-3419, which warms the inventory window ahead of the key. The raw logs and captures stay local.

## Method

Release package built through `./arcanum run --kind export` from two commits of the same base: **before** (the base
plus local measurement spans) and **after** (the same plus the two trims below). Own user folder, a copy of the
player's slot, HD look, 2560x1440, pacing 60, `./arcanum run --kind solo --take-focus` (the focus-guarded numbers are
not comparable). The game opens and closes the inventory five times per run (`I` key as an input event); a local
measurement scaffold prints, per open, the CPU time of frame 0 (input dispatch, `_Process`, the deferred draw) with
JIT counters. Three runs per side, alternating. The scaffold and its spans are not in the PR.

## What the costs are made of

Frame without the key: about 3 ms of main-thread CPU.

- **Repeated open (the "14 ms")**: the input dispatch lands in frame 0. Of its 8-20 ms (same-run noise is large),
  `AreaInventoryPanel.Render` is about 3 ms, nearly all of it the **diagnostic text and button build** (about 2.8 ms:
  header, doll, take-off, wear, drop, use, read, pick and repair buttons, `_pc` text), which the original look hides
  (`ArtMode`) and never shows. The view query is about 1.1 ms, the rest is ordinary per-frame work (clock tick,
  world, hover). About 2.5 MiB is allocated per open.
- **First open (the "28 ms")**: JIT of 170-210 methods (8-25 ms), the first glyph runs of the window text
  (about 4 ms) and the **first set of a parameter on the lens ring shader** (about 9.5 ms: it parses the shader inside
  `AreaInventoryGridArea._Draw`, in the first draw). About 53 MiB are allocated by the first open (art and content,
  mostly pre-warmed by ARC-UI-3419).

## Trims (pure cost, same picture and behaviour)

1. `AreaInventoryPanel.Render` builds the diagnostic texts and buttons only when the diagnostic window shows
   (`!ArtMode`). A self-test accessor builds them on demand (`EnsureDiagnosticForSelfTest`), so the probes still read
   the same lists. Visible state (message, loot rows, take-all, focus, size) is unchanged.
2. `AreaKitLensRingView` sets its `side` shader parameter (1.0, the shader's own default) when the ring view is built,
   so the shader is parsed at panel creation, which the existing warm tick does before the key.

## Before and after (three runs per side, frame-0 CPU, ms)

| | before | after |
| --- | --- | --- |
| repeated open, median of 12 | 19.8 | 11.9 |
| repeated open, mean of 12 | 20.7 | 12.5 |
| first open, three runs | 101.5 / 92.8 / 77.5 | 88.6 / 87.4 / 86.2 |
| alloc per repeated open, MiB | 2.7 / 3.4 / 2.9 | 2.1 / 2.4 / 2.8 |

The repeated open gets about 40 % cheaper. The first open improves only within noise in frame 0: the ring shader parse
moves out of the key's draw, but the first-open JIT (21-25 ms) and the other first-use costs stay. They are not
removable by trimming and belong to a warm path (JIT of the window code before the key).

## Picture check

Captures of the viewport three frames after each open, before versus after, same slot: the third and fourth open are
**pixel-equal in all three pairs** (0 differing pixels of 3,686,400); the first open differs by one pixel; the second
and fifth differ in small areas of the live world (top-left corner, left edge) of the same size as the differences
between two runs of the same side.
