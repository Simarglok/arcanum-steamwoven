# A talk ends with its destroyed NPC (ARC-SCRIPT-6948)

2027-01-01, one reading of the exports of the retail 1.0.7.4 executable; it agrees with the two readings of the dialog end 0x5678D0 in the function audit (slice ARC-RES-6939, R6939-3). Nothing was run in the oracle.
The installed scripts were read as data, and three talks were played headless in the quest kit.

| ID | Function (address) | Finding | Verdict |
| --- | --- | --- | --- |
| R6948-1 | destroy 0x43CCA0; hooks 0x460A20 and 0x4601D0 (callbacks 0x5678D0 and 0x57CAF0 → 0x568830) | After the destroy script (point 2) allowed it, an NPC with a talk partner calls the dialog end 0x5678D0 with that partner; every destroyed object then calls the hook that closes an inventory window it is a party of (0x573590) and every dialog slot it is a party of (0x568830). Both come before the destroyed flag is set. Neither resumes a script: 0x568480 is called by the picked reply 0x567E30 only. | Original, both modes |
| R6948-2 | who else calls the hook 0x4601D0 | The free of an object (0x43CFF0), 0x43D060, for which the exports show no caller, and the preparation of an NPC for another map (0x4D3E20). The off flag (0x43D0E0) and a death do not: a talk with an NPC that was switched off or killed stays open until the next reply, which the can-speak test refuses (R6888-3). | Original |
| R6948-3 | installed scripts 1110, 1864 and 2532, whose calls 2960, 2744 and 2932 destroy the speaker 2, 12 and 5 seconds after the talk | Played from the line that defers the call, with the hero speaking to the NPC again at once. 1110 opens a second talk, and the NPC vanishes under it. 1864 refuses the talk. 2532 opens none, and its NPC attacks. | Installed data: 1110 reaches it |

**What was wrong.** Nothing told the open talk that its speaker was gone. The can-speak test did not know it either for an NPC of the map data: it read the written object flags, and a script's destroy of such an NPC is a
record of its own. So a reply to the vanished NPC even ran its action and brought the next line.

**What is built.** `AreaDialogFlow` asks at each safe point where an asked talk may open whether the speaker was destroyed, and ends the talk then without a resume. The viewer and the quest kit reach that point after the event pump and in each frame, so no destroyer has to
know of the talk. `AreaCanSpeak` reads the destroy as well. A reply picked between the destroy and the safe point ends the talk without a resume too. A talk another script asks for after the destroy is not refused by the one that ended.

**Limit.** The inventory window of a destroyed party (0x573590) is not closed (its registry row says so).
