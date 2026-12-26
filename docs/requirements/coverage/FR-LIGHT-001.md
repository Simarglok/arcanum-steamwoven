# [FR-LIGHT-001](../lighting-time.md#fr-light-001) — One game clock and the day/night boundary

Status: Implemented

## Implemented

One session clock, started from the module's `rules/gameinit.mes`; the day is `[06:00,18:00)`; lighting, the HUD and the snapshot read this clock (ARC-UI-1111: the top strip's clock window and the clock button's time and date line, [clock](../../rendering/terrain-viewer.md#clock-and-date-arc-ui-1111));

the clock profile is tied to the verified exe (ARC-DEV-009).

The session keeps the original's three clocks: real, game and animation (ARC-DEV-122, MIG12 S3); a frame is admitted by the session and spent by the frame step (`FrameStep`, `Arcanum.World`, ARC-DEV-123, MIG12 S4) by the event deadlines on all three clocks together, ordinary game time advances only inside a frame, a jump (wait, world-map step, round second) advances the game and animation clocks together, and the snapshot stores all three (schema 70).

The world time read by the viewer's rules (hero walk, attack and spell, projectiles, effects, death animations, scenery, blood pools, light animation) comes from the frame clock (`FrameClockTap`, `WorldTimeline`, ARC-DEV-125, MIG12 S6): it is paused by the Esc menu (only that pauses, ARC-DEV-126; the death cover is a frozen frame), is cut like the original's ping and is not accelerated by a jump (AI is S5).

The restock of merchants' and containers' goods runs by a saved session queue event (ARC-WORLD-094, ARC-WORLD-096).

The top strip shows the clock (ARC-UI-1111).

NPCs follow the hours: they walk between their day and night standpoints and sleep in their beds (ARC-WORLD-1162, ARC-DEV-170, ARC-AI-1313; Doctor Roberts' day post traced in ARC-AI-4580).

Evidence: `FrameStepTests` and `QuestScenarioNpcResidentRealDataTests`.

## Left

Reservation: the 8× rate of the clock is a source reading.

## Documents

[Clock](../../world/game-clock-runtime.md), [clock policy](../../world/game-clock-runtime.md#original-clock-evidence-carried-from-the-res-020-policy), [lighting](../../rendering/area-lighting.md)
