# [FR-LIGHT-012](../lighting-time.md#fr-light-012) — Saving time and the applied scheme

Status: Implemented

## Implemented

The session snapshot (since ARC-DEV-122 it stores all three of the original's clocks, schema 70; the current schema is 112) carries the clock with its pause and the applied scheme; F7/F8, the save list (ARC-UI-010) and the in-game menu save and load them, the day and night driver is rebound; queue events are saved (goods restock, ARC-WORLD-094).

Evidence: `SnapshotRestoreTests` and the smoke stage `eye-light`, which saves and loads.

## Left

None.

## Documents

[Session snapshot](../../world/game-session-runtime.md#snapshot-schema-62), [quick save](../../rendering/terrain-viewer.md#quick-save-and-quick-load-arc-world-011)
