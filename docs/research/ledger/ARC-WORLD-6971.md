# A walker slips on ice (ARC-WORLD-6971)

Source: [R6965-1](ARC-RES-6965.md) (the walk step 0x4305D0, two readings); 0x4D71C0, 0x4EBB80 and 0x435A90 were read again in the exports. Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6971-1 | who slips, and when | At the centre of each walked tile, after the trap and before the end of the path, the turn and the points of the next tile, the tile's name is asked for the letter `i`. A walker without the spell flags 0x2 and 0x4 and the critter flag 2 0x1000, with an effective Dexterity below 20, rolls 1 to 20; above Dexterity + 6 the path ends there. From 14 to 19 the number is drawn and cannot be above. | Built: `IceSlipRules.Slips`, one rule for all. The hero's and a follower's grid session asks (`AreaGridSession.Slips`), a follower's also when the AI host walks it; an NPC asks in the walk node (`SlipsOnArrival`). The number is the session's (`walk.IceSlip`), drawn only on ice. F1 |
| R6971-2 | the fall | The walk shows the standing frame and its update returns 0; then 0x435A90 interrupts the walker's runs at level 5, the walk's own run among them with everything it was made for, and starts goal 62. One that is dead or in the fall's art already starts nothing. | Built: `AreaAiHost.KnockDown`, `AreaHeroRunsHost.FallFromSlip`. A use, a talk or an attack at the end of the way is not done. F1 |
| R6971-3 | what asks no tile | The walk of a turn at once (0x42E9B0, "fast turn-based") and a window jump (0x42F000) do not run this step. | The same in both rule modes: neither asks, also where Steamwoven takes the fast walk tile by tile. A landing (journey, teleport, a follower's jump to its leader) is no step. F1 |

Not carried: a save in the middle of a step, and a move of the loaded window in the middle of one, keep no mark of it, so the tile that step ends on is not asked.

`QuestScenarioIceRealDataTests` walks over the installed ice. Beside Hardin's Pass a hero with Dexterity 8 fell on 15 of 54 tiles (30 of 100 expected); at The Cold Place a follower fell on 28 of 96.
