# An NPC a script switched off cannot speak (ARC-SCRIPT-6960)

2027-01-01. The original's side is [R6888-3](ARC-RES-6888.md) (0x4AD800 refuses the object flags destroyed and off, 0x3) and [R6948-2](ARC-SCRIPT-6948.md) (the off flag closes no open talk); nothing was read anew.
The installed scripts (2,399) were read as data, with both sides of every condition taken, and their places with the research probe `--script-attachments` over the whole of every map.

| ID | Question | Finding | Verdict |
| --- | --- | --- | --- |
| R6960-1 | which installed scripts can switch off the speaker of an open or asked talk | 209 scripts run toggle state (56), 198 of them on their attachee (OT9). Placed: 361 NPCs carry one, 173 of these also a dialog script, by 108 toggling scripts: 128 at the heartbeat (19), 43 at the first heartbeat (10), 4 at the dialog point (some carry two). **An open talk: none.** The AI gate runs no heartbeat of the hero's partner; the four scripts of the dialog point (1092, 1108, 2901, 2902) toggle after the talk ended, and 1092 does it one second later by a call, when it opens no second talk: the talk completed quest 1026, its condition, and no installed script or dialog sets flag 2039, the other one. The other seven scripts that defer a toggle (1181, 2524, 2526, 2527, 2528, 2730, 2731) stand on no NPC with a dialog script. **A talk the hero is walking to: reached** by heartbeat script 1669, which switches one guard of Caladon's dungeon (dialog 1667) off at nightfall. 2196 reads the time of day too, at the first heartbeat of three NPCs only. Others of the 108 wait for a story flag or a quest and were not followed one by one. | Installed data: 1669 reaches it, played headless |
| R6960-2 | a talk asked and its NPC switched off in one run | The dialog action ends its run; only a caller of an asking script goes on. Of the 64 such calls none is followed by a toggle, and none of the calls of another object's script (81) either. The other order, switched and then asked, is in 1448, 1449 and 1904 (and before a call 81 in seven more): these switch an NPC *on* first, so it can speak. | Not reached |

**What was wrong.** `AreaCanSpeak` read the written object flags. A toggle of an NPC the map data stores on is a record of its own (`obj.off`), so the guard who left at nightfall still opened his talk when the hero arrived, with nobody there.

**What is built.** The can-speak test reads that record too: at the start of a talk, for the generic greeting, at each picked reply and for a line. Both rule modes are the same. A talk that was accepted when the script asked still opens when the NPC is switched
off before the next safe point, as the original has opened it by then (`AreaCanSpeak.StillAble`); its first reply is refused.

**Limit (parked, R6960-2).** When the caller of an asking script switches the NPC off in the same run, the original has opened the talk before; ours asks the test after the run's effects and refuses it. No installed script does this.
