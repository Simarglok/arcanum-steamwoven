# A save with an unforced follower of an NPC loads (ARC-WORLD-6902)

Source: [NLD5](npc-ai.md) (the unwait 0x4AA8C0 and the join 0x45DE90) and [R6500-1](ARC-COMBAT-6500.md) (the raise 0x4B58C0); nothing new was read in the executable. Both rule
modes, no switch, no save schema change: the save always held the mark, and saves refused only for it load again.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6902-1 | the forced mark of a follower of an NPC | The unwait by the follow check and the raise join it to its NPC leader again without the mark. `SessionRestore.ImportParty` took only forced ones, a rule from the time when the forced join alone made such a follower, and refused the whole save. | Project fault, fixed |

## Every refusal of the party's load

Whether a path of today can write the refused state. "Made and loaded" names a state next to the rule that is written and passes (`NpcLedSaveTests`).

| Refusal | Can it be written | Why |
|---|---|---|
| More than `MaxCompanions` records, more than `MaxNpcFollowers` links | no | every path that adds a record or a link asks for room first; a leader check marks only one the hero leads directly, who has a record |
| A follower of the hero that is jilted | no | every join clears the mark, and only what makes it free sets it. Made and loaded: a dead one at its place, also one that waited |
| A waiting NPC of the hero that is forced, jilted or has the wait flag | no | both waits (the order, the change of place) clear the first and the last, and a follower is never jilted |
| A free record without any mark | no | the party drops it as it is stored |
| A follower of an NPC that is not forced | **yes** | the unwait and the raise; also when it then waits or dies. Loaded now |
| The hero as follower or as leader of such a link, a follower that leads itself | no | the join refuses the first and the last, and one under the hero goes to the hero's own list |
| One the hero leads that has an NPC leader too | no | each join leaves the other leader first, and only a direct follower of the hero gets the hero's waiting standing |
| A cycle of leaders | no | the join asks the whole chain, through dead and waiting leaders too; an unwait and a raise keep the leader. Made and loaded: a follower of a follower, with a dead link |
| Order of the leaders, one listed twice | no | the save sorts the leaders, and one has one link |
| An invalid name of the leader | no | the join checks it. Made and loaded: a created creature as leader and as follower; a destroyed leader takes the links of its followers with it, one on another map keeps them |
| A wait timer of one that does not wait | no | every way out of a wait takes the timer; a follower waiting under an NPC, and one whose leader was destroyed meanwhile, hold the flag the load asks for |
| Timers of one critter on two maps | no | no path found (by reading, no test forces it): a wait timer goes on the hero's map, where the one told to wait stands; a traveller brings its timers, a life step takes stray ones along, and the load timer is not set while another lies elsewhere. `ScheduleWaitTimer` itself does not look for timers on another map, so it rests on these paths |
