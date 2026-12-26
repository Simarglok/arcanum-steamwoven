# [FR-SCRIPT-003](../story-social-ai.md#fr-script-003) — Global story changes and deferred calls

Status: Implemented

## Implemented

GF in the session (0..3199), survive transitions and saving; deferred SCR calls as `scr.call` events in the session (ARC-SCRIPT-010); the viewer pumps the queue (ARC-WORLD-039, [host pump](../../world/game-event-queue-runtime.md#host-pump-arc-world-039)): "call script in" (54), "call script at" (55, ARC-SCRIPT-2824) and "remove script call" (125) are admitted in the conversation, use and heartbeat sets and in item events.

A call whose script starts a conversation opens it when it fires (ARC-WORLD-2358, ARC-SCRIPT-2806; one that meets an open conversation loses its talk as in the original, one that meets a viewer panel waits for it, ARC-SCRIPT-2966, [NK6](../../research/ledger/scripts.md#deferred-callees-of-the-notes-use-scripts-arc-script-2806));

global variables (2000) are stored and saved in the session (ARC-DEV-098, schema 67) and are read and written by dialog, use, tile, sector and heartbeat scripts in the viewer (ARC-DEV-100, set S21; Dernholm 1015 is admitted), by item events and by DLG lines (GV, ARC-DEV-152).

Evidence: smoke stage `script-critters`, the opt-in quest scenarios (`QuestScenario…RealDataTests`), `GameEventSnapshotTests`.

## Left

None.

## Documents

[Deferred calls](../../scripting/scr-dispatcher-runtime.md#deferred-calls-arc-script-010-slice-s5), [GF](../../scripting/global-flag-state-runtime.md), [event queue](../../world/game-event-queue-runtime.md)
