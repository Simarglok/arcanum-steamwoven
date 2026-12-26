# [FR-CONTENT-007](../content-product.md#fr-content-007) — Randomness belongs to gameplay state

Status: Implemented

## Implemented

The session generator SplitMix64 with a seed and a position in the snapshot, roll labels (ARC-WORLD-019); the hero's attack rolls from it; the gambling roll thrown in advance and saved (`gamblingRoll`, ARC-UI-1740).

The GI6 switch (ARC-DEV-077): on load, Steamwoven restores the saved generator, Original continues the host's running generator, as the original does.

New sessions are seeded by the clock, tests and smokes by 0 (ARC-DEV-080); the gambling roll is saved (schema 101, ARC-UI-1740).

Evidence: `SnapshotRestoreTests` and `GamblingStateTests`.

## Left

None.

## Documents

[Session randomness](../../world/session-random-runtime.md)
