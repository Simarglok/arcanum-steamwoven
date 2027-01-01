# Raised story NPCs, lines never heard, refused raises (ARC-SCRIPT-6926)

Slice 3 of [#6919](https://github.com/Simarglok/arcanum-steamwoven/issues/6919). Each entry was run headless in the scenario kit on installed data: the NPC dies as the story has it or by a blow, the hero casts Conjure Spirit and Resurrect
themselves, and what a talk then brings is compared with the installed script. Nothing was played in the client. The tests: `QuestScenarioRaisedStoryNpcsRealDataTests`, `QuestScenarioNeverHeardRealDataTests`,
`QuestScenarioRefusedRaisesRealDataTests` (opt-in, `DAT_ROOT`). Numbers are script and dialog number, then the line.

"General line" is the greeting made without the script, which a called spirit says when the file of its dialog script lacks the death speech flag 0x8 ([TZ73](scripts.md)). 31 installed scripts have that flag.

## Read in the executable

2027-01-01, one reader, exports only, F1. What was known before: TZ70 to TZ75 in [scripts](scripts.md), [R6904-2](ARC-WORLD-6904.md), [R6500-1](ARC-COMBAT-6500.md).

| ID | Address | Finding | Verdict |
| --- | --- | --- | --- |
| R6926-1 | 0x447220 to 0x44B030, 0x4449B0 | A script called by action 7 answers nobody: its answer is dropped, and only the outer script's reaches the raise 0x4B58C0. So Brehgo's raise script 2790, which calls 2789, cannot refuse the raise by it. | in the original, ours the same |
| R6926-2 | 0x44B1F0, 0x413A30 | A line over the head has no test for a dead speaker; being dead only skips the turn towards the listener. So a raise script's line shows although its NPC is still dead then. | in the original, ours the same |
| R6926-3 | 0x4A9650 | The attack of a script returns at once when its attacker is dead, and leaves nothing for later. | in the original, ours the same |
| R6926-4 | 0x4B58C0, 0x4AF170 | A raise takes off fleeing only; the state of a fight and its target stay. Such a one answers no talk until the fight is over. | in the original, ours the same |
| R6926-5 | 0x4B58C0, 0x4AD6E0 | The raise ends by queueing an AI event for the raised one unless it is a player character, in place of its pending one, 250 to 5000 ms on by its distance. Ours queues none at the raise, and needs none: the load of a sector gives every NPC in it a tick, dead or alive, and a dead one keeps it, so the 62 raisable bodies of [R6904-2](ARC-WORLD-6904.md), and James, tick before and after it. **Small difference:** the pending tick stays, so the first pass can come earlier, or later by the rest of the old delay (at most 5 s of game time, 10 s after the load of a sector). | ours the same but for that moment ([#6930](https://github.com/Simarglok/arcanum-steamwoven/issues/6930): the gap was the scenario's, which ran without the sector cache) |

## Raised story NPCs

| NPC | Script, line | Result |
| --- | --- | --- |
| Professor James, Elven Ruins | 2284:1 | As written: the window with thanks, the warning, he runs to (45486, 65388); asked again on the way, 2284:80. His heartbeat 2285 switches him off once the hero is within 30 tiles. If the hero stays behind, James stops a few cells short, on which one is up to the rolls, and stands there until then: a tick farther away than 30 tiles ends a run (0x4AD200) and runs no heartbeat. An elven bandit beside him (2652) speaks to the hero first. |
| Virgil in Caladon | 1712:1 | As written. With the story at 15 or more a tile (2498) begins his farewell (2019), a second one (2023) sends him to the cellar under Caladon, where four men (heartbeat 2034) kill him. His spirit says the general line. Raised, he opens 1712:1; that calls Elder Joachim (flag 2388, heartbeat 2035), who walks in. Asked before Joachim is near, Virgil goes on without him (line 27); with him near the word goes 1712, 1912, 1712, 1912, 1712, and he can join again (61), after which he answers with 1712:80. |
| Charles Brehgo, Crash Site cave | 2789:245 | The line is heard at every raise. He does **not** attack, in the original neither (R6926-3): the list of #6919 was wrong. He stands up in peace and opens the window his spirit has (2789:2). |

## Written, never heard

"Confirmed" means that the run brought the general line, at a second call too, or that no way to the script exists.

| NPC | Script, line | Result | Cause |
| --- | --- | --- | --- |
| Vollinger | 2273 | **Partly heard**: his line for the dead (16) is said at every try to raise him, follower or not, and the raise is refused each time. Lines 1 to 11 and 17 are confirmed. | 2273 stands at the raise point, where he is still dead; its branch for the dead ends with "skip the default", which refuses the raise. It is the kind of script other companions have at the dialog point. |
| Jyheirad, Pit of Fires | 2715:230 | Confirmed. He is raised, flag 2630 is set, no thanks; then he talks as if they had not met (2715:1), and again so at a second call. A second raise runs no script: 2717 has removed itself. | The raise script 2717 asks for the line while he is still dead, and 2715 has no flag 0x8 (TZ72). |
| Sogg Mead Mug | 2271, 2272 | Confirmed. Raised, he keeps 1644. | He has no dying script; 2272, which would give him 2271, stands nowhere. Its last line would also give him the dialog of Perriman Smythe (1646). |
| Dr. Tristan Fenwick | 1072:178 | Confirmed; raised, he talks as before. | 1072 has no flag 0x8. |
| Elder Joachim for an evil hero | 1863:60 (and 65) | Confirmed, for the first of the two men of that dialog who showed himself. | 1863 has no flag 0x8. |
| Gilbert Bates | 1051 | Confirmed by the data. | No object, prototype, tile or sector holds it, and no script gives or calls it. |
| Virgil | 1847 | Confirmed by the data. | The same. Its lines are for a death after his return in Caladon; his dying script 1801 gives him 1849 instead, whose raise sets his first dialog 1324 again (read in the scripts, not run). |

**The spirits of the companions who have only a raise**: all 13 say the general line (since [ARC-SCRIPT-6955](ARC-SCRIPT-6955.md) under the Original rules only). In each the dying script gives the script of the raise, its first line asks "is dead" and has a line for it, and the file lacks flag 0x8.

| Companion | Talk | Raise script, unheard line | | Companion | Talk | Raise script, unheard line |
| --- | --- | --- | --- | --- | --- | --- |
| Loghaire | 1758 | 1839:16 | | Waromon | 1645 | 2277 |
| Franklin Payne | 1677 | 1855 | | Sebastian | 2834 | 2835 |
| Geoffrey Tarellond-Ashe | 1358 | 1858:16 | | Kraka-tur | 1114 | 2871 |
| Raven | 1074 | 1874 | | Gorgoth | 1113 | 2872 |
| Z'an Al'urin | 1649 | 1886 | | Jayna Stiles | 2886 | 2887 |
| Perriman Smythe | 1646 | 2265 | | Jormund | 1381 | 3095 |
| Tollo Underhill | 1647 | 2275 | | | | |

The dog (2911, raise 3091) is not among the 13 and belongs to the companions' slice (#6925). Perriman and Sebastian were run as followers at the Crash Site, because frames in the centre of Tarant failed when they were run ([#6929](https://github.com/Simarglok/arcanum-steamwoven/issues/6929), fixed since).

## Refused raises

A refused raise shows message 605 and the body stays dead. Each was tried twice, and each spirit asked twice with the same answer.

| NPC | Refused by | The called spirit |
| --- | --- | --- |
| Wrath 1405, Qintarra | flag | 1405:80, a window |
| Pelojian 1921 | flag | 1921:52, a line |
| Pelonious Schuyler 1054 | flag | 1054:55, a line, outside the seance |
| Kendrick Wales 2294 | flag | general line |
| Kan Hua 1172 | flag | general line |
| A city woman of Caladon 2419, at (102641, 116868) | flag and raise script 2421 | 2419:1, a window |
| A second 2419, at (102570, 116852) | raise script 2421 alone | 2419:1, a window |
| A third woman of Caladon, no dialog | raise script 2421 (she has the flag against Reanimate only) | not run: she has nothing to say |
| The receptionist 1059, centre of Tarant | flag | not run (#6929, fixed since). The flag is read from the data. |
| Vollinger | raise script 2273 | general line |

Over all maps 46 NPCs carry the flag that refuses Resurrect (critter flag 0x1000000, their prototype's counted), 35 of them the one that refuses Reanimate too (0x800000). Seven of the 46 have a dialog, those with "flag" above. Of the raise scripts in the data
only 2273 and 2421 refuse. Three townspeople of one place without flag 0x8, killed and called, said the general line, each twice.

## Found on the way

| Issue | What |
| --- | --- |
| [#6932](https://github.com/Simarglok/arcanum-steamwoven/issues/6932) | Killing Kan Hua (dying script 1095), or the counterpart 1171 (1252), should take the hero to the Void. The teleport of a dying script was refused; built since ([R6932-1](ARC-SCRIPT-6932.md)). |

## Doubtful behaviour, by rule mode

Three results are odd, and the original has them too ([doubtful behaviour](../../world/rule-modes.md#doubtful-behaviour)). The first two are built since ([ARC-SCRIPT-6956](ARC-SCRIPT-6956.md)); Brehgo stays peaceful in both modes, since he is a source for quest 1158 (the coordinator's decision, 2027-01-01).

| Case | Original | Steamwoven, what we hold to be more logical |
| --- | --- | --- |
| Vollinger's raise | refused for ever, with a line in which he speaks as one dead | he can be raised, as every other companion |
| Jyheirad's raise | no word; a stranger afterwards | he thanks once he stands |
| Brehgo's raise | an angry line, then peace | the attack his script orders comes once he stands |

## Ideas of the data that never come to life

For the owner to choose from; Steamwoven mode only, the original stays without them ([rule modes](../../world/rule-modes.md)). The first three of the table above are here too, with what they take. Only Virgil's has an issue yet.

| Idea | What a player would get | What it takes |
| --- | --- | --- |
| The 13 companions' spirits (built: [ARC-SCRIPT-6955](ARC-SCRIPT-6955.md)) | A line of their own when called, as the ten others have | One rule: the scripts named here count as having flag 0x8 |
| Vollinger can be raised (built: [ARC-SCRIPT-6956](ARC-SCRIPT-6956.md)) | His line for the dead by a called spirit, thanks after the raise, the offer to come along again | 2273 answers at his dialog point after his death, not at the raise point |
| Jyheirad thanks (built: the same) | His thanks once after the raise | The call of 2717 waits until he is alive |
| Brehgo attacks the one who raised him | The fight his script wants after his angry line | The attack waits until he is alive; whether it should come at the first raise is worth a thought, since he is a source for quest 1158 |
| Virgil's second death ([#6934](https://github.com/Simarglok/arcanum-steamwoven/issues/6934)) | After Caladon: other words for his spirit and raise, and he keeps his later dialog 1712 instead of falling back to 1324 | His dying script gives 1847 after Caladon |
| Sogg after a raise (built: the same) | Thanks and the offer to come along, as the others | He gets dying script 2272, and the last line of 2271 gives back 1644, not 1646 |
| Dr. Fenwick's and Joachim's spirits (built: the same) | A line of reproach to their killer | The same rule as for the 13 |
| Gilbert Bates raised (built: the same) | One line, kind or bitter by what he thinks of the hero | 1051 is given to his raise point; what variable 1009 is for has to be read first |

## Limits

- Conjure Spirit and Resurrect were cast by the hero, who got the willpower and intelligence for it as a set-up; stages of the story were set by flags, story state and one rumor.
- The people round the scene stand still or, where the raised one has to act, the beasts, thugs and bandits near are killed first (`EndFight`). All three classes passed with the seeds 0 to 3.
- In Caladon the last blow on Virgil is the test's; who of the four men strikes when is luck.
