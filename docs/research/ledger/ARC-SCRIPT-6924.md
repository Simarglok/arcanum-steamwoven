# The called spirits of the town and story NPCs (ARC-SCRIPT-6924)

2027-01-01, slice 1 of [#6919](https://github.com/Simarglok/arcanum-steamwoven/issues/6919). The installed scripts and dialogs were read with the project's own readers; of the executable only the condition interpreter 0x4150D0 (R6924-3), in the
exports, no oracle run. Each entry runs headless on installed data in `QuestScenarioStorySpiritsRealDataTests` (25 cases, about 50 s, part of `./arcanum smoke data-checks`): the NPC stands on its map at its stage of the story, the hero kills it (or the
map or a script has laid the body there), a click on the body talks to nobody, the hero's own Conjure Spirit is cast, the click opens the talk, and the first line, each reply on the way and what it changes are compared, then a
second call. What changes is the difference of the session: known places, quests, rumours, the state of the story, alignment, global flags, named items. The expectations come from the script's lines, not from the list of #6919.

The rules are Steamwoven's; the same cases were run once under Original rules and with other seeds of the rolls (see the end).

| NPC | Map, how it is dead | First line, effects of the talk | Second call | Result |
| --- | --- | --- | --- | --- |
| Ristezze | Shrouded Hills, killed | 1040:485; place 21, quest 1011 accepted, story 1 | line 519 | as the script |
| Professor James | the ruins, dead in the map's data | 2284:50; the rude reply 52 takes 25 alignment | 2284:50 | as the script |
| Charles Brehgo | Crash Site cave, dead in the map's data | says line 1 himself at the entrance (tile scripts 2884, then 2768, whose spell needs no caster), then 2789:2; quest 1158 mentioned, accepted, completed or botched; places 67 and 66 | 2789:2; 2789:210 when freed, 2789:250 when cheated | as the script |
| Simon Fahrkus | his shack, killed | the spell comes from his death's script (2799) a second later; 2792:180; the last reply says line 200 and ends that spell | 2792:180 by the hero's spell | as the script |
| Gaylin | Shrouded Hills, made by the generator, killed | 2816:170; at story 8 places 6 and 17; before it only a refusal; at 9 the hero mocks her | 2816:170 | as the script |
| Pelonious Schuyler | the lowest cellar, dead in the map's data | line 55 to a stranger; in the seance (the son's talk 1049 sets flag 2345 and casts the spell) 1054:1; quests 1010 and 1011 completed, story 2, flag 1022 | line 53 | as the script |
| Gilbert Bates | the mansion, killed | 1047:940; quest 1012 completed with his story, then places 7 (story 4) and 8 | 1047:940 | as the script; the list was short, R6924-1 |
| Thorvald Two Stones | Isle of Despair, killed | 1066:743; place 9, quest 1015 completed, story 7; the threats take 2, 10 and 20 alignment | the general line once the spectacles were named (flag 1035), else 1066:743 | as the script; R6924-1 |
| Randver Thunder Stone | Wheel Clan, killed | 1067:544; nothing but the knowledge | line 570 | as the script |
| Loghaire, the exile | caves of Dredge, killed | 1071:367; place 10, quest 1017 completed, 1018 accepted, story 8 | line 388 | as the script |
| Myrth | Stillwater from story 8 on, killed | 1076:372; places 6 and 17, quest 1018 completed, story 9 | 1076:372, the question of the way is gone (R6924-3) | as the script |
| Stanley Xavier Hippington | Stillwater, killed | 1068:390; items 5609 and 3610; with the giant caught (flag 1057) or unmasked (flag 1054) his other branches | 1068:390 without what he gave | as the script |
| Raven | Qintarra from story 9 on, not in the party, killed | 1074:960; nothing | line 975 | as the script |
| Wrath | Qintarra, killed by his heartbeat (flag 2144) | 1405:80; flags 2161 and 2162, rumour 2133; with flag 2166 the other branch | 1405:80 | as the script; the raise does nothing |
| M'in Gorad | T'sen-Ang from story 14 on, killed | 1087:460; quest 1016 completed, story 15, flag 2000, rumour 2104 | 1087:460 | as the script |
| Pelojian | his pool, dead in the map's data | called before the runes only line 52; after them he comes and speaks first, 1921:1; quest 1139 completed, place 22, flag 2553; then he goes | line 51 | as the script; the raise does nothing |
| Two city women | Caladon, killed by their heartbeats (flag 2537) | 2419:1; flags 2214 and 2536 | both only the general line | as the script; the raise does nothing |
| Elder Joachim | the hideout in Caladon (flag 2388), killed | 1912:50; nothing | line 59, and then the talk of the living, 1912:1 | Original as the script, which has a slip; Steamwoven silent after line 59: R6924-2 |

| ID | Subject | Finding | Verdict |
| --- | --- | --- | --- |
| R6924-1 | where the list of #6919 was wrong or short | Bates has script 1047 only from story 2 on (his heartbeat 1195 changes it); before that his script is 1937, without the death speech flag, and his spirit has the general line. The mines are offered only while quest 1013 is not above accepted; killing him with 1013 accepted botches it (script 1037), and then only the way to the Isle is left. Thorvald's script leaves the dead to the general line when flag 1035 is set, which his own spirit sets. Fahrkus, Myrth, Raven and M'in Gorad are switched off until their stage. Joachim's second call is no mere silence (R6924-2) | the list |
| R6924-2 | Joachim's script 1912, lines 17 to 22 | After the float of line 59 (line 21) the script has no return and runs on into the branch of the living, which opens node 1. All other scripts here return after the last line | in the original's data. Original keeps it; Steamwoven ends the run after line 59 (`SpokenOutJoachimGreetsAsAlive`, [script repairs](../../formats/data-fixes.md#scripts), ARC-SCRIPT-6928). A raised Joachim comes to line 22 from line 17 and talks as before in both |
| R6924-3 | the condition of Myrth's replies 374 and 383, `ss 8.ss -8` with a dot (0x4150D0) | Before each code the interpreter skips every byte that is no letter and no `$`, so a dot separates like a comma: the reply is offered only at story 8 | ours reads it so |
| R6924-4 | the hero's intelligence in a reply's gate | Ours took it when the map opens, the original at each reply ([IQ1](scripts.md)): a hero raised to 12 on the map was not offered Thorvald's reply 820 | reconstruction slip, [#6927](https://github.com/Simarglok/arcanum-steamwoven/issues/6927), built since; the scenario needs no load |

Set up by hand, and why (nothing of it is passed over in the result): the state of the story, quests and flags that earlier talks and maps leave; the ring 2804 of the main story. The runes and the pool of Pelojian (tile script 2230 with the worn item 2848, flag 2552)
are a scene of their own: the flag is set and everything after it runs. Of the women's tiles (script 2418, flag 2537) the same. The seance runs whole through the son's talk; its version with Magnus in the party (1046) does not.

Limits: the lines a talk's last reply floats (`fl`) are not compared, nor are experience and reaction. The followers' versions of Thorvald and Raven belong to #6925, the raise of James and Brehgo to #6926. The first call of the dead is on the day of
the death; a body that has decayed was not tried.

Seeds and rules: on 2027-01-01 the 24 cases of that time ran once more with each of the seeds 1 to 4 of the rolls (`RestoreRandom` before `StartAi`, not committed) and once under Original rules; all passed every time, nothing differed. The case of
Pelojian before the runes came after that and ran with the usual seed only. With the death speech flag of the scripts read at a wrong bit 23 of the 24 failed; the other one expects the general line.
