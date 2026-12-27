# A follower raises the dead hero (ARC-COMBAT-6345)

2026-12-28: read from the decompiled C of the retail 1.0.7.4 executable for [#6345](https://github.com/Simarglok/arcanum-steamwoven/issues/6345); F1, one reader, nothing run.
What the raise itself does to the art is [R6321-1](ARC-COMBAT-6321.md); the heal helper is SP1 and SP2 in [npc-ai](npc-ai.md).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6345-1 | a follower raises the dead PC (kill 0x45DA20, AI tick 0x4AD200, pass 0x4A84F0, heal 0x4A8940 and 0x4A8AA0, chooser 0x4ABF10, eligibility 0x4AE720, area test 0x4F2D20) | The PC's death makes no follower leave, the followers' passes go on, and neither the leader getters nor the chooser nor the area of spell 64 refuses a dead PC. So a follower that knows Resurrect or carries an item with it casts it at the dead leader, subject to the ordinary refusals (cost, fail chance, line of fire). | Original |
| R6345-2 | the death screen's event (0x57D410, sub-code 10; dying goal's end 0x42FF40) | It is queued when the dying goal ends with the PC still dead, 5 s ahead, and does nothing when the PC lives by then. A raise does not remove it. | Original |

With the installed data: Virgil holding the scroll of Resurrect (prototype 11143) raises the hero about a second after the death (`QuestScenarioFollowerRaisesHeroRealDataTests`).
