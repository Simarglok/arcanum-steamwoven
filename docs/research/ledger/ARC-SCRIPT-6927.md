# When a talk reads the player's stats (ARC-SCRIPT-6927)

Read on 2027-01-01 from the exports of the retail 1.0.7.4 `Arcanum.exe` in `research-private/` by one reader (level F1), beside [IQ1](scripts.md). Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6927-1 | reply lister 0x414F50, node builder 0x414E60 | The lister reads the PC's gender (stat 26), intelligence (stat 4) and, above 4, the dumb test 0x45FC00 from the PC object once for each list, before its loop. The node builder calls it at every node, after the NPC line's own action; the action of the picked reply (0x413130) ran before that. The conditions (0x4150D0) read race, skills, gold and the rest live for each candidate. | Original. Ours kept the facts of the moment the map was bound or a save was loaded; fixed |
| R6927-2 | picked reply (0x567E30 → 0x413130) | Gender, intelligence and condition are not tested again: the stored action and response run. | Original. Our facts of the PC stay those of the list; a condition is still read again at the pick, as before |
| R6927-3 | generated lines | The PC's phrases (0x4182D0, 0x418390) ask the PC's dumb test when they are built. NPC lines (0x418480, 0x4185F0, 0x418780) and the NPC's text (0x416840) read the PC's gender then, 0x4185F0 its race too; their dumb test is the NPC's. | Original |
| R6927-4 | quest reply (0x4C4C00) | The bare effective intelligence below 5, not the dumb test: a clever PC with a dumb background gets the normal lines. | Original; ours already did |
| R6927-5 | dumb test (0x45FC00) | The effective intelligence at most 4, or background 55, 74 or 75 (BG5). `QueryHeroDialogFacts` always said "not dumb", so a hero with such a background was offered the replies of its intelligence; it now gets those of intelligence 1 and the dull phrases. | Original; fixed |
| R6927-6 | the dialogue state | It holds object handles, the node, the built texts, responses, actions and the random seed, and no fact of the PC. | Original |

Not settled: which windows hide a talk and bring it back instead of ending it (0x567A20, 0x567A60; the return does not list again), and the window 0x5607E0.
