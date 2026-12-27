# Which actions of the hero play a body clip (ARC-SKILLS-5753)

2026-12-27, F1: the decompiled C and the goal tables in the data section, read by one Opus reader. The implementer read again the goal tables 0x5AA5D0, 0x5A77D0 and 0x5B01D0, the skill bar 0x57A320 with its slot table 0x5CB240,
the callers of the skill starter 0x4350F0 and the frame step 0x42CC80. The independent reviewer (Opus) read the player's goals 16, 39, 40 and 86 and the skill bar a second time before seeing these rows and
contradicted none. The reviewer searched the art change callers for fixed animation numbers and did not read each. Not in that second reading, or read only after seeing the row: R5753-7, the missing-art table and the measured numbers in R5753-8,
the item spells of R5753-4, the concealed animations of R5753-6, and that a round's start ends the clip and a plain hit does not. The implementer then went through all 34 functions that name the animation setter 0x503E50 and every goal node
0x42BD40: animation 12 is set in goals 34, 67 and 86 and tested by 67's starter 0x436220, nowhere else by a fixed number; the callers with a variable number are the stand nodes, the gait, the attack, dying, a script's own animation (0x4332E0),
a spell's cast (0x455C30) and the trait art (0x452CD0). Nothing run. Source: [#5753](https://github.com/Simarglok/arcanum-steamwoven/issues/5753).
It continues HL2, PL3, RP4 and PP11 ([skills](skills.md)), AG8 ([NPC AI](npc-ai.md)) and GT142 to GT144 ([goal table](../../architecture/goal-table.md)).

**In short:** as read, the hero's body plays the skill animation (art animation 12) in one case, a pick pocket that did not succeed. A hero who stands still during the other actions below is as in the original.

| ID | Action of the hero (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5753-1 | healing with a kit, bandage or salve (item cursor 0x571CB0, use 0x462CC0, starter 0x4352C0, goal 40 at 0x5AA5D0) | The skill bar has no heal slot (0x5CB240 holds prowling, pick pocket, disarm traps, repair), so the item is the only start. Goal 40 has three nodes: range 1, the distance test with the walk near, and 0x428E10, which runs the check at once. No turn node and no art node. | **No clip.** Original |
| R5753-2 | pick pocket, steal or plant (0x575180, 0x575100 → 0x4350F0, goal 33 → 86 at 0x5B01D0) | Turn (0x42C0F0), then the attempt (0x42A2A0: 4 action points, the check, the item moved or not, the victim's reaction), then the test of the success flag (0x42A430). Won: stand and pop, **no clip**. A won roll whose item does not move (no room, no-drop, no longer with its holder) has its success taken back in 0x4C7160 (PP3) and counts as not won. Not won, noticed or not: animation 12 from its first frame to its last, then stand. So the whole effect lies before the clip. Without the ART the goal ends after the attempt. | **Clip on a failure only.** Original; built (`AiExecutorRules.HeroAttemptPickpocketNode`, `HeroSkillClip`) |
| R5753-3 | lockpicks on a door, window or container (the same path as R5753-1 with skill 14) | Goal 40 again: the check at once within range 1. The timed pick with its loops (goal 67) has one starter, 0x436220, reached from 0x4350F0 with skill 14; none of the player's calls found passes 14. | **No clip, no wait.** Original |
| R5753-4 | any other item used on a target (goal 39 at 0x5AA3D0, 0x428CD0 → 0x462CC0) | Range 1, then the use. No art node. A spell in the item has its own casting goals. | **No clip.** Original |
| R5753-5 | an item picked up from the ground (goal 15 → 8 → 16 at 0x5A77D0) | Goal 16 has two nodes: 0x42A9B0 → 0x42AA70 takes the item, 0x42BD40 with animation 0 sets the **stand**. There is no bending down. | **No clip.** Original |
| R5753-6 | disarm traps and repair from the skill bar (0x57A320 → 0x4C7160) | A direct call of the check: no goal, no walk, no turn. Prowling (0x57A0A0) only switches the concealed state, whose stand and walk have their own animations. | **No clip.** Original |
| R5753-7 | use of a door, container or scenery (goals 38 and 81, 0x428A10) | The user has no art node; a door runs its own animation. | **No clip.** Original |
| R5753-8 | the clip itself (0x42CB10, 0x42CC80, 0x42BD40; names 0x41D510, 0x41DAE0; missing art 0x41DA40) | The pause is 1000 / the ART's rate, whole (100 ms when the header does not read); speed, haste and load do not enter. The first step comes at once, so frame 1 is the first one seen; the step on the last frame ends the clip and one more pause passes before the stand. The reader measured the installed skill ARTs of the critter bodies: 9 frames, 7 per second, action frame 8, so that frame at 994 ms and the stand at 1278 ms by this arithmetic. The file is named without weapon and shield, with the worn armour; the missing-art table has no row for 12 (nor 14). | Original; built in `ActionClip`, which the NPCs' clips are to use too |

**What ends the clip** (R5753-2): any end of its run. A new order (level 3), a turn-based round's start, stun, knock-down and death, a change of map. A plain hit does not. The check, the action points and the item are done by then, so only the picture is lost.

**The NPC's clips** are not the hero's: goal 34 (0x5A99D0, the generic skill with the effect on the action frame), goal 67 (0x5ADBD0, the lock-pick loops) and goal 86 with the same failure branch. They are
[#5754](https://github.com/Simarglok/arcanum-steamwoven/issues/5754).

**Open:** a game loaded in the middle of the clip goes on here without the picture, and the run still ends in time; whether the original's load resumes the picture was not read.
