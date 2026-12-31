# A bow, pistol or rifle fires on within one swing (ARC-COMBAT-6797)

Sources: the decompiled exports and the goal table of the retail 1.0.7.4 executable, read 2026-12-31; one reader, no oracle (F1). The installed counts are of `FiresOnArtCensusRealDataTests`.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6797-1 | the test in the animation step (0x432990, node 2 of goal 19) | Asked only with no round active (0x4B6D70), for a critter, by the weapon part of the art it shows now: a pistol (6) or rifle (10) when the frame two after the action frame is shown, a bow (8) when the action frame is. In this order: ammunition (0x432CF0), for an NPC the flag "backing off" (0x10000000) clear, the attack possible (0x4294F0). A PC and an NPC differ in that flag alone. The auto-attack option, the combat mode and the non-lethal flag are not asked. The last frame ends the swing before the test. | Original |
| R6797-2 | what it does | The frame goes back three, the art takes the rotation from the attacker's tile to the target's of this moment (0x441B20, 0x4B8D50), and the run's flags 0x4 and 0x8 are cleared, so the action frame marks a hit again. No cost, no attack sound, no begin effect (0x432700 is not run). | Original |
| R6797-3 | ammunition (0x432CF0) | The wielded weapon (location 1004); none, or a weapon of ammunition type 10000, passes; else the attacker's count of the type (0x465820) must reach the consumption (field 0x7E). Every critter is asked, also an enemy, whose shots take nothing from its store: one that carries none shoots once a swing. The test comes after the hit spent its own, so the last bullet is shot. | Original |
| R6797-4 | attack possible (0x4294F0) | The attacker active and not in Body of Air (unless elemental); the target not destroyed, off or dead; past another object in the line a path must exist. An unconscious target is no obstacle, nor is the range. | Original |
| R6797-5 | the hit of each shot (goal 19: 0x42CAA0, then node 13 = reach 0x429960, then node 8 = 0x42A630) | Every shot passes the whole reach test, range and clear line, before its hit step; one that fails goes to the repeat test 0x429760 without a shot. | Original |

Timing: either kind shoots every four frame pauses (a gun is tested three pauses after its hit and hits one later, a bow one and three). Of the installed attack ARTs 103 of 107 of a bow, 90 of 92 of a pistol and 46 of 48 of a rifle can go back; in the others the frame
of the test is the last frame. The common shapes are 8 frames with action frame 6 (bow), 8 with 3 (pistol) and 7 with 3 (rifle). A new swing with auto-attack costs seven, seven and six pauses and 5 ms, so firing on is 1.75, 1.75 and 1.5 times as fast.
Milliseconds between two shots at Speed 8, untrained:

| Weapon | Frame pause | A new swing each time (before) | Firing on (the original) |
|---|---|---|---|
| bow, weapon speed 4 / 8 / 12 | 160 / 120 / 80 | 1125 / 845 / 565 | 640 / 480 / 320 |
| pistol, weapon speed 4 / 8 / 15 | 185 / 145 / 75 | 1300 / 1020 / 530 | 740 / 580 / 300 |
| rifle, weapon speed 5 / 10 / 15 | 216 / 166 / 116 | 1301 / 1001 / 701 | 864 / 664 / 464 |

An NPC gained more: its goal ended after one shot, and the next came with its next AI pass (250 ms beside the PC, later farther away).

Steamwoven: node 4 of goal 19 is the test (`AiExecutorRules`), `RealTimeCombatRules.FireOn` its timing, `AreaHeroAttackSteps.FiresOn` and `AreaAiHost.SuppliedToFireOn` the facts. The hero's weapon must be the one the swing began with, an NPC's of the same
weapon part, where the original reads the part of the art shown now. The hero's hit step asks the whole reach test (R6797-5), where it asked the range alone. A swing a load cut after its hit plays out without another shot; of one cut before it the hero's, which is played again, fires on, and an NPC's shoots that once.
An elemental hero in Body of Air, who may attack in the original, does not fire on: his attack click is refused as well. Both rule modes are the same.

Tests: `RealTimeCombatRulesTests`, `HeroAttackGoalsTests`, `ExecutorRulesTests`, `NpcAmmoStateTests`, `AreaAiHostFiresOnTests`, `FiresOnArtCensusRealDataTests`, `QuestScenarioHeroShotRealDataTests`; the smoke stage `ranged` (line `fires-on`).
