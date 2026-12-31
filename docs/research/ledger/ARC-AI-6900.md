# The NPC in a talk with the hero says no line to others (ARC-AI-6900)

2026-12-31, the functions read in the decompiled C; nothing run. A reading of 0x4AD800 and its callers after [ARC-RES-6888](ARC-RES-6888.md) (R6888-3, G6), which agrees with it.
Source: [#6900](https://github.com/Simarglok/arcanum-steamwoven/issues/6900). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6900-1 | can speak 0x4AD800, partner 0x4C1110; the lines 0x413EA0 (flee, surrender), 0x414130 (a witness), 0x414370 (upset) | The last test, in both modes: the speaker's conversation partner is set and is not the object the line is for, then the answer is 4 and the line is empty. An empty listener is another one too. The three lines pass their own listener (the attacker or the danger object, the offender, the leader), which can be an NPC. So do the refusal 0x413A90 and the warning 0x414290 of the loyalty step 0x4AC380, for the speaker's own leader; ours says these to the hero alone (the refusal: [#6890](https://github.com/Simarglok/arcanum-steamwoven/issues/6890)). | Original, both rule modes: `AreaCanSpeak.LineFree` takes the listener, the partner is the one of the open dialog (`AreaAiHost.TalksToHero`) |
| R6900-2 | dialog start 0x567460, greeting 0x4132A0, reply step 0x413130, follower's inventory 0x575080, the lines to the hero | They ask for the hero, who is the only partner an NPC can have, so the partner never refuses them. | `DialogStart`, `Forecast` and `StillAble` ask for the hero by their meaning |
| R6900-3 | speech display 0x568540 (through 0x568430), bubble 0x4D62B0, 0x4D5FE0 | A refused line is handed on as an empty text, and no step tests it: the speaker turns to the listener, its bubble is removed and an empty one is made. So the dialog line over the partner is lost although the refused line is not said. | Not built, for every refused line as before: the bubble that stands stays, in both rule modes. Found (open): [#6905](https://github.com/Simarglok/arcanum-steamwoven/issues/6905) |

A bubble left over after the talk refuses nothing: the partner ends with the dialog. An attack on the hero ends the dialog first (0x4A9AD0 → 0x5678D0, which empties the partner) and
then tells its followers, so the partner may answer that attack with a line; here the window closes a little later, and from the asked end on (`AreaAiScene.ConversationEnding`) it holds the NPC's tongue no more.
