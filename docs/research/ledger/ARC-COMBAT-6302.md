# An item used with Shift out of reach (ARC-COMBAT-6302)

2026-12-31, one Opus reader that was not given the earlier verdicts: the C exports, the listing and the goal node tables decoded from the file image; the key test at 0x571F5B was read a second time by the author. No oracle run. Source: [#6302](https://github.com/Simarglok/arcanum-steamwoven/issues/6302). It is the second reading of [R6263-4](ARC-COMBAT-6263.md): confirmed.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6302-1 | item cursor 0x571CB0, starter 0x435450 | The choice between the use at once and goal 39 ([IA8](items.md)) asks no key, so within the spell's range Shift changes nothing. The key is asked after the start, and only then run flag 0x100 is set, before the run's first node. The starter reads neither the key nor the distance. | Original, as ours (F2) |
| R6302-2 | goal 39: nodes 0x42BEA0, 0x425130, 0x428CD0 | None asks for the flag, nor for the spell's range. Beside the target with a clear first step the item is used. From anywhere else, also within the spell's range for an item with `OIF_NO_RANGED_USE`, goals 8 and 61 follow, the step start 0x42E9B0 refuses before it turns the hero, and the cycle runs into the node guard ([R6263](ARC-COMBAT-6263.md)). | Original, both modes (F2) |
| R6302-3 | the guard's end (0x423560, 0x4B7C90) | The item, its charges and the fatigue stay, no line and no sound. In a round the hero's turn ends with all its points. | Original; Steamwoven keeps the turn (`RefusedApproachEndsTurn`) (F2) |
| R6302-4 | no way to the target (0x427990, 0x4246D0) | The run ends through the wait goal 6, in a round at once, and the turn stays. | Original, both modes (F2) |
| R6302-5 | the key test at 0x571F5B | Only the left Shift (0x2A) counts here; the click on an object (0x54ED30) asks for both. With the right one the hero walks up and uses the item. | A slip of the original, as the right Ctrl of [R6718-1](ARC-WORLD-6718.md): both keys count in both modes |
| R6302-6 | a start that is refused | The cursor does not look at the starter's answer and sets the flag on the run started last, if that one still lives. | Technical slip, not repeated: ours sets the flag with the start (F1) |
| R6302-7 | a healing kit on somebody else ([IA14](items.md), 0x4352C0) | A skill (goal 33), whose walk is goal 5: a click with Shift on another thing during that walk stops it at the next step, ends the run alone and keeps the turn (R6263-3). | Original, both modes: ours plays the kit with goal 39, whose frame names the healing skill, and leaves the guard out |

Installed data: of the items that ask for a target, most potions and serums for somebody else reach 2 tiles (prototype 10079 and on), one scroll (11162) reaches 2 and the others 99. So the case a player meets is a potion for a companion more than two tiles away, and a trap device on a door or a chest.
