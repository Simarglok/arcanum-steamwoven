# Which way a critter faces after its act (ARC-COMBAT-6782)

Sources: the decompiled exports of the retail 1.0.7.4 executable, read 2026-12-30; one reader, no oracle (F1).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6782-1 | the attack's turn (0x42C0F0, node 3 of goal 19) | The direction from the attacker's tile to the target's (0x4B8D50; the same tile gives 5) goes into the rotation of the attacker's current art (object field 1, setter 0x43EB30), at once, without goal 53. It comes before the reach test, the attack art and the payment, so an attack one of these refuses has turned the attacker. A stoned, stunned or paralysed critter does not turn. | Original |
| R6782-2 | the swing and its end (0x42B9C0, 0x432700, 0x42BD40, 0x429760, the end node 0x42B090) | They write the animation and the frame only. An interrupted run ends in the same end node, a killed run in none: the rotation stays in every case, in real time and in a round, for a player character and an NPC alike. | Original |
| R6782-3 | throw (0x42C390, node 4 of goal 37), cast (0x42C850, node 9 of goals 26 and 82), skill attempts (0x42C0F0, goals 34, 67, 86) | The same: turned at once, never turned back. A cast at a bare tile or at the caster does not turn. | Original |
| R6782-4 | fidget (0x435BD0, goal 2), the round's and the turn's start and end, combat mode (0x4B3F80, 0x465020) | None writes a rotation (the round's functions: direct calls only were followed). | Original |
| R6782-5 | the second turn in the swing (0x432990) | In real time a pistol, rifle or bow that fires on goes back three frames and turns to where the target stands now ([RT9](combat.md)). | Original; built by ARC-COMBAT-6797 ([R6797-2](ARC-COMBAT-6797.md)) |

What Steamwoven did: the hero's swing and throw held their direction in the pose alone, so at the pose's end the hero was drawn, and read by the rules, in the direction of his last step. The cast, the skill and the right button's turn
were kept in the drawing, but the session's place, a save and a change of place took the last step's direction. NPCs and companions were turned for good already. The hero's turn (`HeroFaceAttack`) now comes before the reach test, so a Shift click on a foe out of reach turns him too. Now `DiagnosticGridActor.TurnToward` is the turn of all the hero's acts and
`StandingDirection` the one direction the session, a save, a change of place and a window move write. An act at a far target took the direction by the signs of the distance alone (a target ten tiles ahead and one to the side: a diagonal);
`AreaCombatHost.Facing`, for the hero, companions and NPCs, now follows 0x4B8D50.

Tests: `HeroAttackGoalsTests`, `ActorGaitTests`, `AreaCombatTests`, `QuestScenarioHeroAttackRealDataTests`; the smoke stages `pad-turn` (a blow with the gamepad in a round) and `ranged` (a shot and a throw).
