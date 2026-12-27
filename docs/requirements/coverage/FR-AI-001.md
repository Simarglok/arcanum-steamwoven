# [FR-AI-001](../story-social-ai.md#fr-ai-001) — AI update, schedule and NPC route

Status: Partial — in the viewer

## Implemented

The original's AI loop: event, distance-based interval, pipeline (ARC-RES-054, checked against the exe); the AI parameter table (ARC-DATA-033) and its typed rows: 17 named slots of the A1 dictionary and the lookup of an NPC row with a typed refusal outside the table (ARC-WORLD-077, slice I1; checked against the exe, AP6).

The AI scheduler (ARC-WORLD-084, slice I6; checked against the exe, CL1, CL2, CL5, CL7–CL9, CL11): the event `ai.tick` in the session queue (one per NPC, only on the actor's map, saved; in the Original setting after loading it is rebuilt as a wake-up, OQ2; a map change removes all), the delay `250 + 4750 × d / 30` ms and the wake-up spread 0..5000 ms from the session generator, the wake-up path (check wield, waypoints or standpoints, first heartbeat), the 30-cell ring (heartbeat, generator through the host spawner, pass), the far path (animation interruption, catch-up of the PC leader, destruction of a creature in the way);

the AI pass: a gate of 15 checks in the original's order (scripts 15/16 in combat mode, restoring blindness 1 in 160 and crippling 1 in 8000, stun CL1, rewield CL2, dropping maintained spells, switch CL5), then healing, item search, danger update and execution as host stages; entry into a turn-based combat turn (heartbeat, pass, end of the turn without animation);

the CheckWeapon bit (schema 42).

The host in the AREA viewer (ARC-WORLD-092, slice I10, first part): the tick of every NPC of the shown map except companions, the pass gate, the danger update and execution stages, one goal run per NPC by the world clock (ARC-DEV-124, MIG12 S5: the host is a participant of the `FrameStep` frame step, the runs step on the frame's world milliseconds, once per frame after the event passes; while paused they do not step (TL23, TL40), a time jump does not speed them up (TL26), a round does not stop them (TL38); the AI tick remains an event of the game clock), NPC walking by cells with a moved body, the AI overlay in the status line;

the smoke `ARC_AREA_MAP_SMOKE_ONLY=ai` in the Crash Site cave.

In a turn-based round (ARC-WORLD-095, second part of I10; checked against the exe, TH1–TH6) the NPC thinks in its own turn: the turn hook at its start and after each run, the completion check, interruptions at the start of the round and on a change of turn, the pending cost is zeroed at the start of each turn;

the smoke `ai-turn-based`.

Sector fold (ARC-DEV-104, MIG9 S4; checked against the exe, CX7, CX8): loading a sector gives every non-destroyed NPC an immediate tick, with the wake-up mark only per the fold plan (the third start kind `Immediate` without a mark); in the viewer on whole maps on arrival and on touching the view square;

the host's "sector is loaded" check goes to the session.

After loading a save, a sector that the save listed in the eviction history is folded without the wake-up mark (ARC-DEV-106, MIG9 S6: the history in schema 68), the others with the mark.

The AI host reads passability from the map of loaded sectors (ARC-DEV-118, MIG9 S5b): the scheduler touches the sectors the path goes through (ARC-DEV-119, MIG9 S5c): unloaded sectors on the straight line from the NPC to the target, the nearer ones first, the target's last, no more than 4 per path laying, so a far target loads its sector and the sectors between;

on the main map the gating of first ticks and the fold with wake-up (S4, S4b, S5) work, because it opens residency.

The immediate pass after a hit (ARC-DEV-292; checked against the exe, 0x4B52FC, 0x4B30F5, 0x4B3948): an NPC grazed by a hit, a miss, spell damage, script damage, a burn, a trap or knockback gets one AI pass at once (`AreaAiHost.Struck`), without a tick and a distance check; the headless scenario `QuestScenarioAiReactRealDataTests` checks it (ARC-DEV-264, ARC-DEV-4420).

The census of the map's NPC placement against the AI host is the stage `placement-census` (ARC-DEV-308, SM07, B07: no defect).

The NPCs' day, night, waypoints, standpoints, beds, fidgets and wandering run (ARC-WORLD-1162, ARC-COMBAT-3979, -4061), they pick up what they need from the ground (ARC-AI-1309, -1486, -1655), wield again after a change (ARC-AI-1139, ARC-WORLD-1284), and the combat points and the turn's heartbeat run (ARC-SCRIPT-2820).

## Left

An NPC's item use of a healing item starts no heal (goal 40); nothing in the installed game reaches it ([#6328](https://github.com/Simarglok/arcanum-steamwoven/issues/6328)).

## Documents

[Doc Roberts after payment, #4580](../../workflow/quest-scenarios.md), [AI scheduler](../../world/ai-scheduler.md), [AI host in the viewer](../../world/ai-host.md), [core of the AI loop](../../research/npc-ai-core-loop.md), [AI plan](../../research/npc-combat-ai-plan.md), [AI parameters](../../world/ai-parameters.md), [NPC route rules](../../../src/Arcanum.Simulation/Ai/NpcRouteRules.cs), [ledger WS1–WS14](../../research/ledger/npc-ai.md#npc-waypoints-and-standpoints-arc-dev-117), [ledger TS1–TS9](../../research/ledger/npc-ai.md#tile-sharers-please-move-and-step-apart-built-arc-ai-1315)
