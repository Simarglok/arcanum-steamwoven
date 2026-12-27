# What a jump through a window costs, meets and ends (ARC-AI-6352)

2026-12-28, one Opus reader over the decompiled exports, the listings of 0x42F000 and 0x42F140 and the goal node records of the 1.0.7.4 image; no oracle run. It is the second, independent reading of
[R5777-8](ARC-AI-5777.md), [GT229](../../architecture/goal-table.md) and [R6303](ARC-COMBAT-6303.md): what they agree on is F2, the rest F1. Source: [#6352](https://github.com/Simarglok/arcanum-steamwoven/issues/6352).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6352-1 | cost (goal 14, 0x42F000 against 0x4305D0 and 0x430FC0) | No node of the jump charges action points or asks for them (F2), nor counts a run step that tires. At the centre of a walked tile with path left the points for one more step are asked for, not charged, although the next step is the window; a window that begins the path asks nothing. So n tiles, a window and m tiles cost n + m steps. The preview (0x4B7BA0) counts the window as a step. 0x433270 charges 2 only when the vault cannot begin, which its node 4 has ruled out before. | Original (`WindowJumpIsFree`); Steamwoven charges a step |
| R6352-2 | landing (0x42F000, 0x43E770) | The jump changes the tile once, by the ordinary move: the tile script, a jump point and the sector change follow. The trap at the tile's centre and the bad-ground fall are in the walk step (F2), the look for a trap and for a critter on the next tile in 0x427110, and neither runs for the jump. | Original (`WindowJumpPassesTraps`); in Steamwoven the jumper looks for the trap and sets it off. The tile of a critter stays closed to the jump in both modes. Bad ground is not built for any step |
| R6352-3 | end (0x42F140, 0x41F3C0) | A stored path holds at most 8 steps and is not cut at a window. A jump that is its last step ends the whole run with every goal in it: the use, talk or attack is dropped without a message, and the walk to a tile farther on stops (F2). An earlier jump goes on. In a round an NPC then pays the last asked cost once more (0x423560). | Original (`WindowJumpEndsOrder`, before for a Shift order alone); Steamwoven walks on |
| R6352-4 | a hold in the middle (0x42D910, 0x454A10) | A paralysed or stoned jumper's frame step refuses: the clip ends on the tile it is on, the near one before the action frame and the far one after it. A path with steps left still walks one tile, on the near side past the window without a jump, before the step start refuses; the start of a paralysis or an entanglement also ends a walk run at once. | Both modes: the jumper stands where it is and its run ends; the one tile more is a technical bug |

Technical bugs of the original that are not copied: the second window of one path, the window as its first step (both [R5777](ARC-AI-5777.md)), the closed door or window right behind a jump that is passed without opening or
jumping, and the tile of R6352-4.

Not built: the first tile after a jump is charged without being asked for, so with too few points the original walks it, loses the turn and ends there; ours ends on the landing tile in both modes. The hero is asked for the points of a step before a window that begins
its path too, which only a hero with one point and no more than one fatigue left can fail. A companion on its own walk
behind its leader plans again after a window at the end of its path, so its walk has no such end. The tile script of the far tile runs as the jump begins, as with every step of an NPC, also when a hold then leaves the NPC on the near tile.
