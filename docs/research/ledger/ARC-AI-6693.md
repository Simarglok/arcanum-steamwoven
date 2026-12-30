# Who asks for a critter's main run (ARC-AI-6693)

Sources: the decompiled exports of the retail 1.0.7.4 executable, read 2026-12-30; one reader, no oracle (F1). The **main run** (0x423300) is
the first run whose bottom goal has no no-interrupt flag ([GT5](../../architecture/goal-table.md), [R6690-1](ARC-COMBAT-6690.md)). The flag stands on
the eye candies, the hover (44), 12, 50, 69 (spread out), 73, 74 and 84. Goal 32 (the destroy under an eye candy) has none, so it counts.

| ID | Reader of 0x423300 | Finding | Steamwoven |
|---|---|---|---|
| R6693-1 | the follower's pass 0x4AC380 (OL18) | After the follow request the loyalty step runs only without a main run. Goal 69 stays at the bottom of its run while the hero stands within its range, repeating every 100 ms, so a follower told to spread out settles its loyalty beside it. | `PassMissesLoyalty`, `LoyaltyCheck`: the step was left out for as long as that run lived. Fixed |
| R6693-2 | the subturn hook 0x4B7010 (TH3) | After the pass a critter without a main run has its action points set to 0 and its turn ends. An overlay neither holds the turn nor is ended by it. | `AnimationRunning`: a spread out run, which the start of a round leaves alive, held the turn of its companion and kept the hook from being played again. Fixed |
| R6693-3 | the same with goal 32 | The run of an eye candy with goal 32 under it is a main run of priority 5: the pass's gate (0x4233D0) and the end of the turn both wait for it. It ends with the art and is a significant goal, so its end calls the round's callback and the turn passes, also when the critter is gone. Reached only by Disintegrate (DZ1) on a critter it does not kill, which Steamwoven does not have (MG49). | The turn passed while the art still played. Fixed in both settings |
| R6693-4 | the fidget start 0x435BD0 (TH9) | No fidget beside a main run. | The restart after a done run took a spread out for one and started none. Fixed |

`AreaAiHost.RunOf`, the NPC's own run, is the main run too: a spread out in a lower slot hid the attack, cast or stun beside it from the host.
`RunsBeyondFidget` stands for no read of 0x423300 and does not ask the flag. It says whether the host has a run of the NPC to step: a spread out
walks the NPC, so it holds the companion's own walk and keeps the NPC with the host when its window is left; the eye candies and goal 32 are stepped without the NPC.

Goals 12 and 50 are never the bottom goal of an NPC's run here, and nothing starts 73, 74 or 84. Tests: `AreaCompanionLoyaltyTests`, `AreaAiFollowerTests` (every
goal with a descriptor), `AreaAiHostRoundTests`, `AreaHeldFidgetTests`, `AreaAiHostRebindTests`, `AreaAiHostInterruptTests`.
