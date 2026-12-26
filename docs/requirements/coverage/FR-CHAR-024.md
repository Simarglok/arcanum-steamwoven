# [FR-CHAR-024](../characters-skills.md#fr-char-024) — Fate Points and deferred blessings

Status: Implemented

## Implemented

The hero's Fate Points and armed kinds of fate are stored in the session and the snapshot (schema 26): arming spends a point, cancelling returns it (up to 100), an event uses it; a full heal applies at once; the hero's attack uses "critical hit", the start of a conversation uses "good reaction"; the dialog action `fp` gives a point in the viewer with a hero (ARC-WORLD-054, checked against the exe FT1–FT8, oracle F3).

The Fate Point window (ARC-UI-1112: the Fate Points button and `F`; twelve toggle buttons that arm and undo the kinds through the session; the full heal pops up at once and a kind an event used pops its button up, [ledger FW1–FW6](../../research/ledger/ui-audio.md#fate-point-window-arc-ui-1112)) is the viewer's way to arm fate.

Each of the twelve kinds has its use: the critical hit and miss, the save against magick, the spell at maximum, the good reaction, the full heal and the six skill kinds (`FateKind`), and the script's fate point action runs (ARC-SCRIPT-2377).

Evidence: `FateStateTests` and `AreaFateWindowTests`.

## Left

None.

## Documents

[Fate Points](../../world/fate-points-runtime.md), [attack resolver](../../world/attack-resolver-runtime.md), [skills](../../research/skills-evidence.md)
