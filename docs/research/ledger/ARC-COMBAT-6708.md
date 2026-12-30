# The stun countdown of a round under a kept spell (ARC-COMBAT-6708)

Sources: the decompiled exports of the retail 1.0.7.4 executable, read 2026-12-30; one reader, no oracle (F1). An **overlay** is a run whose
goal has the no-interrupt flag, as in [GT5](../../architecture/goal-table.md).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6708-1 | the countdown 0x427000, called by the participant test 0x4B7580 for who cannot act | In a round, for the current participant with the stunned bit: the finder 0x44E830 is asked for goal 57, 3 leave the count of the found run's current goal, and at 0 or below the run is interrupted at level 6. | Original (confirms GT27, VC2) |
| R6708-2 | the finder 0x44E830 over 0x44D2F0 | It takes the critter's **first** run in slot order and compares only that run's bottom goal (GT3, GS4). A kept spell's glow (goal 45) that began before the stun stands in a lower slot, and the stun's interrupt (level 4) leaves it. So the stun is not found, no skipped turn counts, and the stun node 0x426F60 does not count in a round either: the critter loses every turn until the glow or the round ends. The AI tick 0x4A8570, which clears an orphaned stunned bit, stops before that for who is not the current participant (GT35). GT37 (c) had recorded it, not classified. | Bug of the original, technical: the length of a stun hangs on the order of two table slots, and the critter cannot act while the glow lasts. Fixed in both rule modes, no switch: the stun is found wherever it stands |

## The other readers of the first run

| Reader in Steamwoven | Original | With an overlay in front |
|---|---|---|
| `AreaHeroRunsHost.AppendWalk`, a further waypoint of the town route | 0x433A00, 0x434030, 0x44E830 | The walk is not found and the waypoint starts a fresh walk: the hero goes straight to the last waypoint. So in Original; Steamwoven looks past it ([R6709](ARC-COMBAT-6709.md)). |
| `GoalRunTable.FirstRunAttacks` (`AreaHeroAttackerClick`), a press on an NPC that attacks the hero | 0x44E940 | The attack is not seen and the press does not enter combat mode. So in Original; not in Steamwoven (R6709). |
| `GoalRunTable.IsIdle` (`HeroAttackBackRules`), the hero strikes back | 0x423470 | A hero who plays an idle animation counts as busy and does not strike back. So in Original; not in Steamwoven (R6709). |
| `AreaHeroRunsHost.Walk`, `AreaAiHost.StartRouteWalk`, `ScriptWalk`, `RetargetRunToTile`: a new destination for a walk | 0x433640, 0x433C80, 0x4341C0, 0x434400, 0x44E830 | The walk is not retargeted; a new one starts and ends it (level 2 or 3), and a town route loses its other waypoints and its view follow. So in Original; not in Steamwoven ([R6731](ARC-COMBAT-6731.md)). |
| `AreaAiHost.CombatModeChanged`, a held fidget when combat mode ends | 0x4B3F80, 0x4234F0, 0x44E830 | The fidget is not found and plays on after the end of combat mode. So in Original; not in Steamwoven (R6709). |
| `HeroStartContext.FidgetMain`, a press in a round over a held fidget | 0x54ED30, 0x44E830 | The press adds nothing (R6690-7: no case of it is known). Kept. |
| `HeroAttackBackRules.ArtCountsAsIdle`, the wine fidget (ATB24) | none (Steamwoven's own) | A hero in the wine fidget does not strike back in Original; it does in Steamwoven (R6709). |

The hero's knock-down, stun, get-up and dying runs (`AreaHeroRunsHost.DownRun`, `StunRun`), an NPC's dying run and the fall that
`StartCritterStates` asks for are looked up over all runs; the AI gate's stun (`StunAnimationRunning`) and an NPC's own run leave every overlay out
([R6693-5](ARC-AI-6693.md)). None of these is hidden by the glow of a spell.

Tests: `CritterStateGoalTests.TheGlowOfAKeptSpellBeforeTheStunLeavesTheCountOfTheSkippedTurnsAsItIs`,
`CombatRoundTests.ARoundFreesAStunnedHeroAndAStunnedNpcWithTheGlowOfAKeptSpell`.
