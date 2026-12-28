# Who jumps a window, and how (ARC-AI-5777)

2026-12-27, one Opus reader: the decompiled exports, the goal node records decoded from the 1.0.7.4 image, the ART headers of the installed archives; no oracle run. It continues [W1 to W7](../locomotion-evidence.md#windows-s-o-d) and
[GT229](../../architecture/goal-table.md). Source: [#5777](https://github.com/Simarglok/arcanum-steamwoven/issues/5777). All F1.

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5777-1 | who may (0x45F570) | The art the critter is drawn with now decides, for the hero and an NPC alike: art class 2 (critter) may, class 12 (monster) only with species 2, every other may not, so no unique NPC art. The function asks no flag, but the path set-up asks one before it: 0x426560 and the flag builder 0x4257E0 refuse a critter with the polymorph spell flag (0x20000) doors and windows alike, whatever its art; 0x425BF0 has no such test. The spell itself gives species 20, which jumps nothing, so only a flag stored on a jumping art would differ: not built. The route search of a body that may not meets a window as a wall (path flag 0x4 from 0x425BF0 and 0x426560, read in 0x43FE00), and node 11 (0x4288A0) ends its run. | Original, built in both modes (`WindowJumpRules.MayJump`) |
| R5777-2 | when (0x425BF0, 0x41F9F0, goals 5, 61 and 80) | Always: no goal, fight or time of day is asked. A daily walk, a wander, a follower, an approach and a flight all price a window at 50 over the step, so a townsman leaves its house by the window when that is the cheaper way. | Original, built. Steamwoven: a calm NPC that nobody leads goes by the door while there is a way, past a critter in the doorway too, and does not step along its facing through a window (`CalmNpcJumpsWindows`); it leaves a burning way for a window or a longer way without fire (ARC-AI-6364) |
| R5777-3 | the change of tile (0x42D910, 0x42CAA0, 0x42F000) | In the pass that steps the clip to its action frame. The first frame step comes at once and each frame waits 1000 / the ART's own rate, so action frame 2 at 8 frames a second is reached 125 ms after the start, not 250 as HL2 said (GT229 found the same). The clip of 9 frames lasts 1,125 ms; Speed and gait change nothing. | Original, built for the hero, the companions and the NPCs |
| R5777-4 | the clip (0x42BD40, 0x42D7D0) | Animation 13 of the body's own art. Every installed body of class 2 and of species 2 that has a walk ART has one: 9 frames, 8 a second, action frame 2, but one body whose action frame is 8 (875 ms). | Original, built (drawn from `AreaBodyMoves.Vault`, timed by `AreaCritterArtFiles.Timing`) |
| R5777-5 | a closed window (0x4284F0, goals 11, 12, 70 to 72) | Opened as a door before the jump and closed by its own run 1,500 ms later. Nothing on this path breaks it. An NPC whose AI row denies portals passes empty and broken windows only. | Original, built before (GT49, DN1 to DN3) |
| R5777-6 | a turn of a round (nodes 6 and 9) | The window test comes before the row a fast walk covers at once, so a window on the first tile is jumped as on any walk; a later one is not asked. | Original, built for NPCs as ARC-COMBAT-5524 did for the hero |
| R5777-7 | a cut jump (0x44E2C0, 0x42B090) | An interrupt of level 3 or above ends it; the critter stands on the tile it is on, centred. Nothing completes the jump or takes it back. | Original, as every ended step here |
| R5777-8 | cost, landing and end (0x433270, 0x4305D0, 0x42F140) | The jump is free in a round, springs no trap where it lands, and ends the whole run when it is the last step of a segment. | Built by ARC-AI-6352 ([R6352](ARC-AI-6352.md)) |

Two oddities of 0x42CAA0 and 0x42F140 (a second window in one segment plays the clip without the move; a window as the segment's first step replays the path from its start) are read by static flow only and are not built: they are
technical bugs.

## Before and after

An NPC did cross windows before, although the coverage matrix said it never does: the step was open to every walker, so also to a wolf or a unique NPC, and it was walked at the walk's pace with the walk's drawing. Counted on that code over
every map of the installed game and the town sectors of the main map (every NPC's way between its standpoints and waypoints, at the start of the game): the ways of three NPCs in two towns lead through a window,
two townsmen and one unique NPC, which now goes by the door. A fight or a follower meets a window wherever one can be opened.

Not read: the damage of a fire on the landing tile and the sound of the clip's frames.
