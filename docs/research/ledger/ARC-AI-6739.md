# A foe heard behind a wall (ARC-AI-6739)

2026-12-30, one Opus reader (`arc-exe-reader`), the exports of the retail 1.0.7.4 executable only, F1 unless noted, no oracle run. Source: [#6739](https://github.com/Simarglok/arcanum-steamwoven/issues/6739). Goes on from
[HS3-HS9, AW6](npc-ai.md), [R6288-1, R6288-2](ARC-AI-6288.md) and [R6729-2](ARC-SCRIPT-6729.md).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6739-1 | a target that is only heard (scan 0x4AB460, kill on sight 0x4AE120, validity 0x4AB990, setter 0x4AABE0, danger update 0x4A92D0) | Hearing or sight is enough, and nothing up to the setter asks for a line or a path. A wall takes 2 off the hearing distance (AW6): Perception 9 hears a critter 3 tiles away through one wall. So a beast with the kill-on-sight flag takes a townsman behind a wall as its focus. | Original, in both modes |
| R6739-2 | who answers it (kill on sight 0x4AE120, protect 0x4AE3A0, upset 0x4ADCC0) | A critter whose foe is after itself protects itself (SELF), whatever its class. Then upset compares the foe's leader with its own without a null test: two missing leaders are equal, PARTY, no target (HS9, checked in the listing, F2). So protection and the help of an ally never make a leaderless townsman answer a leaderless beast before its first blow: he stays calm, keeps his routine and can be talked to. The reasons that come before this branch (the kill-on-sight flag, the alignment gap, a decoy) do not ask upset; Doc has none of them. | Original bug; switch `UpsetPartyMatchesMissingLeader` |
| R6739-3 | the same in Steamwoven | Not in the original: HS9 is corrected there, so the townsman does answer. The project decides how far: only while he has a clear line to the foe from where he stands (he may shoot or cast), or a blow or a shot from some cell of the walk the attack takes (`AreaAiHost.ComesToBlows`; living critters in the way do not count). It is asked at each AI pass, so he answers as soon as there is a way. The same holds for a leaderless NPC that helps an ally against a leaderless foe or the hero. | Rule of the project, under the same switch |
| R6739-4 | the way to a target behind a wall (0x4280D0, direct attempt 0x41F840, search 0x41F9F0) | With flag 0x1 the last step, into the target's own tile, is tested for nothing: no wall, no portal. A walker 3 tiles from its foe with the wall on the last edge gets the way to the inner side of the wall, not the way round through the door. A wall on an earlier edge does stop it. | Original |
| R6739-5 | after "attack impossible" (0x4294F0, node 2 of goal 18; 0x4AD200, 0x4A8570, 0x4AC6E0) | No counter, no time limit, no given-up mark for a critter: each pass keeps the valid focus and starts the same attack (R6288-2). The hour, sleep and wandering do not end it, for a fighter has no routine; neither does the hero's distance. It ends when the focus becomes invalid (more than 20 tiles, dead, gone, unseen). A reloaded sector may put the fighter back on its standpoint; the focus stays. | Original, in both modes |
| R6739-6 | the talk (0x4AD800, 0x42ACD0, 0x57CC70, 0x567460) | Any combat focus refuses it, whoever it is, and a click changes neither the focus nor a run. | Original, in both modes |

What happened to Doc Roberts: a beast (prototype 28373, AI row 19, kill-on-sight, no leader) stands at (90200, 84149), west of his house, and wanders four tiles around. When it comes to (90205, 84149), beside the wall, it hears
him at (90208, 84148) and takes him as its focus (R6739-1). It cannot open doors, and the wall is on its first step, so its attack is impossible. In Steamwoven Doc heard it too and answered it (HS9 corrected), walked to
(90206, 84149), the inner side of the wall (R6739-4; the way round through the door is longer than the 16 steps of `RoutePlanner.PlanStrike`), and stood there for good (R6739-5), refusing every talk (R6739-6). In the original only the
beast has a focus.

How often, before the change, in the quest kit: the hero in the town, 1200 frames, seeds 0 to 23: one start (16); the hero on its way to Doc, seeds 0 to 31: one start (8). Black Root, Stillwater, Dernholm and Tarant, seeds 0 to 3
each: no NPC had an NPC as its focus. After the change Doc stays calm in all of them.

Limits: that the original's Doc stays calm is read in the code, not run. An NPC that already fights keeps a focus it can no longer reach, as in the original (R6739-5): the rule decides only whom a leaderless NPC answers. A clear line is
enough, so a townsman who sees a foe across water or through a window takes it as its focus and cannot get at it without a shot or a spell. An NPC that takes a foe by its kill-on-sight flag or the alignment gap is not held back, in both modes, as in the
original. Planning the walk asks a closed door's unlock script (TQ11: one installed door, script 1151), in the original only from a walk, in Steamwoven also from this question. How a stored
focus resolves after a load was not read.
