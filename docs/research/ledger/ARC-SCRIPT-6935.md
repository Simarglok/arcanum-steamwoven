# Slips in the offers of five raised companions (ARC-SCRIPT-6935)

Source: the installed scripts and dialogs, read as data; nothing new was read in the executable. The scenes are those of [ARC-SCRIPT-6925](ARC-SCRIPT-6925.md). Behind the findings: the change script action keeps the flags of the slot
(NS4), a dialog action writes the flag its first operand names with its second, a missing one read as 0 (DAC6, KC1), all in [scripts](scripts.md). Ids only. "Node" is a line of the dialog, "script line" one of the script.

| ID | Subject | Finding | Verdict |
| --- | --- | --- | --- |
| R6935-1 | Magnus 1869, Raven 1874 | The script asks for local flag 30 to choose node 7 over node 1. The replies that ask him or her back (2, 3, 8, 9) write flag 1; Raven's reply 2 is `lf 1`, without a value, and writes 0 into it. So flag 30 is never set and each talk begins with the first thanks. Flag 1 belongs to the living dialogs 1046 and 1074, which read and set it for a question of their own, and the slot keeps its flags. | slip in the dialog files |
| R6935-2 | Waromon 2277 | Script line 1 asks whether he has met the hero, its twins ask whether he follows. One who stayed behind says the thanks of a follower (17) and has dialog 1645 again. | slip in the script |
| R6935-3 | Dante 2461, the end of the talk | The reply after the join leads to script line 6, the one that chooses the node, and opens node 25 again; in the twins it leads to line 10, which gives back the living dialog. | slip in the dialog file |
| R6935-4 | Dante, afterwards | Flag 30, set by the replies of the first offer (2, 3, 9), is in his living script 1013 the mark of "settled at home" (set by node 330): it floats line 329 and opens nothing. So after the offer he has that one line for good: he follows, but cannot be talked to or sent away. No other of the 24 companions has flag 30 in the living script or dialog. | two uses of one flag |
| R6935-5 | Torian Kel 1844 | The thanks (34) are floated over "anyone in the vicinity", so over everybody near, him and the hero included; the twins name him. | slip in the script |

**Original** keeps all as installed. **Steamwoven**:

- Magnus and Raven (`RaisedCompanionRefusalForgotten` off, data fix DF11): the eight replies set flag 30. The script is left alone: asked for flag 1 instead, it would show node 7 before the first thanks whenever the living talk had set that flag.
- Waromon, Dante and Torian Kel (`RaisedCompanionOfferSlips` off, [script repairs](../../formats/data-fixes.md#scripts)): Waromon is asked whether he follows; Dante, once he follows, goes the way of the twins, and flag 30 goes off before he has dialog 1013, also after
  the thanks; Torian Kel's thanks float over him.
- Why not the switch of [ARC-SCRIPT-6934](ARC-SCRIPT-6934.md): `RaisedVirgilLosesHisWords` is about one man's words and his later self. These are slips of the offer, and one can be judged without the other. There are two switches because a dialog file is read by the
  profile of the data and a script by that of the scripts.
- Saves: the format is the same. A Dante who took the offer before this change, or under the Original rules, keeps his one line: his flag cannot be told from that of one who has settled.

Tests: `ScrRepairsTests`, `DataFixTests`; opt-in `DataFixRealDataTests` and `QuestScenarioCompanionsAfterDeathRealDataTests` (the five in both modes).
