# [FR-RUNTIME-001](../world-travel-runtime.md#fr-runtime-001) — The game frame handles events, time and drawing consistently

Status: Implemented

## Implemented

The viewer frame loop drives the clocks, movement, attack animation and sound; the event queue in the session with a pass by domain (ARC-WORLD-022, ARC-WORLD-024).

The AREA viewer pumps the queue in steps up to the deadlines (ARC-WORLD-039, slice E3); since MIG12 (ARC-DEV-121..123, 127) three clocks (real, game, animation) and three queue domains live in the session, the frame step `FrameStep` drives them, and real events (world-map step, turn-based combat event) follow the menu pause;

since MIG13 S3 (ARC-DEV-132) the animation domain has a first kind `goal.step` (a goal run step, not saved): the pass reports urgent steps, `FrameStep` gives them to the host `IGoalStepHost` in deadline order and makes one more pass; since MIG13 S4 (ARC-DEV-134) this host is the viewer's AI host, and NPC goal steps go by deadlines on the animation clock inside the frame, not by one pump at its end; the frame participants (AI, projectiles, scene, ARC-DEV-124, 125) work.

Evidence: `FrameStepTests`.

## Left

None.

## Documents

[Event queue](../../world/game-event-queue-runtime.md), [queue study](../../research/game-event-queue.md)
