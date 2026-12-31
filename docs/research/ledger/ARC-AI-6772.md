# A frightened bystander and the guards (ARC-AI-6772)

2026-12-30, the exports of the retail 1.0.7.4 executable only, F1, no oracle run: read for [#6772](https://github.com/Simarglok/arcanum-steamwoven/issues/6772) and once more by an Opus reader (`arc-exe-reader`) for what could make
it rarer in the original than here. Goes on from [HS3-HS9, VB2-11, VBG3](npc-ai.md) and [R6739-2](ARC-AI-6739.md).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6772-1 | who is frightened (attack event 0x4A9650, noise 0x4A9E10, witness 0x4A9F10) | Every blow of a critter on a critter, a follower's too, is heard within 8 tiles (2 with a silent weapon, 15 with a loud one). An NPC that is no guard, has no NO_FLEE, is in no danger state, protects neither side and sees or hears the **victim** gets FLEE from the attacker. Nothing asks who the attacker is or who began. | Original, in both modes |
| R6772-2 | how long (0x4AC620, 0x4A92D0, 0x4AC660, 0x4AA300, setter 0x4AABE0; tick 0x4AD200, gate 0x4A8570) | The first pass that performs FLEE turns it into SURRENDER with the same source, without a condition. SURRENDER ends by a roll of 1 in 500 per AI pass at 80 % hit points or more, when the source is dead, unconscious or missing, by peace, or by an attack on him. The end of the fight, distance and time do not end it. A pass comes every 250 to 5000 game ms by the distance to the hero (none beyond 30 tiles), so he stays so for about 16 s of play beside the hero, 65 s at 5 tiles and 115 s at 10, on average. | Original, in both modes; ours agrees |
| R6772-3 | whom he calls (scan 0x4AB460, state read 0x4AAB00, validity 0x4AB990, protect 0x4AE3A0, upset 0x4ADCC0) | A calm NPC scans at every pass. The danger source of a fighting, fleeing or surrendered ally (field 0x11B, or 0xE6 for the last two) is its target when it is valid, the scanner protects the ally (a guard: one origin), upset is NONE and it perceives the source. Nothing asks whether the source ever fought the ally. So a guard attacks any follower of the hero who frightened a townsman by striking a robber. A follower is no PARTY to a leaderless guard, for his leader is the hero; the hero himself is (HS9). | Original, doubtful behaviour: switch `FrightenedBystanderCallsHelp` |
| R6772-4 | the same in Steamwoven | Not in the original. A fleeing or surrendered ally calls only against a source that fought it: the source hit it last (field 0x11C), stands on its enemy list, or is in COMBAT_FOCUS on it. The rule asks nothing about who the source is. | Rule of the project, under the same switch |
| R6772-5 | what still brings the guard in Steamwoven | A blow and a noticed theft raise the attack event, which writes who-hit-me-last and puts the attacker's party on the enemy list. A death writes the killer as the dead one's focus (0x45DA20), which avenge (0x4AE450) reads. A guard that sees the blow itself answers by the witness rule. An ally in COMBAT_FOCUS calls as before. What no longer does: a townsman who only saw a real assault or murder and ran. A guard who later meets him, but neither the victim nor the body, stays calm; under the Original rules he may attack a companion then. | Unchanged but for that witness |

How rare it is. The headless kit played the robbery with seeds 0 to 15 and watched whom a guard took as its target, up to 900 frames after the last robber fell (one survey on 2026-12-30; the committed `QuestScenarioRobberyGuardsRealDataTests` repeats four pairs of seed and party under
Steamwoven rules, and seed 4 with Virgil was red there without the rule):

Measured before ARC-WORLD-6794:

| Rules | Virgil | Sogg Mead Mug | both |
| --- | --- | --- | --- |
| Original | 0 of 16 | 2 of 16 (seeds 0 and 9; with seed 9 a guard then took the hero too) | 0 of 16 |
| Steamwoven with this rule | 0 of 16 | 0 of 16 | 0 of 16 |

Before the rule the issue's chain met it under Steamwoven rules with 1 seed of 16 (seed 4, Virgil). Since ARC-WORLD-6794 the hero waits at a shut door for its first frames, which
moves the rolls: of the seeds 0 to 479 only 303 brings it (Virgil), which the scenarios now use, and with Sogg
no guard turns on him under the Original rules with seeds 0 and 9 any more. It needs a townsman within 8 tiles who notices the struck robber, a companion whose blow is the first he notices, and later a calm guard who
perceives both him and the companion, with the hero within 30 tiles.

The townsman of script 1823 has no fixed place: two of them walk rounds of waypoints from the map data (objects at (90236, 84179) and (90236, 84182)), and both rounds pass the bank's front at (90247, 84185) and (90244, 84184). The guards of
script 1934 walk such rounds there too. So whether one is near is the moment of the walk, in the original as here; the cell of the trace, (90245, 84185), lies on those rounds. Where exactly the original has them when the robbery begins was not measured.

Limits: read in the code, not run in the original. The callers of stop attacking (0x4AA4A0), which makes peace, were not compared with ours. The original re-arms an AI tick from the end of the frame, ours from the event's own time, so ours passes
slightly more often (at most a frame per pass); that shortens SURRENDER here and was left alone.
