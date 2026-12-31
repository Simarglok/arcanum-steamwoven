# ARC-AI-6876: a follower's heartbeat after its sector was out of the cache

Sources: rows RL8, RL16 and RL17 of [the object model](../../architecture/original-object-model.md) and [CX9](world.md#sector-fold-arc-dev-104) (the AI event 0x4AD200, the catch-up 0x4AD4D0, the fold 0x441FC0, the first tick 0x4AD790); no new reading of the executable.

| ID | Question | Answer | Verdict |
| --- | --- | --- | --- |
| R6876-1 | when the chain ends | A tick far from the hero, in a sector that is not loaded, that catches nobody up (the follower is unconscious, paralysed or waiting) sets no next one (RL16, CX9). | Original |
| R6876-2 | when it starts again | The fold of the sector goes over the objects that stand in it and gives each NPC an immediate tick (RL8, RL17). | Original |
| R6876-3 | what Steamwoven missed | The session's fold lists by the recorded cell, which is not written while a companion walks, so one who fell in another sector was not listed. One who came round was stood beside the hero by the group's own catch-up, which is no step of a tick, in a sector that was loaded already. | Technical gap, both rule modes |
| R6876-4 | what Steamwoven does | `AreaAiHost` remembers the followers it saw in a sector that is not loaded. One that stands in a loaded sector again and has no tick gets the fold's: immediate, with the wake-up marker by the fold's rule of the rule mode (away 3 s or more; Original also on another game day, CX7), counted from the first frame the host saw it there. One with a tick keeps it. Nothing is saved: a new host schedules the ticks of its followers itself. | Project |

Tests: `WokenCompanion6876Tests`, `QuestScenarioWokenCompanionRealDataTests` (opt-in, Caladon's sewers, both cases in both modes).
