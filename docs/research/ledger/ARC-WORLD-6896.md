# A dead companion is out of the follower array (ARC-WORLD-6896)

Source: [CW12](scripts.md#dead-companion-body-of-another-window-arc-script-4924), [R6887-9 and R6887-17](ARC-RES-6887.md),
[R6497-1](ARC-COMBAT-6497.md), and the exports of the retail 1.0.7.4 executable read again for 0x45DA20, 0x45E040 and 0x56B6F0. Both rule modes, no
switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6896-1 | who is in the array | The kill 0x45DA20 asks the leader-killing scripts, then runs the forced leave 0x45DFC0 and writes the leader back: the dead one has a leader and stands in no array. The portrait list 0x56B6F0 is built from the same array. In ours `FollowerArrays` answers the array of any leader and its tree without the dead, and `QueryParty().Followers`, `QueryFollowers`, `QueryFollowerTree` and the session's own rules read it. The saved order keeps the dead one's place (`FollowersWithDead`), which is how its leader is remembered; the raise puts it at the end (R6497-1). It is out once its death was gone through with (the death time is written), not when its hit points end: a dying script that stops the death (DY3), and a script kill that the taking-damage script refuses, leave it in the array. A save made before with a dead one in the order needs nothing. | Project fault, fixed |
| R6896-2 | who follows a dead one | Its own followers stay in its array and are out of the tree of the hero, as the tree walk 0x441260 never reaches the dead one. Their chain of leaders still ends at the hero (0x45DDA0). | In the original; now the same |
| R6896-3 | what else the leave at a death does | 0x45E040 clears the speed flag of Tempus Fugit (0x459EA0) and, for one that sneaks, ends that for it and its own followers (0x45EE30 with 0). Ours did neither: the dead one was hidden until the hero stood up. It does both at the death now (`LeaveOnDeath`); the leave's interrupt is not told, as the kill ends the runs itself. The forced mark goes at the raise (R6500-1). | Project fault, fixed |

## Every reader

Living means the array without the dead.

| Reader | Takes the dead | Why |
|---|---|---|
| Dialog: `in` and the hand-over, gold total and payment | no (changed) | 0x4411C0 |
| Dialog: `pa`; the word a far companion waits for; the far speakers | no | as before, the own test for the dead is gone |
| Level step, missed steps, Educator's lesson | no (changed) | 0x4A69C0, 0x4C2950 walk the array; a lesson for a dead one is refused by the session too |
| Script lists (focus kinds 2, 3, 13, 14), bad associates | no (changed) | 0x4411C0, 0x45F460 |
| New-sector script, leader-sleeping script of the followers | no (changed) | the direct follower array |
| The dying script, the alignment step of the kill, the leader-killing scripts | the victim only, at its place | the leave comes after them (DY1, LK2) |
| AI host: told followers, comment draw, count of the flee test, the healer's targets, the summon choice of any leader, life targets of the rest, skill users | no (changed) | 0x4411C0, 0x441260 |
| Stop and allow attacking, the team on an enemy list, the peace of an NPC with a group, the followers allowed to attack as the hero enters combat mode | no (changed) | tree 0x441260, array |
| Exit from combat mode: an enemy whose focus is a follower | no (changed) | RT2 reads the arrays |
| Concealment of a group | no (changed) | 0x45EE30 walks the tree; the dead one is hidden no more since its death (R6896-3) |
| Alignment marks of the loyalty | no (changed) | the stat setter walks the array |
| Orders by portrait, key and text | no (changed) | OL16 |
| The followers' markers of the town map | no | they are drawn from the companion group, which holds no dead one |
| Follow limit, keys of the party | no | as before, over the one array |
| Portraits, pad HUD and pad orders, the barter window's step and its background, the NPC sheet's arrows, the click-through in combat | no | the companion group holds no dead one; the array has none now either |
| Change of place: who travels | no | the dead one is named among those left behind (CW24); a dead follower of a follower no longer travels either (changed) |
| Change of place without a move list, the runs and links kept over an opened map, the map of an encumbrance timer | no (changed) | the body stays where it lies |
| A script's teleport of a leader: who goes along | no (changed) | 0x4D3760 walks the array |
| Save, restore, places recorded in a save, a repeated join | yes | the order itself |
| Companion group: which map NPCs have a body, bodies outside the window, those led and not in the group | yes | a body lies on the map as it did before a load |
| Body decay, the cell of a companion's row | yes | which record of the body's place is the later one |
| Change of place asked for a member by anybody but a script | yes | stays refused (NOT READY) |
| Destroy of an NPC that leads somebody | yes | the link of a dead follower would name nobody |

**Two edges left as they are.** The award of a kill comes before the leave too (0x45F110): a companion the hero kills gets the level step when that very award raises the hero. Ours gives the
followers' step after the kill, without it. And the death time of an earlier death stays after a raise, as in the original: when a dying script stops a second death of the same companion, ours has it out of the array.

The walk over followers of followers for the readers of the direct array is [#6898](https://github.com/Simarglok/arcanum-steamwoven/issues/6898). The spell side asks no array: it takes every NPC whose chain of
leaders reaches the hero, the dead too ([#6901](https://github.com/Simarglok/arcanum-steamwoven/issues/6901)).
