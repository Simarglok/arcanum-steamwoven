# [FR-LIGHT-002](../lighting-time.md#fr-light-002) — Time flow, stop and explicit wait

Status: Partial — in the viewer

## Implemented

Time runs by itself (8× the admitted host time), also behind the palette and a dialog; the Menu pause is held only by the Esc menu and its save and load lists (ARC-DEV-126), "+1 hour" in the palette is an explicit wait;

ARC-WORLD-1160: the key S and the bar's Sleep button open the sleep or wait window, a press runs hourly steps that jump the clock (the same jump as a world-map step: due events fire once and late) with the original's lengths, 50 ms and 200 ms real-time timing, until-07:00 / until-20:00 / until-healed ends, the hourly light apply held and the screen faded while it runs ([contract](../../world/sleep-window-runtime.md));

a turn-based combat round stops game time in the session (ARC-COMBAT-003), and in the viewer the round runs (ARC-COMBAT-020).

An unlit map runs on the same frame step with the same Menu pause and event-queue passes (`AreaFrameDriver`, ARC-DEV-124, MIG12 S5).

The hero's bed, the NPCs' beds and the encounter that closes the window are built (ARC-WORLD-1162, -1159), in the original's window art (ARC-UI-1363).

## Left

Under the faded screen the hero's sleeping flag and the bed's nudge are not written (no issue, not visible).

## Documents

[Clock](../../world/game-clock-runtime.md), [lighting](../../rendering/area-lighting.md#viewer-controls)
